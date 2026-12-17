using Core.Battle;
using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Sim;
using Core.Tests.Sim;
using static Core.Tests.War.CombatTestWorld;
using static Core.Tests.War.SiegeTestWorld;

namespace Core.Tests.War;

/// <summary>
/// The wings of the player's army (concept rework step 4, wave 4.6, A3-25): where a regiment stands against the axis from our side to the
/// enemy decides its wing, an army in a heap is cut into thirds, the engines' crews are the engines, an order to a wing goes to each of its
/// regiments keeping their places, and a battle of the player deploys the wings when it opens.
/// </summary>
public sealed class WingTests
{
    private static WingsDef Rules => SimTestData.Real.Combat.SquadRules.Wings!;

    [Fact]
    [Trait("Req", "A3-25")]
    public void TheWingIsWhereTheRegimentStandsAgainstTheAxis()
    {
        Assert.Equal((950, 6, 3), (Rules.CenterCosPermille, Rules.ReserveTiles, Rules.MinSquads));

        // Our camp at (50, 32), the enemy at (50, 10): looking north, the west is the left (tiles y down).
        Assert.Equal(WingKind.Center, Wings.Classify(Rules, 50, 10, 50, 32, 50, 30));
        Assert.Equal(WingKind.Center, Wings.Classify(Rules, 50, 10, 50, 32, 45, 32)); // 5 tiles aside at 22: within ~18°
        Assert.Equal(WingKind.Left, Wings.Classify(Rules, 50, 10, 50, 32, 40, 32));
        Assert.Equal(WingKind.Right, Wings.Classify(Rules, 50, 10, 50, 32, 60, 32));
        Assert.Equal(WingKind.Left, Wings.Classify(Rules, 50, 10, 50, 32, 35, 12)); // far forward on the left is still the left
        Assert.Equal(WingKind.Reserve, Wings.Classify(Rules, 50, 10, 50, 32, 50, 45)); // 13 tiles behind the camp
        Assert.Equal(WingKind.Center, Wings.Classify(Rules, 50, 10, 50, 32, 50, 37)); // 5 behind: still the line

        // Looking east from (58, 50) at (80, 50): the north is the left.
        Assert.Equal(WingKind.Left, Wings.Classify(Rules, 80, 50, 58, 50, 58, 40));
        Assert.Equal(WingKind.Right, Wings.Classify(Rules, 80, 50, 58, 50, 58, 60));
        Assert.Equal(WingKind.Center, Wings.Classify(Rules, 80, 50, 80, 50, 1, 1)); // no axis: all center
    }

    [Fact]
    [Trait("Req", "A3-25")]
    public void AnArmyInAHeapIsCutIntoThirdsAndOnlyThePlayersRegimentsTakeWings()
    {
        (Simulation sim, int[] ids, int x, int y) = Regiments(5, spread: 0);
        GameWorld world = sim.World!;
        EntityId orc = Spawn(sim, "orc_warrior", Orc, x, y + 10);
        sim.Step(sim.Content.Combat.ThinkIntervalTicks);

        Wings.Assign(sim, world, SquadRecord.NoParty, Tile(sim, x, y + 2), Tile(sim, x, y >= 20 ? y - 20 : y + 24));
        WingKind[] wings = [.. ids.Select(id => Wing(world, id))];
        Assert.Equal(1, wings.Count(w => w == WingKind.Left));
        Assert.Equal(3, wings.Count(w => w == WingKind.Center));
        Assert.Equal(1, wings.Count(w => w == WingKind.Right));
        Assert.True(Squads.TryGet(world, orc, out SquadRecord enemy));
        Assert.Equal(WingKind.None, enemy.Wing);
        Assert.Equal(5, Wings.Of(world, SquadRecord.NoParty, WingKind.Left).Count + Wings.Of(world, SquadRecord.NoParty, WingKind.Center).Count
            + Wings.Of(world, SquadRecord.NoParty, WingKind.Right).Count);

        // Spread out across the axis they take the wings where they stand.
        (sim, ids, x, y) = Regiments(3, spread: 10);
        world = sim.World!;
        bool north = y >= 22; // the enemy to the north: the west is the left; to the south: the east
        Wings.Assign(sim, world, SquadRecord.NoParty, Tile(sim, x + 10, y), Tile(sim, x + 10, north ? y - 22 : y + 22));
        WingKind[] expected = north ? [WingKind.Left, WingKind.Center, WingKind.Right] : [WingKind.Right, WingKind.Center, WingKind.Left];
        Assert.Equal(expected, ids.Select(id => Wing(world, id)));
    }

