using System.Globalization;
using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Factions;
using Core.Raids;
using Core.Sim;

namespace Core.DevConsole;

/// <summary>Console commands of the raids (M4, slice C3, NFR-07): force a raid, ring the bell, list the raids.</summary>
internal static partial class BuiltInCommands
{
    private static void RegisterRaids(DevConsole console)
    {
        console.Register("raid", "raid [faction] [points]",
            "A faction (default: the first that raids, the orcs) decides a raid at once, past the grace period and its anger; points 0 or none: the formula's. It gathers, marches and warns like any raid (runs next tick, recorded in replays; see 'raids').",
            ForceRaid);
        // Wave 1a: "everyone to arms" is no longer offered to the player (the militia with a price comes in wave 2); the hidden
        // argument 'arms [on|off]' stays for the tests and old replays and is not named in the usage or the help.
        console.Register("alarm", "alarm [on|off]",
            "Ring the bell or call the alarm off (no argument: switch it). Runs next tick, recorded in replays.",
            Alarm);
        console.Register("militia", "militia [on|off|price]",
            "Call the militia (villagers to the posts for a while; no argument: switch it), dismiss it, or print what a call would cost now. Runs next tick, recorded in replays.",
            Militia);
        console.Register("raids", "raids", "List the raid state: alarm, anger and threshold per faction, wealth, parties with their state, strength and timeline.", RaidList);
        console.Register("raidtest", "raidtest [n] [n|e|s|w|auto] [ram] [catapult[=N]] [direct|weak_wall]",
            "A test raid: n orcs (default from data, warriors and archers) are announced at once (the warning and the alarm) and appear about 40 tiles from the center on that side (auto: towards the orc camp) after the warning time of the data (30 s), then storm. 'ram' adds a ram; 'catapult' adds a catapult ('catapult=N': N of them, up to the data's cap); 'direct' or 'weak_wall' gives it that habit (the sentinel's hint of wave 2b). Runs next tick, recorded in replays.",
            TestRaid);
    }

    private static ConsoleResult TestRaid(DevConsoleContext context, IReadOnlyList<string> args)
    {
        const string UsageText = "Usage: raidtest [n] [n|e|s|w|auto] [ram] [catapult[=N]] [direct|weak_wall]";
        if (args.Count > 5)
        {
            return ConsoleResult.Fail(UsageText);
        }

        if (!TryGetWorld(context, out _))
        {
            return NoWorld();
        }

        Simulation sim = context.Simulation.Current;
        int count = sim.Content.Raids.TestRaidRules.Count;
        string side = "auto";
        bool ram = false;
        int next = 0;
        if (next < args.Count && TryParseInt(args[next], out int parsed))
        {
            if (parsed < 1 || parsed > sim.Content.Raids.MaxFighters)
            {
                return ConsoleResult.Fail(string.Create(CultureInfo.InvariantCulture, $"The number of fighters must be 1..{sim.Content.Raids.MaxFighters}. {UsageText}"));
            }

            count = parsed;
            next++;
        }

        if (next < args.Count && RaidRules.TestRaidSides.Contains(args[next].ToLowerInvariant()))
        {
            side = args[next].ToLowerInvariant();
            next++;
        }

        if (next < args.Count && string.Equals(args[next], "ram", StringComparison.OrdinalIgnoreCase))
        {
            ram = true;
            next++;
        }

        const string CatapultWord = "catapult";
        int catapults = 0;
        if (next < args.Count && args[next].StartsWith(CatapultWord, StringComparison.OrdinalIgnoreCase))
        {
            string word = args[next];
            int cap = sim.Content.Raids.TestRaidRules.MaxCatapults;
            if (word.Length == CatapultWord.Length)
            {
                catapults = 1;
            }
            else if (word[CatapultWord.Length] != '=' || !TryParseInt(word[(CatapultWord.Length + 1)..], out catapults) || catapults < 1 || catapults > cap)
            {
                return ConsoleResult.Fail(string.Create(CultureInfo.InvariantCulture, $"'{word}': use catapult or catapult=N with N 1..{cap}. {UsageText}"));
            }

            next++;
        }

        string habit = string.Empty;
        if (next < args.Count && RaidHabits.TryParse(args[next].ToLowerInvariant(), out RaidHabit parsedHabit) && parsedHabit != RaidHabit.None)
        {
            habit = RaidHabits.NameOf(parsedHabit);
            next++;
        }

        if (next != args.Count)
        {
            return ConsoleResult.Fail($"'{args[next]}' is not a number, a side (n, e, s, w, auto), 'ram', 'catapult[=N]' or a habit (direct, weak_wall). {UsageText}");
        }

        PendingCommand pending = sim.Enqueue(new DevTestRaidCommand(count, side, ram, habit, catapults));
        return ConsoleResult.Ok(string.Create(CultureInfo.InvariantCulture,
            $"test raid of {count}{(ram ? " and a ram" : string.Empty)}{(catapults > 0 ? $" and {catapults} catapult(s)" : string.Empty)} from {side}{(habit.Length > 0 ? " (" + habit + ")" : string.Empty)} queued for tick {pending.ExecuteTick} (see 'raids', 'fighters')"));
    }

