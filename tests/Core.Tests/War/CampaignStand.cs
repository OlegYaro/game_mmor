using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Determinism;
using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Sim;

namespace Core.Tests.War;

/// <summary>How the campaign of a <see cref="CampaignStand"/> storms (06_siege_research §7.3; 07_critic_siege С22, С27).</summary>
internal enum CampaignStandTactic
{
    /// <summary>«Штурм!» and nothing else (campaign_auto).</summary>
    Storm,

    /// <summary>Half the swordsmen carry a ladder to the weakest stretch of wall and climb it, the rest storm the gate (campaign_ladders).</summary>
    Ladders,

    /// <summary>Strike until a quarter is badly hurt, back to the field camp to heal, strike again (campaign_kite).</summary>
    Kite,
}

/// <summary>What a <see cref="CampaignStand"/> came to.</summary>
/// <param name="Taken">The camp was plundered.</param>
/// <param name="Report">The campaign's report.</param>
/// <param name="Strikes">Storms sounded.</param>
/// <param name="Ticks">Ticks from the call to the way home.</param>
/// <param name="CampSorties">Sorties of the camp's garrison while the campaign was out.</param>
/// <param name="SoldiersLost">Soldiers of the default fighters that fell.</param>
/// <param name="EnginesLost">Engines of the default fighters that were destroyed.</param>
internal sealed record CampaignStandOutcome(bool Taken, CampaignReport Report, int Strikes, long Ticks, int CampSorties, int SoldiersLost = 0, int EnginesLost = 0);

/// <summary>
/// A whole campaign of wave 5b-2 (ADR 0029) against the first orc camp of the 512² test map with a garrison of fixed points: called at
/// home, marched, camped and stormed the tactic's way, home again with its report. The combat stream is shifted by the seed (as in
/// <see cref="CampAssault"/>).
/// </summary>
internal sealed class CampaignStand
{
    private const int DrawsPerSeed = 11;

    private readonly CampaignStandTactic _tactic;
    private readonly WagonSize _wagon;
    private readonly Queue<string> _siegeDays;
    private readonly Queue<string> _platform;
    private int _strikes;

    public CampaignStand(CampaignStandTactic tactic, int seed, int guards, int archers, int garrisonPoints, int rams = 0, int mantlets = 0, int ballistas = 0,
        int catapults = 0, int campLevel = -1, string? era = null, WagonSize wagon = WagonSize.None, int stone = 0, IReadOnlyList<string>? siegeDays = null,
        IReadOnlyList<string>? platform = null, int wood = 100)
    {
        _tactic = tactic;
        _wagon = wagon;
        _siegeDays = new Queue<string>(siegeDays ?? []); // step 4, wave 4.11 (A3-05): the orders of the siege days before the storm
        _platform = new Queue<string>(platform ?? []); // step 4, wave 4.12 (A3-09): the platform's engines, built before the siege days
        (Simulation sim, EntityId storage, SettlementRecord camp, _) = CampaignTestWorld.NewGame(guards, archers, food: 600);
        Sim = sim;
        GameWorld world = sim.World!;

        // Step 4, wave 4.4 (A3-06): the player's era (the campaign's cap of fighters) and the camp's level (its walls) when the stand asks for them.
        if (era is not null)
        {
            world.ReachedEra = sim.Content.TryGetId(era, out DefId reached) ? reached : throw new KeyNotFoundException(era);
        }

        (int cx, int cy) = CombatTestWorld.TileOf(sim, world.HeroEntity);
        for (int c = 0; c < catapults; c++)
        {
            (int x, int y) = CombatTestWorld.PassableNear(sim, cx - 3 - mantlets - ballistas - c, cy + 3);
            CombatTestWorld.Spawn(sim, "siege_catapult", FactionIds.Player, x, y);
        }

        if (campLevel >= 0)
        {
            int at = world.Factions.SettlementsList.FindIndex(s => s.Id == camp.Id);
            world.Factions.SettlementsList[at] = world.Factions.SettlementsList[at] with { Level = campLevel };
        }

        // The barracks' rams (ADR 0028), put next to the hero as the barracks puts a finished one out: the campaign takes them along.
        (int hx, int hy) = CombatTestWorld.TileOf(sim, world.HeroEntity);
        for (int r = 0; r < rams; r++)
        {
            (int x, int y) = CombatTestWorld.PassableNear(sim, hx + 3 + r, hy + 3);
            CombatTestWorld.Spawn(sim, "orc_ram", FactionIds.Player, x, y);
        }

        // Wave 4a (Б14): the workshop's engines, put out the same way (a mantlet walks ahead of the storm, a ballista shoots once set up).
        for (int m = 0; m < mantlets + ballistas; m++)
        {
            (int x, int y) = CombatTestWorld.PassableNear(sim, hx - 3 - m, hy + 3);
            CombatTestWorld.Spawn(sim, m < mantlets ? "siege_mantlet" : "siege_ballista", FactionIds.Player, x, y);
        }

        int index = world.Factions.SettlementsList.FindIndex(s => s.Id == camp.Id);
        world.Factions.SettlementsList[index] = world.Factions.SettlementsList[index] with { Garrison = garrisonPoints };
        CampId = camp.Id;
        Core.Tests.Jobs.JobTestWorld.Fill(sim, storage, "wood", wood);
        if (stone > 0)
        {
            Core.Tests.Jobs.JobTestWorld.Fill(sim, storage, "stone", stone); // step 4, wave 4.10: the catapult's shots
        }

        Xoshiro256StarStar combat = sim.Rng[RngStreamId.Combat];
        for (int i = 0; i < seed * DrawsPerSeed; i++)
        {
            combat.NextUInt64();
        }
    }

