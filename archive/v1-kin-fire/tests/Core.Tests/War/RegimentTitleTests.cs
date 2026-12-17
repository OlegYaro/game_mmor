using Core.Battle;
using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Save;
using Core.Sim;
using Core.Tests.Sim;
using static Core.Tests.War.CombatTestWorld;
using static Core.Tests.War.SiegeTestWorld;

namespace Core.Tests.War;

/// <summary>
/// The named regiments (concept rework step 4, wave 4.18, A3-28, <see cref="Regiments"/>): the titles come from the data and a regiment of the
/// player earns the first it fulfils — the hunt of twenty wolves, the gate held, the first on the wall, the hall taken, the Horde survived; a
/// regiment that breaks loses its banner until its next won battle; its fallen are told by name; a detachment takes its regiment's title and
/// number along; the save keeps it all and the hash of a squad without them is what it was.
/// </summary>
public sealed class RegimentTitleTests
{
    private static RegimentTitlesDef Rules => SimTestData.Real.RegimentTitles!;

    [Fact]
    [Trait("Req", "A3-28")]
    public void TheTitlesComeFromTheDataInTheirOrderAndTheDataIsChecked()
    {
        Assert.Equal(["wolf_pelts", "gate_keepers", "wall_first", "hall_breakers", "horde_survivors"], Rules.Titles.Select(t => t.Id));
        Assert.Equal([RegimentTitlesDef.Kills, RegimentTitlesDef.GateHeld, RegimentTitlesDef.FirstOnWall, RegimentTitlesDef.HallTaken, RegimentTitlesDef.HordeSurvived],
            Rules.Titles.Select(t => t.Condition));
        Assert.Equal((20, 100), (Rules.Hunt!.Count, Rules.LostBannerMoralePermille));
        Assert.Equal(["wolf", "wolf_rider"], Rules.Hunt.Units!);
        Assert.Equal("gate_keepers", Rules.Get("gate_keepers")!.Id);
        Assert.Null(Rules.Get("nobody"));
        Assert.Null(Rules.Get(null));

        Assert.Empty(Rules.CheckConsistency());
        Assert.NotEmpty((Rules with { Titles = [.. Rules.Titles, Rules.Titles[1]] }).CheckConsistency()); // an id twice
        Assert.NotEmpty((Rules with { Titles = [Rules.Titles[0] with { Condition = "luck" }] }).CheckConsistency());
        Assert.NotEmpty((Rules with { Titles = [Rules.Titles[0] with { Count = 0 }] }).CheckConsistency());
        Assert.NotEmpty((Rules with { Titles = [Rules.Titles[0] with { Units = [] }] }).CheckConsistency());
        Assert.NotEmpty((Rules with { Titles = [Rules.Titles[1] with { Count = 3 }] }).CheckConsistency()); // only the hunt counts
        Assert.NotEmpty((Rules with { Titles = [Rules.Titles[0], Rules.Titles[0] with { Id = "more_pelts" }] }).CheckConsistency());
    }

