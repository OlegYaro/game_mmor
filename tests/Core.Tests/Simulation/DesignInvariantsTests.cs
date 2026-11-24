using Core.Combat;
using Core.Determinism;
using Core.Entities;
using Core.Save;
using Core.Sim;
using Core.Tests.Sim.Strategies;
using Core.Tests.War;

namespace Core.Tests.Sim;

/// <summary>
/// The invariants of the design (docs/iteration2/06_plan.md §2.1, wave 0). Unlike the golden files and the audit's corridors
/// these are NEVER recreated: if one turns red, the code is mended, not the test. Every threshold is a deliberately loose floor
/// under the numbers measured on 06.11.2026 (docs/iteration2/baseline.md), not a fit to them, so a recalibration of the combat
/// or the economy may move the numbers inside the floor and must not move them across it.
/// Invariants that need code which does not exist yet (the lone <c>war_only</c> bot, the occupancy of the tiles, the retreat
/// at intact gates) are not stubbed here: they are listed in docs/iteration2/WAVES-invariants-pending.md. Category
/// <c>Simulation</c>: run with <c>tools/test.sh --filter Category=Simulation</c>.
/// </summary>
public sealed class DesignInvariantsTests(ITestOutputHelper output)
{
    /// <summary>Runs per fortification (the combat stream shifted).</summary>
    private const int Seeds = 8;

    private const int DrawsPerSeed = 7;

    /// <summary>Warriors and archers of the raid of the «лучше замок» stand.</summary>
    private const int Warriors = 8;

    private const int Archers = 4;

    private static readonly ulong[] _auditSeeds = [1001, 2002, 3003, 4004];

    /// <summary>
    /// «Лучше замок»: the same raid against the same garrison costs the defenders fewer lives behind a palisade than in the open and
    /// fewer behind stone than behind the palisade, and the stone gate holds longer. Measured (means of 8 runs): 447 > 176 > 83 ‰;
    /// the gates 710 against 2998 ticks. Only the order and a margin are held, not the corridors of <see cref="War.SiegeSimulationTests"/>.
    /// </summary>
    [Fact]
    [Trait("Req", "FR-WAR-15")]
    [Trait("Category", "Simulation")]
    public void ABetterCastleLosesFewerDefenders()
    {
        int open = MeanLost(Fortification.None);
        int palisade = MeanLost(Fortification.Palisade);
        int stone = MeanLost(Fortification.Stone);
        output.WriteLine($"defenders lost, mean of {Seeds}: no walls {open}‰ > palisade {palisade}‰ > stone {stone}‰");

        Assert.True(open > palisade && palisade > stone, $"a better castle must lose fewer defenders: {open} > {palisade} > {stone}");
        Assert.True(palisade * 4 <= open * 3, "the palisade saves at least a quarter of the lives the open field loses");
        Assert.True(stone * 4 <= palisade * 3 || stone <= 50, "stone saves at least a quarter of the lives the palisade loses (or almost all are saved)");

        AssaultOutcome palisadeGate = Assault(Fortification.Palisade, 0, retreat: false, defended: false, research: true);
        AssaultOutcome stoneGate = Assault(Fortification.Stone, 0, retreat: false, defended: false, research: true);
        output.WriteLine($"gate held without defenders: palisade {palisadeGate.BreachTicks} ticks, stone {stoneGate.BreachTicks}");
        Assert.True(palisadeGate.BreachTicks > 0, "the palisade gate breaks under a raid with nobody to stop it");
        Assert.True(stoneGate.BreachTicks > palisadeGate.BreachTicks * 2, "the stone gate holds at least twice as long as the palisade's");
    }

