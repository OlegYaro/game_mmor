using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Sim;
using Core.Tests.Sim;
using static Core.Tests.War.CombatTestWorld;

namespace Core.Tests.War;

/// <summary>
/// Formations of the player's fighters (wave 2b, 06_siege_research §4.1, OD-D18 «сливаются в одного», 07_critic_siege С20: the
/// shape follows the order, no mode): the geometry of line, column and wedge, and a move that lays a squad out as a line facing the
/// way it went, the swordsmen in front of the archers.
/// </summary>
public sealed class FormationTests
{
    private static readonly FormationsDef _rules = new("line", "column", 5, 2, true);

    private static readonly (int X, int Y)[] _facings = [(0, 1), (1, 1), (1, 0), (1, -1), (0, -1), (-1, -1), (-1, 0), (-1, 1)];

    [Theory]
    [Trait("Req", "FR-WAR-02")]
    [InlineData(0, 0, 10, 0, 1, 0)]
    [InlineData(0, 0, 10, 4, 1, 0)]
    [InlineData(0, 0, 10, 6, 1, 1)]
    [InlineData(0, 0, -3, -9, 0, -1)]
    [InlineData(5, 5, 5, 5, 0, 1)]
    public void TheFacingIsOneOfEightDirections(int fromX, int fromY, int toX, int toY, int fx, int fy) =>
        Assert.Equal((fx, fy), Formations.Facing(fromX, fromY, toX, toY));

    [Theory]
    [Trait("Req", "FR-WAR-02")]
    [InlineData("line")]
    [InlineData("column")]
    [InlineData("wedge")]
    public void EverySlotIsItsOwnAndTheFrontRankIsCentredOnTheAnchor(string kind)
    {
        foreach ((int fx, int fy) in _facings)
        {
            for (int n = 1; n <= 64; n++)
            {
                IReadOnlyList<(int Dx, int Dy)> slots = Formations.Slots(Formations.Parse(kind), n, fx, fy, _rules);
                Assert.Equal(n, slots.Count);
                Assert.Equal(n, slots.Distinct().Count());
                Assert.Equal((0, 0), slots[0]);

                // Nobody stands ahead of the anchor.
                Assert.All(slots, s => Assert.True((s.Dx * fx) + (s.Dy * fy) <= 0));
            }
        }
    }

    [Fact]
    [Trait("Req", "FR-WAR-02")]
    public void ALineIsWideAColumnNarrowAndAWedgeGrowsByTwo()
    {
        // Facing south (0, 1): across the way is x, back is −y.
        IReadOnlyList<(int Dx, int Dy)> line = Formations.Slots(FormationKind.Line, 7, 0, 1, _rules);
        Assert.Equal([(0, 0), (1, 0), (-1, 0), (2, 0), (-2, 0), (0, -1), (1, -1)], line);
        IReadOnlyList<(int Dx, int Dy)> column = Formations.Slots(FormationKind.Column, 5, 0, 1, _rules);
        Assert.Equal([(0, 0), (1, 0), (0, -1), (1, -1), (0, -2)], column);
        IReadOnlyList<(int Dx, int Dy)> wedge = Formations.Slots(FormationKind.Wedge, 9, 0, 1, _rules);
        Assert.Equal([(0, 0), (0, -1), (1, -1), (-1, -1), (0, -2), (1, -2), (-1, -2), (2, -2), (-2, -2)], wedge);

        // With the shooters behind, they start a rank of their own: four swordsmen and two archers in a line of five.
        IReadOnlyList<(int Dx, int Dy)> mixed = Formations.Layout(FormationKind.Line, 4, 2, 0, 1, _rules);
        Assert.Equal([(0, 0), (1, 0), (-1, 0), (2, 0), (0, -1), (1, -1)], mixed);
        Assert.Equal(Formations.Slots(FormationKind.Line, 6, 0, 1, _rules), Formations.Layout(FormationKind.Line, 4, 2, 0, 1, _rules with { RangedBehind = false }));
        Assert.Equal((2, 3, 3, 0), (Formations.RanksOf(FormationKind.Line, 6, _rules), Formations.RanksOf(FormationKind.Column, 5, _rules),
            Formations.RanksOf(FormationKind.Wedge, 9, _rules), Formations.RanksOf(FormationKind.Blob, 9, _rules)));
        IReadOnlyList<(int Dx, int Dy)> wedge2 = Formations.Layout(FormationKind.Wedge, 1, 3, 0, 1, _rules);
        Assert.Equal([(0, 0), (0, -1), (1, -1), (-1, -1)], wedge2);

        // The march starts one rank behind the hero; the blob has no slots (the ring of before).
        Assert.Equal((0, -1), Formations.Slots(FormationKind.Column, 1, 0, 1, _rules, firstRank: 1)[0]);
        Assert.Empty(Formations.Slots(FormationKind.Blob, 5, 0, 1, _rules));
        Assert.Equal(FormationKind.Blob, Formations.Parse("square"));
    }

