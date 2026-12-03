using Core.Combat;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Logging;
using Core.Sim;

namespace Core.Heroes;

/// <summary>
/// The hero's gear (wave 5a, MOT-009, CON-015, ADR 0026): nine slots (<see cref="HeroBalanceDef.EquipmentSlots"/>, the hero's
/// <see cref="Inventory.Equipment"/>) and the armory of spare pieces (<see cref="ChiefState.Armory"/>). Gear is the hero's own, never a
/// good of the storages. A piece comes from a chest or ruins, a place of power or a repelled raid (the trophies); without
/// micromanagement it is worn at once when its slot is empty or it scores higher than the worn piece
/// (<see cref="ChiefBalanceDef.GearScore"/>; the worn one goes to the armory), else it goes to the armory; a piece the chief owns
/// already becomes gold. The player swaps by hand in the hero window (<see cref="EquipGearCommand"/>, <see cref="UnequipGearCommand"/>).
/// Step 2, wave 2.2 (CUT-09): the forge makes no gear any more (no blueprints of gear, no forge orders).
/// </summary>
public static class GearRules
{
    private const string TrophySource = "trophy";

    /// <summary>The pieces the hero wears, in slot order.</summary>
    public static IEnumerable<GearDef> Worn(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || world.HeroEntity == EntityId.None || !world.Inventories.TryGet(world.HeroEntity, out Inventory inventory))
        {
            yield break;
        }