    [Fact]
    [Trait("Req", "A3-25")]
    public void AnOrderToAWingGoesToEachOfItsRegimentsKeepingTheirPlaces()
    {
        (Simulation sim, int[] ids, int x, int y) = Regiments(3, spread: 6);
        GameWorld world = sim.World!;
        foreach (int id in ids)
        {
            Assert.True(Squads.TryGetById(world, id, out SquadRecord s));
            world.Combat.SquadsList[world.Combat.SquadsList.IndexOf(s)] = s with { Wing = id == ids[1] ? WingKind.Center : WingKind.Left };
        }

        // Hold at a tile: the two of the left wing go there as they stand (about 12 tiles apart), the center is left alone.
        int goal = Tile(sim, x + 3, y + 4);
        Assert.True(Squads.TryGetById(world, ids[0], out SquadRecord a));
        Assert.True(Squads.TryGetById(world, ids[2], out SquadRecord c));
        int apart = TileOf(sim, c.Leader).X - TileOf(sim, a.Leader).X;
        int rows = TileOf(sim, c.Leader).Y - TileOf(sim, a.Leader).Y;
        Assert.InRange(apart, 10, 14);
        sim.Enqueue(new SquadOrderCommand(ids[0], SquadOrderKind.Hold, goal, 0, EntityId.None, false, WingKind.Left));
        sim.Step();
        Assert.True(Squads.TryGetById(world, ids[0], out a));
        Assert.True(Squads.TryGetById(world, ids[2], out c));
        Assert.True(Squads.TryGetById(world, ids[1], out SquadRecord b));
        Assert.Equal((SquadOrderKind.Hold, SquadOrderKind.Hold, SquadOrderKind.None), (a.Order.Kind, c.Order.Kind, b.Order.Kind));
        Assert.Equal((apart, rows), ((c.Order.Tile % world.Size) - (a.Order.Tile % world.Size), (c.Order.Tile / world.Size) - (a.Order.Tile / world.Size)));
        Assert.InRange((((a.Order.Tile % world.Size) + (c.Order.Tile % world.Size)) / 2) - (x + 3), -1, 1);

        // A wing nobody stands in, or an anchor that is no regiment of ours, is refused.
        sim.Enqueue(new SquadOrderCommand(ids[0], SquadOrderKind.Hold, goal, 0, EntityId.None, false, WingKind.Reserve));
        sim.Enqueue(new SquadOrderCommand(9999, SquadOrderKind.Hold, goal, 0, EntityId.None, false, WingKind.Left));
        sim.Step();
        Assert.Contains(world.CombatEvents, e => e.Kind == CombatEventKind.CommandRejected && e.Name == SquadOrderCommand.KindName && e.Reason == Wings.NoWing);
        Assert.Contains(world.CombatEvents, e => e.Kind == CombatEventKind.CommandRejected && e.Name == SquadOrderCommand.KindName && e.Reason == Squads.NoSquad);
    }

    [Fact]
    [Trait("Req", "A3-25")]
    public void ADefenceDeploysTheRegimentsAtHomeOnTheirWings()
    {
        (Simulation sim, _, _, BattleTheatre theatre) = Battle.BattleTestWorld.DefenceAtWarning(villagers: 4, guards: 3, archers: 2);
        Assert.True(theatre.Setup.EntryTile >= 0);
        SquadRecord[] ours = [.. Squads.All(sim).Where(s => s.Faction == FactionIds.Player && s.Party == SquadRecord.NoParty)];
        Assert.NotEmpty(ours);
        Assert.All(ours, s => Assert.NotEqual(WingKind.None, s.Wing));
    }

