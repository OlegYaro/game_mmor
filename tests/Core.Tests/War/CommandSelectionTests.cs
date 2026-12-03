using Core.Combat;
using Core.Entities;

namespace Core.Tests.War;

/// <summary>
/// The selection rules of the army control without a command mode (30.10.2026, variant B of
/// <c>docs/research/command-ux.md</c>): <see cref="CommandSelection"/>.
/// </summary>
public sealed class CommandSelectionTests
{
    private const int Cap = 64;

    private static EntityId E(int index, int generation = 1) => new(index, generation);

    private static EntityId[] Range(int from, int count) => [.. Enumerable.Range(from, count).Select(i => E(i))];

    [Fact]
    [Trait("Req", "FR-WAR-02")]
    public void NormalizeSortsDropsDuplicatesAndInvalidIdsAndCutsToTheCap()
    {
        List<EntityId> list = CommandSelection.Normalize([E(5), E(2), E(5), EntityId.None, E(2, 2), E(1)], Cap, out bool truncated);
        Assert.Equal([E(1), E(2), E(2, 2), E(5)], list);
        Assert.False(truncated);

        List<EntityId> cut = CommandSelection.Normalize(Range(1, 70).Reverse(), Cap, out truncated);
        Assert.True(truncated);
        Assert.Equal(Cap, cut.Count);
        Assert.Equal(E(1), cut[0]);
        Assert.Equal(E(64), cut[^1]);
        Assert.Throws<ArgumentOutOfRangeException>(() => CommandSelection.Normalize([E(1)], 0, out _));
    }

    [Fact]
    [Trait("Req", "FR-WAR-02")]
    public void APlainClickTakesTheWholeSquadAndAltOnlyTheFighter()
    {
        EntityId[] squad = [E(3), E(4), E(7)];
        Assert.Equal(squad, CommandSelection.Click([E(9)], E(4), squad, ClickModifier.Replace, Cap, out _));
        Assert.Equal([E(4)], CommandSelection.Click([E(9)], E(4), squad, ClickModifier.OnlyThis, Cap, out _));

        // A fighter in no squad is selected alone; a squad list without the fighter is not taken for its squad.
        Assert.Equal([E(8)], CommandSelection.Click([E(9)], E(8), [], ClickModifier.Replace, Cap, out _));
        Assert.Equal([E(8)], CommandSelection.Click([E(9)], E(8), squad, ClickModifier.Replace, Cap, out _));

        // No fighter under the cursor: the selection stays.
        Assert.Equal([E(9)], CommandSelection.Click([E(9)], EntityId.None, squad, ClickModifier.Replace, Cap, out _));
    }

    [Fact]
    [Trait("Req", "FR-WAR-02")]
    public void ShiftAddsTheSquadOrTakesOutOnlyTheClickedFighter()
    {
        EntityId[] squad = [E(3), E(4)];
        List<EntityId> added = CommandSelection.Click([E(1)], E(3), squad, ClickModifier.Toggle, Cap, out _);
        Assert.Equal([E(1), E(3), E(4)], added);

        List<EntityId> removed = CommandSelection.Click(added, E(3), squad, ClickModifier.Toggle, Cap, out _);
        Assert.Equal([E(1), E(4)], removed);
    }

    [Fact]
    [Trait("Req", "FR-WAR-02")]
    public void CtrlTogglesTheWholeSquadOfTheClickedFighter()
    {
        EntityId[] squad = [E(3), E(4)];
        List<EntityId> once = CommandSelection.Click([E(1), E(3)], E(4), squad, ClickModifier.ToggleSquad, Cap, out _);
        Assert.Equal([E(1), E(3), E(4)], once);

        // All of it is selected now: the same click takes the squad out and keeps the rest.
        List<EntityId> twice = CommandSelection.Click(once, E(3), squad, ClickModifier.ToggleSquad, Cap, out _);
        Assert.Equal([E(1)], twice);
    }

