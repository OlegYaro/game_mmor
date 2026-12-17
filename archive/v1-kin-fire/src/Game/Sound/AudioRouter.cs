using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Factions;
using Core.Residents;
using Core.Sim;
using Core.Trade;

namespace Game.Sound;

/// <summary>An event of the game for the sound: its key (<see cref="AudioEventKeys"/>) and the tile it happened on (-1: nowhere in particular).</summary>
/// <param name="Key">Event key.</param>
/// <param name="X">Tile column, or -1.</param>
/// <param name="Y">Tile row, or -1.</param>
/// <param name="Timbre">The voice of the sound (wave 3б.18): empty for the sound the data names, else the data's sound id with <c>_</c> and this appended when such a sound exists.</param>
public readonly record struct AudioCue(string Key, int X = -1, int Y = -1, string Timbre = "")
{
    /// <summary>True when the event has a place on the map.</summary>
    public bool HasPlace => X >= 0 && Y >= 0;
}

/// <summary>
/// Turns what happens in the simulation into <see cref="AudioCue"/>s (ADR 0017). It reads the event logs of Core like
/// <c>ResidentMessages</c> (by <c>Sequence</c>, each once; after the simulation was replaced it starts from the current
/// numbers, so a loaded game does not ring fifty old bells) and compares snapshots for what has no event: a finished
/// building, a new era. Core is only read. Without Godot: the tests drive it on real simulations.
/// </summary>
/// <remarks>
/// Iteration 2 (Б3, 03_combat_design §2.4): the blows and shots come from Core's channel of hits (<see cref="CombatFeed"/>). A blow
/// that lands thuds, a parried one (the lower quarter of the roll) clangs; how many single blows sound grows with the blows of the
/// last second (<see cref="BlowsPerCall"/>), and from <see cref="DinBlowsPerSecond"/> the single blows give way to the din of a
/// melee — one bus of the fight whose loudness follows its density. Shooters loosing in one tick sound once, as a volley; a charge
/// cries, a rout blows its horn.
/// </remarks>
public sealed class AudioRouter
{
    /// <summary>Blows a second from which the fight sounds as the din of a melee instead of single blows.</summary>
    public const int DinBlowsPerSecond = 20;

    /// <summary>Arrows loosed in one tick from which they sound as one volley.</summary>
    public const int VolleyArrows = 3;

    // Ticks the density of the blows is counted over (a second at 10 ticks a second).
    private const int DensityTicks = 10;

    private readonly Dictionary<EntityId, BuildingState> _sites = [];
    private readonly CombatHit[] _hits = new CombatHit[256];
    private readonly int[] _blowsByTick = new int[DensityTicks];
    private Simulation? _seen;
    private long _lastSeq;
    private long _densityTick = -1;
    private long _lastResident;
    private long _lastEconomy;
    private long _lastCombat;
    private long _lastFaction;
    private long _lastTrade;
    private long _lastBuilding;
    private long _lastLair;
    private long _lastChief;
    private long _lastCampaign;
    private long _lastTick;
    private DefId _era;

    /// <summary>Most hits reported in one call (the pool limits the voices anyway; this keeps a big melee cheap).</summary>
    public const int MaxHitsPerCall = 6;

    /// <summary>
    /// Appends the cues of everything that happened in <paramref name="sim"/> since the last call. The first call on a
    /// simulation only takes its current state and reports nothing.
    /// </summary>
    public void Collect(Simulation sim, List<AudioCue> cues)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(cues);
        if (sim.World is not { } world)
        {
            return;
        }

        if (!ReferenceEquals(sim, _seen))
        {
            Reset(sim, world);
            return;
        }

        if (sim.Tick == _lastTick)
        {
            return;
        }

        ReadFactions(world, cues);
        ReadCombat(world, cues);
        ReadResidents(world, cues);
        ReadEconomy(world, cues);
        ReadTrade(world, cues);
        ReadLairs(world, cues);
        ReadChief(world, cues);
        ReadCampaign(world, cues);
        ReadBuildingOrders(world, cues);
        CompareBuildings(sim, world, cues);
        ReadHits(sim, world, cues);
        CompareGates(sim, world, cues);
        if (world.ReachedEra != _era)
        {
            _era = world.ReachedEra;
            cues.Add(new AudioCue(AudioEventKeys.EraReached));
        }