    [Fact]
    [Trait("Req", "A3-25")]
    [Trait("Req", "UX-21")]
    public void AWingSelectedByItsBannerTakesOneOrderAndGoesToTheCommanderWhole()
    {
        (Simulation sim, _, PartyRecord party, BattleTheatre theatre) = Battle.BattleTestWorld.DefenceAtWarning(villagers: 4, guards: 3, archers: 2);
        Battle.BattleTestWorld.StepTo(sim, party.WarnTick + 30);
        GameWorld world = sim.World!;
        SquadRecord[] ours = [.. Game.Battle.BattleOrders.SquadsIn(world, theatre)];
        Assert.True(ours.Length >= 2);
        WingKind wing = ours[0].Wing;
        IReadOnlyList<SquadRecord> of = Wings.Of(world, SquadRecord.NoParty, wing);
        EntityId[] members = [.. of.SelectMany(s => s.Members)];

        // The banner's selection is the whole wing; one regiment of a wider wing, or none, is not.
        Assert.Equal(wing, Game.Battle.BattleOrders.WholeWing(world, Game.Battle.BattleOrders.SquadsOf(world, members)));
        Assert.Equal(WingKind.None, Game.Battle.BattleOrders.WholeWing(world, []));
        if (of.Count > 1)
        {
            Assert.Equal(WingKind.None, Game.Battle.BattleOrders.WholeWing(world, [of[0]]));
        }

        Assert.Equal("ui.wing." + CombatNames.Wings[(int)wing], Game.Battle.BattleOrders.WingKey(wing));

        // One command with the wing; Core takes it.
        (SquadOrderCommand? command, string? refusal) = Game.Battle.BattleOrders.WingOrder(sim, of[0], wing, SquadOrderKind.Hold, theatre);
        Assert.Null(refusal);
        Assert.Equal(wing, command!.Wing);
        sim.Enqueue(command);
        sim.Step();
        Assert.DoesNotContain(world.CombatEvents, e => e.Kind == CombatEventKind.CommandRejected && e.Name == SquadOrderCommand.KindName);
        Assert.All(Wings.Of(world, SquadRecord.NoParty, wing), s => Assert.Equal(SquadOrderKind.Hold, s.Order.Kind));

        // «Доверить командиру» with the wing selected hands each of its regiments over.
        IReadOnlyList<BattleDelegateCommand> delegated = Game.Battle.BattleDelegate.SquadCommands(sim, theatre, members, out string? why);
        Assert.Null(why);
        Assert.Equal(of.Select(s => s.Id).Order(), delegated.Select(d => d.Squad).Order());
    }

    // `count` hotkey regiments of two guards each, `spread` tiles apart along a row on flat ground; their ids in that order.
    private static (Simulation Sim, int[] Ids, int X, int Y) Regiments(int count, int spread)
    {
        Simulation sim = NewSiege();
        GameWorld world = sim.World!;
        (int x, int y) = FlatArea(sim, Math.Max(4, (spread * count) + 4), 14, level: false);
        y += 6;
        var ids = new int[count];
        for (int i = 0; i < count; i++)
        {
            EntityId one = Soldier(sim, "guard", x + (i * spread), y);
            EntityId two = Soldier(sim, "guard", x + (i * spread) + 1, y);
            sim.Enqueue(new SetSquadCommand(i + 1, new UnitSelection([one, two])));
            sim.Step();
            Assert.True(Squads.TryGet(world, one, out SquadRecord squad));
            ids[i] = squad.Id;
        }

        return (sim, ids, x, y);
    }

    private static WingKind Wing(GameWorld world, int id) => Squads.TryGetById(world, id, out SquadRecord s) ? s.Wing : WingKind.None;
}