    public Simulation Sim { get; }

    public int CampId { get; }

    /// <summary>The orders of the siege days given (wave 4.11), in order.</summary>
    public List<string> SiegeDaysGiven { get; } = [];

    /// <summary>Called after each step (probes).</summary>
    public Action? OnStep { get; set; }

    /// <summary>Step 4, wave 4.12: where the player puts a work of the platform (the card's offer when null or -1).</summary>
    public Func<Simulation, string, int>? PlatformSite { get; set; }

    /// <summary>The platform's works ordered (wave 4.12), in order.</summary>
    public List<string> PlatformOrdered { get; } = [];

    /// <summary>Runs the campaign to its end (at most <paramref name="limit"/> ticks).</summary>
    public CampaignStandOutcome Run(int limit = 60000)
    {
        long start = Sim.Tick;
        List<EntityId> going = CampaignRules.DefaultFighters(Sim);
        HashSet<EntityId> machines = [.. going.Where(f => Core.Siege.SiegeWorks.IsEngine(Sim, f))];
        CampaignTestWorld.Start(Sim, CampId, "plunder", wagon: _wagon);
        int sorties = 0;
        long seen = Sim.World!.CombatEvents.Count == 0 ? 0 : Sim.World.CombatEvents[^1].Sequence;
        bool fellBack = false;
        long seenCampaign = Sim.World.CampaignEvents.Count == 0 ? 0 : Sim.World.CampaignEvents[^1].Sequence;
        bool broken = false;
        for (int i = 0; i < limit && CampaignRules.TryGet(Sim.World!, out PartyRecord party); i++)
        {
            foreach (CombatEvent e in Sim.World.CombatEvents.Where(e => e.Sequence > seen))
            {
                seen = e.Sequence;
                sorties += e.Kind == CombatEventKind.Sortie ? 1 : 0;
            }

            // Iteration 2 (Б8, К2): the army fell back to the camp by itself, broken; the stand's player storms again («Новый штурм»), once.
            foreach (CampaignEvent e in Sim.World.CampaignEvents.Where(e => e.Sequence > seenCampaign))
            {
                seenCampaign = e.Sequence;
                broken |= e.Kind == CampaignEventKind.FellBack && e.Reason == CampaignRules.ArmyRetreatReason;
            }

            if (party.Phase == CampaignPhase.Camp && _strikes == 0 && (_platform.Count > 0 || SiegePlatformRules.Sites(Sim).Any(s => !s.Built)))
            {
                // Step 4, wave 4.12 (A3-09): the platform's works first, one a tick; the siege days and the storm wait until they stand (or are ruined).
                if (_platform.Count > 0)
                {
                    string unit = _platform.Dequeue();
                    int tile = PlatformSite?.Invoke(Sim, unit) ?? -1;
                    tile = tile >= 0 ? tile : SiegePlatformRules.SiteFor(Sim, unit);
                    if (SiegePlatformRules.WhyNot(Sim, unit, tile) is null)
                    {
                        Sim.Enqueue(new BuildEngineCommand(EntityId.None, unit, tile));
                        PlatformOrdered.Add(unit);
                    }
                }
            }
            else if (party.Phase == CampaignPhase.Camp && _strikes == 0 && (_siegeDays.Count > 0 || SiegeDayRules.Of(Sim)?.Order is not (null or SiegeOrder.None)))
            {
                // Step 4, wave 4.11 (A3-05): the siege days first — one order a day; an order refused is skipped; the storm waits for the day after.
                if (_siegeDays.Count > 0 && SiegeDayRules.Of(Sim)?.Order == SiegeOrder.None)
                {
                    string order = _siegeDays.Dequeue();
                    if (SiegeDayRules.WhyNot(Sim, order) is null)
                    {
                        Sim.Enqueue(new CampaignOrderCommand(order));
                        SiegeDaysGiven.Add(order);
                    }
                }
            }
            else if (party.Phase == CampaignPhase.Camp && (_strikes == 0 || broken || (_tactic == CampaignStandTactic.Kite && fellBack && Healed(party))))
            {
                broken = false;
                if (_tactic == CampaignStandTactic.Ladders && _strikes == 0)
                {
                    PlaceLadder();
                }

                Sim.Enqueue(new CampaignOrderCommand(CampaignRules.AssaultOrder));
                _strikes++;
                fellBack = false;
            }
            else if (party.Phase == CampaignPhase.Assault && _tactic == CampaignStandTactic.Kite && Sim.Tick - party.PhaseTick >= 100 && Wounded(250))
            {
                Sim.Enqueue(new CampaignOrderCommand(CampaignRules.CampOrder));
                fellBack = true;
            }

            Sim.Step();
            OnStep?.Invoke();
        }

        Assert.False(CampaignRules.TryGet(Sim.World!, out _), "the campaign did not come home");
        CampaignReport report = Sim.World!.CampaignEvents.Last(e => e.Kind == CampaignEventKind.Report).Report!;
        int engines = going.Count(f => machines.Contains(f) && !CombatRules.IsAlive(Sim, f));
        int soldiers = going.Count(f => !machines.Contains(f) && !CombatRules.IsAlive(Sim, f));
        return new CampaignStandOutcome(report.Outcome == CampaignRules.NameOf(CampaignOutcome.Plundered), report, _strikes, Sim.Tick - start, sorties, soldiers, engines);
    }

