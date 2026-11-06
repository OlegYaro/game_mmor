using Core.Battle;
using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Residents;
using Core.Sim;
using Core.Tests.Jobs;
using Core.Tests.War;
using static Core.Tests.Battle.BattleTestWorld;
using BattleOutcome = Core.Battle.BattleOutcome;

namespace Core.Tests.Battle;

/// <summary>
/// The life of a battle theatre (iteration 2, Б21, scenarios 16, 18–20 of 03_combat_design §17.11, ADR 0038): the city's defence goes
/// threat → deployment → fight → result with the villagers working until the deployment (Q3 (б)); the result is built from the ledger
/// and matches the world; the assault follows the campaign and its result alone writes the fame and the relation; the town lives on in
/// the same ticks with a theatre open; a save in every phase goes on tick for tick.
/// </summary>
public sealed class BattleLifecycleTests
{
    private static BattleBalanceDef Rules => Core.Tests.Sim.SimTestData.Real.Battle;

    // Scenario 16: the defence's life, the shelter from the deployment on, the close within 10 ticks of the last raider, the result as the
    // ledger and the world say.
    [Fact]
    [Trait("Req", "FR-COMBAT")]
    [Trait("Req", "FR-WAR-06")]
    public void TheDefenceGoesFromTheThreatThroughTheDeploymentAndTheFightToItsResult()
    {
        (Simulation sim, EntityId storage, PartyRecord party, BattleTheatre theatre) = DefenceAtWarning(villagers: 6, guards: 3, archers: 2, arrows: 60);
        GameWorld world = sim.World!;
        BattleSetup setup = theatre.Setup;
        Assert.Equal((BattleKind.Defense, BattlePhase.Threat, party.Id, BattleSetup.None), (theatre.Kind, theatre.Phase, setup.Party, setup.Settlement));
        Assert.Equal(((int)party.Faction, FactionIds.Player, party.EntryTile), (setup.AttackerFaction, setup.DefenderFaction, setup.EntryTile));
        Assert.True(Math.Abs((setup.EntryTile % world.Size) - (setup.CenterTile % world.Size)) <= setup.HalfWidth, "the entry lies inside the bounds");
        Assert.Equal(AlarmRules.QuoteMilitia(sim).Cap, setup.MilitiaCap);
        Assert.True(setup.AttackerPower > 0 && setup.DefenderPower > 0);
        Assert.Contains(world.CombatEvents, e => e.Kind == CombatEventKind.BattleOpened && e.Name == "defense" && e.Reason == setup.Id.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.Null(BattleRules.OpenDefense(sim, party.Id)); // one theatre per party

        // The threat: the alarm is on and the guards are at their posts, but the villagers go on working.
        StepTo(sim, party.WarnTick + 20);
        Assert.True(AlarmRules.IsOn(sim));
        Assert.True(BattleRules.DelaysShelter(world));
        Assert.All(Villagers(sim), v => Assert.False(Sheltering(sim, v)));
        Assert.Contains(world.Residents.Entities.ToArray(), r => world.Residents.Get(r).State == ResidentState.Defending);

        // The deployment opens exactly deployLeadTicks before the raid arrives, and the villagers take shelter.
        long deploy = party.ArriveTick - Rules.DeployLeadTicks;
        StepTo(sim, deploy - 1);
        Assert.Equal(BattlePhase.Threat, theatre.Phase);
        Step(sim);
        Assert.Equal((BattlePhase.Deploy, deploy), (theatre.Phase, theatre.PhaseTick));
        Assert.Contains(world.CombatEvents, e => e.Kind == CombatEventKind.BattlePhaseChanged && e.Name == "deploy");
        Assert.Equal(1, theatre.Ledger.LastShelter);
        StepUntil(sim, () => Villagers(sim).All(v => Sheltering(sim, v)), 50);

        // The fight from the first raider on the map.
        StepUntil(sim, () => theatre.Phase == BattlePhase.Fight, 2000);
        Assert.Equal(PartyState.Engaged, Party(sim, party.Id)?.State);
        Assert.Equal(theatre.PhaseTick, theatre.FightTick);
        DefId lumber = JobTestWorld.Item(sim, "lumber");
        long usedAtFight = world.Ledger.Get(Core.Economy.LedgerFlow.Consumed, lumber);
        Assert.True(JobTestWorld.Stored(sim, storage, "lumber") > 0);

        // To the result: never later than 10 ticks after the last raider stood alive inside the bounds.
        long lastInside = sim.Tick;
        StepUntil(sim, () =>
        {
            if (RaidTactics.MembersOf(world, party.Id).Any(m => CombatRules.IsAlive(sim, m) && BattleRules.InBounds(sim, theatre, m)))
            {
                lastInside = sim.Tick;
            }

            return theatre.Phase == BattlePhase.Result;
        }, 2 * sim.Content.Raids.MaxSiegeTicks + 100);
        long closed = sim.Tick;
        Assert.InRange(closed - lastInside, 0, 10);
        Assert.InRange(closed - theatre.FightTick, 0, 2L * sim.Content.Raids.MaxSiegeTicks);
        Assert.Contains(world.CombatEvents, e => e.Kind == CombatEventKind.BattleClosed);

        // The result is the ledger's: what the port wrote and the world agree.
        BattleResult result = Assert.IsType<BattleResult>(theatre.Result);
        Assert.Equal(result, BattleRules.ResultOf(sim, theatre));
        Assert.Equal((theatre.Id, closed, theatre.Outcome), (result.Id, result.EndTick, (BattleOutcome?)result.Outcome));
        Assert.Equal(theatre.Ledger.CountOf(BattleLedgerKind.Fell), result.Fallen.Count);
        Assert.All(result.Fallen, f => Assert.False(CombatRules.IsAlive(sim, f.Entity)));
        Assert.All(result.Wounded, w => Assert.True(CombatRules.IsAlive(sim, w)));
        Assert.Equal(theatre.Ledger.Sum(BattleLedgerKind.Spent), result.Spent.Sum(s => (long)s.Count));
        // Every arrow shot in the fight went through the port (the raiders may carry the rest of the stack off).
        Assert.Equal(world.Ledger.Get(Core.Economy.LedgerFlow.Consumed, lumber) - usedAtFight, theatre.Ledger.Sum(BattleLedgerKind.Spent));
        Assert.Equal(theatre.Ledger.CountOf(BattleLedgerKind.LootTaken) + theatre.Ledger.CountOf(BattleLedgerKind.GoldTaken)
            + theatre.Ledger.CountOf(BattleLedgerKind.LootReturned) + theatre.Ledger.CountOf(BattleLedgerKind.Delivered), result.Loot.Count);
        Assert.Equal(BattleOutcomeRules.Repelled(sim.Content, theatre.Party) ? BattleOutcome.Held : BattleOutcome.AttackersWithdrew, result.Outcome);
        Assert.Equal(result.Outcome == BattleOutcome.Held ? sim.Content.Chief.Fame.RaidRepelled : 0, result.Fame);

        // releaseOnResult: no other raid comes, so the alarm ends at the result and the villagers go back to their work.
        Assert.False(AlarmRules.IsOn(sim));
        Assert.Equal(0, theatre.Ledger.LastShelter);
        Assert.All(Villagers(sim), v => Assert.False(Sheltering(sim, v)));
        Assert.Contains(world.CombatEvents, e => e.Kind == CombatEventKind.AlarmChanged && e.Name == "off" && e.Reason == BattleRules.ResultReason);
        Step(sim);
        Assert.Empty(BattleRules.Theatres(world));
    }

    // «К обороне» (battle_prepare): the deployment, and the shelter, begin at once; without a threat it is refused.
    [Fact]
    [Trait("Req", "FR-COMBAT")]
    public void ThePreparationDeploysAtOnce()
    {
        (Simulation sim, _, PartyRecord party, BattleTheatre theatre) = DefenceAtWarning(villagers: 4, guards: 1);
        StepTo(sim, party.WarnTick + 5);
        Assert.Equal(BattlePhase.Threat, theatre.Phase);
        Assert.True(BattleRules.Prepare(sim));
        Assert.Equal((BattlePhase.Deploy, sim.Tick), (theatre.Phase, theatre.PhaseTick));
        Assert.True(sim.Tick < party.ArriveTick - Rules.DeployLeadTicks);
        StepUntil(sim, () => Villagers(sim).All(v => Sheltering(sim, v)), 50);

        Assert.False(BattleRules.Prepare(sim));
        Assert.Contains(sim.World!.CombatEvents, e => e.Kind == CombatEventKind.CommandRejected && e.Name == BattleRules.PrepareKind);
    }

    // The raid opens its theatre with the warning (3a-2), so the villagers work on in the threat; without a theatre nothing changes:
    // an alarm with no raid shelters the villagers at once, as before.
    [Fact]
    [Trait("Req", "FR-NPC-10")]
    public void TheWarningOpensTheTheatreAndWithoutOneTheVillagersTakeShelterAtOnce()
    {
        (Simulation sim, _) = RaidTestWorld.NewTown(villagers: 4);
        PartyRecord party = RaidTestWorld.ForceRaid(sim, 60);
        StepTo(sim, party.WarnTick);
        BattleTheatre theatre = Assert.IsType<BattleTheatre>(BattleRules.TheatreOfParty(sim.World!, party.Id));
        Assert.Equal((BattleKind.Defense, BattlePhase.Threat, party.WarnTick), (theatre.Kind, theatre.Phase, theatre.Setup.StartTick));
        Assert.True(BattleRules.DelaysShelter(sim.World!));
        Step(sim, 20);
        Assert.All(Villagers(sim), v => Assert.False(Sheltering(sim, v)));

        (Simulation calm, _) = RaidTestWorld.NewTown(villagers: 4);
        calm.Enqueue(new SetAlarmCommand(true));
        Step(calm);
        Assert.True(AlarmRules.IsOn(calm));
        Assert.Empty(BattleRules.Theatres(calm.World!));
        Assert.False(BattleRules.DelaysShelter(calm.World!));
        Assert.True(calm.World!.Combat.Battles.IsDefault);
        StepUntil(calm, () => Villagers(calm).All(v => Sheltering(calm, v)), 50);
    }

    // At most battle.json maxTheatres, one per party; a theatre needs a raid on the city or a campaign at its camp.
    [Fact]
    [Trait("Req", "FR-COMBAT")]
    public void TheatresAreOpenedOnlyForTheirPartiesAndNeverMoreThanTheData()
    {
        (Simulation sim, _) = RaidTestWorld.NewTown(villagers: 2);
        Assert.Null(BattleRules.OpenDefense(sim, 99));
        Assert.Null(BattleRules.OpenAssault(sim, 99));
        PartyRecord party = RaidTestWorld.ForceRaid(sim, 60);
        Assert.Null(BattleRules.OpenAssault(sim, party.Id)); // a raid has no campaign

        GameWorld world = sim.World!;
        for (int i = 0; i < Rules.MaxTheatres; i++)
        {
            PartyRecord copy = party with { Id = party.Id + 10 + i };
            world.Factions.PartiesList.Add(copy);
            Assert.NotNull(BattleRules.OpenDefense(sim, copy.Id));
        }

        Assert.Null(BattleRules.OpenDefense(sim, party.Id));
        Assert.Equal(Rules.MaxTheatres, BattleRules.Theatres(world).Count);
        Assert.Equal(Enumerable.Range(BattleTheatreState.FirstId, Rules.MaxTheatres), BattleRules.Theatres(world).Select(t => t.Id));
    }

    // Scenario 16 for the assault, and the one writer: the theatre follows the campaign (approaches, storm, withdrawal), its result
    // takes the camp, and the fame and the relation of the plunder are written once, by the result.
    [Fact]
    [Trait("Req", "FR-COMBAT")]
    [Trait("Req", "FR-WAR-10")]
    public void TheAssaultFollowsTheCampaignAndItsResultAloneWritesTheFameAndTheRelation()
    {
        (Simulation sim, _, SettlementRecord camp, _) = CampaignTestWorld.NewGame(guards: 8, archers: 2);
        GameWorld world = sim.World!;
        PartyRecord party = CampaignTestWorld.Start(sim, camp.Id);
        Assert.Null(BattleRules.OpenAssault(sim, party.Id)); // still at the banner
        CampaignTestWorld.StepUntil(sim, CampaignPhase.Camp, 10_000);
        BattleTheatre theatre = Assert.IsType<BattleTheatre>(BattleRules.TheatreOfParty(world, party.Id)); // opened with the field camp (3a-2)
        Assert.Null(BattleRules.OpenAssault(sim, party.Id)); // one theatre per party
        Assert.Equal((BattleKind.Assault, BattlePhase.Approach, camp.Id), (theatre.Kind, theatre.Phase, theatre.Setup.Settlement));
        Assert.Equal((FactionIds.Player, (int)camp.Faction), (theatre.Setup.AttackerFaction, theatre.Setup.DefenderFaction));
        Assert.True(theatre.Setup.Fortifications.Count > 0, "the camp's palisade stands inside the bounds");
        Assert.Equal(-1, theatre.FightTick);

        int fameBefore = world.Chief.Fame;
        sim.Enqueue(new CampaignOrderCommand(CampaignRules.AssaultOrder, -1));
        Step(sim);
        Assert.Equal((BattlePhase.Assault, sim.Tick), (theatre.Phase, theatre.FightTick));
        Step(sim, 100);
        Assert.Contains(BattleRules.Theatres(world)[0].Ledger.Lines, l => l.Kind == BattleLedgerKind.Joined && l.Side == BattleSide.Attacker);
        PlayerRaidTestWorld.KillGarrison(sim, camp.Id);
        StepUntil(sim, () => theatre.Phase is BattlePhase.Withdraw or BattlePhase.Result, 30_000);
        StepUntil(sim, () => theatre.Phase == BattlePhase.Result, 30_000);

        BattleResult result = Assert.IsType<BattleResult>(theatre.Result);
        Assert.Equal(BattleOutcome.Taken, result.Outcome);
        Assert.True(result.AttackersWon);
        Assert.Equal(sim.Content.Chief.Fame.CampPlundered, result.Fame);
        Assert.Equal(fameBefore + result.Fame, world.Chief.Fame); // once: the plunder left it to the result
        RelationDelta delta = Assert.Single(result.Relations);
        Assert.Equal(((int)camp.Faction, sim.Content.Factions.PlunderReason), (delta.Faction, delta.Reason));
        Assert.True(sim.Content.TryGetId(sim.Content.Factions.PlunderReason, out DefId plunder));
        RelationPair pair = world.Factions.Relations.Single(p => p.A == FactionIds.Player && p.B == camp.Faction);
        Assert.Single(pair.Modifiers, m => m.Reason == plunder);
        Assert.Equal(theatre.Ledger.Sum(BattleLedgerKind.Delivered), result.Loot.Sum(l => (long)l.Count));
        Assert.True(theatre.Ledger.Sum(BattleLedgerKind.Delivered) > 0, "the plunder came home through the port");
    }

    // Scenario 18: the battle does not freeze the town — with an assault theatre open the town's economy (storages, treasury, the daily
    // meal and pay) goes tick for tick as without it.
    [Fact]
    [Trait("Req", "FR-COMBAT")]
    [Trait("Req", "FR-ECO-10")]
    public void TheTownLivesOnInTheSameTicksWhileTheAssaultRuns()
    {
        (Simulation with, _, SettlementRecord camp, _) = CampaignTestWorld.NewGame(guards: 6);
        (Simulation without, _, _, _) = CampaignTestWorld.NewGame(guards: 6);
        foreach (Simulation sim in new[] { with, without })
        {
            CampaignTestWorld.Start(sim, camp.Id);
            CampaignTestWorld.StepUntil(sim, CampaignPhase.Camp, 10_000);
        }

        // The field camp opened the theatre in both (3a-2); the game without one drops it (the theatres' load with no block clears them).
        Assert.NotNull(BattleRules.TheatreOfParty(with.World!, CampaignTestWorld.Party(with).Id));
        Assert.Null(BattleTheatreState.Read(without, null));
        Assert.Empty(BattleRules.Theatres(without.World!));
        foreach (Simulation sim in new[] { with, without })
        {
            sim.Enqueue(new CampaignOrderCommand(CampaignRules.AssaultOrder, -1));
        }

        int day = with.Calendar.TicksPerDay;
        for (int i = 0; i < day + 50; i++)
        {
            Step(with);
            Step(without);
            Assert.Equal(without.World!.Treasury, with.World!.Treasury);
            if (i % 25 == 0)
            {
                Assert.Equal(HashOf(without, Simulation.ComponentsHashName), HashOf(with, Simulation.ComponentsHashName));
                Assert.Equal(HashOf(without, Simulation.EconomyHashName), HashOf(with, Simulation.EconomyHashName));
            }
        }

        Assert.Equal(without.World!.EconomyEvents.Select(e => (e.Tick, e.Kind)), with.World!.EconomyEvents.Select(e => (e.Tick, e.Kind)));
    }

    // Scenario 19: a save in every phase of the defence (threat, deployment, fight, result) loads into the same phase and goes on tick for
    // tick with the game it was taken from.
    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "NFR-04")]
    public void ASaveInEveryPhaseOfTheDefenceGoesOnTickForTick()
    {
        (Simulation sim, _, PartyRecord party, BattleTheatre theatre) = DefenceAtWarning(villagers: 4, guards: 2, archers: 1, arrows: 20);
        GoesOnAlike(sim, BattlePhase.Threat);
        StepTo(sim, party.ArriveTick - Rules.DeployLeadTicks);
        GoesOnAlike(sim, BattlePhase.Deploy);
        StepUntil(sim, () => theatre.Phase == BattlePhase.Fight, 2000);
        Step(sim, 5);
        GoesOnAlike(sim, BattlePhase.Fight, ticks: 5);
        StepUntil(sim, () => theatre.Phase == BattlePhase.Result, 3 * sim.Content.Raids.MaxSiegeTicks);
        GoesOnAlike(sim, BattlePhase.Result, ticks: 20); // the result leaves in the next tick, in both
        Assert.Empty(BattleRules.Theatres(sim.World!));
    }

    // Scenario 19 for the assault: approaches, storm and withdrawal save and go on alike.
    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "NFR-04")]
    public void ASaveInEveryPhaseOfTheAssaultGoesOnTickForTick()
    {
        (Simulation sim, _, SettlementRecord camp, _) = CampaignTestWorld.NewGame(guards: 6);
        PartyRecord party = CampaignTestWorld.Start(sim, camp.Id);
        CampaignTestWorld.StepUntil(sim, CampaignPhase.Camp, 10_000);
        BattleTheatre theatre = Assert.IsType<BattleTheatre>(BattleRules.TheatreOfParty(sim.World!, party.Id));
        GoesOnAlike(sim, BattlePhase.Approach);
        sim.Enqueue(new CampaignOrderCommand(CampaignRules.AssaultOrder, -1));
        Step(sim, 50);
        GoesOnAlike(sim, BattlePhase.Assault);
        sim.Enqueue(new CampaignOrderCommand(CampaignRules.WithdrawOrder, -1));
        StepUntil(sim, () => theatre.Phase is BattlePhase.Withdraw or BattlePhase.Result, 2000);
        if (theatre.Phase == BattlePhase.Withdraw)
        {
            GoesOnAlike(sim, BattlePhase.Withdraw);
        }

        StepUntil(sim, () => theatre.Phase == BattlePhase.Result, 20_000);
        Assert.Equal(BattleOutcome.AttackersWithdrew, theatre.Outcome);
    }

    // A theatre's block that does not fit the world is refused: the load names the problem and leaves no theatre.
    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    public void AnInconsistentTheatreBlockIsRefused()
    {
        (Simulation sim, _, _, BattleTheatre _) = DefenceAtWarning(villagers: 2, guards: 1);
        BattleTheatresDto block = Assert.IsType<BattleTheatresDto>(sim.World!.Combat.Battles.Write(sim.Content));
        BattleTheatreDto t = block.Theatres[0];
        BattleTheatresDto[] broken =
        [
            block with { NextId = 0 },
            block with { Theatres = [t with { Phase = "approach" }] },
            block with { Theatres = [t with { Phase = "result" }] },
            block with { Theatres = [t with { Kind = "duel" }] },
            block with { Theatres = [t with { PhaseTick = sim.Tick + 1 }] },
            block with { Theatres = [t with { Party = 999 }] },
            block with { Theatres = [t with { FortificationHp = [.. t.FortificationHp, 5] }] },
            block with { Theatres = [t with { Id = block.NextId }] },
            block with { Theatres = [t, t] },
            block with { Theatres = [t with { Ledger = [new BattleLedgerLineDto(sim.Tick, "nothing", new(0, 0), new(0, 0), null, 0, 0, "attacker", "melee", string.Empty)] }] },
        ];
        foreach (BattleTheatresDto bad in broken)
        {
            Assert.NotNull(BattleTheatreState.Read(sim, bad));
            Assert.True(sim.World.Combat.Battles.IsDefault);
        }

        Assert.Null(BattleTheatreState.Read(sim, block));
        Assert.Single(BattleRules.Theatres(sim.World));
        Assert.Null(BattleTheatreState.Read(sim, null));
        Assert.True(sim.World.Combat.Battles.IsDefault);
    }

    // The fall of a fighter inside the bounds (CombatRules' call, step 3a-1) is written once with its unit, side, name and cause.
    [Fact]
    [Trait("Req", "FR-COMBAT")]
    public void AFallInsideTheBoundsIsWrittenOnceWithItsCause()
    {
        (Simulation sim, _, PartyRecord party, BattleTheatre theatre) = DefenceAtWarning(villagers: 3, guards: 1);
        GameWorld world = sim.World!;
        EntityId villager = Villagers(sim)[0];
        BattleRules.OnFell(sim, villager, EntityId.None, HitKind.Arrow);
        BattleRules.OnFell(sim, villager, EntityId.None, HitKind.Melee);
        BattleLedgerLine fell = Assert.Single(theatre.Ledger.Lines, l => l.Kind == BattleLedgerKind.Fell);
        Assert.Equal((villager, world.Combatants.Get(villager).Unit, BattleSide.Defender, HitKind.Arrow), (fell.Subject, fell.Item, fell.Side, fell.Cause));
        Assert.Equal(ResidentRules.NameOf(sim.Content, world.Residents.Get(villager)), fell.Name);
        Assert.NotEmpty(fell.Name);
        Assert.Equal(party.Id, theatre.Setup.Party);
    }

    // Saves in `phase`, loads, and checks that the copy is in the same phase and goes on tick for tick for `ticks` ticks.
    private static void GoesOnAlike(Simulation sim, BattlePhase phase, int ticks = 100)
    {
        Assert.Equal(phase, Theatre(sim).Phase);
        Simulation copy = SaveAndLoad(sim);
        BattleTheatre loaded = Theatre(copy);
        Assert.Equal(phase, loaded.Phase);
        Assert.Equal(Theatre(sim).Ledger.Lines, loaded.Ledger.Lines);
        for (int i = 1; i <= ticks; i++)
        {
            Step(sim);
            Step(copy);
            Assert.Null(sim.ComputeHashes().FindFirstMismatch(copy.ComputeHashes()));
        }
    }

    private static ulong HashOf(Simulation sim, string subsystem) =>
        sim.ComputeHashes().TryGetHash(subsystem, out ulong hash) ? hash : throw new InvalidOperationException(subsystem);

    private static PartyRecord? Party(Simulation sim, int id) => sim.World!.Factions.Parties.FirstOrDefault(p => p.Id == id);
}
