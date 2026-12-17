using System.Globalization;
using Core.Entities;
using Core.Fog;
using Core.Sim;
using Core.WorldGen;

namespace Core.DevConsole;

/// <summary>Console command of the chests and ruins (K1, NFR-07): open.</summary>
internal static partial class BuiltInCommands
{
    // How many points 'open' lists without coordinates.
    private const int MaxListedPoints = 10;

    private static void RegisterPoi(DevConsole console) =>
        console.Register("open", "open [x y]",
            "List the explored chests and ruins nearest to the hero (open or not), or send the hero to open the one at x,y: it walks up and opens it once (runs next tick; see 'hero').",
            OpenPoint);

    private static ConsoleResult OpenPoint(DevConsoleContext context, IReadOnlyList<string> args)
    {
        const string UsageText = "Usage: open [x y] (tile coordinates of a chest or ruins)";
        if (args.Count is not (0 or 2))
        {
            return ConsoleResult.Fail(UsageText);
        }

        if (!TryGetHero(context, out GameWorld? world, out EntityId hero, out ConsoleResult failure))
        {
            return failure;
        }

        Simulation sim = context.Simulation.Current;
        CultureInfo inv = CultureInfo.InvariantCulture;
        if (args.Count == 0)
        {
            return ListPoints(sim, world, hero);
        }

        if (!TryParseInt(args[0], out int x) || !TryParseInt(args[1], out int y))
        {
            return ConsoleResult.Fail($"Coordinates must be whole numbers. {UsageText}");
        }

        if (!HeroRules.TryFindOpenable(sim, world, x, y, out int index))
        {
            return ConsoleResult.Fail(string.Create(inv, $"There is no chest or ruins at {x},{y} (see 'open')."));
        }

        if (world.Pois.IsOpened(index))
        {
            return ConsoleResult.Fail(string.Create(inv, $"The {WorldNames.ToName(world.Pois.Get(index).Kind)} at {x},{y} is open already."));
        }

        PendingCommand pending = sim.Enqueue(new OpenPointOfInterestCommand(x, y));
        return ConsoleResult.Ok(string.Create(inv, $"open {x},{y} queued for tick {pending.ExecuteTick} (see 'hero' for the result)"));
    }

    // The explored chests and ruins by distance to the hero (ties by tile order), with their state.
    private static ConsoleResult ListPoints(Simulation sim, GameWorld world, EntityId hero)
    {
        CultureInfo inv = CultureInfo.InvariantCulture;
        Position position = sim.Positions.TryGet(hero, out Position p) ? p : default;
        List<(int Distance, int Index)> points = [];
        for (int i = 0; i < world.Pois.Count; i++)
        {
            PointOfInterest point = world.Pois.Get(i);
            if (world.Fog.GetState(point.X, point.Y) != FogState.Unknown && HeroRules.TryFindOpenable(sim, world, point.X, point.Y, out _))
            {
                points.Add((HeroRules.Distance(position.TileX, position.TileY, point.X, point.Y), i));
            }
        }

        points.Sort();
        List<string> lines =
        [
            string.Create(inv, $"chests and ruins: {world.Pois.OpenedCount} of {world.Pois.Count} points opened, {points.Count} explored; open range {sim.Content.Loot.OpenRange}"),
        ];
        foreach ((int distance, int index) in points.Take(MaxListedPoints))
        {
            PointOfInterest point = world.Pois.Get(index);
            lines.Add(string.Create(inv,
                $"  {WorldNames.ToName(point.Kind)} at {point.X},{point.Y}: {(world.Pois.IsOpened(index) ? "open" : "closed")}, {distance} tiles away"));
        }

        return ConsoleResult.Ok(lines);
    }
}