    private static ConsoleResult ForceRaid(DevConsoleContext context, IReadOnlyList<string> args)
    {
        const string UsageText = "Usage: raid [faction] [points]";
        if (args.Count > 2)
        {
            return ConsoleResult.Fail(UsageText);
        }

        if (!TryGetWorld(context, out _))
        {
            return NoWorld();
        }

        Simulation sim = context.Simulation.Current;
        string faction = args.Count > 0 ? args[0] : string.Empty;
        if (faction.Length > 0 && (!FactionIds.TryParse(sim.Content, faction, out byte id) || !FactionIds.IsAi(sim.Content, id)))
        {
            return ConsoleResult.Fail($"'{faction}' is not a race id. {UsageText}");
        }

        int points = 0;
        if (args.Count == 2 && (!TryParseInt(args[1], out points) || points < 0))
        {
            return ConsoleResult.Fail($"Points must be a whole number, 0 or more. {UsageText}");
        }

        PendingCommand pending = sim.Enqueue(new DevForceRaidCommand(faction, points));
        return ConsoleResult.Ok(string.Create(CultureInfo.InvariantCulture, $"raid {(faction.Length > 0 ? faction : "(first raiding faction)")} queued for tick {pending.ExecuteTick} (see 'raids')"));
    }

    private static ConsoleResult Alarm(DevConsoleContext context, IReadOnlyList<string> args)
    {
        const string UsageText = "Usage: alarm [on|off]";
        bool arms = args.Count > 0 && args[0] == "arms";
        if (arms ? args.Count > 2 || (args.Count == 2 && args[1] is not ("on" or "off")) : args.Count > 1 || (args.Count == 1 && args[0] is not ("on" or "off")))
        {
            return ConsoleResult.Fail(UsageText);
        }

        if (!TryGetWorld(context, out GameWorld? world))
        {
            return NoWorld();
        }

        if (arms)
        {
            bool call = args.Count == 1 || args[1] == "on";
            PendingCommand queued = context.Simulation.Current.Enqueue(new CallToArmsCommand(call));
            return ConsoleResult.Ok(string.Create(CultureInfo.InvariantCulture, $"everyone to the defence {(call ? "on" : "off")} queued for tick {queued.ExecuteTick}"));
        }

        bool on = args.Count == 0 ? !world.Combat.Alarm.On : args[0] == "on";
        PendingCommand pending = context.Simulation.Current.Enqueue(new SetAlarmCommand(on));
        return ConsoleResult.Ok(string.Create(CultureInfo.InvariantCulture, $"alarm {(on ? "on" : "off")} queued for tick {pending.ExecuteTick}"));
    }

    private static ConsoleResult Militia(DevConsoleContext context, IReadOnlyList<string> args)
    {
        const string UsageText = "Usage: militia [on|off|price]";
        if (args.Count > 1 || (args.Count == 1 && args[0] is not ("on" or "off" or "price")))
        {
            return ConsoleResult.Fail(UsageText);
        }

        if (!TryGetWorld(context, out GameWorld? world))
        {
            return NoWorld();
        }

        Simulation sim = context.Simulation.Current;
        CultureInfo inv = CultureInfo.InvariantCulture;
        if (args.Count == 1 && args[0] == "price")
        {
            MilitiaQuote q = AlarmRules.QuoteMilitia(sim);
            return ConsoleResult.Ok(string.Create(inv,
                $"militia: {q.Count} of {q.Eligible} villagers (cap {q.Cap} of {q.Residents} residents), away about {q.ReturnTicks} ticks, {q.Raiders} raiders, withdraw at {q.WithdrawHpPermille} permille{(q.Refusal is { } r ? $", refused: {r}" : string.Empty)}"));
        }

        bool on = args.Count == 0 ? world.Combat.Militia is null : args[0] == "on";
        PendingCommand pending = sim.Enqueue(new CallMilitiaCommand(on));
        return ConsoleResult.Ok(string.Create(inv, $"militia {(on ? "on" : "off")} queued for tick {pending.ExecuteTick}"));
    }

