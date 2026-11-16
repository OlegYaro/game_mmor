using System.Globalization;
using Core.Battle;
using Core.Combat;
using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Sim;
using Core.Tests.War;
using static Core.Tests.Battle.BattleTestWorld;

namespace Core.Tests.Battle;

/// <summary>
/// «Доверить командиру» (iteration 2, Б23, 03_combat_design §17.9, §17.10): <c>battle_delegate</c> drops the player's own orders of the
/// fighters in the battle and their squads' orders and marks the battle; the delegated defence keeps the alarm's posts, calls the militia
/// when it is weaker and sends the posts after the raiders in the town; the delegated assault storms from its approaches while the army
/// stands and goes home once it is broken; the mark is saved and hashed; the fast run's stops are named.
/// </summary>
public sealed class BattleDelegateTests
{
    [Fact]
    [Trait("Req", "FR-COMBAT")]
    [Trait("Req", "FR-SAVE-04")]
    public void DelegatingTheDefenceDropsThePlayersOrdersAndIsSavedAndHashed()
    {
        (Simulation sim, _, PartyRecord party, BattleTheatre theatre) = DefenceAtWarning(villagers: 4, guards: 3);
        GameWorld world = sim.World!;
        StepTo(sim, party.WarnTick + 30);
        EntityId guard = Guards(sim)[0];
        Assert.True(CombatRules.SetOrder(sim, guard, new CombatOrder(CombatOrderKind.Hold, TileOf(sim, guard), EntityId.None, CombatStance.Hold, sim.Tick, ByPlayer: true)));
        Assert.Contains(guard, BattleDelegation.Fighters(sim, theatre));
        Assert.DoesNotContain(world.HeroEntity, BattleDelegation.Fighters(sim, theatre));
        ulong before = CombatHash(sim);

        sim.Enqueue(new BattleDelegateCommand(theatre.Id));
        Step(sim);
        Assert.True(theatre.Delegated);
        Assert.False(world.CombatOrders.TryGet(guard, out CombatOrder dropped) && dropped.ByPlayer);
        Assert.NotEqual(before, CombatHash(sim));
        Step(sim, 2);
        Assert.True(world.CombatOrders.TryGet(guard, out CombatOrder post) && post is { Kind: CombatOrderKind.Hold, ByPlayer: false }, "the alarm posts it again");

        // The mark goes with the save and the hash, and only while the battle is delegated (an older file reads as not).
        BattleTheatresDto block = Assert.IsType<BattleTheatresDto>(world.Combat.Battles.Write(sim.Content));
        Assert.True(block.Theatres[0].Delegated);
        Simulation copy = SaveAndLoad(sim);
        Assert.True(Theatre(copy).Delegated);
        Assert.Null(BattleTheatreState.Read(copy, block with { Theatres = [block.Theatres[0] with { Delegated = null }] }));
        Assert.False(Theatre(copy).Delegated);

        sim.Enqueue(new BattleDelegateCommand(theatre.Id, On: false));
        Step(sim);
        Assert.False(theatre.Delegated);
        Assert.Null(world.Combat.Battles.Write(sim.Content)!.Theatres[0].Delegated);
    }

    [Fact]
    [Trait("Req", "FR-COMBAT")]
    public void ANoBattleOrAStrangeSquadIsRefusedWithItsReason()
    {
        (Simulation sim, _, PartyRecord party, BattleTheatre theatre) = DefenceAtWarning(villagers: 2, guards: 2);
        StepTo(sim, party.WarnTick + 30);
        Assert.Equal(BattleDelegation.NoTheatre, BattleDelegation.WhyNot(sim, theatre.Id + 7, 0));
        Assert.Equal(Squads.NoSquad, BattleDelegation.WhyNot(sim, theatre.Id, 999));
        Assert.Null(BattleDelegation.WhyNot(sim, theatre.Id, 0));

        sim.Enqueue(new BattleDelegateCommand(theatre.Id + 7));
        sim.Enqueue(new BattleDelegateCommand(theatre.Id, 999));
        Step(sim);
        Assert.Contains(sim.World!.CombatEvents, e => e.Kind == CombatEventKind.CommandRejected && e.Name == BattleDelegation.Kind && e.Reason == BattleDelegation.NoTheatre);
        Assert.Contains(sim.World.CombatEvents, e => e.Kind == CombatEventKind.CommandRejected && e.Name == BattleDelegation.Kind && e.Reason == Squads.NoSquad);
        Assert.False(theatre.Delegated);
    }