    [Fact]
    [Trait("Req", "A3-28")]
    public void TwentyWolvesKilledEarnTheHuntersTitleAndOtherKillsDoNot()
    {
        Simulation sim = NewSiege();
        GameWorld world = sim.World!;
        (int x, int y) = FlatArea(sim, 12, 4, level: false);
        EntityId guard = Soldier(sim, "guard", x, y);
        EntityId warrior = Spawn(sim, "orc_warrior", Orc, x + 8, y + 2);
        sim.Step(sim.Content.Combat.ThinkIntervalTicks);
        Assert.True(Squads.TryGet(world, guard, out SquadRecord squad));
        Assert.True(Regiments.IsRegiment(squad));
        Assert.False(squad.HasTitleFields);

        // Orcs do not count; wolves do, up to the twentieth, which earns the title at once (and the event).
        CombatRules.Damage(sim, Spawn(sim, "orc_warrior", Orc, x + 1, y + 3), 100_000, guard);
        for (int i = 0; i < Rules.Hunt!.Count - 1; i++)
        {
            CombatRules.Damage(sim, Spawn(sim, "wolf", Orc, x + 1 + (i % 10), y + 3), 100_000, guard);
        }

        Assert.True(Squads.TryGet(world, guard, out squad));
        Assert.Equal((19, null), (squad.Hunted, squad.Title));
        CombatRules.Damage(sim, Spawn(sim, "wolf", Orc, x + 2, y + 3), 100_000, guard);
        Assert.True(Squads.TryGet(world, guard, out squad));
        Assert.Equal((20, "wolf_pelts"), (squad.Hunted, squad.Title));
        CombatEvent titled = Assert.Single(world.CombatEvents, e => e.Kind == CombatEventKind.RegimentTitled);
        Assert.Equal((guard, "wolf_pelts", squad.Id.ToString(System.Globalization.CultureInfo.InvariantCulture)), (titled.Subject, titled.Name, titled.Reason));
        Assert.Equal(1, Regiments.TitledCount(sim));

        // A title is kept for good: more kills give no second event. The orcs' regiments never hunt.
        CombatRules.Damage(sim, Spawn(sim, "wolf", Orc, x + 3, y + 3), 100_000, guard);
        Assert.Single(world.CombatEvents, e => e.Kind == CombatEventKind.RegimentTitled);
        CombatRules.Damage(sim, Spawn(sim, "wolf", Orc, x + 4, y + 3), 100_000, warrior);
        Assert.True(Squads.TryGet(world, warrior, out SquadRecord orcs));
        Assert.False(orcs.HasTitleFields);
    }

    [Fact]
    [Trait("Req", "A3-28")]
    public void ABrokenRegimentLosesItsBannerAndStartsLowerAndTheFallenAreToldByName()
    {
        Simulation sim = NewSiege();
        GameWorld world = sim.World!;
        (int x, int y) = FlatArea(sim, 10, 4, level: false);
        EntityId guard = Soldier(sim, "guard", x, y);
        EntityId second = Soldier(sim, "guard", x + 1, y);
        sim.Step(sim.Content.Combat.ThinkIntervalTicks);
        int index = world.Combat.SquadIndexOf(guard);
        UnitDef unit = sim.Content.Get<UnitDef>(CombatantOf(sim, guard).Unit);
        int plain = Squads.StartMorale(sim, world, guard, unit, 0, FactionIds.Player);

        Regiments.OnRouted(sim, world, index);
        SquadRecord squad = world.Combat.SquadsList[index];
        Assert.True(squad.BannerLost);
        Assert.Single(world.CombatEvents, e => e.Kind == CombatEventKind.RegimentBannerLost && e.Subject == squad.Leader);
        Regiments.OnRouted(sim, world, index); // once only
        Assert.Single(world.CombatEvents, e => e.Kind == CombatEventKind.RegimentBannerLost);
        // −10 % of the start morale (as a star adds +10 %).
        Assert.Equal(plain * (1000 - Rules.LostBannerMoralePermille) / 1000, Squads.StartMorale(sim, world, guard, unit, 0, FactionIds.Player, bannerLost: true));
        Assert.Equal(450, Veterans.Morale(sim, 0, 500, FactionIds.Player, bannerLost: true));
        Assert.Equal(Veterans.Morale(sim, 0, 500), Veterans.Morale(sim, 0, 500, Orc, bannerLost: true)); // the player's only

        // One of it falls for good: told with its name and the regiment's number.
        CombatRules.Damage(sim, second, 100_000, EntityId.None);
        string name = BattleRules.City(sim).NameOf(second);
        if (name.Length > 0)
        {
            CombatEvent fell = Assert.Single(world.CombatEvents, e => e.Kind == CombatEventKind.RegimentFallen);
            Assert.Equal((second, name, squad.RegimentId.ToString(System.Globalization.CultureInfo.InvariantCulture)), (fell.Subject, fell.Name, fell.Reason));
        }
    }