    /// <summary>
    /// Playing by design on normal the settlement repels at least 70 % of the raids that ended (measured on 06.11.2026, 512², 60 days,
    /// four seeds: 2.5 of 3 per run, about 83 %). The floor is the audit's <see cref="DesignAuditThresholds.DesignMinRepelledPermille"/>.
    /// </summary>
    [Fact]
    [Trait("Req", "FR-WAR-06")]
    [Trait("Category", "Simulation")]
    public void TheDesignRepelsMostRaids()
    {
        StrategyEntry design = StrategyCatalog.All.Single(e => e.Name == "design");
        var runs = new AuditRun[_auditSeeds.Length];
        Parallel.For(0, _auditSeeds.Length, i => runs[i] = StrategyRunner.Run(design, _auditSeeds[i], 512, Difficulty.Normal, 60));

        long ended = runs.Sum(r => r.Last.Long("raids_ended"));
        long repelled = runs.Sum(r => r.Last.Long("raids_repelled"));
        output.WriteLine($"design on normal, 60 days: {repelled} of {ended} raids repelled; bugs {runs.Sum(r => r.Bugs.Count)}");
        foreach (AuditRun run in runs)
        {
            // Every raid of the run (the fallen are known only for a broken one, from its RaidRepelled event).
            output.WriteLine($"seed {run.Seed}: " + string.Join("; ", run.Raids.Select(r =>
                $"day {r.Warned / AuditRun.TicksPerDay} {r.Fighters} came, {r.Stacks} stacks{(r.Beaten ? ", beaten" : r.Broken ? $", broken ({r.Fallen} fell)" : string.Empty)}, soldiers {r.SoldiersAtWarning}"
                + (r.Repelled ? " → repelled" : r.Ended < 0 ? " → not ended" : " → lost"))));
        }

        Assert.True(ended >= _auditSeeds.Length, "raids come at all (at least one per seed in 60 days)");
        Assert.True(repelled * 1000 >= ended * 700, $"{repelled} of {ended} raids repelled, the design must repel 70 %");
        Assert.Empty(runs.SelectMany(r => r.Bugs));
    }

    /// <summary>
    /// «Поход окупается, но не доминирует» (03 §12 сценарий 6, 06_plan Б20; wave 4b): <c>war_only</c> (an early campaign, weapons from the
    /// gold, no bread, tavern, chapel, specialists or walls) ends 60 days on a 1024 map with at most 900 ‰ of the residents and of the
    /// worth of <c>design</c> on the same seeds (sums over the four seeds). Pending since wave 0 (WAVES-invariants-pending.md); never recreated.
    /// </summary>
    [Fact]
    [Trait("Req", "FR-WAR-13")]
    [Trait("Category", "Simulation")]
    public void AWarOnlyBotIsNoBetterThanTheDesignByResidentsAndWorth()
    {
        StrategyEntry design = StrategyCatalog.All.Single(e => e.Name == "design");
        StrategyEntry warOnly = StrategyCatalog.All.Single(e => e.Name == "war_only");
        var designRuns = new AuditRun[_auditSeeds.Length];
        var warRuns = new AuditRun[_auditSeeds.Length];
        Parallel.For(0, _auditSeeds.Length * 2, i =>
        {
            if (i < _auditSeeds.Length)
            {
                designRuns[i] = StrategyRunner.Run(design, _auditSeeds[i], 1024, Difficulty.Normal, 60);
            }
            else
            {
                warRuns[i - _auditSeeds.Length] = StrategyRunner.Run(warOnly, _auditSeeds[i - _auditSeeds.Length], 1024, Difficulty.Normal, 60);
            }
        });

        long designPop = designRuns.Sum(r => r.Last.Long("population"));
        long warPop = warRuns.Sum(r => r.Last.Long("population"));
        long designWorth = designRuns.Sum(r => r.Last.Long("net_worth"));
        long warWorth = warRuns.Sum(r => r.Last.Long("net_worth"));
        output.WriteLine($"1024, 60 days, sums over {_auditSeeds.Length} seeds: war_only {warPop} residents and worth {warWorth}, design {designPop} and {designWorth} " +
            $"({warPop * 1000 / Math.Max(1, designPop)}‰ and {warWorth * 1000 / Math.Max(1, designWorth)}‰ of design)");
        for (int i = 0; i < _auditSeeds.Length; i++)
        {
            output.WriteLine($"seed {_auditSeeds[i]}: war_only {warRuns[i].Last.Get("population")} residents, worth {warRuns[i].Last.Get("net_worth")}, campaigns {warRuns[i].Last.Get("campaigns")}; " +
                $"design {designRuns[i].Last.Get("population")}, {designRuns[i].Last.Get("net_worth")}");
        }

        Assert.Empty(warRuns.SelectMany(r => r.Bugs));
        Assert.True(warPop * 1000 <= designPop * 900, $"war_only has {warPop} residents against design's {designPop}: more than 900 ‰");
        Assert.True(warWorth * 1000 <= designWorth * 900, $"war_only is worth {warWorth} against design's {designWorth}: more than 900 ‰");
    }