    [Fact]
    [Trait("Req", "FR-COMBAT")]
    public void OneSquadIsHandedOverWithoutTheWholeBattle()
    {
        (Simulation sim, _, PartyRecord party, BattleTheatre theatre) = DefenceAtWarning(villagers: 2, guards: 3);
        StepTo(sim, party.WarnTick + 30);
        SquadRecord squad = PlayerSquad(sim, theatre);
        GameWorld world = sim.World!;
        sim.Enqueue(new SquadOrderCommand(squad.Id, SquadOrderKind.Hold, -1, 0, EntityId.None, false));
        Step(sim);
        Assert.True(Squads.TryGetById(world, squad.Id, out SquadRecord held) && held.Order.Kind == SquadOrderKind.Hold);
        Assert.Contains(held.Members, m => world.CombatOrders.TryGet(m, out CombatOrder o) && o.ByPlayer);

        sim.Enqueue(new BattleDelegateCommand(theatre.Id, squad.Id));
        Step(sim);
        Assert.True(Squads.TryGetById(world, squad.Id, out SquadRecord given));
        Assert.Equal(SquadOrderKind.None, given.Order.Kind);
        Assert.DoesNotContain(given.Members, m => world.CombatOrders.TryGet(m, out CombatOrder o) && o.ByPlayer);
        Assert.False(theatre.Delegated);
    }

    [Fact]
    [Trait("Req", "FR-COMBAT")]
    [Trait("Req", "FR-NPC-10")]
    public void TheDelegatedDefenceCallsTheMilitiaWhenItIsWeakerAndTheUndelegatedOneDoesNot()
    {
        foreach (bool delegated in new[] { true, false })
        {
            (Simulation sim, _, PartyRecord party, BattleTheatre theatre) = DefenceAtWarning(villagers: 10, guards: 1, points: 150);
            if (delegated)
            {
                sim.Enqueue(new BattleDelegateCommand(theatre.Id));
            }

            StepUntil(sim, () => theatre.Phase == BattlePhase.Fight, 5000);
            (long ours, long theirs) = PlayerDefense.Powers(sim, sim.World!, theatre);
            Step(sim, sim.Content.Combat.ThinkIntervalTicks * 4);
            Assert.True(theirs > 0 && ours < theirs, $"the defence is weaker ({ours} against {theirs})");
            Assert.Equal(delegated, theatre.Ledger.CountOf(BattleLedgerKind.Drafted) > 0);
            Assert.Equal(party.Id, theatre.Setup.Party);
        }
    }

    [Fact]
    [Trait("Req", "FR-COMBAT")]
    public void ARaiderInTheTownDrawsAtMostItsHuntersFromThePostsAndOnlyUnderTheCommander()
    {
        foreach (bool delegated in new[] { true, false })
        {
            (Simulation sim, _, PartyRecord party, BattleTheatre theatre) = DefenceAtWarning(villagers: 2, guards: 6, points: 90);
            GameWorld world = sim.World!;
            if (delegated)
            {
                sim.Enqueue(new BattleDelegateCommand(theatre.Id));
            }

            StepUntil(sim, () => theatre.Phase == BattlePhase.Fight, 5000);
            int hunts = 0;
            for (int i = 0; i < 600 && theatre.IsOpen; i++)
            {
                Step(sim);
                if (Party(sim, party.Id)?.State != PartyState.Engaged)
                {
                    break; // the alarm's guards chase the thieves of a retreating raid: not the commander's
                }

                var members = new HashSet<EntityId>(RaidTactics.MembersOf(world, party.Id));
                var load = new Dictionary<EntityId, int>();
                foreach (EntityId guard in Guards(sim))
                {
                    if (world.CombatOrders.TryGet(guard, out CombatOrder o) && o is { Kind: CombatOrderKind.Attack, ByPlayer: false } && members.Contains(o.Target))
                    {
                        Assert.True(o.Tile >= 0, "the hunter remembers its post");
                        load[o.Target] = load.GetValueOrDefault(o.Target) + 1;
                        hunts++;
                    }
                }

                Assert.All(load.Values, n => Assert.InRange(n, 1, sim.Content.Battle.Delegate!.HuntersPerRaider));
            }

            Assert.Equal(delegated, hunts > 0);
        }
    }