    [Fact]
    [Trait("Req", "A3-28")]
    [Trait("Req", "FR-SAVE-04")]
    public void AWonDefenceBringsTheBannersBackAndTheSaveKeepsTheTitles()
    {
        (Simulation sim, _, _, BattleTheatre theatre) = Battle.BattleTestWorld.DefenceAtWarning(villagers: 6, guards: 3, archers: 1);
        GameWorld world = sim.World!;
        sim.Step(sim.Content.Combat.ThinkIntervalTicks);
        List<SquadRecord> squads = world.Combat.SquadsList;
        for (int i = 0; i < squads.Count; i++)
        {
            if (Regiments.IsRegiment(squads[i]))
            {
                squads[i] = squads[i] with { BannerLost = true };
            }
        }

        Battle.BattleTestWorld.StepUntil(sim, () => theatre.Phase == BattlePhase.Result, (2 * sim.Content.Raids.MaxSiegeTicks) + 3000);
        Assert.True(theatre.FightTick >= 0);
        Assert.True(Regiments.PlayerWon(theatre, theatre.Outcome!.Value), $"the defence ended {theatre.Outcome}");
        SquadRecord[] ours = [.. Squads.All(sim).Where(Regiments.IsRegiment)];
        SquadRecord[] fought = [.. ours.Where(s => s.Members.Any(theatre.Ledger.HasJoined))];
        Assert.NotEmpty(fought);
        Assert.All(fought, s => Assert.False(s.BannerLost));
        Assert.All(ours.Except(fought), s => Assert.True(s.BannerLost));

        // A titled regiment, a hunt, a lost banner and a detachment's origin go through the save and on alike.
        int index = world.Combat.SquadIndexOf(fought[0].Leader);
        world.Combat.SquadsList[index] = world.Combat.SquadsList[index] with { Title = "gate_keepers", Hunted = 7, BannerLost = true };
        Simulation twin = SaveGame.Read(SaveGame.ToBytes(sim), sim.Content).Simulation!;
        Assert.Equal(Squads.All(sim), Squads.All(twin));
        Assert.True(Squads.TryGetById(twin.World!, fought[0].Id, out SquadRecord loaded));
        Assert.Equal(("gate_keepers", 7, true, 0), (loaded.Title, loaded.Hunted, loaded.BannerLost, loaded.Origin));
        sim.Step(200);
        twin.Step(200);
        Assert.Null(sim.ComputeHashes().FindFirstMismatch(twin.ComputeHashes()));

        // A title the data does not know, a regiment of another faction with one, or an origin not before it are refused.
        world.Combat.SquadsList[index] = world.Combat.SquadsList[index] with { Title = "knights" };
        Assert.False(SaveGame.Read(SaveGame.ToBytes(sim), sim.Content).Succeeded);
        world.Combat.SquadsList[index] = world.Combat.SquadsList[index] with { Title = null, Origin = world.Combat.SquadsList[index].Id };
        Assert.False(SaveGame.Read(SaveGame.ToBytes(sim), sim.Content).Succeeded);
        world.Combat.SquadsList[index] = world.Combat.SquadsList[index] with { Origin = 0, Hunted = -1 };
        Assert.False(SaveGame.Read(SaveGame.ToBytes(sim), sim.Content).Succeeded);
    }

    [Fact]
    [Trait("Req", "A3-28")]
    public void TheHashOfASquadWithoutATitleIsWhatItWasAndATitleChangesIt()
    {
        Simulation sim = NewSiege();
        (int x, int y) = FlatArea(sim, 4, 4, level: false);
        EntityId guard = Soldier(sim, "guard", x, y);
        sim.Step(sim.Content.Combat.ThinkIntervalTicks);
        Assert.True(Squads.TryGet(sim.World!, guard, out SquadRecord plain));
        plain = plain with { Id = 5 };
        byte[] Hash(SquadRecord s)
        {
            var writer = new Core.Determinism.StateWriter();
            s.WriteState(writer);
            return writer.ToArray();
        }

        Assert.False(plain.HasTitleFields);
        Assert.Equal(5, plain.RegimentId);
        Assert.Equal(Hash(plain), Hash(plain with { }));
        Assert.NotEqual(Hash(plain), Hash(plain with { Title = "wall_first" }));
        Assert.NotEqual(Hash(plain), Hash(plain with { BannerLost = true }));
        Assert.Equal(3, (plain with { Origin = 3 }).RegimentId);
    }