        foreach (ItemSlot slot in inventory.Equipment)
        {
            if (!slot.IsEmpty && sim.Content.Get(slot.Item) is GearDef gear)
            {
                yield return gear;
            }
        }
    }

    /// <summary>The piece worn in equipment slot <paramref name="slot"/>, or null.</summary>
    public static GearDef? WornIn(Simulation sim, int slot)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || world.HeroEntity == EntityId.None || !world.Inventories.TryGet(world.HeroEntity, out Inventory inventory)
            || slot < 0 || slot >= inventory.Equipment.Count || inventory.Equipment[slot].IsEmpty)
        {
            return null;
        }

        return sim.Content.Get(inventory.Equipment[slot].Item) as GearDef;
    }

    /// <summary>True when the chief owns <paramref name="gear"/>: worn or in the armory.</summary>
    public static bool Owns(Simulation sim, DefId gear)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return false;
        }

        if (world.Chief.Armory.Contains(gear))
        {
            return true;
        }

        return world.HeroEntity != EntityId.None && world.Inventories.TryGet(world.HeroEntity, out Inventory inventory)
            && inventory.Equipment.Any(s => !s.IsEmpty && s.Item == gear);
    }

    /// <summary>
    /// A piece of gear comes to the chief from <paramref name="source"/>: worn at once when a fitting slot is empty or holds a piece
    /// that scores lower (the lowest such slot; the worn one goes to the armory), else into the armory; a piece the chief owns
    /// already is <see cref="ChiefBalanceDef.DuplicateGearGold"/> gold for the treasury instead. An event and a log line.
    /// </summary>
    internal static void Give(Simulation sim, DefId gear, string source)
    {
        if (sim.World is not { } world || sim.Content.Get(gear) is not GearDef def)
        {
            return;
        }

        if (Owns(sim, gear))
        {
            int gold = Treasury.Add(sim, sim.Content.Chief.DuplicateGearGold, LedgerFlow.Found);
            world.AddChiefEvent(sim.Tick, ChiefEventKind.GearDuplicate, def.Id, source, gold);
            sim.Log.Write(sim.Tick, LogLevel.Info, ChiefRules.LogCategory, "The chief owns {gear} already: {gold} gold instead", LogField.Of("gear", def.Id),
                LogField.Of("gold", gold));
            return;
        }

        int slot = BestSlotFor(sim, def);
        if (slot >= 0)
        {
            ref Inventory inventory = ref world.Inventories.Get(world.HeroEntity);
            ItemSlot old = inventory.Equipment[slot];
            inventory = inventory.WithEquipment(slot, new ItemSlot(gear, 1));
            if (!old.IsEmpty)
            {
                world.Chief.ArmoryList.Add(old.Item);
            }
        }
        else
        {
            world.Chief.ArmoryList.Add(gear);
        }

        world.AddChiefEvent(sim.Tick, ChiefEventKind.GearFound, def.Id, source, slot >= 0 ? 1 : 0);
        ClampHealth(sim, world);
        sim.Log.Write(sim.Tick, LogLevel.Info, ChiefRules.LogCategory, "The chief gets {gear} from {source} ({where})", LogField.Of("gear", def.Id),
            LogField.Of("source", source), LogField.Of("where", slot >= 0 ? "worn" : "armory"));
    }

    /// <summary>Gives a piece by id (a loot line, a place's cache); false when <paramref name="id"/> is not gear.</summary>
    internal static bool TryGive(Simulation sim, string id, string source)
    {
        if (!sim.Content.TryGet(id, out GearDef _) || !sim.Content.TryGetId(id, out DefId gear))
        {
            return false;
        }

        Give(sim, gear, source);
        return true;
    }

    /// <summary>A repelled raid leaves the next trophy of <see cref="ChiefBalanceDef.Trophies"/> (none once they are all given).</summary>
    internal static void GiveTrophy(Simulation sim)
    {
        if (sim.World is not { } world)
        {
            return;
        }

        IReadOnlyList<string> trophies = sim.Content.Chief.Trophies;
        if (world.Chief.TrophiesGiven >= trophies.Count)
        {
            return;
        }

        string id = trophies[world.Chief.TrophiesGiven];
        world.Chief.TrophiesGiven++;
        TryGive(sim, id, TrophySource);
    }

    /// <summary>
    /// Wave 4a (Б14, И5 ч. 3, 05_progression §9 п. 6): a blueprint of the kind «engine» — the player learns the blueprint of the siege engine
    /// <paramref name="unitId"/> (<see cref="EngineBlueprintDef"/>), found at <paramref name="source"/> (the ruins, a taken camp); once, with a
    /// <see cref="ChiefEventKind.BlueprintFound"/> event naming the unit. It opens the engine at the workshop
    /// (<see cref="EngineDef.RequiresBlueprint"/>). False when it was known or the unit is no engine of the data's blueprints.
    /// </summary>
    internal static bool LearnEngineBlueprint(Simulation sim, string unitId, string source)
    {
        if (sim.World is not { } world || !sim.Content.Loot.EngineBlueprintList.Any(b => string.Equals(b.Unit, unitId, StringComparison.Ordinal))
            || !sim.Content.TryGetId(unitId, out DefId unit) || !world.Engines.Learn(unit))
        {
            return false;
        }

        world.AddChiefEvent(sim.Tick, ChiefEventKind.BlueprintFound, unitId, source, 0);
        sim.Log.Write(sim.Tick, LogLevel.Info, ChiefRules.LogCategory, "The player learns the blueprint of the engine {unit} at {source}", LogField.Of("unit", unitId),
            LogField.Of("source", source));
        return true;
    }

    /// <summary>
    /// Wave 4a (Б14): opened ruins may hold the blueprint of a siege engine — every engine blueprint of the data not known yet with a
    /// <see cref="EngineBlueprintDef.RuinsChancePermille"/>, in data order, rolls it on the <c>loot</c> stream; the first one rolled is learnt.
    /// </summary>
    /// <returns>The engine whose blueprint was learnt, or null.</returns>
    internal static string? RollEngineBlueprint(Simulation sim, string source)
    {
        foreach (EngineBlueprintDef blueprint in sim.Content.Loot.EngineBlueprintList)
        {
            if (blueprint.RuinsChancePermille > 0 && !Siege.Engines.EngineRules.KnowsBlueprint(sim, blueprint.Unit)
                && sim.Rng[Determinism.RngStreamId.Loot].ChancePermille(blueprint.RuinsChancePermille) && LearnEngineBlueprint(sim, blueprint.Unit, source))
            {
                return blueprint.Unit;
            }
        }

        return null;
    }

    /// <summary>
    /// Executes <see cref="EquipGearCommand"/>: the piece <paramref name="gearId"/> of the armory goes into equipment slot
    /// <paramref name="slot"/> (it must fit), the piece worn there into the armory. False with a reason otherwise.
    /// </summary>
    internal static bool Equip(Simulation sim, string gearId, int slot, out string? refusal)
    {
        refusal = null;
        if (sim.World is not { } world || world.HeroEntity == EntityId.None || !world.Inventories.Has(world.HeroEntity))
        {
            refusal = "there is no hero";
            return false;
        }

        IReadOnlyList<string> slots = sim.Content.Hero.EquipmentSlots;
        if (!sim.Content.TryGet(gearId, out GearDef def) || !sim.Content.TryGetId(gearId, out DefId gear) || !world.Chief.Armory.Contains(gear))
        {
            refusal = $"'{gearId}' is not in the armory";
            return false;
        }

        if (slot < 0 || slot >= slots.Count || !GearSlots.Fits(def.Slot, slots[slot]))
        {
            refusal = $"'{gearId}' is not worn in slot {slot}";
            return false;
        }

        ref Inventory inventory = ref world.Inventories.Get(world.HeroEntity);
        ItemSlot old = inventory.Equipment[slot];
        inventory = inventory.WithEquipment(slot, new ItemSlot(gear, 1));
        world.Chief.ArmoryList.Remove(gear);
        if (!old.IsEmpty)
        {
            world.Chief.ArmoryList.Add(old.Item);
        }

        world.AddChiefEvent(sim.Tick, ChiefEventKind.GearChanged, gearId, slots[slot], 1);
        ClampHealth(sim, world);
        return true;
    }

    /// <summary>Executes <see cref="UnequipGearCommand"/>: the piece in equipment slot <paramref name="slot"/> goes into the armory.</summary>
    internal static bool Unequip(Simulation sim, int slot, out string? refusal)
    {
        refusal = null;
        if (sim.World is not { } world || world.HeroEntity == EntityId.None || !world.Inventories.Has(world.HeroEntity))
        {
            refusal = "there is no hero";
            return false;
        }

        ref Inventory inventory = ref world.Inventories.Get(world.HeroEntity);
        if (slot < 0 || slot >= inventory.Equipment.Count || inventory.Equipment[slot].IsEmpty)
        {
            refusal = $"nothing is worn in slot {slot}";
            return false;
        }

        DefId gear = inventory.Equipment[slot].Item;
        inventory = inventory.WithEquipment(slot, default);
        world.Chief.ArmoryList.Add(gear);
        world.AddChiefEvent(sim.Tick, ChiefEventKind.GearChanged, sim.Content.Get(gear).Id, sim.Content.Hero.EquipmentSlots[slot], 0);
        ClampHealth(sim, world);
        return true;
    }

    // The hero's health never stays above its maximum when a piece comes off.
    private static void ClampHealth(Simulation sim, GameWorld world)
    {
        EntityId hero = world.HeroEntity;
        if (hero == EntityId.None || !world.Combatants.Has(hero))
        {
            return;
        }

        int max = Combatants.MaxHp(sim, hero);
        ref Combatant combatant = ref world.Combatants.Get(hero);
        if (combatant.Hp > max)
        {
            combatant = combatant with { Hp = max };
        }
    }

    // The slot a new piece goes into: the first empty fitting slot, else the fitting slot whose piece scores lowest when the new
    // piece scores higher; -1 to the armory (also without a hero).
    private static int BestSlotFor(Simulation sim, GearDef gear)
    {
        GameWorld world = sim.World!;
        if (world.HeroEntity == EntityId.None || !world.Inventories.TryGet(world.HeroEntity, out Inventory inventory))
        {
            return -1;
        }

        IReadOnlyList<string> slots = sim.Content.Hero.EquipmentSlots;
        GearScoreDef weights = sim.Content.Chief.GearScore;
        long score = gear.ScoreBy(weights);
        int best = -1;
        long bestScore = long.MaxValue;
        for (int i = 0; i < slots.Count && i < inventory.Equipment.Count; i++)
        {
            if (!GearSlots.Fits(gear.Slot, slots[i]))
            {
                continue;
            }

            if (inventory.Equipment[i].IsEmpty)
            {
                return i;
            }

            long worn = sim.Content.Get(inventory.Equipment[i].Item) is GearDef current ? current.ScoreBy(weights) : long.MinValue;
            if (worn < score && worn < bestScore)
            {
                best = i;
                bestScore = worn;
            }
        }

        return best;
    }
}
