using Core.Buildings;
using Core.Content;
using Core.Determinism;
using Core.Entities;
using Core.Sim;

namespace Core.Economy;

/// <summary>
/// The bonus of a building whose work has one (<see cref="WorkDef.Bonus"/>: a pasture's hides, M3b): finished cycles
/// since the last bonus and the bonus items waiting at the building. Created when such a building is completed, kept
/// over upgrades and moves, gone with the building (what waits goes to the storages). A farm worker that comes with
/// empty hands takes what waits to a storage first (<see cref="Jobs.JobKind.Farm"/>, ADR 0009).
/// </summary>
/// <param name="Cycles">Cycles finished since the last bonus (or since the building was completed).</param>
/// <param name="Waiting">Bonus items waiting at the building, 0 to one stack of the bonus item.</param>
public readonly record struct WorkBonus(int Cycles, int Waiting) : IComponent
{
    /// <summary>Writes the cycles and the waiting items.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteInt32(Cycles);
        writer.WriteInt32(Waiting);
    }
}

/// <summary>
/// The rules of the work bonus (M3b): creating the component when a building with a bonus is completed, counting the
/// finished cycles, handing the waiting items to a worker, loading saved bonuses. Stateless: everything lives in
/// <see cref="GameWorld.WorkBonuses"/>.
/// </summary>
/// <remarks>
/// Every <see cref="WorkBonusDef.EveryCycles"/>-th finished cycle adds <see cref="WorkBonusDef.Yield"/> items to what
/// waits, counted as <see cref="LedgerFlow.Harvested"/> at once (waiting items are items the economy holds, like a
/// workshop's buffer). At most one stack waits: a bonus that does not fit any more is not made (nothing that exists is
/// lost; the main item of the cycle is made all the same). That happens only while no storage takes the bonus item.
/// </remarks>
internal static class WorkBonusRules
{
    /// <summary>The bonus of the building type's work (the same item on every level, the content check makes sure), or null.</summary>
    public static WorkBonusDef? BonusOf(BuildingDef def) => def.Levels.Count > 0 ? def.Levels[0].Work?.Bonus : null;

    /// <summary>
    /// The component of a building with a bonus whose construction just completed (buffered: played back after the
    /// construction system); nothing for a building without one or one that already has it (an upgrade, a move).
    /// </summary>
    public static void OnCompleted(Simulation sim, GameWorld world, EntityId entity, BuildingDef def)
    {
        if (!world.WorkBonuses.Has(entity) && BonusOf(def) is not null)
        {
            sim.Buffer.Add(entity, new WorkBonus(0, 0));
        }
    }

    /// <summary>
    /// A cycle of <paramref name="building"/> finished with the work bonus <paramref name="bonus"/> of its level: the cycle
    /// is counted, and every <see cref="WorkBonusDef.EveryCycles"/>-th one adds the bonus to what waits (up to one stack).
    /// </summary>
    public static void CountCycle(Simulation sim, EntityId building, WorkBonusDef bonus)
    {
        GameWorld world = sim.World!;
        ref WorkBonus state = ref world.WorkBonuses.Get(building);
        int cycles = state.Cycles + 1;
        int added = 0;
        if (cycles >= bonus.EveryCycles)
        {
            cycles = 0;
            DefId item = ItemId(sim.Content, bonus.Item);
            added = Math.Max(0, Math.Min(bonus.Yield, sim.Content.Get<ItemDef>(item).StackSize - state.Waiting));
            world.Ledger.Add(LedgerFlow.Harvested, item, added);
        }

        state = new WorkBonus(cycles, state.Waiting + added);
    }

    /// <summary>Takes up to <paramref name="count"/> waiting items of <paramref name="building"/>; returns how many.</summary>
    public static int TakeWaiting(Simulation sim, EntityId building, int count)
    {
        ref WorkBonus state = ref sim.World!.WorkBonuses.Get(building);
        int taken = Math.Min(count, state.Waiting);
        state = state with { Waiting = state.Waiting - taken };
        return taken;
    }

    /// <summary>
    /// Loads the saved bonuses after the buildings, validating them: exactly the finished buildings with a bonus have
    /// one, the cycles are below the largest period of the type's levels, the waiting items fit one stack.
    /// </summary>
    /// <exception cref="ArgumentException">A bonus is inconsistent, or a finished building with a bonus has none.</exception>
    public static void Restore(Simulation sim, WorldState state)
    {
        GameWorld world = sim.World!;
        ContentCatalog content = sim.Content;
        foreach (ComponentEntry<WorkBonus> entry in state.WorkBonuses)
        {
            WorkBonus b = entry.Value;
            if (!world.Buildings.TryGet(entry.Entity, out Building building) || building.State == BuildingState.Constructing
                || Construction.DefOf(content, building) is not { } def || BonusOf(def) is not { } bonus
                || b.Cycles < 0 || b.Cycles >= def.Levels.Max(l => l.Work?.Bonus?.EveryCycles ?? 0)
                || b.Waiting < 0 || b.Waiting > content.Get<ItemDef>(ItemId(content, bonus.Item)).StackSize)
            {
                throw new ArgumentException($"Work bonus of {entry.Entity} is invalid: {b}.", nameof(state));
            }

            world.WorkBonuses.Add(entry.Entity, b);
        }

        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (buildings[i].State != BuildingState.Constructing && BonusOf(Construction.DefOf(content, buildings[i])) is not null
                && !world.WorkBonuses.Has(owners[i]))
            {
                throw new ArgumentException($"Building {owners[i]} has a work bonus but no bonus component.", nameof(state));
            }
        }
    }

    private static DefId ItemId(ContentCatalog content, string id) =>
        content.TryGetId(id, out DefId item) ? item : throw new InvalidOperationException($"'{id}' is not in the content.");
}
