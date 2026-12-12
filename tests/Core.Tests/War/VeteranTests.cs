using Core.Battle;
using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Save;
using Core.Sim;
using Core.Tests.Sim;
using static Core.Tests.War.CombatTestWorld;
using static Core.Tests.War.SiegeTestWorld;

namespace Core.Tests.War;

/// <summary>
/// The regiment grows in battles (concept rework step 4, wave 4.6, A3-28, CUT-16): battles and kills earn a regiment of the player its stars,
/// each star adds to the damage of its members and to its start morale, the chief's talent gives new regiments a star, a regrouping keeps
/// the fewest, the save keeps them all, and the hash of a squad without them is what it was.
/// </summary>
public sealed class VeteranTests
{
    private static VeteransDef Rules => SimTestData.Real.Combat.SquadRules.Veterans!;

    [Fact]
    [Trait("Req", "A3-28")]
    public void TheThresholdsNeedBattlesAndKillsTogetherAndTheDataIsChecked()
    {
        Assert.Equal((3, 60, 100), (Rules.MaxStars, Rules.AttackPermille, Rules.MoralePermille));
        Assert.Equal([1, 3, 6], Rules.Battles);
        Assert.Equal([5, 15, 40], Rules.Kills);
        Assert.Equal(0, Rules.StarsFor(0, 100)); // kills alone earn nothing
        Assert.Equal(0, Rules.StarsFor(10, 4)); // nor battles alone
        Assert.Equal(1, Rules.StarsFor(1, 5));
        Assert.Equal(2, Rules.StarsFor(3, 15));
        Assert.Equal(2, Rules.StarsFor(5, 100));
        Assert.Equal(3, Rules.StarsFor(6, 40));
        Assert.Equal(3, Rules.StarsFor(60, 400)); // never more than three

        Assert.Empty(Rules.CheckConsistency());
        Assert.NotEmpty((Rules with { Kills = [5, 15] }).CheckConsistency());
        Assert.NotEmpty((Rules with { Battles = [3, 1, 6] }).CheckConsistency());
        Assert.NotEmpty((Rules with { Battles = [1, 2, 3, 4], Kills = [1, 2, 3, 4] }).CheckConsistency());
        Assert.NotEmpty((Rules with { Battles = [0, 3, 6] }).CheckConsistency());
    }

    [Fact]
    [Trait("Req", "A3-28")]
    public void KillsByARegimentOfThePlayerEarnItsStarWhichHitsHarderAndStandsFirmer()
    {
        Simulation sim = NewSiege();
        GameWorld world = sim.World!;
        (int x, int y) = FlatArea(sim, 10, 4, level: false);
        EntityId guard = Soldier(sim, "guard", x, y);
        EntityId warrior = Spawn(sim, "orc_warrior", Orc, x + 6, y + 2);
        sim.Step(sim.Content.Combat.ThinkIntervalTicks);
        Assert.True(Squads.TryGet(world, guard, out SquadRecord squad));
        Assert.True(squad.IsPlainSquad);
        Assert.Equal(1000, Veterans.Scale(sim, world, guard, 1000));

        // An enemy killed by the guard counts for its regiment; one of ours killed by an orc counts for nobody.
        int index = world.Combat.SquadIndexOf(guard);
        world.Combat.SquadsList[index] = squad with { Battles = 1 };
        for (int i = 0; i < Rules.Kills[0]; i++)
        {
            EntityId orc = Spawn(sim, "orc_warrior", Orc, x + 1 + i, y + 3);
            CombatRules.Damage(sim, orc, 100_000, guard);
        }

        Assert.True(Squads.TryGet(world, guard, out squad));
        Assert.Equal((1, Rules.Kills[0], 1), (squad.Battles, squad.Kills, squad.Stars));
        Assert.True(Squads.TryGet(world, warrior, out SquadRecord orcs));
        Assert.True(orcs.IsPlainSquad);

        // The star: +6 % on the counter of every blow, +10 % on the start morale (up to the most).
        Assert.Equal(1060, Veterans.Scale(sim, world, guard, 1000));
        Assert.Equal(1000, Veterans.Scale(sim, world, warrior, 1000));
        Assert.Equal(1000 + (3 * Rules.AttackPermille), Veterans.AttackPermille(sim, 3));
        UnitDef unit = sim.Content.Get<UnitDef>(CombatantOf(sim, guard).Unit);
        int plain = Squads.StartMorale(sim, world, guard, unit);
        Assert.Equal(Math.Min(MoraleDef.Max, plain * 11 / 10), Squads.StartMorale(sim, world, guard, unit, 1));
        Assert.Equal(MoraleDef.Max, Veterans.Morale(sim, 3, 950));
        sim.Enqueue(new SetSquadCommand(1, new UnitSelection([guard]))); // a hotkey regiment (a garrison's morale stands still); the star stays
        sim.Step();
        Assert.True(Squads.TryGet(world, guard, out squad));
        Assert.Equal((1, 1), (squad.Number, squad.Stars));
        Assert.Equal(plain, squad.Morale); // a regrouping cures nothing: the lower morale of the old squad

        // A star is never lost, and kills alone earn no second one.
        CombatRules.Damage(sim, Spawn(sim, "orc_warrior", Orc, x + 8, y + 3), 100_000, guard);
        world.Combat.SquadsList[world.Combat.SquadIndexOf(guard)] = squad with { Kills = 100 };
        CombatRules.Damage(sim, Spawn(sim, "orc_warrior", Orc, x + 9, y + 3), 100_000, guard);
        Assert.True(Squads.TryGet(world, guard, out squad));
        Assert.Equal((1, 101), (squad.Stars, squad.Kills));
    }

