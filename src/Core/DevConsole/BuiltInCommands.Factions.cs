using System.Globalization;
using Core.Content;
using Core.Factions;
using Core.Sim;

namespace Core.DevConsole;

/// <summary>Console commands of the factions (M4 C1, NFR-07): factions, relation, settlements.</summary>
internal static partial class BuiltInCommands
{
    // Largest shift 'relation' accepts either way (twice the relation scale: any relation can reach any other).
    private const int MaxRelationShift = 2 * FactionBalanceDef.RelationMax;

    private static void RegisterFactions(DevConsole console)
    {
        console.Register("factions", "factions",
            "List the factions: relation with the player (base and every modifier with its reason, value now and decay), hostility, anger, settlements, grace period.",
            FactionList);
        console.Register("relation", "relation <faction> <shift>",
            "Shift the player's relation with a faction (reason debug, kept for good; runs next tick, recorded in replays; see 'factions').",
            RelationShift);
        console.Register("settlements", "settlements",
            "List the faction settlements on the strategic layer: level, population, garrison, treasury, state and position.",
            SettlementList);
        RegisterRaids(console);
    }

    private static ConsoleResult FactionList(DevConsoleContext context, IReadOnlyList<string> args)
    {
        if (args.Count != 0)
        {
            return ConsoleResult.Fail("Usage: factions");
        }

        if (!TryGetWorld(context, out GameWorld? world))
        {
            return NoWorld();
        }

        Simulation sim = context.Simulation.Current;
        ContentCatalog content = sim.Content;
        CultureInfo inv = CultureInfo.InvariantCulture;
        FactionTable table = world.Factions;
        if (!table.IsSetUp)
        {
            return ConsoleResult.Ok("factions: not set up");
        }

        List<string> lines =
        [
            string.Create(inv, $"factions: grace until tick {table.GraceUntilTick} (day {table.GraceUntilTick / sim.Calendar.TicksPerDay}), hostile at {content.Factions.HostileRelation} or below"),
        ];
        for (int faction = FactionIds.Player + 1; faction < FactionIds.Count(content); faction++)
        {
            RaceDef race = FactionIds.RaceOf(content, faction);
            int relation = RelationRules.Get(sim, FactionIds.Player, faction);
            int anger = table.States.FirstOrDefault(s => s.Faction == faction).Anger;
            int settlements = table.Settlements.Count(s => s.Faction == faction);
            lines.Add(string.Create(inv,
                $"  {race.Id} ({race.Side}): relation {relation} (base {RelationRules.BaseOf(content, FactionIds.Player, faction)}), {Stance(sim, faction, relation)}; anger {anger}; settlements {settlements}"));
            foreach (RelationPart part in RelationRules.Breakdown(sim, FactionIds.Player, faction))
            {
                lines.Add("    " + Describe(sim, part));
            }
        }

        foreach (RelationPair pair in table.Relations.Where(p => p.A != FactionIds.Player))
        {
            lines.Add(string.Create(inv,
                $"  {FactionIds.NameOf(content, pair.A)}-{FactionIds.NameOf(content, pair.B)}: relation {RelationRules.Get(sim, pair.A, pair.B)}"));
            foreach (RelationPart part in RelationRules.Breakdown(sim, pair.A, pair.B))
            {
                lines.Add("    " + Describe(sim, part));
            }
        }

        return ConsoleResult.Ok(lines);
    }

    private static ConsoleResult RelationShift(DevConsoleContext context, IReadOnlyList<string> args)
    {
        const string UsageText = "Usage: relation <faction> <shift>";
        if (args.Count != 2)
        {
            return ConsoleResult.Fail(UsageText);
        }

        if (!TryGetWorld(context, out _))
        {
            return NoWorld();
        }

        Simulation sim = context.Simulation.Current;
        CultureInfo inv = CultureInfo.InvariantCulture;
        if (!FactionIds.TryParse(sim.Content, args[0], out byte faction) || faction == FactionIds.Player)
        {
            string known = string.Join(", ", sim.Content.Races.Select(r => r.Id));
            return ConsoleResult.Fail($"Unknown faction '{args[0]}' (one of: {known}).");
        }

        if (!TryParseInt(args[1], out int shift) || shift == 0 || Math.Abs(shift) > MaxRelationShift)
        {
            return ConsoleResult.Fail(string.Create(inv, $"The shift must be a whole number from -{MaxRelationShift} to {MaxRelationShift}, not 0. {UsageText}"));
        }

        PendingCommand pending = sim.Enqueue(new DevRelationCommand(args[0], shift));
        return ConsoleResult.Ok(string.Create(inv, $"relation {args[0]} {shift:+0;-0} queued for tick {pending.ExecuteTick} (see 'factions')"));
    }

    private static ConsoleResult SettlementList(DevConsoleContext context, IReadOnlyList<string> args)
    {
        if (args.Count != 0)
        {
            return ConsoleResult.Fail("Usage: settlements");
        }

        if (!TryGetWorld(context, out GameWorld? world))
        {
            return NoWorld();
        }

        Simulation sim = context.Simulation.Current;
        ContentCatalog content = sim.Content;
        CultureInfo inv = CultureInfo.InvariantCulture;
        IReadOnlyList<SettlementRecord> all = StrategicSettlements.All(world);
        List<string> lines = [string.Create(inv, $"settlements: {all.Count} (day {sim.Now.Day})")];
        foreach (SettlementRecord s in all)
        {
            RaceDef race = FactionIds.RaceOf(content, s.Faction);
            SettlementLevelDef level = race.SettlementLevels[s.Level];
            int distance = Math.Max(Math.Abs(s.X - world.Map.Start.X), Math.Abs(s.Y - world.Map.Start.Y));
            string state = FactionNames.SettlementStates[(int)s.State];
            string until = s.StateUntilTick == FactionTable.Never ? string.Empty : string.Create(inv, $" until tick {s.StateUntilTick}");
            lines.Add(string.Create(inv,
                $"  #{s.Id} {race.Id} {level.Id} (level {s.Level + 1} of {race.SettlementLevels.Count}) at {s.X},{s.Y}, {distance} tiles from the start: population {level.Population}, garrison {s.Garrison}/{level.Garrison}, treasury {s.Treasury}/{StrategicSettlements.TreasuryCap(content, s)}, {state}{until}"));
        }

        return ConsoleResult.Ok(lines);
    }

    // hostile, neutral, friendly or alliance by the bands of the balance (between the bands: unfriendly).
    private static string Stance(Simulation sim, int faction, int relation)
    {
        FactionBalanceDef balance = sim.Content.Factions;
        if (FactionRules.IsHostile(sim, FactionIds.Player, faction))
        {
            return "hostile";
        }

        return relation >= balance.AllianceMin ? "alliance"
            : relation >= balance.FriendlyMin && relation > balance.NeutralMax ? "friendly"
            : relation >= balance.NeutralMin ? "neutral"
            : "unfriendly";
    }

    // "-5 poach_resident (now -4, fading over 180000 ticks, about 3, since tick 1200)".
    private static string Describe(Simulation sim, RelationPart part)
    {
        CultureInfo inv = CultureInfo.InvariantCulture;
        string decay = part.DecayKind == "none" ? "kept" : string.Create(inv, $"{part.DecayKind} over {part.DecayTicks} ticks");
        string about = part.Param == 0 ? string.Empty : string.Create(inv, $", about {part.Param}");
        return string.Create(inv, $"{part.Delta:+0;-0} {part.Reason} (now {part.Value:+0;-0;0}, {decay}{about}, since tick {part.CreatedTick}, age {sim.Tick - part.CreatedTick})");
    }
}
