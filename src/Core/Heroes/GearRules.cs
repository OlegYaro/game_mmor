using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Logging;
using Core.Sim;

namespace Core.Heroes;

/// <summary>Why the forge does not take a blueprint order (<see cref="GearRules.CheckForge"/>). Append only.</summary>
public enum ForgeRefusal : byte
{
    /// <summary>The order can be given.</summary>
    None = 0,

    /// <summary>The id is not a piece of gear the forge makes.</summary>
    Unknown = 1,

    /// <summary>The chief has not found its blueprint.</summary>
    NoBlueprint = 2,

    /// <summary>The chief owns the piece already, or the smith works on it.</summary>
    Owned = 3,

    /// <summary>The smith works on another piece.</summary>
    Busy = 4,

    /// <summary>No finished forge in the settlement.</summary>
    NoForge = 5,

    /// <summary>No forge has a smith in its crew (<see cref="ChiefBalanceDef.ForgeSmith"/>).</summary>
    NoSmith = 6,

    /// <summary>The storages and the treasury do not hold the cost.</summary>
    NoMaterials = 7,
}

/// <summary>
/// The hero's gear (wave 5a, MOT-009, CON-015, ADR 0026): nine slots (<see cref="HeroBalanceDef.EquipmentSlots"/>, the hero's
/// <see cref="Inventory.Equipment"/>) and the armory of spare pieces (<see cref="ChiefState.Armory"/>). Gear is the hero's own, never a
/// good of the storages. A piece comes from a chest or ruins, a place of power, a repelled raid (the trophies) or the forge (from
/// its blueprint); without micromanagement it is worn at once when its slot is empty or it scores higher than the worn piece
/// (<see cref="ChiefBalanceDef.GearScore"/>; the worn one goes to the armory), else it goes to the armory; a piece the chief owns
/// already becomes gold. The player swaps by hand in the hero window (<see cref="EquipGearCommand"/>, <see cref="UnequipGearCommand"/>).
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

    /// <summary>True when the chief owns <paramref name="gear"/>: worn, in the armory or on the forge.</summary>
    public static bool Owns(Simulation sim, DefId gear)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return false;
        }

        if (world.Chief.Armory.Contains(gear) || world.Chief.ForgeOrders.Any(o => o.Gear == gear))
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
    /// The chief learns the blueprint of <paramref name="gearId"/> found at <paramref name="source"/> (once; an event). False when it
    /// knew it or the id is not gear.
    /// </summary>
    internal static bool LearnBlueprint(Simulation sim, string gearId, string source)
    {
        if (sim.World is not { } world || !sim.Content.TryGet(gearId, out GearDef _) || !sim.Content.TryGetId(gearId, out DefId gear)
            || world.Chief.Blueprints.Contains(gear))
        {
            return false;
        }

        List<DefId> blueprints = world.Chief.BlueprintList;
        int at = blueprints.FindIndex(b => b.Value > gear.Value);
        blueprints.Insert(at < 0 ? blueprints.Count : at, gear);
        world.AddChiefEvent(sim.Tick, ChiefEventKind.BlueprintFound, gearId, source, 0);
        sim.Log.Write(sim.Tick, LogLevel.Info, ChiefRules.LogCategory, "The chief finds the blueprint of {gear} at {source}", LogField.Of("gear", gearId),
            LogField.Of("source", source));
        return true;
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
    /// A blueprint was found (<paramref name="source"/>) but the chief knows every one of the place's list (iteration 2, I5): the
    /// roll is no loss, it is <see cref="ChiefBalanceDef.DuplicateGearGold"/> gold for the treasury, like a piece of gear owned
    /// already. A <see cref="ChiefEventKind.BlueprintFound"/> event with the gold as its amount (a learned blueprint has 0) and a log line.
    /// </summary>
    internal static int BlueprintExhausted(Simulation sim, string source)
    {
        if (sim.World is not { } world)
        {
            return 0;
        }

        int gold = Treasury.Add(sim, sim.Content.Chief.DuplicateGearGold, LedgerFlow.Found);
        world.AddChiefEvent(sim.Tick, ChiefEventKind.BlueprintFound, string.Empty, source, gold);
        sim.Log.Write(sim.Tick, LogLevel.Info, ChiefRules.LogCategory, "The chief knows every blueprint of {source}: {gold} gold instead", LogField.Of("source", source),
            LogField.Of("gold", gold));
        return gold;
    }

    /// <summary>The first of <paramref name="blueprints"/> the chief does not know yet, or null.</summary>
    public static string? NextBlueprint(Simulation sim, IReadOnlyList<string>? blueprints)
    {
        ArgumentNullException.ThrowIfNull(sim);
        foreach (string id in blueprints ?? [])
        {
            if (sim.Content.TryGetId(id, out DefId gear) && sim.World is { } world && !world.Chief.Blueprints.Contains(gear))
            {
                return id;
            }
        }

        return null;
    }

    /// <summary>Whether the forge takes an order for <paramref name="gearId"/> now (see <see cref="ForgeRefusal"/>).</summary>
    public static ForgeRefusal CheckForge(Simulation sim, string gearId)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || !sim.Content.TryGet(gearId, out GearDef def) || def.Forge is null || !sim.Content.TryGetId(gearId, out DefId gear))
        {
            return ForgeRefusal.Unknown;
        }

        if (!world.Chief.Blueprints.Contains(gear))
        {
            return ForgeRefusal.NoBlueprint;
        }

        if (Owns(sim, gear))
        {
            return ForgeRefusal.Owned;
        }

        if (world.Chief.ForgeOrders.Count > 0)
        {
            return ForgeRefusal.Busy;
        }

        ForgeRefusal forge = ForgeState(sim, world);
        if (forge != ForgeRefusal.None)
        {
            return forge;
        }

        return Construction.CanPay(sim, def.Forge.Cost) ? ForgeRefusal.None : ForgeRefusal.NoMaterials;
    }

    /// <summary>
    /// Executes <see cref="ForgeGearCommand"/>: takes the cost (the storages and the treasury) and sets the smith to work; the piece
    /// is ready in <see cref="GearForgeDef.Hours"/> game hours. False with the refusal otherwise.
    /// </summary>
    internal static ForgeRefusal Forge(Simulation sim, string gearId)
    {
        ForgeRefusal refusal = CheckForge(sim, gearId);
        if (refusal != ForgeRefusal.None)
        {
            return refusal;
        }

        GameWorld world = sim.World!;
        GearDef def = sim.Content.TryGet(gearId, out GearDef found) ? found : throw new InvalidOperationException("Checked gear is gone.");
        sim.Content.TryGetId(gearId, out DefId gear);
        BuildingRules.Spend(sim, def.Forge!.Cost);
        long ticksPerHour = Math.Max(1, sim.Calendar.TicksPerDay / Calendar.HoursPerDay);
        world.Chief.ForgeList.Add(new ForgeOrder(gear, sim.Tick + (def.Forge.Hours * ticksPerHour)));
        world.AddChiefEvent(sim.Tick, ChiefEventKind.ForgeOrdered, gearId, string.Empty, def.Forge.Hours);
        sim.Log.Write(sim.Tick, LogLevel.Info, ChiefRules.LogCategory, "The smith forges {gear} ({hours} h)", LogField.Of("gear", gearId),
            LogField.Of("hours", def.Forge.Hours));
        return ForgeRefusal.None;
    }

    /// <summary>The forge's orders that are ready go to the chief (the <c>chief</c> system).</summary>
    internal static void CompleteForge(Simulation sim, GameWorld world)
    {
        List<ForgeOrder> orders = world.Chief.ForgeList;
        for (int i = 0; i < orders.Count;)
        {
            if (orders[i].ReadyTick > sim.Tick)
            {
                i++;
                continue;
            }

            DefId gear = orders[i].Gear;
            orders.RemoveAt(i);
            Give(sim, gear, "forge");
        }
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

    // A finished forge of the player's settlement, with a smith in its crew when the data asks for one.
    private static ForgeRefusal ForgeState(Simulation sim, GameWorld world)
    {
        if (!sim.Content.TryGetId(sim.Content.Combat.ForgeBuilding, out DefId forge))
        {
            return ForgeRefusal.NoForge;
        }

        bool any = false;
        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < buildings.Length; i++)
        {
            if (buildings[i].Def != forge || buildings[i].Settlement != Building.PlayerSettlement || buildings[i].State == BuildingState.Constructing)
            {
                continue;
            }

            any = true;
            if (!sim.Content.Chief.ForgeSmith || sim.Content.Combat.Specialists is not { } work || WeaponTiers.HasSmith(sim, world, owners[i], work))
            {
                return ForgeRefusal.None;
            }
        }

        return any ? ForgeRefusal.NoSmith : ForgeRefusal.NoForge;
    }
}
