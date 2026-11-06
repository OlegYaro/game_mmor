using Core.Combat;
using Core.Determinism;
using Core.Entities;
using Core.Factions;
using Core.Fog;
using Core.Raids;
using Core.Save;
using Core.Sim;
using Core.Tests.Jobs;

namespace Core.Tests.War;

/// <summary>
/// The answer to a raid (iteration 2 И4, «ответный поход»): a raid that ends on the map leaves the faction table's last raid
/// (<see cref="FactionTable.LastRaid"/>: its source camp, faction, entry tile, end, outcome and fallen), and the player's scouts follow
/// its track, so the source is explored and a campaign on it is not refused; it survives a save; without soldiers the refusal names it
/// (<see cref="CampaignRules.NoArmy"/>); a threat at home holds the muster at the banner instead of refusing it.
/// </summary>
public sealed class RetaliationTests
{
    private const string Plunder = "plunder";

    // The shared 512² game with food and guards by the hero, the grace over; no camp of the table explored yet.
    private static (Simulation Sim, List<EntityId> Soldiers) NewGame(int guards)
    {
        (Simulation sim, EntityId storage, _) = PlayerRaidTestWorld.NewGame();
        JobTestWorld.Fill(sim, storage, "berries", 400);
        RaidTestWorld.EndGrace(sim);
        var soldiers = new List<EntityId>();
        (int hx, int hy) = CombatTestWorld.TileOf(sim, sim.World!.HeroEntity);
        for (int i = 0; i < guards; i++)
        {
            (int x, int y) = CombatTestWorld.PassableAt(sim, hx, hy, 1 + (i / 8));
            soldiers.Add(CombatTestWorld.Soldier(sim, "guard", x, y));
        }

        return (sim, soldiers);
    }

    // A forced orc raid comes onto the map and every fighter of it is killed there; returns the party as it was engaged.
    private static PartyRecord RepelRaid(Simulation sim, int points = 150)
    {
        GameWorld world = sim.World!;
        sim.Enqueue(new DevForceRaidCommand("orc", points));
        sim.Step();
        PartyRecord raid = Assert.Single(world.Factions.Parties, p => p.Kind == PartyKind.Raid);
        CombatTestWorld.StepUntil(sim, () => world.Factions.Parties.Any(p => p.Id == raid.Id && p.State == PartyState.Engaged), 30_000);
        raid = world.Factions.Parties.Single(p => p.Id == raid.Id);
        foreach (EntityId member in RaidTactics.MembersOf(world, raid.Id))
        {
            sim.Enqueue(new DevKillCommand(member));
        }

        CombatTestWorld.StepUntil(sim, () => world.Factions.Parties.All(p => p.Id != raid.Id), 200);
        return raid;
    }

    // Steps until the alarm is over and the hero is out of the shelter (a raid's warning rang the bell).
    private static void StepUntilCalm(Simulation sim)
    {
        GameWorld world = sim.World!;
        CombatTestWorld.StepUntil(sim, () => !world.Combat.Alarm.On
            && world.Heroes.Get(world.HeroEntity).Activity is not (Core.Heroes.HeroActivity.Sheltering or Core.Heroes.HeroActivity.Sheltered), 3_000);
    }

    private static Simulation RoundTrip(Simulation sim)
    {
        byte[] bytes = SaveGame.ToBytes(sim);
        SaveLoadResult loaded = SaveGame.Read(bytes, sim.Content);
        Assert.True(loaded.Succeeded, loaded.Error?.Message);
        Simulation copy = loaded.Simulation!;
        Assert.Equal(bytes, SaveGame.ToBytes(copy));
        return copy;
    }

    [Fact]
    [Trait("Req", "FR-WAR-09")]
    [Trait("Req", "FR-WAR-05")]
    [Trait("Req", "FR-SAVE-04")]
    public void ARepelledRaidLeadsTheAnswerToItsExploredSourceAlsoAfterASave()
    {
        (Simulation sim, _) = NewGame(guards: 4);
        GameWorld world = sim.World!;
        Assert.Null(world.Factions.LastRaid);
        int sources = world.Factions.Settlements.Count(s => s.Faction == CombatTestWorld.Orc && world.Fog.GetState(s.X, s.Y) == FogState.Unknown);
        Assert.True(sources > 0, "an orc camp lies in the fog");

        PartyRecord party = RepelRaid(sim);
        SettlementRecord source = PlayerRaidTestWorld.Record(sim, party.Source);
        LastRaidRecord last = Assert.IsType<LastRaidRecord>(world.Factions.LastRaid);
        Assert.Equal((party.Source, party.Faction, party.EntryTile, RaidOutcome.Repelled, RaidParty.CountOf(party.Composition)),
            (last.Source, last.Faction, last.EntryTile, last.Outcome, last.Fallen));
        Assert.Equal(world.FactionEvents.Single(e => e.Kind == FactionEventKind.RaidRepelled).Tick, last.EndTick);

        // The scouts followed the track: the camp and the ring of trackRevealTiles around it are explored.
        int radius = sim.Content.Raids.TrackRevealTiles;
        Assert.Equal(12, radius);
        Assert.NotEqual(FogState.Unknown, world.Fog.GetState(source.X, source.Y));
        Assert.NotEqual(FogState.Unknown, world.Fog.GetState(Math.Max(0, source.X - radius + 1), source.Y));
        StepUntilCalm(sim);
        Assert.Null(CampaignRules.WhyNot(sim, party.Source, Plunder, default));

        Simulation copy = RoundTrip(sim);
        Assert.Equal(last, copy.World!.Factions.LastRaid);
        Assert.NotEqual(FogState.Unknown, copy.World.Fog.GetState(source.X, source.Y));
        Assert.Null(CampaignRules.WhyNot(copy, party.Source, Plunder, default));
        for (int i = 0; i < 200; i++)
        {
            sim.Step();
            copy.Step();
        }

        Assert.Null(sim.ComputeHashes().FindFirstMismatch(copy.ComputeHashes()));
    }