    [Fact]
    [Trait("Req", "FR-WAR-02")]
    public void AMoveLaysTheSquadOutAsALineFacingTheWayWithTheSwordsmenInFront()
    {
        Simulation sim = NewSettlement();
        GameWorld world = sim.World!;
        sim.Enqueue(new RevealAllCommand());
        (int mx, int my) = MeetingTile(sim);
        var guards = new List<EntityId>();
        var archers = new List<EntityId>();
        for (int i = 0; i < 6; i++)
        {
            (int x, int y) = PassableAt(sim, mx, my, 1 + (i % 2));
            (i < 4 ? guards : archers).Add(Soldier(sim, i < 4 ? "guard" : "archer", x, y));
        }

        (int gx, int gy) = PassableAt(sim, mx, my, 14);
        EntityId[] all = [.. archers, .. guards]; // the selection order puts the archers first: the formation still puts them behind
        (int cx, int cy) = (all.Sum(e => TileOf(sim, e).X) / all.Length, all.Sum(e => TileOf(sim, e).Y) / all.Length);
        (int fx, int fy) = Formations.Facing(cx, cy, gx, gy);
        sim.Enqueue(new CommandMoveCommand(new UnitSelection(all), gx, gy));
        sim.Step();

        int Back(EntityId e)
        {
            int tile = world.CombatOrders.Get(e).Tile;
            return -((((tile % world.Size) - gx) * fx) + (((tile / world.Size) - gy) * fy));
        }

        int[] tiles = [.. all.Select(e => world.CombatOrders.Get(e).Tile)];
        Assert.Equal(tiles.Length, tiles.Distinct().Count());
        Assert.True(archers.Min(Back) > guards.Max(Back),
            $"the archers stand behind the swordsmen: facing ({fx},{fy}) goal ({gx},{gy}) guards {string.Join(" ", guards.Select(e => $"{world.CombatOrders.Get(e).Tile % world.Size},{world.CombatOrders.Get(e).Tile / world.Size}"))} archers {string.Join(" ", archers.Select(e => $"{world.CombatOrders.Get(e).Tile % world.Size},{world.CombatOrders.Get(e).Tile / world.Size}"))}");
        Assert.True(guards.Max(Back) - guards.Min(Back) <= 1, "four swordsmen fit one rank of a line of five");
        StepUntil(sim, () => all.All(e => !world.Movers.Get(e).IsMoving), 1500);
        Assert.Equal(tiles, all.Select(e => (TileOf(sim, e).Y * world.Size) + TileOf(sim, e).X));
    }

    [Fact]
    [Trait("Req", "FR-WAR-02")]
    public void WithoutTheSectionAMoveKeepsTheRingOfBefore()
    {
        Assert.Equal(("blob", "blob"), (FormationsDef.Blob.Move, FormationsDef.Blob.Follow));
        CombatBalanceDef codeBuilt = SimTestData.Real.Combat with { Formations = null };
        Assert.Same(FormationsDef.Blob, codeBuilt.FormationRules);
    }
}
