using System.Globalization;
using Core.Entities;
using Core.Sim;
using Core.Travel;

namespace Core.DevConsole;

/// <summary>Console commands of the travel across the world map (M5 slice C5, NFR-07): travel.</summary>
internal static partial class BuiltInCommands
{
    private static void RegisterTravel(DevConsole console) =>
        console.Register("travel", "travel [<x> <y> [<resident>...] | cancel]",
            "Without arguments: where the party travels and when it arrives. With a tile: the hero and the residents named ('#5v1', '5v1' or the index) travel to that explored tile (prints the time or why it would be refused). 'cancel' stops the party where it has got to. Runs next tick, recorded in replays.",
            TravelCommandLine);

    private static ConsoleResult TravelCommandLine(DevConsoleContext context, IReadOnlyList<string> args)
    {
        if (!TryGetWorld(context, out GameWorld? world))
        {
            return NoWorld();
        }

        Simulation sim = context.Simulation.Current;
        CultureInfo inv = CultureInfo.InvariantCulture;
        int size = world.Size;
        if (args.Count == 0)
        {
            if (world.Factions.Travel is not { } travel)
            {
                return ConsoleResult.Ok("travel: nobody travels");
            }

            int at = TravelRules.CurrentTile(sim);
            return ConsoleResult.Ok(string.Create(inv,
                $"travel to {travel.TargetTile % size},{travel.TargetTile / size} with {travel.Members.Count - 1} companions: tick {sim.Tick - travel.StartTick} of {travel.ArriveTick - travel.StartTick}, {travel.ArriveTick - sim.Tick} left, now near {at % size},{at / size}"));
        }

        if (args.Count == 1 && args[0] == "cancel")
        {
            PendingCommand cancel = sim.Enqueue(new TravelCancelCommand());
            string outlook = world.Factions.Travel is null ? " (would be refused now: not_travelling)" : string.Empty;
            return ConsoleResult.Ok(string.Create(inv, $"travel_cancel queued for tick {cancel.ExecuteTick}{outlook}"));
        }

        if (args.Count < 2 || !TryParseInt(args[0], out int x) || !TryParseInt(args[1], out int y))
        {
            return ConsoleResult.Fail("Usage: travel [<x> <y> [<resident>...] | cancel]");
        }

        var companions = new List<EntityId>();
        for (int i = 2; i < args.Count; i++)
        {
            if (!TryGetResidentArg(world, args[i], out EntityId resident))
            {
                return ConsoleResult.Fail($"'{args[i]}' is not a resident ('#5v1', '5v1' or the index).");
            }

            companions.Add(resident);
        }

        TravelPlan plan = TravelRules.Plan(sim, x, y, companions);
        PendingCommand pending = sim.Enqueue(new TravelCommand(x, y, new UnitSelection(companions)));
        string result = plan.CanStart
            ? string.Create(inv, $"{plan.Ticks} ticks to {plan.TargetTile % size},{plan.TargetTile / size} over {plan.Route.Count} route points")
            : $"would be refused now: {TravelRefusals.NameOf(plan.Refusal)}";
        return ConsoleResult.Ok(string.Create(inv, $"travel to {x},{y} with {companions.Count} companions queued for tick {pending.ExecuteTick} ({result})"));
    }

    // A resident argument: "#5v1", "5v1" or the index of a living resident.
    private static bool TryGetResidentArg(GameWorld world, string text, out EntityId entity)
    {
        entity = EntityId.None;
        string trimmed = text.TrimStart('#');
        int v = trimmed.IndexOf('v', StringComparison.OrdinalIgnoreCase);
        if (v >= 0)
        {
            if (TryParseInt(trimmed[..v], out int index) && TryParseInt(trimmed[(v + 1)..], out int generation))
            {
                entity = new EntityId(index, generation);
            }
        }
        else if (TryParseInt(trimmed, out int index))
        {
            foreach (EntityId owner in world.Residents.Entities)
            {
                entity = owner.Index == index ? owner : entity;
            }
        }

        return entity != EntityId.None && world.Residents.Has(entity);
    }
}
