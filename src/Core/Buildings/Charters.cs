using Core.Content;
using Core.Determinism;
using Core.Economy;
using Core.Entities;
using Core.Heroes;
using Core.Logging;
using Core.Siege;
using Core.Sim;

namespace Core.Buildings;

/// <summary>
/// The charters of the town hall (wave 4b, Г2, 05_progression §2.3 and §9 п. 4, 06_plan Г2 and critic В1, ADR 0037;
/// <c>data/balance/charters.json</c>): once the settlement has reached <see cref="CharterBalanceDef.Era"/>, the player chooses one charter of the
/// pair at the town hall (<see cref="ChooseCharterCommand"/>). Only lasting effects, read by the rules that name them through
/// <see cref="Effect"/>: the health of the player's walls and towers (<see cref="Fortifications.FullHp"/>), a cauldron without materials
/// (<see cref="SiegeWorks"/>), the fitting time of a ballista (<see cref="Siege.Engines.BallistaFits"/>), the start morale of a squad behind
/// its wall (<see cref="Combat.Squads"/>), the campaign's supplies and the speed of its trips (<see cref="Raids.CampaignRules"/>) and the
/// ageing of the player's intel (<see cref="Raids.Intel"/>).
/// </summary>
/// <remarks>
/// <para>The first choice costs nothing when <see cref="CharterBalanceDef.FirstFree"/>, and its effects start at once. A change costs
/// <see cref="CharterBalanceDef.SwitchGold"/> out of the treasury: the old charter's effects stop at once, the new one's start
/// <see cref="CharterBalanceDef.DelayDays"/> days later (no arbitrage «take the strong walls, build, switch», critic В1). The walls and towers of
/// the player follow the charter in force: when its effects stop nothing stays above the full health, when they start a standing wall or tower
/// gains the added health (a breach waits for its restoration, <see cref="Fortifications.Update"/>). The <c>chief</c> system starts the
/// effects in their tick (<see cref="Update"/>). Integers only, nothing rolls.</para>
/// </remarks>
public static class CharterRules
{
    /// <summary>Log category of the charters.</summary>
    public const string LogCategory = "charter";

    /// <summary>Refusal: no such charter in the data.</summary>
    public const string Unknown = "unknown";

    /// <summary>Refusal: the settlement has not reached the charters' era yet.</summary>
    public const string EraTooLow = "era";

    /// <summary>Refusal: this charter is the one chosen already.</summary>
    public const string Same = "same";

    /// <summary>Refusal: the treasury holds less than the change costs.</summary>
    public const string NoGold = "no_gold";

    /// <summary>The charter chosen, or null before the first choice.</summary>
    public static CharterDef? Chosen(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { } world && !world.Charter.IsDefault ? sim.Content.Charters.CharterOf(world.Charter.Charter) : null;
    }

    /// <summary>True while the chosen charter's effects are in force (none chosen: false; a change waits out its delay: false).</summary>
    public static bool InForce(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { } world && !world.Charter.IsDefault && sim.Tick >= world.Charter.ActiveFromTick;
    }

