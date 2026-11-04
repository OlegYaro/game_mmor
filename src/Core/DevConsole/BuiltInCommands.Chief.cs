using System.Globalization;
using Core.Content;
using Core.Heroes;
using Core.Sim;

namespace Core.DevConsole;

/// <summary>
/// Console commands of the chief (wave 5a, NFR-07): chief [fame N | gear id | blueprint id | talent id]; wave 5b: party [goal id |
/// mode id | edict id | step | win | lose | setback].
/// </summary>
internal static partial class BuiltInCommands
{
    private static void RegisterChief(DevConsole console)
    {
        console.Register("chief", "chief [fame N | gear id | blueprint id | talent id]",
            "The chief: level, fame and the next threshold, talents taken and offered, gear worn, the armory, blueprints and the forge. With 'fame N' the chief earns N fame, with 'gear id' he gets a piece of gear, with 'blueprint id' its blueprint, with 'talent id' he takes an offered talent (all as commands of the next tick).",
            Chief);
        console.Register("party", "party [goal id | mode id | edict id | step | win | lose | setback]",
            "The party (wave 5b): goal and milestones, mode, outcome, the ruin clock, the decrees in force and at rest. With 'goal id' or 'mode id' the party chooses (while it may), with 'edict id' the chief issues a decree, 'step' reaches the next milestone, 'win' the goal, 'lose' ends the party, 'setback' sets the settlement back as the soft mode does (all as commands of the next tick).",
            Party);
    }

    private static ConsoleResult Party(DevConsoleContext context, IReadOnlyList<string> args)
    {
        const string UsageText = "Usage: party [goal id | mode id | edict id | step | win | lose | setback]";
        if (!TryGetWorld(context, out GameWorld? world))
        {
            return ConsoleResult.Fail("There is no world.");
        }

        Simulation sim = context.Simulation.Current;
        CultureInfo inv = CultureInfo.InvariantCulture;
        ChiefBalanceDef rules = sim.Content.Chief;
        if (args.Count == 2)
        {
            string arg = args[1];
            switch (args[0])
            {
                case "goal" when rules.GoalOf(arg) is not null:
                    return ConsoleResult.Ok(string.Create(inv, $"goal {arg} queued for tick {sim.Enqueue(new ChooseGoalCommand(arg)).ExecuteTick}"));
                case "goal":
                    return ConsoleResult.Fail($"'{arg}' is no goal: {string.Join(", ", rules.Goals.Select(g => g.Id))}");
                case "mode" when rules.ModeOf(arg) is not null:
                    return ConsoleResult.Ok(string.Create(inv, $"mode {arg} queued for tick {sim.Enqueue(new ChooseModeCommand(arg)).ExecuteTick}"));
                case "mode":
                    return ConsoleResult.Fail($"'{arg}' is no mode: {string.Join(", ", rules.Modes.Select(m => m.Id))}");
                case "edict" when rules.EdictOf(arg) is not null:
                    return ConsoleResult.Ok(string.Create(inv, $"edict {arg} queued for tick {sim.Enqueue(new IssueEdictCommand(arg)).ExecuteTick}"));
                case "edict":
                    return ConsoleResult.Fail($"'{arg}' is no decree: {string.Join(", ", rules.Edicts.Select(e => e.Id))}");
                default:
                    return ConsoleResult.Fail(UsageText);
            }
        }

        if (args.Count == 1)
        {
            return DevPartyCommand.Actions.Contains(args[0])
                ? ConsoleResult.Ok(string.Create(inv, $"party {args[0]} queued for tick {sim.Enqueue(new DevPartyCommand(args[0])).ExecuteTick}"))
                : ConsoleResult.Fail(UsageText);
        }

        if (args.Count != 0)
        {
            return ConsoleResult.Fail(UsageText);
        }

        ChiefState chief = world.Chief;
        PartyGoalDef goal = PartyRules.Goal(sim);
        var lines = new List<string>
        {
            string.Create(inv, $"goal {goal.Id}: {chief.Milestone}/{goal.Milestones.Count} milestones; mode {PartyRules.Mode(sim).Id}; outcome {chief.Outcome}{(chief.OutcomeTick >= 0 ? $" at tick {chief.OutcomeTick}" : string.Empty)}"),
        };
        foreach (MilestoneDef milestone in goal.Milestones)
        {
            MilestoneProgress progress = PartyRules.Progress(sim, milestone);
            lines.Add(string.Create(inv, $"  {(progress.Met ? "[x]" : "[ ]")} {milestone.Id} ({milestone.Kind}) {progress.Current}/{progress.Target}"));
        }

        int ruin = PartyRules.RuinDaysLeft(sim);
        lines.Add(string.Create(inv, $"ruin clock: {(ruin < 0 ? "off" : $"{ruin} days left")}; setbacks: {chief.Setbacks}"));
        lines.Add("decrees: " + (chief.Edicts.Count == 0 ? "none" : string.Join(", ", chief.Edicts.Select(e =>
            string.Create(inv, $"{e.Edict} {(EdictRules.InForce(sim, e) ? $"in force until tick {e.UntilTick}" : $"rests until tick {EdictRules.RestUntil(sim, e)}")}")))));
        return ConsoleResult.Ok([.. lines]);
    }