    /// <summary>
    /// A weakened camp (its war party away) falls to a small band: the best of the three tactics takes it in at least half of the
    /// runs, and a plain «Штурм!» of a whole campaign takes a camp of half the garrison in at least half of the runs (measured on
    /// 06.11.2026: 6 of 6 for both).
    /// </summary>
    [Fact]
    [Trait("Req", "FR-WAR-09")]
    [Trait("Category", "Simulation")]
    public void AWeakenedCampIsTaken()
    {
        const int Runs = 6;
        AssaultTactic[] tactics = [AssaultTactic.Direct, AssaultTactic.Ladders, AssaultTactic.Combined];
        int best = tactics.Max(t => Enumerable.Range(0, Runs).Count(seed => new CampAssault(CampConfig.Away, t, seed).Run().Won));
        output.WriteLine($"weakened camp, own assault: best tactic takes {best}/{Runs}");
        Assert.True(best * 2 >= Runs, $"the best tactic takes the weakened camp in only {best} of {Runs} runs");

        int stormed = Enumerable.Range(0, Runs).Count(seed => new CampaignStand(CampaignStandTactic.Storm, seed, guards: 6, archers: 2, garrisonPoints: 120).Run().Taken);
        output.WriteLine($"weakened camp (120 points), whole campaign, storm only: taken {stormed}/{Runs}");
        Assert.True(stormed * 2 >= Runs, $"a plain storm takes the weakened camp in only {stormed} of {Runs} runs");
    }

    /// <summary>
    /// Determinism: two runs of the same assault (ram, cauldron, active defense included) give the same hashes of every subsystem.
    /// </summary>
    [Fact]
    [Trait("Req", "NFR-04")]
    [Trait("Category", "Simulation")]
    public void TheAssaultWithAMachineIsTheSameEveryRun()
    {
        var first = new SiegeAssault(Fortification.Palisade, warriors: Warriors, archers: Archers, rams: 1, cauldron: true, active: true);
        var second = new SiegeAssault(Fortification.Palisade, warriors: Warriors, archers: Archers, rams: 1, cauldron: true, active: true);
        for (int i = 0; i < 1800; i++)
        {
            first.Step();
            second.Step();
        }

        Assert.Null(first.Sim.ComputeHashes().FindFirstMismatch(second.Sim.ComputeHashes()));
        Assert.Contains(first.Sim.World!.CombatEvents, e => e.Kind is CombatEventKind.EnemyKilled or CombatEventKind.ResidentKilled or CombatEventKind.LadderPlaced);
    }