        _lastTick = sim.Tick;
    }

    private void Reset(Simulation sim, GameWorld world)
    {
        _seen = sim;
        _lastResident = world.LastResidentEventSequence;
        _lastEconomy = world.LastEconomyEventSequence;
        _lastCombat = world.LastCombatEventSequence;
        _lastFaction = world.LastFactionEventSequence;
        _lastTrade = world.LastTradeEventSequence;
        _lastBuilding = world.LastBuildingEventSequence;
        _lastLair = world.LastLairEventSequence;
        _lastChief = world.LastChiefEventSequence;
        _lastCampaign = world.LastCampaignEventSequence;
        _lastTick = sim.Tick;
        _era = world.ReachedEra;
        _sites.Clear();
        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            _sites[owners[i]] = buildings[i].State;
        }

        _lastSeq = sim.CombatFeed.LastSeq;
        Array.Clear(_blowsByTick);
        _densityTick = -1;
    }

    /// <summary>Blows a second the fight has had over its last second (the density the din follows).</summary>
    public int BlowsPerSecond => _blowsByTick.Sum();

    /// <summary>
    /// How many single blows may sound in one call when the last second had <paramref name="blowsPerSecond"/>: one for a lone
    /// duel, more as the fight thickens (one more per four blows a second), at most <see cref="MaxHitsPerCall"/>; none from
    /// <see cref="DinBlowsPerSecond"/>, where the din of the melee sounds instead.
    /// </summary>
    public static int BlowsPerCall(int blowsPerSecond) =>
        blowsPerSecond >= DinBlowsPerSecond ? 0 : Math.Min(MaxHitsPerCall, 1 + (Math.Max(0, blowsPerSecond) / 4));

    // Wave 5b-2: the campaign's horn, drums, camp, storm, withdrawal and homecoming (the camp at its place when it has one).
    private void ReadCampaign(GameWorld world, List<AudioCue> cues)
    {
        foreach (Core.Raids.CampaignEvent e in world.CampaignEvents)
        {
            if (e.Sequence <= _lastCampaign)
            {
                continue;
            }

            string? key = e.Kind switch
            {
                Core.Raids.CampaignEventKind.Mustered => AudioEventKeys.CampaignMustered,
                Core.Raids.CampaignEventKind.SetOut => AudioEventKeys.CampaignSetOut,
                Core.Raids.CampaignEventKind.Camped => AudioEventKeys.CampaignCamped,
                Core.Raids.CampaignEventKind.Assault => AudioEventKeys.CampaignAssault,
                Core.Raids.CampaignEventKind.Withdraw => AudioEventKeys.CampaignWithdraw,
                Core.Raids.CampaignEventKind.Report => AudioEventKeys.CampaignHome,
                _ => null,
            };
            if (key is not null)
            {
                cues.Add(e.Tile >= 0 && e.Kind == Core.Raids.CampaignEventKind.Camped
                    ? new AudioCue(key, e.Tile % world.Size, e.Tile / world.Size)
                    : new AudioCue(key));
            }
        }

        _lastCampaign = world.LastCampaignEventSequence;
    }

    private void ReadFactions(GameWorld world, List<AudioCue> cues)
    {
        foreach (FactionEvent e in world.FactionEvents)
        {
            if (e.Sequence <= _lastFaction)
            {
                continue;
            }

            string? key = e.Kind switch
            {
                FactionEventKind.RaidWarning or FactionEventKind.RetaliationWarning => AudioEventKeys.RaidWarning,
                FactionEventKind.RaidArrived => AudioEventKeys.RaidArrived,
                FactionEventKind.RaidDefeated => AudioEventKeys.RaidDefeated,
                FactionEventKind.RaidRetreated => AudioEventKeys.RaidRetreated,
                FactionEventKind.RaidRepelled when e.Total > 0 => AudioEventKeys.Trophies,
                FactionEventKind.PlayerRaidStarted => AudioEventKeys.PlayerRaidStarted,
                FactionEventKind.PlayerRaidEnded when e.Reason is "plundered" or "destroyed" => AudioEventKeys.PlayerRaidWon,
                FactionEventKind.PlayerRaidEnded when e.Reason == "beaten" => AudioEventKeys.PlayerRaidLost,

                // Wave 6: the living world — the camp falls under the banner, the tribute, the captives.
                FactionEventKind.CampSubjugated => AudioEventKeys.CampSubjugated,
                FactionEventKind.TributePaid => AudioEventKeys.TributePaid,
                FactionEventKind.CaptiveReleased or FactionEventKind.CaptiveRansomed or FactionEventKind.CampReleased => AudioEventKeys.CaptiveFreed,
                _ => null,
            };
            // The horn of a raid warned or arrived is the voice of its camp's character.
            Add(cues, key, timbre: e.Kind is FactionEventKind.RaidWarning or FactionEventKind.RetaliationWarning or FactionEventKind.RaidArrived && _seen is { } seen
                ? HornTimbreOf(seen, e.Settlement) : string.Empty);
        }

        _lastFaction = world.LastFactionEventSequence;
    }

    private void ReadCombat(GameWorld world, List<AudioCue> cues)
    {
        foreach (CombatEvent e in world.CombatEvents)
        {
            if (e.Sequence <= _lastCombat)
            {
                continue;
            }

            string? key = e.Kind switch
            {
                CombatEventKind.AlarmChanged => e.Name == "on" ? AudioEventKeys.AlarmOn : AudioEventKeys.AlarmOff,
                CombatEventKind.HeroDowned => AudioEventKeys.HeroDowned,
                CombatEventKind.EnemyKilled => AudioEventKeys.EnemyKilled,
                CombatEventKind.GateBroken => AudioEventKeys.GateBroken,
                CombatEventKind.LadderPlaced => AudioEventKeys.LadderPlaced,
                CombatEventKind.CommandRejected => AudioEventKeys.CommandRejected,
                CombatEventKind.LootReturned => AudioEventKeys.LootReturned,
                CombatEventKind.MilitiaChanged when e.Name == "on" => AudioEventKeys.MilitiaCalled,
                CombatEventKind.MilitiaChanged when e.Name == "off" => AudioEventKeys.MilitiaDismissed,
                CombatEventKind.StoneThrown => AudioEventKeys.StoneDropped,
                CombatEventKind.OilPoured => AudioEventKeys.OilPoured,
                CombatEventKind.LadderPushed => AudioEventKeys.LadderPushed,
                CombatEventKind.EngineBuilt when e.Reason.Length == 0 => AudioEventKeys.EngineBuilt,
                CombatEventKind.EngineDestroyed => AudioEventKeys.EngineDestroyed,
                CombatEventKind.Sortie => AudioEventKeys.Sortie,
                CombatEventKind.CauldronFitted when e.Name == "ready" => AudioEventKeys.CauldronReady,
                CombatEventKind.SquadCharged => AudioEventKeys.BattleCry,
                CombatEventKind.SquadRouted => AudioEventKeys.Rout,
                CombatEventKind.WallBreached => AudioEventKeys.WallBreached,
                _ => null,
            };

            // The militia's X and Y are counts, not a tile; a squad's cry and horn sound where its leader stands.
            bool placed = e.Kind != CombatEventKind.MilitiaChanged;
            if (e.Kind is CombatEventKind.SquadCharged or CombatEventKind.SquadRouted && world.Combatants.Has(e.Subject)
                && _seen!.Positions.TryGet(e.Subject, out Position leader))
            {
                Add(cues, key, leader.TileX, leader.TileY);
                continue;
            }

            Add(cues, key, placed ? e.X : -1, placed ? e.Y : -1);
        }

        _lastCombat = world.LastCombatEventSequence;
    }

    private void ReadResidents(GameWorld world, List<AudioCue> cues)
    {
        foreach (ResidentEvent e in world.ResidentEvents)
        {
            if (e.Sequence <= _lastResident)
            {
                continue;
            }

            string? key = e.Kind switch
            {
                ResidentEventKind.Arrived or ResidentEventKind.Spawned => AudioEventKeys.ResidentArrived,
                ResidentEventKind.LeftHungry or ResidentEventKind.Left => AudioEventKeys.ResidentLeft,
                ResidentEventKind.Killed => AudioEventKeys.ResidentKilled,
                ResidentEventKind.ProfessionChanged => AudioEventKeys.ResidentTrade,
                _ => null,
            };
            Add(cues, key, e.X, e.Y);
        }

        _lastResident = world.LastResidentEventSequence;
    }

    private void ReadEconomy(GameWorld world, List<AudioCue> cues)
    {
        foreach (EconomyEvent e in world.EconomyEvents)
        {
            if (e.Sequence <= _lastEconomy)
            {
                continue;
            }

            string? key = e.Kind switch
            {
                EconomyEventKind.FoodLow or EconomyEventKind.FoodShortage => AudioEventKeys.FoodLow,
                EconomyEventKind.Tax when e.Amount > 0 => AudioEventKeys.Tax,
                EconomyEventKind.Found => AudioEventKeys.Found,
                EconomyEventKind.SeasonBegan when e.Item == "winter" => AudioEventKeys.WinterCame,
                EconomyEventKind.Firewood when e.Lost > 0 => AudioEventKeys.ColdHouses,
                EconomyEventKind.ArmyDebt => AudioEventKeys.ArmyDebt,
                _ => null,
            };
            Add(cues, key);
        }

        _lastEconomy = world.LastEconomyEventSequence;
    }

    // Wave 4: the places of power (the daily income is silent: the tax has its coins already).
    private void ReadLairs(GameWorld world, List<AudioCue> cues)
    {
        foreach (Core.Loot.LairEvent e in world.LairEvents)
        {
            if (e.Sequence <= _lastLair)
            {
                continue;
            }

            string? key = e.Kind switch
            {
                Core.Loot.LairEventKind.GuardSeen => AudioEventKeys.LairGuard,
                Core.Loot.LairEventKind.Taken => AudioEventKeys.LairTaken,
                _ => null,
            };
            Add(cues, key);
        }

        _lastLair = world.LastLairEventSequence;
    }

    // Wave 5a: the chief's rise, gear, finds and talents (the fame itself is silent: it comes with its deed's own sound). Wave 5b: the
    // decrees, the milestones, the outcome of the party, the setback and the empty settlement.
    private void ReadChief(GameWorld world, List<AudioCue> cues)
    {
        foreach (Core.Heroes.ChiefEvent e in world.ChiefEvents)
        {
            if (e.Sequence <= _lastChief)
            {
                continue;
            }

            string? key = e.Kind switch
            {
                Core.Heroes.ChiefEventKind.LevelUp => AudioEventKeys.ChiefRose,
                Core.Heroes.ChiefEventKind.GearFound when e.Amount == 1 => AudioEventKeys.GearWorn,
                Core.Heroes.ChiefEventKind.GearChanged => AudioEventKeys.GearWorn,
                Core.Heroes.ChiefEventKind.GearFound or Core.Heroes.ChiefEventKind.BlueprintFound => AudioEventKeys.ChiefFound,
                Core.Heroes.ChiefEventKind.TalentChosen => AudioEventKeys.TalentChosen,
                Core.Heroes.ChiefEventKind.EdictIssued => AudioEventKeys.EdictIssued,
                Core.Heroes.ChiefEventKind.MilestoneReached => AudioEventKeys.Milestone,
                Core.Heroes.ChiefEventKind.Victory => AudioEventKeys.PartyWon,
                Core.Heroes.ChiefEventKind.Defeat => AudioEventKeys.PartyLost,
                Core.Heroes.ChiefEventKind.Setback => AudioEventKeys.Setback,
                Core.Heroes.ChiefEventKind.Deserted => AudioEventKeys.Deserted,
                _ => null,
            };
            Add(cues, key);
        }

        _lastChief = world.LastChiefEventSequence;
    }

    private void ReadTrade(GameWorld world, List<AudioCue> cues)
    {
        foreach (TradeEvent e in world.TradeEvents)
        {
            if (e.Sequence <= _lastTrade)
            {
                continue;
            }

            string? key = e.Kind switch
            {
                TradeEventKind.CaravanArrived => AudioEventKeys.CaravanArrived,
                TradeEventKind.Bought or TradeEventKind.Sold => AudioEventKeys.Deal,
                TradeEventKind.Refused => AudioEventKeys.TradeRefused,
                _ => null,
            };
            bool placed = e.Tile >= 0 && e.Kind == TradeEventKind.CaravanArrived;
            Add(cues, key, placed ? e.Tile % world.Size : -1, placed ? e.Tile / world.Size : -1);
        }

        _lastTrade = world.LastTradeEventSequence;
    }

    private void ReadBuildingOrders(GameWorld world, List<AudioCue> cues)
    {
        foreach (BuildingEvent e in world.BuildingEvents)
        {
            if (e.Sequence <= _lastBuilding)
            {
                continue;
            }

            string? key = e.Result switch
            {
                BuildResult.None => null,
                BuildResult.Ok => e.Command switch
                {
                    PlaceBuildingCommand.KindName or UpgradeBuildingCommand.KindName or UpgradeWallLineCommand.KindName or MoveBuildingCommand.KindName
                        or BuildRoadCommand.KindName or PlaceRingCommand.KindName => AudioEventKeys.BuildingPlaced,
                    DemolishBuildingCommand.KindName or CancelBuildingCommand.KindName => AudioEventKeys.BuildingRemoved,
                    _ => null,
                },
                _ => AudioEventKeys.BuildingRefused,
            };
            Add(cues, key, e.X, e.Y);
        }

        _lastBuilding = world.LastBuildingEventSequence;
    }

    // A building of the player's settlement that was being built or upgraded and is active now is finished.
    private void CompareBuildings(Simulation sim, GameWorld world, List<AudioCue> cues)
    {
        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        if (owners.Length < _sites.Count)
        {
            // Something was pulled down: forget the gone ones (rare, so a fresh set is fine).
            var alive = new HashSet<EntityId>(owners.ToArray());
            foreach (EntityId gone in _sites.Keys.Where(k => !alive.Contains(k)).ToList())
            {
                _sites.Remove(gone);
            }
        }

        for (int i = 0; i < owners.Length; i++)
        {
            Building building = buildings[i];
            if (_sites.TryGetValue(owners[i], out BuildingState before) && before is BuildingState.Constructing or BuildingState.Upgrading
                && building.State == BuildingState.Active && building.Settlement == Building.PlayerSettlement)
            {
                (int width, int height) = Construction.FootprintOf(Construction.DefOf(sim.Content, building), building.Rotation);
                cues.Add(new AudioCue(AudioEventKeys.BuildingDone, building.X + (width / 2), building.Y + (height / 2)));
            }

            _sites[owners[i]] = building.State;
        }
    }

    // Б3: the hits written since the last call — the blows (a thud, a clang, or the din of a dense melee) and the shots (one sound a
    // tick, a volley from VolleyArrows) — in the order Core wrote them.
    private void ReadHits(Simulation sim, GameWorld world, List<AudioCue> cues)
    {
        int blows = 0;
        int sounded = 0;
        int arrows = 0;
        long arrowTick = -1;
        int arrowTile = -1;
        int dinTile = -1;
        int allowed = BlowsPerCall(BlowsPerSecond);
        CombatFeed feed = sim.CombatFeed;
        while (feed.LastSeq > _lastSeq)
        {
            int count = feed.ReadSince(_lastSeq, _hits);
            if (count == 0)
            {
                _lastSeq = feed.LastSeq;
                break;
            }

            for (int i = 0; i < count; i++)
            {
                CombatHit hit = _hits[i];
                if (hit.Kind == HitKind.Arrow && hit.FlightTicks > 0)
                {
                    if (hit.Tick != arrowTick)
                    {
                        SoundArrows(world, cues, arrows, arrowTile);
                        arrows = 0;
                        arrowTick = hit.Tick;
                        arrowTile = hit.FromTile;
                    }

                    arrows++;
                    continue;
                }

                if (hit.Kind is HitKind.Bolt or HitKind.Stone && hit.Building != EntityId.None && hit.ToTile >= 0)
                {
                    // Wave 4a: a ballista's bolt or a catapult's stone landing on a building (the defenders' dropped stone hits a fighter).
                    cues.Add(new AudioCue(hit.Kind == HitKind.Bolt ? AudioEventKeys.BoltShot : AudioEventKeys.CatapultHit, hit.ToTile % world.Size, hit.ToTile / world.Size));
                    continue;
                }

                if (hit.Kind != HitKind.Melee || hit.Target == EntityId.None)
                {
                    continue;
                }

                blows++;
                dinTile = hit.ToTile;
                if (sounded < allowed && hit.ToTile >= 0)
                {
                    bool parry = !hit.Killed && Game.World.LifeMath.IsParry(hit.Damage, hit.RollMin, hit.RollMax);
                    cues.Add(new AudioCue(parry ? AudioEventKeys.Parry : AudioEventKeys.Hit, hit.ToTile % world.Size, hit.ToTile / world.Size));
                    sounded++;
                }
            }

            _lastSeq = _hits[count - 1].Seq;
        }

        SoundArrows(world, cues, arrows, arrowTile);
        CountBlows(sim.Tick, blows);
        if (BlowsPerSecond >= DinBlowsPerSecond && dinTile >= 0)
        {
            cues.Add(new AudioCue(AudioEventKeys.Din, dinTile % world.Size, dinTile / world.Size));
        }
    }

    // The arrows of one tick: one string, or a volley from VolleyArrows.
    private static void SoundArrows(GameWorld world, List<AudioCue> cues, int arrows, int tile)
    {
        if (arrows > 0 && tile >= 0)
        {
            cues.Add(new AudioCue(arrows >= VolleyArrows ? AudioEventKeys.Volley : AudioEventKeys.ArrowShot, tile % world.Size, tile / world.Size));
        }
    }

    // Keeps the blows of the last DensityTicks ticks, by tick (the ticks with no call count as quiet).
    private void CountBlows(long tick, int blows)
    {
        if (_densityTick >= 0)
        {
            for (long t = _densityTick + 1; t < tick && t <= _densityTick + DensityTicks; t++)
            {
                _blowsByTick[(int)(t % DensityTicks)] = 0;
            }
        }

        if (tick != _densityTick)
        {
            _blowsByTick[(int)(tick % DensityTicks)] = 0;
        }

        _blowsByTick[(int)(tick % DensityTicks)] += blows;
        _densityTick = tick;
    }

    // Wave 5b-1: a gate struck since the last call (a ram's blow or a fighter's): the dull thud at the gate, at most one a gate.
    private void CompareGates(Simulation sim, GameWorld world, List<AudioCue> cues)
    {
        ReadOnlySpan<EntityId> owners = world.Durabilities.Entities;
        Span<Core.Siege.Durability> values = world.Durabilities.Values;
        int hits = 0;
        for (int i = 0; i < owners.Length && hits < MaxHitsPerCall; i++)
        {
            if (values[i].LastDamageTick > _lastTick && values[i].Hp > 0 && world.Buildings.TryGet(owners[i], out Building b))
            {
                cues.Add(new AudioCue(AudioEventKeys.RamHit, b.X, b.Y));
                hits++;
            }
        }
    }

    private static void Add(List<AudioCue> cues, string? key, int x = -1, int y = -1, string timbre = "")
    {
        if (key is not null)
        {
            cues.Add(new AudioCue(key, x, y, timbre));
        }
    }

    /// <summary>
    /// Step 3b, wave 3б.18 (VIS-26): the voice of the horn of the camp <paramref name="settlement"/>: <c>cunning</c> or <c>cautious</c> by the camp's
    /// character (<see cref="Game.World.CampLook"/>), empty for the furious (the war horn as it was), for a settlement of no raiding race and for none.
    /// </summary>
    public static string HornTimbreOf(Simulation sim, int settlement)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (settlement <= 0 || sim.World is not { } world || !StrategicSettlements.TryGet(world, settlement, out SettlementRecord camp)
            || !Game.World.ClanCrest.IsRaidingCamp(sim, camp.Faction))
        {
            return string.Empty;
        }

        return Game.World.CampLook.CharacterOf(sim, settlement) switch
        {
            Game.World.CampCharacter.Cunning => "cunning",
            Game.World.CampCharacter.Cautious => "cautious",
            _ => string.Empty,
        };
    }
}
