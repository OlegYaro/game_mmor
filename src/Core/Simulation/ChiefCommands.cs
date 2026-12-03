using Core.Determinism;
using Core.Heroes;

namespace Core.Sim;

/// <summary>The chief takes the talent <paramref name="Talent"/>, one of those offered now (wave 5a, <see cref="ChiefRules.Offer"/>).</summary>
/// <param name="Talent">Talent id.</param>
public sealed record ChooseTalentCommand(string Talent) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "choose_talent";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (!ChiefRules.Choose(sim, Talent, out string? refusal))
        {
            ChiefRules.Refuse(sim, KindName, refusal!);
        }
    }

    /// <summary>Writes the talent id.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteString(Talent);
    }
}

/// <summary>The hero puts on the piece <paramref name="Gear"/> of the armory in equipment slot <paramref name="Slot"/> (wave 5a, <see cref="GearRules.Equip"/>).</summary>
/// <param name="Gear">Gear id.</param>
/// <param name="Slot">Equipment slot index (<see cref="Content.HeroBalanceDef.EquipmentSlots"/>).</param>
public sealed record EquipGearCommand(string Gear, int Slot) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "equip_gear";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (!GearRules.Equip(sim, Gear, Slot, out string? refusal))
        {
            ChiefRules.Refuse(sim, KindName, refusal!);
        }
    }

    /// <summary>Writes the gear id and the slot.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteString(Gear);
        writer.WriteInt32(Slot);
    }
}

/// <summary>The hero takes off the piece in equipment slot <paramref name="Slot"/>; it goes into the armory (wave 5a).</summary>
/// <param name="Slot">Equipment slot index.</param>
public sealed record UnequipGearCommand(int Slot) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "unequip_gear";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (!GearRules.Unequip(sim, Slot, out string? refusal))
        {
            ChiefRules.Refuse(sim, KindName, refusal!);
        }
    }

    /// <summary>Writes the slot.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteInt32(Slot);
    }
}

/// <summary>The smith forges the piece <paramref name="Gear"/> from its blueprint (wave 5a, AP11, <see cref="GearRules.Forge"/>).</summary>
/// <param name="Gear">Gear id.</param>
public sealed record ForgeGearCommand(string Gear) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "forge_gear";

    /// <summary>Save, event and translation names of <see cref="ForgeRefusal"/>, indexed by value.</summary>
    public static IReadOnlyList<string> RefusalNames { get; } = ["none", "unknown", "no_blueprint", "owned", "busy", "no_forge", "no_smith", "no_materials"];

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ForgeRefusal refusal = GearRules.Forge(sim, Gear);
        if (refusal != ForgeRefusal.None)
        {
            ChiefRules.Refuse(sim, KindName, RefusalNames[(int)refusal]);
        }
    }

    /// <summary>Writes the gear id.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteString(Gear);
    }
}

/// <summary>
/// Developer command (console <c>chief fame N</c>, the smoke and the screenshots; wave 5a): the chief earns <paramref name="Amount"/>
/// fame as for a deed of the console (levels and their events as usual).
/// </summary>
/// <param name="Amount">Fame, at least 1.</param>
public sealed record DevFameCommand(int Amount) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "dev_fame";

    /// <summary>The deed name of the console's fame (events and log).</summary>
    public const string Deed = "console";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (Amount <= 0)
        {
            ChiefRules.Refuse(sim, KindName, "the fame must be positive");
            return;
        }

        ChiefRules.AddFame(sim, Amount, Deed);
    }

    /// <summary>Writes the amount.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteInt32(Amount);
    }
}