    /// <summary>
    /// A game saved in the middle of an assault (a ladder stands, blows have fallen) loads whole, saves to the same bytes and goes on
    /// tick for tick with the game it was taken from: the hashes of every subsystem agree every 25 ticks, and the end saves alike.
    /// </summary>
    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "NFR-04")]
    [Trait("Category", "Simulation")]
    public void ASaveInTheMiddleOfAnAssaultGoesOnTickForTick()
    {
        // A whole campaign on the real camp, stopped 250 ticks into the storm (the stand's forge of the siege world is no real building).
        var stand = new CampaignStand(CampaignStandTactic.Storm, 0, guards: 6, archers: 2, garrisonPoints: 240);
        Simulation sim = stand.Sim;
        CampaignTestWorld.Start(sim, stand.CampId, "plunder");
        CampaignTestWorld.StepUntil(sim, Core.Factions.CampaignPhase.Camp);
        CampaignTestWorld.Order(sim, Core.Raids.CampaignRules.AssaultOrder);
        CampaignTestWorld.StepUntil(sim, Core.Factions.CampaignPhase.Assault);
        sim.Step(250);
        Assert.Equal(Core.Factions.CampaignPhase.Assault, CampaignTestWorld.Phase(sim));
        Assert.NotEmpty(CampaignTestWorld.Fighters(sim));

        byte[] bytes = SaveGame.ToBytes(sim);
        SaveLoadResult loaded = SaveGame.Read(bytes, sim.Content);
        Assert.True(loaded.Succeeded, loaded.Error?.Message);
        Simulation copy = loaded.Simulation!;
        Assert.Equal(bytes, SaveGame.ToBytes(copy));
        Assert.Null(copy.ComputeHashes().FindFirstMismatch(sim.ComputeHashes()));
        Assert.Equal(sim.Tick, copy.Tick);

        for (int i = 1; i <= 600; i++)
        {
            sim.Step();
            copy.Step();
            if (i % 25 == 0)
            {
                Assert.Null(sim.ComputeHashes().FindFirstMismatch(copy.ComputeHashes()));
            }
        }

        Assert.Equal(SaveGame.ToBytes(sim), SaveGame.ToBytes(copy));
        output.WriteLine($"saved at tick {copy.Tick - 600}, the copy and the original agree 600 ticks later");
    }

    /// <summary>
    /// Iteration 2 (ядро 3a, Б1, 03_combat_design §12 сценарий 7): in a raid on the open town and in a storm of the palisade (ram,
    /// cauldron, ladders, an active defense) no two fighters stand still on one tile and no fighter has more than
    /// <c>maxMeleePerTarget</c> melee fighters standing at it, at any tick while a raider lives.
    /// </summary>
    [Fact]
    [Trait("Req", "FR-WAR-01")]
    [Trait("Category", "Simulation")]
    public void NoTwoFightersStandOnOneTile()
    {
        foreach (Fortification fortification in new[] { Fortification.None, Fortification.Palisade })
        {
            var assault = new SiegeAssault(fortification, warriors: Warriors, archers: Archers, rams: 1, cauldron: fortification != Fortification.None, active: true);
            int watched = 0;
            for (int i = 0; i < 1800; i++)
            {
                assault.Step();
                if (assault.Sim.World!.Combatants.Values.ToArray().Any(c => c.Faction != Core.Factions.FactionIds.Player && c.Hp > 0))
                {
                    Assert.Empty(OccupancyTests.Breaches(assault.Sim));
                    watched++;
                }
            }

            output.WriteLine($"{fortification}: {watched} ticks of the raid on the map without two fighters on a tile");
            Assert.True(watched >= 100, $"{fortification}: the raid was on the map for {watched} ticks only");
        }
    }

    /// <summary>
    /// A battle theatre never stays open (iteration 2, Б21, 03_combat_design §17.12 «застревание в режиме»): the defence of a raid with a
    /// ram, opened at its warning, is closed no later than twice <c>raids.json maxSiegeTicks</c> after its fight began — by the raid's end
    /// or by its own time-out.
    /// </summary>
    [Fact]
    [Trait("Req", "FR-COMBAT")]
    [Trait("Category", "Simulation")]
    public void ABattleTheatreClosesWithinTwiceTheSiegeTime()
    {
        (Simulation sim, _) = RaidTestWorld.NewTown(villagers: 4, guards: 2);
        RaidTestWorld.EndGrace(sim);
        sim.Enqueue(new DevTestRaidCommand(sim.Content.Raids.TestRaidRules.Count, "auto", Ram: true));
        sim.Step();
        Core.Factions.PartyRecord party = RaidTestWorld.Party(sim);
        // The raid's warning opens the theatre itself since 3a-2 (before, the test opened it).
        Core.Battle.BattleTheatre theatre = Assert.IsType<Core.Battle.BattleTheatre>(Core.Battle.BattleRules.TheatreOfParty(sim.World!, party.Id)
            ?? Core.Battle.BattleRules.OpenDefense(sim, party.Id));
        long limit = 2L * sim.Content.Raids.MaxSiegeTicks;
        Core.Tests.Battle.BattleTestWorld.StepUntil(sim, () => theatre.Phase == Core.Battle.BattlePhase.Result, (int)(party.ArriveTick - sim.Tick + limit + 20));
        output.WriteLine($"fight from tick {theatre.FightTick}, closed at {theatre.PhaseTick} ({theatre.Outcome}), the bound {limit} ticks");
        Assert.True(theatre.FightTick >= 0, "the raid came onto the map");
        Assert.InRange(theatre.PhaseTick - theatre.FightTick, 0, limit);
    }

    /// <summary>
    /// A withdrawing raid does not stand at a whole gate (ядро 3a, поток 3a-2, Б4, 03 §7.1 S7, §12 scenario 4): a raid with a ram
    /// storms the gate of a walled town, then turns back; no withdrawing fighter stands still beside a whole gate of the town for
    /// more than 50 ticks in a row (its way home never seeks the gate).
    /// </summary>
    [Fact]
    [Trait("Req", "FR-WAR-15")]
    [Trait("Category", "Simulation")]
    public void AWithdrawingRaidDoesNotStandAtAWholeGate()
    {
        const int MaxStandTicks = 50;
        (Simulation sim, GameWorld world, _, _, _) = AssaultCommanderTests.WalledTown(guards: 4);
        sim.Enqueue(new DevTestRaidCommand(8, "s", Ram: true));
        sim.Step();
        Core.Factions.PartyRecord party = RaidTestWorld.Party(sim);
        RaidTestWorld.StepUntil(sim, Core.Factions.PartyState.Engaged);
        sim.Step(300); // at the gate with the ram
        bool engaged = world.Factions.Parties.Any(p => p.Id == party.Id && p.State == Core.Factions.PartyState.Engaged);
        Assert.True(!engaged || Core.Raids.RaidRules.BeginRetreat(sim, party.Id));

        var still = new Dictionary<EntityId, (int Tile, int Ticks)>();
        int worst = 0;
        int size = world.Size;
        for (int t = 0; t < 2 * sim.Content.Raids.MaxSiegeTicks && world.Factions.Parties.Any(p => p.Id == party.Id && p.State == Core.Factions.PartyState.Retreating); t++)
        {
            sim.Step();
            foreach (EntityId member in Core.Raids.RaidTactics.MembersOf(world, party.Id))
            {
                if (!sim.Positions.TryGet(member, out Position p) || !CombatRules.IsAlive(sim, member))
                {
                    continue;
                }

                int tile = (p.TileY * size) + p.TileX;
                bool atGate = false;
                for (int dy = -1; dy <= 1 && !atGate; dy++)
                {
                    for (int dx = -1; dx <= 1 && !atGate; dx++)
                    {
                        atGate = world.Walls.Layer.TryGetGate(((p.TileY + dy) * size) + p.TileX + dx, out EntityId gate, out _) && world.Walls.IsWhole(gate);
                    }
                }

                (int Tile, int Ticks) seen = still.GetValueOrDefault(member, (-1, 0));
                still[member] = atGate && !world.Movers.Get(member).IsMoving ? (tile, seen.Tile == tile ? seen.Ticks + 1 : 1) : (-1, 0);
                worst = Math.Max(worst, still[member].Ticks);
            }
        }

        output.WriteLine($"the longest a withdrawing fighter stood at a whole gate: {worst} ticks");
        Assert.True(worst <= MaxStandTicks, $"a withdrawing fighter stood at a whole gate for {worst} ticks");
    }

    private static int MeanLost(Fortification fortification) =>
        (int)Enumerable.Range(0, Seeds).Average(seed => Assault(fortification, seed).DefendersLostPermille);

    // The raid of the corridors against 8 guards and 4 archers; the combat stream shifted by `seed` × DrawsPerSeed draws.
    private static AssaultOutcome Assault(Fortification fortification, int seed, bool retreat = true, bool defended = true, bool research = false)
    {
        Simulation sim = SiegeTestWorld.NewSiege(Core.Tests.Jobs.JobTestWorld.QuietArmed);
        Xoshiro256StarStar combat = sim.Rng[RngStreamId.Combat];
        for (int i = 0; i < seed * DrawsPerSeed; i++)
        {
            combat.NextUInt64();
        }

        return new SiegeAssault(fortification, defenderScale: defended ? 1 : 0, sim: sim, warriors: research ? SiegeAssault.DefaultWarriors : Warriors,
            archers: research ? SiegeAssault.DefaultArchers : Archers).Run(retreat: retreat);
    }
}
