using Core.Battle;
using Core.Geometry;
using Core.Raids;
using Core.Sim;

namespace Game.Battle;

/// <summary>A rectangle of tiles, both corners inside (the camera's bounds in the battle mode).</summary>
/// <param name="MinX">Leftmost tile column.</param>
/// <param name="MinY">Topmost tile row.</param>
/// <param name="MaxX">Rightmost tile column.</param>
/// <param name="MaxY">Bottom tile row.</param>
public readonly record struct TileBounds(int MinX, int MinY, int MaxX, int MaxY)
{
    /// <summary>Width in tiles.</summary>
    public int Width => MaxX - MinX + 1;

    /// <summary>Height in tiles.</summary>
    public int Height => MaxY - MinY + 1;

    /// <summary>The middle tile.</summary>
    public (int X, int Y) Center => ((MinX + MaxX) / 2, (MinY + MaxY) / 2);
}

/// <summary>
/// The rules of the battle mode the game shows (iteration 2, Б22 part 1, owner's decision 05.11.2026 OD-E01, 03_combat_design §17.2,
/// §17.5, 04_ui_design §B13), Godot-free so the tests check them: which theatre opens the mode, the camera's bounds and how a point is
/// held inside them, the phase's name and the clock. The mode only shows: it reads the theatre of Core and never changes the world.
/// </summary>
public static class BattleModeRules
{
    /// <summary>The translation key of a phase: <c>ui.battle.phase.threat</c>, <c>…deploy</c>, <c>…fight</c>, <c>…result</c>.</summary>
    public static string PhaseKey(BattlePhase phase) => "ui.battle.phase." + BattleNames.Phases[(int)phase];

    /// <summary>
    /// True when <paramref name="theatre"/> opens the mode: the defence of the city from its deployment on (03 §17.2: the threat is the
    /// city's, with «К обороне» in the raid block); the player's assault from its approaches at the field camp on (wave 3b, Б22 part 2).
    /// </summary>
    /// <remarks>
    /// Step 4, wave 4.3 (CUT-20, Р15): a small raid (<see cref="BattleScale.Small"/>: up to <c>battle.json smallRaidMaxFighters</c> without engines)
    /// opens nothing — the city's windows stay, the guards take their posts by themselves — unless the player expanded it with «К бою»
    /// (<paramref name="expanded"/>: its id).
    /// </remarks>
    public static bool Opens(BattleTheatre theatre, int expanded = BattleSetup.None)
    {
        ArgumentNullException.ThrowIfNull(theatre);
        return theatre.Kind switch
        {
            BattleKind.Defense => theatre.Phase is BattlePhase.Deploy or BattlePhase.Fight && (!IsSmall(theatre) || theatre.Id == expanded),
            BattleKind.Assault => theatre.Phase is BattlePhase.Approach or BattlePhase.Assault or BattlePhase.Withdraw,
            _ => false,
        };
    }

    /// <summary>Step 4, wave 4.3 (CUT-20): true for the city's defence against a small raid (<see cref="BattleScale.Small"/>).</summary>
    public static bool IsSmall(BattleTheatre theatre)
    {
        ArgumentNullException.ThrowIfNull(theatre);
        return theatre.Kind == BattleKind.Defense && theatre.Scale == BattleScale.Small;
    }

    /// <summary>
    /// Step 4, wave 4.3 (CUT-20): the city's small defence «К бою» may expand into the battle mode now — not expanded yet (<paramref name="expanded"/>)
    /// and not over — or null.
    /// </summary>
    public static BattleTheatre? Expandable(GameWorld world, int expanded)
    {
        ArgumentNullException.ThrowIfNull(world);
        return BattleRules.CityTheatre(world) is { } city && IsSmall(city) && city.Id != expanded
            && city.Phase is BattlePhase.Threat or BattlePhase.Deploy or BattlePhase.Fight ? city : null;
    }

    /// <summary>
    /// Step 4, wave 4.3 (CUT-20): the compact news of a small raid's result — the outcome's key, our fallen, theirs, the attackers who got away and the
    /// loads they carried off.
    /// </summary>
    public static (string OutcomeKey, int Ours, int Theirs, int Fled, int Loads) SmallSummary(BattleTheatre theatre, BattleResult result)
    {
        ArgumentNullException.ThrowIfNull(theatre);
        ArgumentNullException.ThrowIfNull(result);
        BattleSide ours = theatre.Setup.AttackerFaction == 0 ? BattleSide.Attacker : BattleSide.Defender;
        int ourFallen = result.Fallen.Count(c => c.Side == ours);
        return ("ui.battle.outcome." + BattleNames.Outcomes[(int)result.Outcome], ourFallen, result.Fallen.Count - ourFallen, theatre.Party.Survivors,
            result.Loot.Count);
    }

    /// <summary>
    /// The theatre the mode should show in <paramref name="world"/> now, or null (also right after a load in the middle of a battle). Two
    /// theatres at once (03 §17.2 «Два театра сразу»): the defence of the city wins; the assault opens the mode while the city's defence
    /// does not, unless the player sent the mode back to the city in its approaches (<paramref name="dismissed"/>: its id; it opens again
    /// once its storm begins). Step 4, wave 4.3: a small defence only once expanded (<paramref name="expanded"/>).
    /// </summary>
    public static BattleTheatre? Shown(GameWorld world, int dismissed = BattleSetup.None, int expanded = BattleSetup.None)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (BattleRules.CityTheatre(world) is { } city && Opens(city, expanded))
        {
            return city;
        }

