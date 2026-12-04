using Core.Content;
using Core.Factions;
using Core.Sim;
using static Core.Tests.Factions.FactionTestWorld;

namespace Core.Tests.Factions;

/// <summary>Relations as a base plus modifiers with reasons, decay, the mirror for the good and the merge (M4 C1, P-18, P-27).</summary>
public sealed class RelationRulesTests
{
    private const byte Player = FactionIds.Player;

    [Fact]
    [Trait("Req", "FR-FAC-02")]
    public void TheRelationIsTheBasePlusTheModifiersClampedToAHundred()
    {
        Simulation sim = NewRealGame();
        sim.Step(10);

        Assert.True(RelationRules.Add(sim, Player, Orc, Id("debug"), 0, -15));
        Assert.True(RelationRules.Add(sim, Orc, Player, Id("debug"), 0, -4));
        Assert.Equal(-99, RelationRules.Get(sim, Player, Orc));
        Assert.Equal(-99, RelationRules.Get(sim, Orc, Player));

        Assert.True(RelationRules.Add(sim, Player, Orc, Id("debug"), 0, -50));
        Assert.Equal(-100, RelationRules.Get(sim, Player, Orc));

        // +250 towards the orcs: −80 − 69 + 250 = 101, clamped; the humans get −125 for it: 20 − 125 = −105, clamped.
        Assert.True(RelationRules.Add(sim, Player, Orc, Id("debug"), 0, 250));
        Assert.Equal(100, RelationRules.Get(sim, Player, Orc));
        Assert.Equal(-100, RelationRules.Get(sim, Player, Human));
        Assert.Equal((-80, 20, 0, 100), (RelationRules.BaseOf(Data, Orc, Player), RelationRules.BaseOf(Data, Player, Human),
            RelationRules.BaseOf(Data, Human, Orc), RelationRules.BaseOf(Data, Orc, Orc)));
        Assert.Equal(100, RelationRules.Get(sim, Human, Human));

        // Nothing is added for a zero shift, a computed reason without a shift or a faction with itself; bad input throws.
        Assert.False(RelationRules.Add(sim, Player, Orc, Id("debug"), 0, 0));
        Assert.False(RelationRules.Add(sim, Player, Orc, Id("friend_of_evil"), 0));
        Assert.False(RelationRules.Add(sim, Orc, Orc, Id("debug"), 0, 5));
        Assert.Throws<ArgumentException>(() => RelationRules.Add(sim, Player, Orc, Id("wood"), 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => RelationRules.Add(sim, Player, 9, Id("debug"), 0, 5));
        Assert.Throws<ArgumentOutOfRangeException>(() => RelationRules.Get(sim, -1, Orc));
    }

    [Theory]
    [Trait("Req", "FR-FAC-02")]
    [InlineData("none", 0, -5, 0, -5)]
    [InlineData("none", 0, 7, 1_000_000, 7)]
    [InlineData("expiring", 100, -30, 0, -30)]
    [InlineData("expiring", 100, -30, 99, -30)]
    [InlineData("expiring", 100, -30, 100, 0)]
    [InlineData("expiring", 100, -30, -5, -30)]
    [InlineData("fading", 180_000, -5, 0, -5)]
    [InlineData("fading", 180_000, -5, 1, -4)]          // −4.99997 towards zero
    [InlineData("fading", 180_000, -5, 36_000, -4)]     // exactly −4
    [InlineData("fading", 180_000, -5, 36_001, -3)]
    [InlineData("fading", 180_000, -5, 144_000, -1)]    // exactly −1
    [InlineData("fading", 180_000, -5, 144_001, 0)]
    [InlineData("fading", 180_000, -5, 180_000, 0)]
    [InlineData("fading", 180_000, -5, 900_000, 0)]
    [InlineData("fading", 540_000, -50, 529_200, -1)]
    [InlineData("fading", 540_000, -50, 529_201, 0)]
    [InlineData("fading", 1000, 9, 500, 4)]             // 4.5 towards zero
    public void DecayIsExactInWholeNumbersAtTheBounds(string kind, int decayTicks, int delta, long age, int expected) =>
        Assert.Equal(expected, RelationRules.Decay(kind, decayTicks, delta, age));

    [Fact]
    [Trait("Req", "FR-FAC-02")]
    public void AnUnknownDecayKindThrows() =>
        Assert.Throws<ArgumentException>(() => RelationRules.Decay("slow", 10, 1, 1));

    [Fact]
    [Trait("Req", "FR-FAC-02")]
    [Trait("Req", "FR-FAC-03")]
    public void AFadingModifierFadesOverTwentyDaysAndIsDroppedInTheNextHour()
    {
        // captive_ransomed: +3, fading over 180000 ticks (20 days); the mirror to the good factions lands in another pair.
        Simulation sim = NewRealGame();
        sim.Step(1000);
        long made = sim.Tick;
        Assert.True(RelationRules.Add(sim, Player, Orc, Id("captive_ransomed"), 7));

        Assert.Equal(-77, RelationRules.Get(sim, Player, Orc));
        RelationPart part = Assert.Single(RelationRules.Breakdown(sim, Player, Orc));
        Assert.Equal(new RelationPart("captive_ransomed", 7, 3, 3, made, "fading", 180_000), part);

        // 3 × (180000 − age) / 180000 rounded towards zero is still 1 at age 120000 and 0 one tick later.
        StepTo(sim, made + 120_000);
        Assert.Equal(-79, RelationRules.Get(sim, Player, Orc));
        StepTo(sim, made + 120_001);
        Assert.Equal(-80, RelationRules.Get(sim, Player, Orc));
        Assert.Equal(0, Assert.Single(RelationRules.Breakdown(sim, Player, Orc)).Value);

        // The next hourly pass drops it; the pair stays.
        long nextHour = ((sim.Tick / TicksPerHour) + 1) * TicksPerHour;
        StepTo(sim, nextHour - 1);
        Assert.Single(RelationRules.Breakdown(sim, Player, Orc));
        StepTo(sim, nextHour);
        Assert.Empty(RelationRules.Breakdown(sim, Player, Orc));
        Assert.Contains(new RelationPair(Player, Orc, []), sim.World!.Factions.Relations);
    }

    [Fact]
    [Trait("Req", "FR-FAC-03")]
    public void APositiveModifierWithTheEvilCostsHalfWithTheGood()
    {
        Simulation sim = NewRealGame();
        sim.Step(5);

        Assert.True(RelationRules.Add(sim, Player, Orc, Id("debug"), 0, 30));
        Assert.Equal((-50, 5), (RelationRules.Get(sim, Player, Orc), RelationRules.Get(sim, Player, Human)));
        Assert.Equal([new RelationPart("friend_of_evil", Orc, -15, -15, 5, "none", 0)], RelationRules.Breakdown(sim, Player, Human));
        Assert.Equal(
            [(FactionEventKind.RelationChanged, Orc, "debug", 30, -50), (FactionEventKind.RelationChanged, Human, "friend_of_evil", -15, 5)],
            sim.World!.FactionEvents.Select(e => (e.Kind, e.Faction, e.Reason, e.Shift, e.Total)));

        // Half rounds towards zero: +3 costs 1, +1 costs nothing.
        Assert.True(RelationRules.Add(sim, Player, Orc, Id("debug"), 0, 3));
        Assert.True(RelationRules.Add(sim, Player, Orc, Id("trade"), 0));
        Assert.Equal([-15, -1], RelationRules.Breakdown(sim, Player, Human).Select(p => p.Delta));

        // No mirror for a penalty with the evil, a friendship with the good, or a good race befriending the evil alone.
        Assert.True(RelationRules.Add(sim, Player, Orc, Id("debug"), 0, -10));
        Assert.True(RelationRules.Add(sim, Player, Human, Id("trade"), 0));
        Assert.True(RelationRules.Add(sim, Human, Orc, Id("debug"), 0, 10));
        Assert.Equal(3, RelationRules.Breakdown(sim, Player, Human).Count);
        Assert.Equal(10, RelationRules.Get(sim, Orc, Human));
        Assert.Equal([(0, Human), (0, Orc), (Human, Orc)], sim.World.Factions.Relations.Select(p => ((int)p.A, p.B)));
    }

    [Fact]
    [Trait("Req", "FR-FAC-02")]
    public void BeyondThirtyTwoModifiersTheTwoOldestOfOneReasonMerge()
    {
        Simulation sim = NewRealGame();
        sim.Step();
        Assert.True(RelationRules.Add(sim, Player, Orc, Id("debug"), 0, -1));
        for (int i = 0; i < 31; i++)
        {
            sim.Step();
            Assert.True(RelationRules.Add(sim, Player, Orc, Id("trade"), 0));
        }

        Assert.Equal(32, RelationRules.Breakdown(sim, Player, Orc).Count);
        Assert.Equal(-50, RelationRules.Get(sim, Player, Orc));
        sim.Step();
        Assert.True(RelationRules.Add(sim, Player, Orc, Id("debug"), 0, -2));

        IReadOnlyList<RelationPart> parts = RelationRules.Breakdown(sim, Player, Orc);
        Assert.Equal(32, parts.Count);
        Assert.Equal(("debug", -1, 1L), (parts[0].Reason, parts[0].Delta, parts[0].CreatedTick));
        Assert.Equal(("trade", 2, 2L), (parts[1].Reason, parts[1].Delta, parts[1].CreatedTick));
        Assert.Equal(("trade", 1, 4L), (parts[2].Reason, parts[2].Delta, parts[2].CreatedTick));
        Assert.Equal(("debug", -2, 33L), (parts[^1].Reason, parts[^1].Delta, parts[^1].CreatedTick));
        Assert.Equal(-52, RelationRules.Get(sim, Player, Orc));
    }

    [Fact]
    [Trait("Req", "FR-FAC-02")]
    public void MergingKeepsTheOlderTickAndDropsTheOldestWithoutAPair()
    {
        DefId a = Id("debug");
        DefId b = Id("trade");
        List<RelationModifier> list = [new(a, 4, -1, 1), new(b, 0, 1, 2), new(a, 5, -2, 3), new(b, 0, 1, 4)];
        Assert.Equal(1, RelationRules.MergeOldest(list, 4));
        Assert.Equal([new RelationModifier(a, 0, -3, 1), new RelationModifier(b, 0, 1, 2), new RelationModifier(b, 0, 1, 4)], list);

        List<RelationModifier> distinct = [new(a, 0, -1, 1), new(b, 0, 1, 2)];
        Assert.Equal(1, RelationRules.MergeOldest(distinct, 2));
        Assert.Equal([new RelationModifier(b, 0, 1, 2)], distinct);
        Assert.Equal(0, RelationRules.MergeOldest(distinct, 2));
    }

    [Fact]
    [Trait("Req", "FR-FAC-02")]
    [Trait("Req", "FR-WAR-01")]
    public void HostileAtMinusFiftyOrWhileAPartyFights()
    {
        Simulation sim = NewRealGame();
        Assert.True(FactionRules.IsHostile(sim, Player, Orc));
        Assert.False(FactionRules.IsHostile(sim, Player, Human));
        Assert.False(FactionRules.IsHostile(sim, Human, Orc));
        Assert.False(FactionRules.IsHostile(sim, Orc, Orc));

        Assert.True(RelationRules.Add(sim, Player, Orc, Id("debug"), 0, 29));
        Assert.True(FactionRules.IsHostile(sim, Orc, Player));
        Assert.True(RelationRules.Add(sim, Player, Orc, Id("debug"), 0, 1));
        Assert.True(FactionRules.IsHostile(sim, Orc, Player));
        Assert.True(RelationRules.Add(sim, Player, Orc, Id("debug"), 0, 1));
        Assert.Equal(-49, RelationRules.Get(sim, Player, Orc));
        Assert.False(FactionRules.IsHostile(sim, Orc, Player));

        // A human retaliation on the map is a fight although the humans are friends (+20 − 14 = 6).
        SimulationState state = sim.CaptureState();
        FactionTableState table = state.World!.Factions;
        int humanSite = table.Settlements.First(s => s.Faction == Human).Id;
        PartyRecord party = new(1, Human, PartyKind.Retaliation, humanSite, 1, 75, [new PartyUnitCount(Id("human_militia"), 3)], PartyState.Marching,
            0, 1, 2, 1, -1, 0, -1);
        Simulation marching = Simulation.Restore(Data, state with { World = state.World with { Factions = table with { Parties = [party], NextPartyId = 2 } } });
        Assert.False(FactionRules.IsHostile(marching, Player, Human));
        Simulation engaged = Simulation.Restore(Data, state with
        {
            World = state.World with { Factions = table with { Parties = [party with { State = PartyState.Engaged }], NextPartyId = 2 } },
        });
        Assert.True(FactionRules.IsHostile(engaged, Human, Player));
        Assert.False(FactionRules.IsHostile(engaged, Human, Orc));

        // The player's own raid on a camp: the camp's faction fights the player while it lasts.
        int orcSite = table.Settlements.First(s => s.Faction == Orc).Id;
        PartyRecord own = new(1, Player, PartyKind.Player, 1, orcSite, 0, [], PartyState.Retreating, 0, 1, 2, 1, -1, 0, -1);
        Simulation raiding = Simulation.Restore(Data, state with { World = state.World with { Factions = table with { Parties = [own], NextPartyId = 2 } } });
        Assert.True(FactionRules.IsHostile(raiding, Orc, Player));
    }

    [Fact]
    [Trait("Req", "FR-FAC-02")]
    [Trait("Req", "NFR-07")]
    public void TheDevCommandAddsADebugModifierRecordedInTheQueue()
    {
        Simulation sim = NewRealGame();
        sim.Enqueue(new DevRelationCommand("orc", -10));
        sim.Enqueue(new DevRelationCommand("elf", 10));
        sim.Enqueue(new DevRelationCommand("player", 10));
        sim.Step();

        Assert.Equal([new RelationPart("debug", 0, -10, -10, 1, "none", 0)], RelationRules.Breakdown(sim, Player, Orc));
        Assert.Equal(-90, RelationRules.Get(sim, Player, Orc));
        Assert.Empty(RelationRules.Breakdown(sim, Player, Human));
        FactionEvent changed = Assert.Single(sim.World!.FactionEvents);
        Assert.Equal((1L, FactionEventKind.RelationChanged, Orc, "debug", -10, -90), (changed.Tick, changed.Kind, changed.Faction, changed.Reason, changed.Shift, changed.Total));
        Assert.Equal([changed], FactionEvents.Since(sim.World, 0));
        Assert.Empty(FactionEvents.Since(sim.World, changed.Sequence));
        Assert.Empty(sim.World.CombatEvents);
    }
}
