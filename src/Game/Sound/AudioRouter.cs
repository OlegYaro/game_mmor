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
public readonly record struct AudioCue(string Key, int X = -1, int Y = -1)
{
    /// <summary>True when the event has a place on the map.</summary>
    public bool HasPlace => X >= 0 && Y >= 0;
}

/// <summary>
/// Turns what happens in the simulation into <see cref="AudioCue"/>s (ADR 0017). It reads the event logs of Core like
/// <c>ResidentMessages</c> (by <c>Sequence</c>, each once; after the simulation was replaced it starts from the current
/// numbers, so a loaded game does not ring fifty old bells) and compares snapshots for what has no event: a finished
/// building, a new era, a loosed arrow, a blow that hurt. Core is only read. Without Godot: the tests drive it on real
/// simulations.
/// </summary>
public sealed class AudioRouter
{
    private readonly Dictionary<EntityId, BuildingState> _sites = [];
    private readonly HashSet<int> _arrows = [];
    private readonly HashSet<int> _arrowsNow = [];
    private Simulation? _seen;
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
        CompareArrows(world, cues);
        CompareHits(sim, world, cues);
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

        _arrows.Clear();
        foreach (Projectile arrow in world.Combat.Projectiles)
        {
            _arrows.Add(arrow.Id);
        }
    }

    // Wave 5b-2: the campaign's horn, drums, camp, storm, withdrawal, homecoming and razed huts (at their place when they have one).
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
                Core.Raids.CampaignEventKind.HutRazed => AudioEventKeys.HutRazed,
                _ => null,
            };
            if (key is not null)
            {
                cues.Add(e.Tile >= 0 && e.Kind is Core.Raids.CampaignEventKind.Camped or Core.Raids.CampaignEventKind.HutRazed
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

                // Wave 6: the living world — the camp falls under the banner, the tribute, the captives, the neighbours' orders, the ally's guards.
                FactionEventKind.CampSubjugated => AudioEventKeys.CampSubjugated,
                FactionEventKind.TributePaid => AudioEventKeys.TributePaid,
                FactionEventKind.CaptiveReleased or FactionEventKind.CaptiveRansomed or FactionEventKind.CampReleased => AudioEventKeys.CaptiveFreed,
                FactionEventKind.OrderGiven => AudioEventKeys.OrderNew,
                FactionEventKind.OrderDone => AudioEventKeys.OrderDone,
                FactionEventKind.OrderFailed => AudioEventKeys.OrderFailed,
                FactionEventKind.AllyArrived => AudioEventKeys.AllyArrive,
                _ => null,
            };
            Add(cues, key);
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
                CombatEventKind.CallToArmsChanged when e.Name == "on" => AudioEventKeys.CallToArms,
                CombatEventKind.HeroDowned => AudioEventKeys.HeroDowned,
                CombatEventKind.EnemyKilled => AudioEventKeys.EnemyKilled,
                CombatEventKind.GateBroken => AudioEventKeys.GateBroken,
                CombatEventKind.LadderPlaced => AudioEventKeys.LadderPlaced,
                CombatEventKind.CommandRejected => AudioEventKeys.CommandRejected,
                CombatEventKind.LootReturned => AudioEventKeys.LootReturned,
                CombatEventKind.OutOfAmmo => AudioEventKeys.NoArrows,
                CombatEventKind.MilitiaChanged when e.Name == "on" => AudioEventKeys.MilitiaCalled,
                CombatEventKind.MilitiaChanged when e.Name == "off" => AudioEventKeys.MilitiaDismissed,
                CombatEventKind.StoneThrown => AudioEventKeys.StoneDropped,
                CombatEventKind.OilPoured => AudioEventKeys.OilPoured,
                CombatEventKind.LadderPushed => AudioEventKeys.LadderPushed,
                CombatEventKind.EngineBuilt when e.Reason.Length == 0 => AudioEventKeys.EngineBuilt,
                CombatEventKind.EngineDestroyed => AudioEventKeys.EngineDestroyed,
                CombatEventKind.Sortie => AudioEventKeys.Sortie,
                CombatEventKind.CauldronFitted when e.Name == "ready" => AudioEventKeys.CauldronReady,
                _ => null,
            };

            // The militia's X and Y are counts, not a tile.
            bool placed = e.Kind != CombatEventKind.MilitiaChanged;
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
                EconomyEventKind.Feast when e.Amount > 0 => AudioEventKeys.Feast,
                EconomyEventKind.Grumbling => AudioEventKeys.Grumbling,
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
                Core.Loot.LairEventKind.CaptiveFreed => AudioEventKeys.LairCaptive,
                Core.Loot.LairEventKind.AttackWarned or Core.Loot.LairEventKind.Attacked => AudioEventKeys.LairThreat,
                Core.Loot.LairEventKind.Defended => AudioEventKeys.LairDefended,
                Core.Loot.LairEventKind.Plundered => AudioEventKeys.LairPlundered,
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
                TradeEventKind.Bought or TradeEventKind.Sold or TradeEventKind.Hired => AudioEventKeys.Deal,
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
                        => AudioEventKeys.BuildingPlaced,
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

    // A projectile id not seen before was just loosed.
    private void CompareArrows(GameWorld world, List<AudioCue> cues)
    {
        _arrowsNow.Clear();
        foreach (Projectile arrow in world.Combat.Projectiles)
        {
            _arrowsNow.Add(arrow.Id);
            if (!_arrows.Contains(arrow.Id) && arrow.FromTile >= 0)
            {
                cues.Add(new AudioCue(AudioEventKeys.ArrowShot, arrow.FromTile % world.Size, arrow.FromTile / world.Size));
            }
        }

        _arrows.Clear();
        _arrows.UnionWith(_arrowsNow);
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

    // A fighter hurt since the last call was hit (melee or an arrow landing): the clash at its place.
    private void CompareHits(Simulation sim, GameWorld world, List<AudioCue> cues)
    {
        ReadOnlySpan<EntityId> fighters = world.Combatants.Entities;
        Span<Combatant> states = world.Combatants.Values;
        int hits = 0;
        for (int i = 0; i < fighters.Length && hits < MaxHitsPerCall; i++)
        {
            if (states[i].LastDamageTick > _lastTick && sim.Positions.TryGet(fighters[i], out Position position))
            {
                cues.Add(new AudioCue(AudioEventKeys.Hit, position.TileX, position.TileY));
                hits++;
            }
        }
    }

    private static void Add(List<AudioCue> cues, string? key, int x = -1, int y = -1)
    {
        if (key is not null)
        {
            cues.Add(new AudioCue(key, x, y));
        }
    }
}
