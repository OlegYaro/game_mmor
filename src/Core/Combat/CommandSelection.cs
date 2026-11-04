using Core.Entities;

namespace Core.Combat;

/// <summary>How a click on a fighter changes the selection (<see cref="CommandSelection.Click"/>).</summary>
public enum ClickModifier : byte
{
    /// <summary>A plain click: the selection becomes the fighter's squad (or only the fighter when it is in none).</summary>
    Replace = 0,

    /// <summary>Shift: a selected fighter leaves the selection alone; another one joins with its squad.</summary>
    Toggle = 1,

    /// <summary>Ctrl or Cmd: the fighter's whole squad joins the selection, or leaves it when all of it is selected already.</summary>
    ToggleSquad = 2,

    /// <summary>Alt: only this fighter, without its squad.</summary>
    OnlyThis = 3,
}

/// <summary>What a right click with fighters selected orders (<see cref="CommandSelection.TargetOf"/>).</summary>
public enum CommandTarget : byte
{
    /// <summary>No order: nobody is selected or nothing can be picked there.</summary>
    None = 0,

    /// <summary>Go to the ground tile (or the building standing there): <c>command_move</c>.</summary>
    Move = 1,

    /// <summary>Attack the enemy: <c>command_attack</c>.</summary>
    Attack = 2,

    /// <summary>Follow the hero: <c>command_follow</c>.</summary>
    Follow = 3,

    /// <summary>Go up onto the player's tower or wall: <c>command_station</c>.</summary>
    Station = 4,

    /// <summary>Back to duty at the player's barracks: <c>command_release</c>.</summary>
    Release = 5,

    /// <summary>Wave 5b-1: storm the enemy gate (a ram strikes it, the others go with it): <c>command_breach</c>.</summary>
    Breach = 6,

    /// <summary>Wave 5b-1: carry an assault ladder to the enemy wall, set it up and climb it: <c>command_ladder</c>.</summary>
    Ladder = 7,

    /// <summary>Wave 5b-2: raze the hut of a hostile camp (07_critic_siege С13, no fire): <c>command_raze</c>.</summary>
    Raze = 8,
}

/// <summary>How much of a squad the selection holds (the badge of the squad strip shows it).</summary>
public enum SquadPresence : byte
{
    /// <summary>None of its fighters is selected.</summary>
    None = 0,

    /// <summary>Some of its fighters are selected.</summary>
    Partial = 1,

    /// <summary>All its fighters are selected.</summary>
    Full = 2,
}

/// <summary>
/// The rules of selecting fighters and of the right click without a command mode (30.10.2026, variant B of
/// <c>docs/research/command-ux.md</c>, FR-WAR-02, FR-UI-11). Pure functions over lists of ids: they read no world and change
/// no state, so the interface (Game) and the tests use the same rules. A selection is always distinct, in ascending entity
/// order (index, then generation) and at most <c>cap</c> long (the most fighters one order names,
/// <see cref="Content.CombatBalanceDef.MaxCommandUnits"/>); what does not fit is dropped from the end.
/// </summary>
public static class CommandSelection
{
    /// <summary>True for a fighter a click or a box may select: everyone of the squad but the hero (the player steers the hero itself).</summary>
    public static bool IsSelectable(in SquadMember member) => member.Role != SquadRole.Hero;

    /// <summary>The ids distinct, in ascending entity order, cut to <paramref name="cap"/>; <paramref name="truncated"/> says whether some were cut.</summary>
    public static List<EntityId> Normalize(IEnumerable<EntityId> units, int cap, out bool truncated)
    {
        ArgumentNullException.ThrowIfNull(units);
        ArgumentOutOfRangeException.ThrowIfLessThan(cap, 1);
        var list = new List<EntityId>();
        foreach (EntityId unit in units)
        {
            if (unit.IsValid && !list.Contains(unit))
            {
                list.Add(unit);
            }
        }

        list.Sort(Compare);
        truncated = list.Count > cap;
        if (truncated)
        {
            list.RemoveRange(cap, list.Count - cap);
        }

        return list;
    }