    [Fact]
    [Trait("Req", "FR-COMBAT")]
    [Trait("Req", "FR-WAR-06")]
    public void TheDelegatedAssaultStormsFromItsApproachesAndTheCommanderTakesThePlayersFighters()
    {
        (Simulation sim, _, SettlementRecord camp, List<EntityId> soldiers) = CampaignTestWorld.NewGame(guards: 8);
        GameWorld world = sim.World!;
        PartyRecord party = CampaignTestWorld.Start(sim, camp.Id, units: soldiers.Take(6));
        CampaignTestWorld.StepUntil(sim, CampaignPhase.Camp, 10_000);
        BattleTheatre theatre = Assert.IsType<BattleTheatre>(BattleRules.TheatreOfParty(world, party.Id));
        Assert.Equal(BattlePhase.Approach, theatre.Phase);
        EntityId held = soldiers.First(s => BattleDelegation.Fighters(sim, theatre).Contains(s));
        Assert.True(CombatRules.SetOrder(sim, held, new CombatOrder(CombatOrderKind.Hold, TileOf(sim, held), EntityId.None, CombatStance.Hold, sim.Tick, ByPlayer: true)));

        sim.Enqueue(new BattleDelegateCommand(theatre.Id));
        long seen = world.CombatEvents[^1].Sequence;
        Step(sim, 2);
        Assert.True(theatre.Delegated);
        Assert.Equal(BattlePhase.Assault, theatre.Phase);
        Assert.Equal(BattleDelegation.PhaseStop, BattleDelegation.StopReason(sim, theatre.Id, seen));
        Assert.False(world.CombatOrders.TryGet(held, out CombatOrder o) && o.ByPlayer);
        Step(sim, 50);
        Assert.True(world.CombatOrders.TryGet(held, out CombatOrder led) && !led.ByPlayer, "the commander leads it");

        // The soldiers that stayed at home are in no squad of this battle.
        SquadRecord home = Squads.All(sim).First(s => s.Faction == FactionIds.Player && s.Members.All(h => !BattleDelegation.Fighters(sim, theatre).Contains(h)));
        Assert.Equal(BattleDelegation.NotInBattle, BattleDelegation.WhyNot(sim, theatre.Id, home.Id));
    }

    [Fact]
    [Trait("Req", "FR-COMBAT")]
    public void ABrokenArmyInItsApproachesIsTakenHomeByTheCommander()
    {
        (Simulation sim, _, SettlementRecord camp, _) = CampaignTestWorld.NewGame(guards: 11);
        GameWorld world = sim.World!;
        PartyRecord party = CampaignTestWorld.Start(sim, camp.Id);
        CampaignTestWorld.StepUntil(sim, CampaignPhase.Camp, 10_000);
        BattleTheatre theatre = Assert.IsType<BattleTheatre>(BattleRules.TheatreOfParty(world, party.Id));

        // Six of eleven fall: fewer than the campaign's own retreat by losses (600 ‰), but its power is below the line (500 ‰).
        foreach (EntityId fighter in BattleDelegation.Fighters(sim, theatre).Take(6))
        {
            sim.Enqueue(new DevKillCommand(fighter));
        }

        Step(sim);
        (long start, long now) = CampaignRules.ArmyPower(sim, CampaignTestWorld.Party(sim));
        Assert.True(now * 1000 < start * sim.Content.Campaign.ArmyRetreatPermille, $"broken: {now} of {start}");
        Assert.Equal((CampaignPhase.Camp, CampaignOutcome.None), (CampaignTestWorld.Party(sim).Phase, CampaignTestWorld.Party(sim).Outcome));
        sim.Enqueue(new BattleDelegateCommand(theatre.Id));
        StepUntil(sim, () => theatre.Phase is BattlePhase.Withdraw or BattlePhase.Result, 200);
        Assert.Equal(CampaignOutcome.Withdrew, CampaignTestWorld.Party(sim).Outcome);
    }