        return BattleRules.AssaultTheatre(world) is { } assault && Opens(assault) && !(assault.Id == dismissed && assault.Phase == BattlePhase.Approach)
            ? assault : null;
    }

    /// <summary>
    /// The second theatre while <paramref name="shown"/> is shown (03 §17.2): the defence of the city from its threat on while an assault is
    /// shown («Орки идут на город — К обороне»), the open assault while the defence is («Штурм: идёт, наших 18»); null without one.
    /// </summary>
    public static BattleTheatre? Other(GameWorld world, BattleTheatre shown)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(shown);
        BattleTheatre? other = shown.Kind == BattleKind.Assault ? BattleRules.CityTheatre(world) : BattleRules.AssaultTheatre(world);
        return other is not null && !ReferenceEquals(other, shown) ? other : null;
    }

    /// <summary>True when the player may send the mode of <paramref name="theatre"/> back to the city (03 §17.15 Q4): an assault in its approaches only.</summary>
    public static bool MayLeave(BattleTheatre theatre)
    {
        ArgumentNullException.ThrowIfNull(theatre);
        return theatre.Kind == BattleKind.Assault && theatre.Phase == BattlePhase.Approach;
    }

    /// <summary>
    /// True when the mode showing <paramref name="theatre"/> goes on to its result card: the theatre is in its result, or it left the
    /// list between two frames (a theatre stays in its result for one tick only).
    /// </summary>
    public static bool Ended(GameWorld world, BattleTheatre theatre)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(theatre);
        return theatre.Phase == BattlePhase.Result || !BattleRules.Theatres(world).Contains(theatre);
    }

    /// <summary>
    /// The camera's bounds for <paramref name="setup"/> on a map of <paramref name="mapSize"/> tiles (03 §17.5): the theatre's bounds plus
    /// <paramref name="margin"/> tiles on every side, at least <paramref name="minSize"/> tiles on each side, inside the map.
    /// </summary>
    public static TileBounds CameraBounds(BattleSetup setup, int mapSize, int margin, int minSize)
    {
        ArgumentNullException.ThrowIfNull(setup);
        ArgumentOutOfRangeException.ThrowIfLessThan(mapSize, 1);
        int cx = setup.CenterTile % mapSize;
        int cy = setup.CenterTile / mapSize;
        int half = Math.Max(0, minSize / 2); // 2 × half + 1 ≥ minSize
        int hw = Math.Max(setup.HalfWidth + margin, half);
        int hh = Math.Max(setup.HalfHeight + margin, half);
        return new TileBounds(Math.Max(0, cx - hw), Math.Max(0, cy - hh), Math.Min(mapSize - 1, cx + hw), Math.Min(mapSize - 1, cy + hh));
    }

    /// <summary>
    /// The world point (isometric pixels, <see cref="IsoProjection"/>) nearest to (<paramref name="px"/>, <paramref name="py"/>) whose
    /// ground lies inside <paramref name="bounds"/>: the camera's centre never leaves the theatre.
    /// </summary>
    public static (float X, float Y) Clamp(float px, float py, TileBounds bounds)
    {
        // Continuous tile coordinates (u, v): the centre of tile (x, y) is (x + ½, y + ½).
        float a = (px - IsoProjection.HalfWidth) / IsoProjection.HalfWidth;
        float b = py / IsoProjection.HalfHeight;
        float u = Math.Clamp((a + b) / 2, bounds.MinX, bounds.MaxX + 1);
        float v = Math.Clamp((b - a) / 2, bounds.MinY, bounds.MaxY + 1);
        return ((IsoProjection.HalfWidth * (u - v)) + IsoProjection.HalfWidth, IsoProjection.HalfHeight * (u + v));
    }

    /// <summary>
    /// The clock of the phase in game minutes: before the fight the time left until the raid arrives (<paramref name="arriveTick"/>;
    /// none: 0), at an assault's approaches the time the army has stood in its camp, in the fight the time since it began.
    /// </summary>
    public static long ClockMinutes(BattleTheatre theatre, long tick, long arriveTick, long ticksPerDay)
    {
        ArgumentNullException.ThrowIfNull(theatre);
        long perHour = Math.Max(1, ticksPerDay / Calendar.HoursPerDay);
        long ticks = theatre.Phase is BattlePhase.Threat or BattlePhase.Deploy
            ? Math.Max(0, arriveTick - tick)
            : theatre.Phase == BattlePhase.Approach ? Math.Max(0, tick - theatre.PhaseTick)
            : theatre.FightTick < 0 ? 0 : Math.Max(0, tick - theatre.FightTick);
        return ticks * 60 / perHour;
    }

    /// <summary>The translation key of a side of the world (<c>direction.north</c>, <c>direction.south_west</c>), as the raid block names it.</summary>
    public static string DirectionKey(CompassDirection direction) => direction switch
    {
        CompassDirection.North => "direction.north",
        CompassDirection.NorthEast => "direction.north_east",
        CompassDirection.East => "direction.east",
        CompassDirection.SouthEast => "direction.south_east",
        CompassDirection.South => "direction.south",
        CompassDirection.SouthWest => "direction.south_west",
        CompassDirection.West => "direction.west",
        _ => "direction.north_west",
    };

    /// <summary>The attackers still standing by the theatre's view of its raid: entered, minus fallen, minus gone home.</summary>
    public static int AttackersLeft(BattlePartyView party) => Math.Max(0, party.InitialCount - party.Fallen - party.Survivors);
}