/// <summary>
/// Developer command (console <c>chief gear id</c>, <c>chief blueprint id</c>; wave 5a): the chief gets the piece of gear
/// <paramref name="Gear"/> as if found (worn when better), or with <paramref name="Blueprint"/> its blueprint.
/// </summary>
/// <param name="Gear">Gear id.</param>
/// <param name="Blueprint">True: the blueprint instead of the piece.</param>
public sealed record DevGearCommand(string Gear, bool Blueprint) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "dev_gear";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        bool done = Blueprint ? GearRules.LearnBlueprint(sim, Gear, DevFameCommand.Deed) : GearRules.TryGive(sim, Gear, DevFameCommand.Deed);
        if (!done)
        {
            ChiefRules.Refuse(sim, KindName, $"'{Gear}' is no gear{(Blueprint ? " or its blueprint is known" : string.Empty)}");
        }
    }

    /// <summary>Writes the gear id and the flag.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteString(Gear);
        writer.WriteBool(Blueprint);
    }
}

/// <summary>The chief issues the decree <paramref name="Edict"/> (wave 5b, К28, <see cref="EdictRules.Issue"/>).</summary>
/// <param name="Edict">Decree id.</param>
public sealed record IssueEdictCommand(string Edict) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "issue_edict";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        EdictRefusal refusal = EdictRules.Issue(sim, Edict);
        if (refusal != EdictRefusal.None)
        {
            ChiefRules.Refuse(sim, KindName, EdictRules.RefusalNames[(int)refusal]);
        }
    }

    /// <summary>Writes the decree id.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteString(Edict);
    }
}

/// <summary>The party's goal becomes <paramref name="Goal"/> (wave 5b, Q1, <see cref="PartyRules.ChooseGoal"/>): at the start or until its first milestone.</summary>
/// <param name="Goal">Goal id.</param>
public sealed record ChooseGoalCommand(string Goal) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "choose_goal";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (!PartyRules.ChooseGoal(sim, Goal, out string? refusal))
        {
            ChiefRules.Refuse(sim, KindName, refusal!);
        }
    }

    /// <summary>Writes the goal id.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteString(Goal);
    }
}

/// <summary>The party's mode becomes <paramref name="Mode"/> (wave 5b, Q2, <see cref="PartyRules.ChooseMode"/>): on the first day only.</summary>
/// <param name="Mode">Mode id.</param>
public sealed record ChooseModeCommand(string Mode) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "choose_mode";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (!PartyRules.ChooseMode(sim, Mode, out string? refusal))
        {
            ChiefRules.Refuse(sim, KindName, refusal!);
        }
    }

    /// <summary>Writes the mode id.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteString(Mode);
    }
}

/// <summary>
/// The party's «лёгкая разведка» is turned on or off (concept rework step 1, A2-38, <see cref="PartyRules.ChooseScouting"/>): a setting of
/// the new game, on the first day only, like the mode.
/// </summary>
/// <param name="Easy">True: a raid's camp is explored when the raid ends; false: a scout has to go on its track.</param>
public sealed record ChooseScoutingCommand(bool Easy) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "choose_scouting";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (!PartyRules.ChooseScouting(sim, Easy, out string? refusal))
        {
            ChiefRules.Refuse(sim, KindName, refusal!);
        }
    }

    /// <summary>Writes the choice.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteBool(Easy);
    }
}

/// <summary>
/// Developer command (console <c>party step|win|lose|setback</c>, the smoke and the screenshots; wave 5b): the next milestone, the
/// victory, a defeat or the setback of the soft mode, as if they had happened.
/// </summary>
/// <param name="Action">One of <see cref="Actions"/>.</param>
public sealed record DevPartyCommand(string Action) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "dev_party";

    /// <summary>The actions, in the console's order.</summary>
    public static IReadOnlyList<string> Actions { get; } = ["step", "win", "lose", "setback"];

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        bool done = Action switch
        {
            "step" => PartyRules.Step(sim),
            "win" => PartyRules.Win(sim),
            "lose" => PartyRules.LoseNow(sim, DevFameCommand.Deed),
            "setback" => PartyRules.SetBackNow(sim),
            _ => false,
        };
        if (!done)
        {
            ChiefRules.Refuse(sim, KindName, Actions.Contains(Action) ? "the party is over or every milestone is reached" : $"'{Action}' is no action");
        }
    }

    /// <summary>Writes the action.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteString(Action);
    }
}