    /// <summary>The selection with <paramref name="add"/> joined to it (a squad added by Shift+digit or Ctrl+click on its badge).</summary>
    public static List<EntityId> Union(IReadOnlyList<EntityId> current, IEnumerable<EntityId> add, int cap, out bool truncated)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(add);
        return Normalize(current.Concat(add), cap, out truncated);
    }

    /// <summary>The selection without <paramref name="remove"/>.</summary>
    public static List<EntityId> Except(IReadOnlyList<EntityId> current, IEnumerable<EntityId> remove)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(remove);
        var gone = new HashSet<EntityId>(remove);
        return Normalize(current.Where(e => !gone.Contains(e)), Math.Max(1, current.Count), out _);
    }

    /// <summary>
    /// A group toggled in the selection (Ctrl+click on a squad badge or on a fighter): when every fighter of
    /// <paramref name="group"/> is selected it leaves the selection, otherwise it joins it. An empty group changes nothing.
    /// </summary>
    public static List<EntityId> ToggleGroup(IReadOnlyList<EntityId> current, IReadOnlyList<EntityId> group, int cap, out bool truncated)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(group);
        truncated = false;
        if (group.Count > 0 && PresenceOf(current, group) == SquadPresence.Full)
        {
            return Except(current, group);
        }

        return Union(current, group, cap, out truncated);
    }

    /// <summary>
    /// A left click on fighter <paramref name="picked"/>, whose squad is <paramref name="squad"/> (empty when it is in none),
    /// with <paramref name="modifier"/> (see <see cref="ClickModifier"/>). <see cref="EntityId.None"/> leaves the selection as it is.
    /// </summary>
    public static List<EntityId> Click(IReadOnlyList<EntityId> current, EntityId picked, IReadOnlyList<EntityId> squad, ClickModifier modifier, int cap, out bool truncated)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(squad);
        truncated = false;
        if (!picked.IsValid)
        {
            return Normalize(current, Math.Max(1, current.Count), out _);
        }

        IReadOnlyList<EntityId> unit = squad.Count > 0 && squad.Contains(picked) ? squad : [picked];
        return modifier switch
        {
            ClickModifier.OnlyThis => Normalize([picked], cap, out truncated),
            ClickModifier.Toggle when current.Contains(picked) => Except(current, [picked]),
            ClickModifier.Toggle => Union(current, unit, cap, out truncated),
            ClickModifier.ToggleSquad => ToggleGroup(current, unit, cap, out truncated),
            _ => Normalize(unit, cap, out truncated),
        };
    }

    /// <summary>How much of <paramref name="group"/> the selection holds.</summary>
    public static SquadPresence PresenceOf(IReadOnlyList<EntityId> selected, IReadOnlyList<EntityId> group)
    {
        ArgumentNullException.ThrowIfNull(selected);
        ArgumentNullException.ThrowIfNull(group);
        int inside = 0;
        foreach (EntityId unit in group)
        {
            inside += selected.Contains(unit) ? 1 : 0;
        }

        return inside == 0 ? SquadPresence.None : inside == group.Count ? SquadPresence.Full : SquadPresence.Partial;
    }

    /// <summary>
    /// What a right click orders the selected fighters, from what lies under the cursor. The first match wins: an enemy (attack),
    /// the hero (follow it), an enemy gate (storm it, wave 5b-1), an enemy wall or tower (a ladder against it, wave 5b-1), a hut of a
    /// hostile camp (raze it, wave 5b-2), the player's tower or wall (go up there), the player's barracks (back to duty), the ground or a building standing on it (go
    /// there). Nobody selected or nothing under the cursor: <see cref="CommandTarget.None"/>.
    /// </summary>
    public static CommandTarget TargetOf(bool anySelected, bool enemy, bool hero, bool station, bool garrison, bool ground, bool enemyGate = false,
        bool enemyWall = false, bool enemyHut = false)
    {
        if (!anySelected)
        {
            return CommandTarget.None;
        }

        return enemy ? CommandTarget.Attack
            : hero ? CommandTarget.Follow
            : enemyGate ? CommandTarget.Breach
            : enemyWall ? CommandTarget.Ladder
            : enemyHut ? CommandTarget.Raze
            : station ? CommandTarget.Station
            : garrison ? CommandTarget.Release
            : ground ? CommandTarget.Move
            : CommandTarget.None;
    }

    private static int Compare(EntityId a, EntityId b) => a.Index != b.Index ? a.Index.CompareTo(b.Index) : a.Generation.CompareTo(b.Generation);
}
