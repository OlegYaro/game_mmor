using System.Globalization;
using Core.Entities;
using Core.Fog;
using Core.Loot;
using Core.Sim;
using Core.WorldGen;

namespace Core.DevConsole;

/// <summary>Console command of the places of power (wave 4, Q9, NFR-07): lair.</summary>
internal static partial class BuiltInCommands
{
    // How many places 'lair' lists.
    private const int MaxListedLairs = 12;

    private static void RegisterLairs(DevConsole console) =>
        console.Register("lair", "lair",
            "List the explored places of power nearest to the hero: kind, guard today (points and fighters), whether the player holds it, the captive, the estimate against the force near the hero and this week's attack on a held place. Read-only; send the hero with 'open x y'.",
            ListLairs);

    private static ConsoleResult ListLairs(DevConsoleContext context, IReadOnlyList<string> args)
    {
        if (args.Count != 0)
        {
            return ConsoleResult.Fail("Usage: lair");
        }

        if (!TryGetHero(context, out GameWorld? world, out EntityId hero, out ConsoleResult failure))
        {
            return failure;
        }

        Simulation sim = context.Simulation.Current;
        if (!LairSites.IsEnabled(sim))
        {
            return ConsoleResult.Fail("The content defines no places of power (loot.json lairs).");
        }

        CultureInfo inv = CultureInfo.InvariantCulture;
        Position at = sim.Positions.TryGet(hero, out Position p) ? p : default;
        var explored = new List<(int Distance, int Point)>();
        int held = 0;
        foreach (int point in LairSites.All(sim))
        {
            held += world.Pois.IsOpened(point) ? 1 : 0;
            PointOfInterest poi = world.Pois.Get(point);
            if (world.Fog.GetState(poi.X, poi.Y) != FogState.Unknown)
            {
                explored.Add((HeroRules.Distance(at.TileX, at.TileY, poi.X, poi.Y), point));
            }
        }

        explored.Sort();
        (int gold, int arrival) = LairSites.Yield(sim);
        List<string> lines =
        [
            string.Create(inv, $"places of power: {LairSites.All(sim).Count}, {explored.Count} explored, {held} held; income {gold} gold a day, wanderers +{arrival}; force near the hero {LairSites.ForcePoints(sim)} points"),
        ];
        foreach ((int distance, int point) in explored.Take(MaxListedLairs))
        {
            LairInfo info = LairSites.Describe(sim, point);
            string units = string.Join(", ", info.GuardUnits.Select(u => string.Create(inv, $"{u.Count} {u.Unit}")));
            string state = info.Taken ? (info.Occupied ? "held, a band stands on it" : "held") : "guarded";
            string attack = info.NextAttackTick >= 0 ? string.Create(inv, $", attack at tick {info.NextAttackTick}") : string.Empty;
            lines.Add(string.Create(inv,
                $"  {info.Kind.Id} at {info.X},{info.Y}, {distance} tiles: {state}; {info.Guard.Id} {info.GuardPoints} points ({units}), on the map {info.OnMap}; estimate {info.Estimate}; captive {info.Captive ?? "none"}; income {info.Kind.IncomeGold}{attack}"));
        }

        return ConsoleResult.Ok(lines);
    }
}