    [Fact]
    [Trait("Req", "FR-WAR-09")]
    public void ARaidThatLeavesWithItsLootIsRecordedAsRetreatedAndRevealsItsSourceToo()
    {
        (Simulation sim, _) = NewGame(guards: 0);
        GameWorld world = sim.World!;
        sim.Enqueue(new DevForceRaidCommand("orc", 150));
        sim.Step();
        PartyRecord raid = Assert.Single(world.Factions.Parties, p => p.Kind == PartyKind.Raid);
        CombatTestWorld.StepUntil(sim, () => world.Factions.Parties.Any(p => p.Id == raid.Id && p.State == PartyState.Engaged), 30_000);
        Assert.True(RaidTactics.BeginRetreat(sim, world, raid.Id));
        CombatTestWorld.StepUntil(sim, () => world.Factions.LastRaid is not null, 5_000);

        LastRaidRecord last = world.Factions.LastRaid!;
        Assert.Equal((raid.Source, RaidOutcome.Retreated, 0), (last.Source, last.Outcome, last.Fallen));
        SettlementRecord source = PlayerRaidTestWorld.Record(sim, raid.Source);
        Assert.NotEqual(FogState.Unknown, world.Fog.GetState(source.X, source.Y));
    }

    [Fact]
    [Trait("Req", "FR-WAR-09")]
    public void WithoutSoldiersTheAnswerIsRefusedAsNoArmyAndWithPostedOnesAsNoFighters()
    {
        (Simulation sim, _) = NewGame(guards: 0);
        PartyRecord party = RepelRaid(sim);
        StepUntilCalm(sim);
        Assert.Equal(CampaignRules.NoArmy, CampaignRules.WhyNot(sim, party.Source, Plunder, default));

        // A named fighter that cannot go is no missing army.
        Assert.Equal(PlayerRaidRules.NoFighters, CampaignRules.WhyNot(sim, party.Source, Plunder, new UnitSelection([sim.World!.HeroEntity])));
    }

    [Fact]
    [Trait("Req", "FR-WAR-09")]
    public void AThreatAtHomeHoldsTheMusterAtTheBannerInsteadOfRefusingIt()
    {
        (Simulation sim, _) = NewGame(guards: 4);
        GameWorld world = sim.World!;
        PartyRecord raid = RepelRaid(sim);
        StepUntilCalm(sim);
        Assert.Null(CampaignRules.HeldAtHome(sim));
        CampaignTestWorld.Start(sim, raid.Source);

        // The bell rings during the muster: the threat is no refusal, but the campaign does not leave past its muster time.
        sim.Enqueue(new SetAlarmCommand(true));
        sim.Step();
        Assert.Equal(CampaignRules.Threat, CampaignRules.HeldAtHome(sim));
        Assert.NotEqual(CampaignRules.Threat, CampaignRules.WhyNot(sim, raid.Source, Plunder, default));
        sim.Step(sim.Content.Campaign.MusterTicks + 10);
        Assert.Equal(CampaignPhase.Muster, CampaignTestWorld.Phase(sim));

        sim.Enqueue(new SetAlarmCommand(false));
        CombatTestWorld.StepUntil(sim, () => CampaignRules.HeldAtHome(sim) is null, 2_000);
        sim.Step(2);
        Assert.NotEqual(CampaignPhase.Muster, CampaignTestWorld.Phase(sim));
        Assert.True(CampaignRules.IsOut(world));
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    public void TheLastRaidIsCheckedOnLoadAndAGameWithoutOneHashesAsBefore()
    {
        (Simulation sim, _) = NewGame(guards: 0);
        GameWorld world = sim.World!;
        SubsystemHashes before = sim.ComputeHashes();
        FactionTableState state = world.Factions.CaptureState();
        Assert.Null(state.LastRaid);
        Assert.Null(FactionTable.Check(state, sim.Content, world.Size));

        SettlementRecord camp = world.Factions.Settlements.First(s => s.Faction == CombatTestWorld.Orc);
        var good = new LastRaidRecord(camp.Id, camp.Faction, 0, 10, RaidOutcome.Retreated, 2);
        Assert.Null(FactionTable.Check(state with { LastRaid = good }, sim.Content, world.Size));
        foreach (LastRaidRecord bad in new[]
        {
            good with { Source = 9999 }, good with { Faction = FactionIds.Player }, good with { EntryTile = -1 },
            good with { EntryTile = world.Size * world.Size }, good with { EndTick = -1 }, good with { Outcome = (RaidOutcome)9 }, good with { Fallen = -1 },
        })
        {
            Assert.NotNull(FactionTable.Check(state with { LastRaid = bad }, sim.Content, world.Size));
        }

        // Only a recorded raid changes the factions' hash (the marker block, ADR 0028).
        world.Factions.LastRaid = good;
        Assert.NotNull(before.FindFirstMismatch(sim.ComputeHashes()));
        world.Factions.LastRaid = null;
        Assert.Null(before.FindFirstMismatch(sim.ComputeHashes()));
    }
}