    private static ConsoleResult RaidList(DevConsoleContext context, IReadOnlyList<string> args)
    {
        if (args.Count != 0)
        {
            return ConsoleResult.Fail("Usage: raids");
        }

        if (!TryGetWorld(context, out GameWorld? world))
        {
            return NoWorld();
        }

        Simulation sim = context.Simulation.Current;
        ContentCatalog content = sim.Content;
        CultureInfo inv = CultureInfo.InvariantCulture;
        AlarmState alarm = world.Combat.Alarm;
        List<string> lines =
        [
            string.Create(inv, $"alarm: {(alarm.On ? $"on ({CombatNames.AlarmReasons[(int)alarm.Reason]}) since tick {alarm.SinceTick}, quiet since {alarm.QuietSinceTick}{(alarm.CallToArms ? ", everyone to the defence" : string.Empty)}" : "off")}{(world.Combat.Militia is { } m ? $", militia {m.Members.Count} of {m.Called} until tick {m.UntilTick}" : string.Empty)}"),
            string.Create(inv, $"goods wealth {RaidDecision.GoodsWealth(sim)}, grace {(RaidDecision.IsInGrace(sim, world) ? "yes" : "no")} (until tick {world.Factions.GraceUntilTick}, first raid not before tick {RaidDecision.FirstRaidTick(sim, world)}), difficulty {DifficultyNames.ToName(sim.Difficulty)}"),
        ];
        foreach (FactionState state in world.Factions.States)
        {
            if (FactionIds.RaceOf(content, state.Faction).Raids)
            {
                lines.Add(string.Create(inv,
                    $"  {FactionIds.NameOf(content, state.Faction)}: anger {state.Anger}/{(state.CycleThreshold == FactionTable.NoThreshold ? "-" : state.CycleThreshold.ToString(inv))}, cooldown until {state.CooldownUntilTick}, last raid ended {state.LastRaidEndTick}, adaptation {state.AdaptPermille} permille"));
            }
        }

        int residents = Construction.SettlementPopulation(sim);
        foreach (SettlementRecord settlement in world.Factions.Settlements)
        {
            RaceDef race = FactionIds.RaceOf(content, settlement.Faction);
            if (race.Raids && settlement.State != SettlementState.Destroyed)
            {
                int adapt = world.Factions.States.FirstOrDefault(s => s.Faction == settlement.Faction).AdaptPermille;
                lines.Add(string.Create(inv,
                    $"  settlement {settlement.Id} ({race.SettlementLevels[settlement.Level].Id}): garrison {settlement.Garrison}, might {settlement.Might}, next raid {RaidDecision.RaidPoints(content, race, settlement, residents, sim.Difficulty, adapt, false)} points"));
            }
        }

        foreach (PartyRecord party in world.Factions.Parties)
        {
            lines.Add(string.Create(inv,
                $"  party {party.Id} {FactionNames.PartyKinds[(int)party.Kind]} of {FactionIds.NameOf(content, party.Faction)}: {FactionNames.PartyStates[(int)party.State]}, {RaidParty.CountOf(party.Composition)} fighters ({party.Points} points, habit {RaidHabits.NameOf(party.Habit)}) from settlement {party.Source}, warn {party.WarnTick}, arrive {party.ArriveTick} from the {RaidParty.DirectionFromCenter(sim, world, party.EntryTile)}, on the map {RaidTactics.MembersOf(world, party.Id).Count} of {party.InitialCount}, fallen {RaidParty.CountOf(party.FallenList)}, killed {party.ResidentsLost} ({party.SoldiersLost} soldiers), took {party.StacksTaken} stacks and {party.GoldTaken} gold"));
        }

        if (world.Factions.Parties.Count == 0)
        {
            lines.Add("  no parties");
        }

        return ConsoleResult.Ok(lines);
    }
}
