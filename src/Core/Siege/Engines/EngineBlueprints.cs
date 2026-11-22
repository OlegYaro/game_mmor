using Core.Combat;
using Core.Content;
using Core.Determinism;
using Core.Economy;
using Core.Entities;
using Core.Factions;
using Core.Logging;
using Core.Sim;

namespace Core.Siege.Engines;

/// <summary>
/// The third way to an engine's blueprint (wave 4a, Б14, 06_plan §5.2 «03 Q6», В3): an ally sells it once for
/// <see cref="EngineBlueprintDef.BuyGold"/> out of the treasury (<see cref="BuyEngineBlueprintCommand"/>) while the player's relation with it is
/// at least <see cref="EngineBlueprintDef.BuyMinRelation"/> and it is not hostile. The other two ways are the ruins
/// (<see cref="Heroes.GearRules.RollEngineBlueprint"/>) and a plundered camp (<see cref="EngineTrophies"/>).
/// </summary>
public static class EngineBlueprints
{
    /// <summary>Refusal: the data sells no blueprint of that engine.</summary>
    public const string NotForSale = "not_for_sale";

    /// <summary>Refusal: the player knows the blueprint already.</summary>
    public const string Known = "blueprint_known";

    /// <summary>Refusal: the seller is no AI faction the player is friends enough with.</summary>
    public const string NoAlly = "no_ally";

    /// <summary>Refusal: the treasury holds less than the price.</summary>
    public const string NoGold = "no_gold";

    /// <summary>The source of a bought blueprint (the chief's event).</summary>
    public const string BoughtSource = "bought";

    /// <summary>Why <see cref="BuyEngineBlueprintCommand"/> for <paramref name="unitId"/> from <paramref name="seller"/> would be refused now, or null.</summary>
    public static string? WhyNotBuy(Simulation sim, string unitId, int seller)
    {
        ArgumentNullException.ThrowIfNull(sim);
        EngineBlueprintDef? blueprint = sim.Content.Loot.EngineBlueprintList.FirstOrDefault(b => string.Equals(b.Unit, unitId, StringComparison.Ordinal));
        if (sim.World is null || blueprint is not { BuyGold: > 0 })
        {
            return NotForSale;
        }

        if (EngineRules.KnowsBlueprint(sim, unitId))
        {
            return Known;
        }

        if (!FactionIds.IsAi(sim.Content, seller) || FactionRules.IsHostile(sim, FactionIds.Player, seller)
            || RelationRules.Get(sim, FactionIds.Player, seller) < blueprint.BuyMinRelation)
        {
            return NoAlly;
        }

        return Treasury.GoldOf(sim) < blueprint.BuyGold ? NoGold : null;
    }

    /// <summary>Executes <see cref="BuyEngineBlueprintCommand"/> (see the class remarks).</summary>
    internal static void Buy(Simulation sim, string unitId, int seller)
    {
        if (WhyNotBuy(sim, unitId, seller) is { } why)
        {
            sim.Log.Write(sim.Tick, LogLevel.Warning, Fortifications.LogCategory, "{kind} ignored: {why}", LogField.Of("kind", BuyEngineBlueprintCommand.KindName),
                LogField.Of("why", why));
            sim.World?.AddCombatEvent(sim.Tick, CombatEventKind.CommandRejected, EntityId.None, EntityId.None, BuyEngineBlueprintCommand.KindName, why, -1, -1);
            return;
        }

        EngineBlueprintDef blueprint = sim.Content.Loot.EngineBlueprintList.First(b => string.Equals(b.Unit, unitId, StringComparison.Ordinal));
        Treasury.Pay(sim, blueprint.BuyGold);
        Heroes.GearRules.LearnEngineBlueprint(sim, unitId, BoughtSource);
        sim.Log.Write(sim.Tick, LogLevel.Info, Fortifications.LogCategory, "The player buys the blueprint of {unit} from {faction} for {gold} gold", LogField.Of("unit", unitId),
            LogField.Of("faction", FactionIds.NameOf(sim.Content, (byte)seller)), LogField.Of("gold", blueprint.BuyGold));
    }
}

/// <summary>Wave 4a (Б14): buys the blueprint of the engine <paramref name="Unit"/> from the ally <paramref name="Seller"/> (<see cref="EngineBlueprints"/>).</summary>
/// <param name="Unit">The engine's unit id.</param>
/// <param name="Seller">The selling faction.</param>
public sealed record BuyEngineBlueprintCommand(string Unit, int Seller) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "buy_engine_blueprint";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        EngineBlueprints.Buy(sim, Unit, Seller);
    }

    /// <summary>Writes the unit and the seller.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteString(Unit);
        writer.WriteInt32(Seller);
    }
}