    [Fact]
    [Trait("Req", "A3-28")]
    [Trait("Req", "FR-SAVE-04")]
    public void ADefenceFoughtCountsABattleForTheRegimentsInItAndTheSaveKeepsTheirStars()
    {
        (Simulation sim, _, _, BattleTheatre theatre) = Battle.BattleTestWorld.DefenceAtWarning(villagers: 6, guards: 3, archers: 1);
        GameWorld world = sim.World!;
        Battle.BattleTestWorld.StepUntil(sim, () => theatre.Phase == BattlePhase.Result, (2 * sim.Content.Raids.MaxSiegeTicks) + 3000);
        Assert.True(theatre.FightTick >= 0);

        SquadRecord[] ours = [.. Squads.All(sim).Where(s => s.Faction == FactionIds.Player)];
        SquadRecord[] fought = [.. ours.Where(s => s.Members.Any(theatre.Ledger.HasJoined))];
        Assert.NotEmpty(fought);
        Assert.All(fought, s => Assert.Equal(1, s.Battles));
        Assert.All(ours.Except(fought), s => Assert.Equal(0, s.Battles));
        Assert.All(Squads.All(sim).Where(s => s.Faction != FactionIds.Player), s => Assert.True(s.IsPlainSquad));

        // A regiment with a star, kills and a wing goes through the save and on alike.
        int index = world.Combat.SquadIndexOf(fought[0].Leader);
        world.Combat.SquadsList[index] = world.Combat.SquadsList[index] with { Stars = 2, Battles = 4, Kills = 17, Wing = WingKind.Right };
        Simulation twin = SaveGame.Read(SaveGame.ToBytes(sim), sim.Content).Simulation!;
        Assert.Equal(Squads.All(sim), Squads.All(twin));
        Assert.True(Squads.TryGetById(twin.World!, fought[0].Id, out SquadRecord loaded));
        Assert.Equal((2, 4, 17, WingKind.Right), (loaded.Stars, loaded.Battles, loaded.Kills, loaded.Wing));
        sim.Step(200);
        twin.Step(200);
        Assert.Null(sim.ComputeHashes().FindFirstMismatch(twin.ComputeHashes()));

        // A save with stars out of range is refused.
        world.Combat.SquadsList[index] = world.Combat.SquadsList[index] with { Stars = 4 };
        Assert.False(SaveGame.Read(SaveGame.ToBytes(sim), sim.Content).Succeeded);
    }

