using Core.Factions;
using Core.Raids;
using Core.Sim;

namespace Game.World;

/// <summary>A camp's smoke the view draws over the fog (step 3b, wave 3б.15, A2-39).</summary>
/// <param name="Settlement">The camp or the stand.</param>
/// <param name="X">Column of its center.</param>
/// <param name="Y">Row of its center.</param>
/// <param name="Gathering">True while it gathers a raid: the column is thicker and darker.</param>
/// <param name="Investigation">The open investigation of its raid that the board shows, or 0 when none is open for it.</param>
public readonly record struct SmokeColumn(int Settlement, int X, int Y, bool Gathering, int Investigation);

/// <summary>A burnt camp's or stand's black column (step 3b, wave 3б.18, VIS-37): it rises from the ruin and dies down.</summary>
/// <param name="Settlement">The burnt camp or stand.</param>
/// <param name="X">Column of its center.</param>
/// <param name="Y">Row of its center.</param>
/// <param name="Permille">How strong the column is now, 1000 at the burning, falling to 0 as it dies down.</param>
public readonly record struct BurntColumn(int Settlement, int X, int Y, int Permille);

/// <summary>
/// Step 3b, wave 3б.15 «Дым и вороны» (A2-39), only the view: the eye tells where to look. A column of smoke rises over the fog from every camp or
/// stand Core says is seen (<see cref="SearchRules.SmokeSources"/>: within the range of a finished tower or the chief); crows circle over the
/// fresh marks of the last raid's trail and over the place the raid broke in for a day after a fight with dead. Godot-free for the tests; the
/// numbers are the view's ([на глаз], the plan of the wave).
/// </summary>
public static class SmokeCrowRules
{
    /// <summary>[на глаз] Crows circle over a mark of the trail at least this strong now (thousandths, <see cref="TrailRules.StrengthAt"/>).</summary>
    public const int FreshStrength = 500;

    /// <summary>[на глаз] Most flocks over one trail, spread along its fresh marks.</summary>
    public const int MostTrailFlocks = 3;

    /// <summary>[на глаз] Game hours the crows keep over the place of a fight with dead.</summary>
    public const int BattleHours = 24;

    /// <summary>[на глаз] Game hours the black column of a burnt camp or stand takes to die down.</summary>
    public const int BurntHours = 30;

    /// <summary>
    /// Step 3b, wave 3б.18 (VIS-37): the black columns over the camps and stands the player has burnt, while they die down: every destroyed camp of an
    /// evil faction whose center the player has seen (the fog there is not unknown), from the tick its huts burnt (<see cref="CampaignEventKind.HutBurned"/>),
    /// and every stand taken (<see cref="FactionEventKind.StandTaken"/>; a stand left by its clan did not burn), for <see cref="BurntHours"/> game hours.
    /// Empty without a world.
    /// </summary>
    public static IReadOnlyList<BurntColumn> BurntColumnsOf(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return [];
        }

        long span = Math.Max(1, BurntHours * (sim.Calendar.TicksPerDay / Calendar.HoursPerDay));
        var columns = new List<BurntColumn>();
        foreach (SettlementRecord s in world.Factions.Settlements)
        {
            if (s.State != SettlementState.Destroyed || !Core.Factions.FactionIds.IsEvil(sim.Content, s.Faction) || world.Fog.GetState(s.X, s.Y) == Core.Fog.FogState.Unknown)
            {
                continue;
            }

            long burnt = BurnTickOf(world, s);
            long age = sim.Tick - burnt;
            if (burnt < 0 || age < 0 || age >= span)
            {
                continue;
            }

            columns.Add(new BurntColumn(s.Id, s.X, s.Y, (int)(1000 - (age * 1000 / span))));
        }