    [Fact]
    [Trait("Req", "A3-28")]
    [Trait("Req", "A3-25")]
    public void ADetachmentTakesItsRegimentsTitleAndNumberAlong()
    {
        Simulation sim = NewSiege();
        GameWorld world = sim.World!;
        (int x, int y) = FlatArea(sim, 12, 4, level: false);
        EntityId[] guards = [.. Enumerable.Range(0, 4).Select(i => Soldier(sim, "guard", x + i, y))];
        sim.Step(sim.Content.Combat.ThinkIntervalTicks);
        Assert.True(Squads.TryGet(world, guards[0], out SquadRecord regiment));
        int index = world.Combat.SquadIndexOf(guards[0]);
        world.Combat.SquadsList[index] = regiment with { Title = "wolf_pelts", Hunted = 21, BannerLost = true };

        foreach (EntityId guard in guards.Skip(2))
        {
            world.PartyMembers.Add(guard, new PartyMember(7, PartyRole.Fighter));
        }

        sim.Step();
        Assert.True(Squads.TryGet(world, guards[2], out SquadRecord detachment));
        Assert.NotEqual(regiment.Id, detachment.Id);
        Assert.Equal(("wolf_pelts", 21, true, regiment.Id, regiment.Id), (detachment.Title, detachment.Hunted, detachment.BannerLost, detachment.Origin, detachment.RegimentId));
        Assert.Null(Squads.Check(world.Combat.SquadsList, world.Combat.NextSquadId, sim.Tick, sim.Content.Combat.SquadRules.SquadMax, sim.Content.Combat.SquadRules.QueueMax));
    }

    [Fact]
    [Trait("Req", "A3-28")]
    public void TheFirstOnTheWallAndTheHallTakenEarnTheirTitlesInAWonAssault()
    {
        (Simulation sim, _, SettlementRecord camp, _) = CampaignTestWorld.NewGame(8, food: 1200);
        GameWorld world = sim.World!;
        CampaignTestWorld.Start(sim, camp.Id);
        CampaignTestWorld.StepUntil(sim, CampaignPhase.Camp, 8000);
        CampaignTestWorld.Order(sim, CampaignRules.AssaultOrder);
        StepUntil(sim, () => BattleRules.AssaultTheatre(world, camp.Id) is { IsOpen: true } t && t.FightTick >= 0, 400);
        BattleTheatre theatre = BattleRules.AssaultTheatre(world, camp.Id)!;
        PartyRecord party = CampaignTestWorld.Party(sim);
        SquadRecord[] ours = [.. world.Combat.SquadsList.Where(s => s.Party == party.Id && Regiments.IsRegiment(s))];
        Assert.NotEmpty(ours);

        // The first regiment on the wall goes into the ledger once.
        Regiments.OnWall(sim, world, ours[0]);
        Regiments.OnWall(sim, world, ours[^1]);
        BattleLedgerLine first = Assert.Single(theatre.Ledger.Lines, l => l.Kind == BattleLedgerKind.FirstOnWall);
        Assert.Equal((ours[0].Id, ours[0].Leader), (first.Count, first.Subject));

        // A lost assault gives no title; a won one gives the first on the wall its title.
        Regiments.OnBattleClosed(sim, world, theatre, global::Core.Battle.BattleOutcome.AttackersRouted);
        Assert.All(world.Combat.SquadsList.Where(s => s.Party == party.Id), s => Assert.Null(s.Title));
        Regiments.OnBattleClosed(sim, world, theatre, global::Core.Battle.BattleOutcome.Taken);
        SquadRecord[] joined = [.. world.Combat.SquadsList.Where(s => s.Party == party.Id && Regiments.IsRegiment(s) && s.Members.Any(theatre.Ledger.HasJoined))];
        Assert.NotEmpty(joined);
        Assert.Equal("wall_first", world.Combat.SquadsList.Single(s => s.Id == ours[0].Id).Title);
        Assert.All(joined.Where(s => s.Id != ours[0].Id), s => Assert.Null(s.Title)); // not a stronghold: no hall to take
    }
}