    private static ConsoleResult Chief(DevConsoleContext context, IReadOnlyList<string> args)
    {
        const string UsageText = "Usage: chief [fame N | gear id | blueprint id | talent id]";
        if (!TryGetWorld(context, out GameWorld? world))
        {
            return ConsoleResult.Fail("There is no world.");
        }

        Simulation sim = context.Simulation.Current;
        CultureInfo inv = CultureInfo.InvariantCulture;
        if (args.Count == 2)
        {
            string arg = args[1];
            switch (args[0])
            {
                case "fame" when int.TryParse(arg, NumberStyles.Integer, inv, out int amount) && amount > 0:
                    return ConsoleResult.Ok(string.Create(inv, $"{amount} fame queued for tick {sim.Enqueue(new DevFameCommand(amount)).ExecuteTick}"));
                case "gear" or "blueprint":
                    if (!sim.Content.TryGet(arg, out GearDef _))
                    {
                        return ConsoleResult.Fail($"'{arg}' is no gear: {string.Join(", ", sim.Content.Gear.Select(g => g.Id))}");
                    }

                    PendingCommand gear = sim.Enqueue(new DevGearCommand(arg, args[0] == "blueprint"));
                    return ConsoleResult.Ok(string.Create(inv, $"{args[0]} {arg} queued for tick {gear.ExecuteTick}"));
                case "talent":
                    return ConsoleResult.Ok(string.Create(inv, $"talent {arg} queued for tick {sim.Enqueue(new ChooseTalentCommand(arg)).ExecuteTick}"));
                default:
                    return ConsoleResult.Fail(UsageText);
            }
        }

        if (args.Count != 0)
        {
            return ConsoleResult.Fail(UsageText);
        }

        ChiefState chief = world.Chief;
        HeroBonus bonus = ChiefRules.Bonus(sim);
        string Names(IEnumerable<DefId> ids) => ids.Any() ? string.Join(", ", ids.Select(i => sim.Content.Get(i).Id)) : "none";
        int next = ChiefRules.FameForNext(sim);
        return ConsoleResult.Ok(
            string.Create(inv, $"chief level {ChiefRules.Level(sim)}/{sim.Content.Chief.MaxLevel}, fame {chief.Fame}{(next < 0 ? " (top)" : $", next level at {next}")}, title {ChiefRules.Title(sim).Id}"),
            string.Create(inv, $"bonus: attack +{bonus.Attack}, defense +{bonus.Defense}, health +{bonus.Health}, sight +{bonus.Sight}, speed +{bonus.SpeedPermille}‰"),
            "talents: " + Names(chief.Talents) + "; offered: " + (ChiefRules.Offer(sim) is { Count: > 0 } offer ? string.Join(" | ", offer.Select(t => t.Id)) : "none"),
            "gear worn: " + (GearRules.Worn(sim).Any() ? string.Join(", ", GearRules.Worn(sim).Select(g => g.Id)) : "none") + "; armory: " + Names(chief.Armory),
            "blueprints: " + Names(chief.Blueprints) + "; forge: " + (chief.ForgeOrders.Count == 0 ? "idle"
                : string.Create(inv, $"{sim.Content.Get(chief.ForgeOrders[0].Gear).Id} ready at tick {chief.ForgeOrders[0].ReadyTick}")),
            string.Create(inv, $"waiting captives: {chief.WaitingCaptives.Count}; wounded places: {chief.Wounds.Count}; trophies given: {chief.TrophiesGiven}"));
    }
}