        return columns;
    }

    // The tick camp or stand `s` burnt, or −1: the last burning of a hut of the camp, or the taking of the stand.
    private static long BurnTickOf(GameWorld world, SettlementRecord s)
    {
        long tick = -1;
        if (s.IsStand)
        {
            foreach (FactionEvent e in world.FactionEvents)
            {
                if (e.Settlement == s.Id && e.Kind == FactionEventKind.StandTaken)
                {
                    tick = Math.Max(tick, e.Tick);
                }
            }

            return tick;
        }

        foreach (CampaignEvent e in world.CampaignEvents)
        {
            if (e.Settlement == s.Id && e.Kind == CampaignEventKind.HutBurned)
            {
                tick = Math.Max(tick, e.Tick);
            }
        }

        return tick;
    }

    /// <summary>The columns of smoke to draw now (Core's sources, each with the open investigation of its camp); empty without a world.</summary>
    public static IReadOnlyList<SmokeColumn> ColumnsOf(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return [];
        }

        var columns = new List<SmokeColumn>();
        foreach (SmokeSource source in SearchRules.SmokeSources(sim))
        {
            Investigation? open = world.Investigations.All.LastOrDefault(i => i.IsOpen && i.Source == source.Settlement);
            columns.Add(new SmokeColumn(source.Settlement, source.X, source.Y, source.Gathering, open?.Id ?? 0));
        }

        return columns;
    }

    /// <summary>
    /// The tiles the crows circle over now: up to <see cref="MostTrailFlocks"/> of the marks of the last raid's trail still at least
    /// <see cref="FreshStrength"/> strong, spread from its first fresh mark to its last (a fork's side way too), and the place the last raid
    /// broke in while a fight with dead is at most <see cref="BattleHours"/> old. Empty without a world.
    /// </summary>
    public static IReadOnlyList<(int X, int Y)> CrowSpotsOf(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return [];
        }

        var spots = new List<(int X, int Y)>();
        int size = world.Size;
        if (sim.Content.Raids.Trail is { } rules && TrailRules.OfLastRaid(world) is { } trail)
        {
            List<int> fresh = [.. trail.Marks.Where(m => TrailRules.StrengthAt(rules, trail, m, sim.Tick, sim.Calendar.TicksPerDay) >= FreshStrength).Select(m => m.Tile)];
            foreach (int tile in Spread(fresh, MostTrailFlocks))
            {
                spots.Add((tile % size, tile / size));
            }
        }

        long hour = Math.Max(1, sim.Calendar.TicksPerDay / Calendar.HoursPerDay);
        if (world.Factions.LastRaid is { Fallen: > 0, EntryTile: >= 0 } last && sim.Tick - last.EndTick <= BattleHours * hour && sim.Tick >= last.EndTick
            && !spots.Contains((last.EntryTile % size, last.EntryTile / size)))
        {
            spots.Add((last.EntryTile % size, last.EntryTile / size));
        }

        return spots;
    }

    /// <summary>
    /// Step 4 wave 4.1 (P-324): the sign «Дым над туманом» is for smoke over the fog — a column whose camp's tile the player has not explored; a
    /// smoke over the open ground (the camp seen) gets no sign. False without a world.
    /// </summary>
    public static bool OverFog(Simulation sim, SmokeColumn column)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { } world && column.X >= 0 && column.Y >= 0 && column.X < world.Size && column.Y < world.Size
            && !world.Fog.IsExplored(column.X, column.Y);
    }

    /// <summary>
    /// The column of <paramref name="columns"/> the sign «Дым над туманом» stands over: the one nearest to (<paramref name="x"/>, <paramref name="y"/>),
    /// a camp still sought before the others at the same distance; −1 for none.
    /// </summary>
    public static int Nearest(IReadOnlyList<SmokeColumn> columns, float x, float y)
    {
        ArgumentNullException.ThrowIfNull(columns);
        int best = -1;
        float bestDistance = float.MaxValue;
        for (int i = 0; i < columns.Count; i++)
        {
            float dx = columns[i].X - x;
            float dy = columns[i].Y - y;
            float d = (dx * dx) + (dy * dy) - (columns[i].Investigation > 0 ? 0.5f : 0f);
            if (d < bestDistance)
            {
                (best, bestDistance) = (i, d);
            }
        }

        return best;
    }

    // At most `most` of `tiles`, spread evenly from the first to the last (all of them when there are no more).
    private static IEnumerable<int> Spread(List<int> tiles, int most)
    {
        if (tiles.Count <= most)
        {
            return tiles;
        }

        return Enumerable.Range(0, most).Select(i => tiles[most == 1 ? 0 : i * (tiles.Count - 1) / (most - 1)]);
    }
}