    [Fact]
    [Trait("Req", "A3-28")]
    public void TheChiefsTalentGivesNewRegimentsAStarAndARegroupingKeepsTheFewest()
    {
        Simulation sim = NewSiege();
        GameWorld world = sim.World!;
        (int x, int y) = FlatArea(sim, 10, 4, level: false);
        EntityId first = Soldier(sim, "guard", x, y);
        sim.Step(sim.Content.Combat.ThinkIntervalTicks);
        Assert.Equal(0, Veterans.StarsOf(world, first));

        // "Выучка" (warlord_drill): every regiment formed from now on starts with a star.
        world.Chief.TalentList.Add(Id(sim, "warlord_drill"));
        Assert.Equal(1, Veterans.StartStars(sim));
        EntityId second = Soldier(sim, "archer", x + 3, y);
        sim.Step(sim.Content.Combat.ThinkIntervalTicks);
        Assert.Equal((0, 1), (Veterans.StarsOf(world, first), Veterans.StarsOf(world, second)));

        // A regiment of three stars and one of none regroup into one: the fewest, but never below the talent's; no battles or kills.
        int index = world.Combat.SquadIndexOf(first);
        world.Combat.SquadsList[index] = world.Combat.SquadsList[index] with { Stars = 3, Battles = 9, Kills = 50 };
        index = world.Combat.SquadIndexOf(second);
        world.Combat.SquadsList[index] = world.Combat.SquadsList[index] with { Stars = 0 };
        sim.Enqueue(new SetSquadCommand(1, new UnitSelection([first, second])));
        sim.Step();
        Assert.True(Squads.TryGet(world, first, out SquadRecord squad));
        Assert.Equal((1, 1, 0, 0), (squad.Number, squad.Stars, squad.Battles, squad.Kills));
    }

    [Fact]
    [Trait("Req", "A3-28")]
    [Trait("Req", "A3-25")]
    public void APartOfAVeteranRegimentThatGoesOnACampaignTakesItsRecordAlong()
    {
        Simulation sim = NewSiege();
        GameWorld world = sim.World!;
        (int x, int y) = FlatArea(sim, 12, 4, level: false);
        EntityId[] guards = [.. Enumerable.Range(0, 4).Select(i => Soldier(sim, "guard", x + i, y))];
        EntityId[] archers = [.. Enumerable.Range(0, 2).Select(i => Soldier(sim, "archer", x + i, y + 2))];
        sim.Step(sim.Content.Combat.ThinkIntervalTicks);
        Assert.True(Squads.TryGet(world, guards[0], out SquadRecord regiment));
        Assert.Equal(4, regiment.Members.Count);
        int index = world.Combat.SquadIndexOf(guards[0]);
        world.Combat.SquadsList[index] = regiment with { Stars = 1, Battles = 2, Kills = 7 };

        // Three of the four veterans go into a party: at once a detachment of it with the regiment's star and counts; the fourth stays.
        foreach (EntityId guard in guards.Skip(1))
        {
            world.PartyMembers.Add(guard, new PartyMember(7, PartyRole.Fighter));
        }

        world.PartyMembers.Add(archers[1], new PartyMember(7, PartyRole.Fighter));
        sim.Step();
        Assert.True(Squads.TryGet(world, guards[1], out SquadRecord detachment));
        Assert.NotEqual(regiment.Id, detachment.Id);
        Assert.Equal((7, 3, 1, 2, 7), (detachment.Party, detachment.Members.Count, detachment.Stars, detachment.Battles, detachment.Kills));
        Assert.Equal(detachment.Id, world.Combat.SquadsList[world.Combat.SquadIndexOf(guards[3])].Id);
        Assert.True(Squads.TryGet(world, guards[0], out SquadRecord home));
        Assert.Equal((regiment.Id, SquadRecord.NoParty, 1, 1), (home.Id, home.Party, home.Members.Count, home.Stars));
        Assert.Null(Squads.Check(world.Combat.SquadsList, world.Combat.NextSquadId, sim.Tick, sim.Content.Combat.SquadRules.SquadMax, sim.Content.Combat.SquadRules.QueueMax));

        // A fresh regiment's archer finds a plain squad of its party at the next think, as before.
        sim.Step(sim.Content.Combat.ThinkIntervalTicks);
        Assert.True(Squads.TryGet(world, archers[1], out SquadRecord archer));
        Assert.Equal(7, archer.Party);
        Assert.True(archer.IsPlainSquad);
    }
}