    [Fact]
    [Trait("Req", "FR-COMBAT")]
    public void TheFastRunStopsOnARoutTheChiefDownAThreatToTheCityAndTheEnd()
    {
        (Simulation sim, _, PartyRecord party, BattleTheatre theatre) = DefenceAtWarning(villagers: 2, guards: 2);
        GameWorld world = sim.World!;
        StepTo(sim, party.WarnTick + 30);
        long seen = world.CombatEvents.Count == 0 ? 0 : world.CombatEvents[^1].Sequence;
        Assert.Null(BattleDelegation.StopReason(sim, theatre.Id, seen));

        CombatEvent orc = world.AddCombatEvent(sim.Tick, CombatEventKind.SquadRouted, EntityId.None, EntityId.None, string.Empty, "losses", -1, -1);
        Assert.Null(BattleDelegation.StopReason(sim, theatre.Id, seen)); // not ours
        world.AddCombatEvent(sim.Tick, CombatEventKind.SquadRouted, Guards(sim)[0], EntityId.None, string.Empty, "losses", -1, -1);
        Assert.Equal(BattleDelegation.RoutedStop, BattleDelegation.StopReason(sim, theatre.Id, orc.Sequence - 1));
        CombatEvent down = world.AddCombatEvent(sim.Tick, CombatEventKind.HeroDowned, world.HeroEntity, EntityId.None, string.Empty, string.Empty, -1, -1);
        Assert.Equal(BattleDelegation.ChiefDownStop, BattleDelegation.StopReason(sim, theatre.Id, down.Sequence - 1));

        // A defence opening is a threat to the city only while an assault is shown.
        CombatEvent opened = world.AddCombatEvent(sim.Tick, CombatEventKind.BattleOpened, EntityId.None, EntityId.None, "defense", "9", -1, -1);
        Assert.Null(BattleDelegation.StopReason(sim, theatre.Id, opened.Sequence - 1));
        world.AddCombatEvent(sim.Tick, CombatEventKind.BattleClosed, EntityId.None, EntityId.None, "held", theatre.Id.ToString(CultureInfo.InvariantCulture), -1, -1);
        Assert.Equal(BattleDelegation.ClosedStop, BattleDelegation.StopReason(sim, theatre.Id, opened.Sequence));
        Assert.Equal(BattleDelegation.ClosedStop, BattleDelegation.StopReason(sim, theatre.Id + 5, world.CombatEvents[^1].Sequence));
    }

    // The town's soldiers (residents with a sword).
    private static EntityId[] Guards(Simulation sim) =>
        [.. sim.World!.Residents.Entities.ToArray().Where(e => !Combatants.IsVillager(sim, e) && sim.World.Combatants.Has(e))];

    // A squad of the player with a member inside the battle's bounds (they form once a think interval).
    private static SquadRecord PlayerSquad(Simulation sim, BattleTheatre theatre)
    {
        StepUntil(sim, () => Squads.All(sim).Any(s => s.Faction == FactionIds.Player && s.Members.Any(m => BattleRules.InBounds(sim, theatre, m))), 200);
        return Squads.All(sim).First(s => s.Faction == FactionIds.Player && s.Members.Any(m => BattleRules.InBounds(sim, theatre, m)));
    }

    private static PartyRecord? Party(Simulation sim, int id) => sim.World!.Factions.Parties.FirstOrDefault(p => p.Id == id);

    private static int TileOf(Simulation sim, EntityId entity)
    {
        Position p = sim.Positions.Get(entity);
        return (p.TileY * sim.World!.Size) + p.TileX;
    }

    private static ulong CombatHash(Simulation sim) =>
        sim.ComputeHashes().TryGetHash(Simulation.CombatHashName, out ulong hash) ? hash : throw new InvalidOperationException("no combat hash");
}