    /// <summary>The value of the effect <paramref name="kind"/> (<see cref="CharterEffects"/>) in force now; 0 without one.</summary>
    public static int Effect(Simulation sim, string kind)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return InForce(sim) ? sim.Content.Charters.EffectOf(sim.World!.Charter.Charter, kind) : 0;
    }

    /// <summary>
    /// <paramref name="value"/> scaled by the thousandths of the effect <paramref name="kind"/> in force (500: half); unchanged without one.
    /// </summary>
    public static long Scale(Simulation sim, string kind, long value)
    {
        int permille = Effect(sim, kind);
        return permille > 0 ? value * permille / 1000 : value;
    }

    /// <summary>Gold choosing a charter costs now: nothing for the first one when the data make it free, else the change's price.</summary>
    public static int PriceNow(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        CharterBalanceDef rules = sim.Content.Charters;
        return sim.World is { } world && world.Charter.IsDefault && rules.FirstFree ? 0 : rules.SwitchGold;
    }

    /// <summary>Why <see cref="ChooseCharterCommand"/> for <paramref name="charter"/> would be refused now (a reason above), or null.</summary>
    public static string? WhyNot(Simulation sim, string? charter)
    {
        ArgumentNullException.ThrowIfNull(sim);
        CharterBalanceDef rules = sim.Content.Charters;
        if (sim.World is not { } world || rules.CharterOf(charter) is null)
        {
            return Unknown;
        }

        if (!sim.Content.TryGet(rules.Era, out EraDef era) || Construction.CurrentEra(sim).Order < era.Order)
        {
            return EraTooLow;
        }

        if (string.Equals(world.Charter.Charter, charter, StringComparison.Ordinal))
        {
            return Same;
        }

        return Treasury.GoldOf(sim) < PriceNow(sim) ? NoGold : null;
    }

    /// <summary>Executes <see cref="ChooseCharterCommand"/> (see the class remarks), or refuses it with an event.</summary>
    internal static void Choose(Simulation sim, string charter)
    {
        if (WhyNot(sim, charter) is { } why)
        {
            ChiefRules.Refuse(sim, ChooseCharterCommand.KindName, why);
            return;
        }

        GameWorld world = sim.World!;
        CharterBalanceDef rules = sim.Content.Charters;
        bool first = world.Charter.IsDefault;
        int gold = PriceNow(sim);
        if (gold > 0)
        {
            Treasury.Pay(sim, gold);
        }

        string old = world.Charter.Charter;
        world.Charter.Charter = charter;
        world.Charter.ActiveFromTick = first ? sim.Tick : sim.Tick + ((long)rules.DelayDays * sim.Calendar.TicksPerDay);
        if (!first)
        {
            FitWalls(sim, world, start: false); // the old charter's effects stop at once
        }

        world.AddChiefEvent(sim.Tick, ChiefEventKind.CharterChosen, charter, world.Charter.ActiveFromTick == sim.Tick ? "now" : "later", gold);
        sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "The town hall takes the charter {charter} instead of {old} for {gold} gold; in force from tick {tick}",
            LogField.Of("charter", charter), LogField.Of("old", first ? "none" : old), LogField.Of("gold", gold), LogField.Of("tick", world.Charter.ActiveFromTick));
    }

    /// <summary>The <c>chief</c> system's part: in the tick the chosen charter's effects start, the walls gain their health and it is told.</summary>
    internal static void Update(Simulation sim, GameWorld world)
    {
        if (world.Charter.IsDefault || world.Charter.ActiveFromTick != sim.Tick)
        {
            return;
        }

        FitWalls(sim, world, start: true);
        world.AddChiefEvent(sim.Tick, ChiefEventKind.CharterInForce, world.Charter.Charter, string.Empty, 0);
        sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "The charter {charter} is in force", LogField.Of("charter", world.Charter.Charter));
    }

    // The player's walls and towers follow the charter in force (see the class remarks), in entity order.
    private static void FitWalls(Simulation sim, GameWorld world, bool start)
    {
        ReadOnlySpan<EntityId> owners = world.Durabilities.Entities;
        Span<Durability> values = world.Durabilities.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (!world.Buildings.TryGet(owners[i], out Building b) || b.Settlement != Building.PlayerSettlement
                || SiegeHooks.WorkingLevel(sim.Content, b)?.Defense is not { Kind: "wall" or "tower" } defense)
            {
                continue;
            }

            int full = Fortifications.FullHp(sim, b, defense);
            Durability d = values[i];
            int hp = Math.Min(full, start && d.Hp > 0 ? d.Hp + (full - defense.Hp) : d.Hp);
            if (hp != d.Hp)
            {
                values[i] = d with { Hp = hp };
            }
        }
    }
}

/// <summary>The town hall takes the charter <paramref name="Charter"/> (wave 4b, Г2, <see cref="CharterRules.Choose"/>).</summary>
/// <param name="Charter">Charter id.</param>
public sealed record ChooseCharterCommand(string Charter) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "choose_charter";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        CharterRules.Choose(sim, Charter ?? string.Empty);
    }

    /// <summary>Writes the charter id.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteString(Charter);
    }
}