    // The kite storms again once nobody is badly hurt, the food is out, or half a day went by in the camp.
    private bool Healed(PartyRecord party) =>
        !Wounded(1) || party.HungryTick != FactionTable.Never || Sim.Tick - party.PhaseTick >= Sim.Calendar.TicksPerDay / 2;

    // True when at least `permille` of the campaign's fighters have less than half their health.
    private bool Wounded(int permille)
    {
        List<EntityId> fighters = CampaignTestWorld.Fighters(Sim);
        int hurt = fighters.Count(f => (long)Sim.World!.Combatants.Get(f).Hp * 2 < Combatants.MaxHp(Sim, f));
        return fighters.Count > 0 && (long)hurt * 1000 >= (long)permille * fighters.Count;
    }

    private void PlaceLadder()
    {
        GameWorld world = Sim.World!;
        List<EntityId> swords = [.. CampaignTestWorld.Fighters(Sim).Where(f => Sim.Content.Get<UnitDef>(world.Combatants.Get(f).Unit) is { IsRanged: false, Engine: null })];
        (int hx, int hy) = CombatTestWorld.TileOf(Sim, world.HeroEntity);
        int wall = world.SiegeHooks.WeakestWall(Sim, CampId, (hy * world.Size) + hx);
        var half = new UnitSelection(swords.Take(Math.Max(1, swords.Count / 2)));
        if (wall >= 0 && CommandOrders.WhyNotLadder(Sim, half, wall) is null)
        {
            Sim.Enqueue(new CommandLadderCommand(half, wall));
        }
    }
}