    [Fact]
    [Trait("Req", "FR-WAR-02")]
    public void SeveralSquadsJoinOneSelectionWithoutANewSquadAndStopAtTheCap()
    {
        EntityId[] one = Range(1, 40);
        EntityId[] two = Range(100, 40);
        List<EntityId> first = CommandSelection.Union([], one, Cap, out bool truncated);
        Assert.False(truncated);
        List<EntityId> both = CommandSelection.ToggleGroup(first, two, Cap, out truncated);
        Assert.True(truncated);
        Assert.Equal(Cap, both.Count);
        Assert.Equal(SquadPresence.Full, CommandSelection.PresenceOf(both, one));
        Assert.Equal(SquadPresence.Partial, CommandSelection.PresenceOf(both, two));

        // A partly selected squad is completed by a toggle (within the cap), a fully selected one leaves.
        List<EntityId> small = CommandSelection.ToggleGroup([E(1)], [E(1), E(2)], Cap, out _);
        Assert.Equal([E(1), E(2)], small);
        Assert.Empty(CommandSelection.ToggleGroup(small, [E(1), E(2)], Cap, out _));
        Assert.Equal([E(5)], CommandSelection.ToggleGroup([E(5)], [], Cap, out _));
        Assert.Equal([E(1), E(5)], CommandSelection.Except([E(1), E(2), E(5)], [E(2), E(9)]));
    }

    [Fact]
    [Trait("Req", "FR-WAR-02")]
    public void PresenceSaysNonePartialOrFull()
    {
        Assert.Equal(SquadPresence.None, CommandSelection.PresenceOf([E(1)], [E(2), E(3)]));
        Assert.Equal(SquadPresence.Partial, CommandSelection.PresenceOf([E(2)], [E(2), E(3)]));
        Assert.Equal(SquadPresence.Full, CommandSelection.PresenceOf([E(1), E(2), E(3)], [E(2), E(3)]));
        Assert.Equal(SquadPresence.None, CommandSelection.PresenceOf([E(1)], []));
    }

    [Fact]
    [Trait("Req", "FR-WAR-02")]
    [Trait("Req", "FR-WAR-14")]
    public void TheRightClickOrdersByWhatLiesUnderTheCursorInPriority()
    {
        Assert.Equal(CommandTarget.None, CommandSelection.TargetOf(false, true, true, true, true, true));
        Assert.Equal(CommandTarget.Attack, CommandSelection.TargetOf(true, true, true, true, true, true));
        Assert.Equal(CommandTarget.Follow, CommandSelection.TargetOf(true, false, true, true, true, true));
        Assert.Equal(CommandTarget.Station, CommandSelection.TargetOf(true, false, false, true, true, true));
        Assert.Equal(CommandTarget.Release, CommandSelection.TargetOf(true, false, false, false, true, true));
        Assert.Equal(CommandTarget.Move, CommandSelection.TargetOf(true, false, false, false, false, true));
        Assert.Equal(CommandTarget.None, CommandSelection.TargetOf(true, false, false, false, false, false));
        Assert.Equal(CommandTarget.Breach, CommandSelection.TargetOf(true, false, false, true, true, true, enemyGate: true, enemyWall: true)); // wave 5b-1
        Assert.Equal(CommandTarget.Ladder, CommandSelection.TargetOf(true, false, false, true, true, true, enemyWall: true));
    }

    [Fact]
    [Trait("Req", "FR-WAR-02")]
    public void TheHeroIsNeverSelectable()
    {
        SquadMember hero = default(SquadMember) with { Role = SquadRole.Hero };
        SquadMember guard = default(SquadMember) with { Role = SquadRole.Melee };
        SquadMember archer = default(SquadMember) with { Role = SquadRole.Ranged };
        Assert.False(CommandSelection.IsSelectable(hero));
        Assert.True(CommandSelection.IsSelectable(guard));
        Assert.True(CommandSelection.IsSelectable(archer));
    }
}
