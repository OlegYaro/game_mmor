using Core.Combat;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Heroes;
using Core.Logging;
using Core.Residents;

namespace Core.Sim;

/// <summary>The hero in a fight (M4, FR-HERO-09, ADR 0014 b; slice C2): going down and rising again.</summary>
internal static partial class HeroRules
{
    /// <summary>
    /// The hero lost all its health: it goes down where it stands (activity <see cref="HeroActivity.Downed"/>, no walking, no
    /// orders) and loses <see cref="CombatBalanceDef.HeroLossPermille"/> of its backpack stacks, rounded down, the last
    /// filled slots first. The combat rules raise it after <see cref="CombatBalanceDef.HeroDownedTicks"/> (<see cref="Revive"/>).
    /// </summary>
    /// <returns>The number of stacks lost.</returns>
    public static int GoDown(Simulation sim, GameWorld world, EntityId entity)
    {
        ref Mover mover = ref world.Movers.Get(entity);
        if (mover.IsMoving && sim.Positions.TryGet(entity, out Position position))
        {
            sim.Positions.Get(entity) = Simulation.TileCenter(position.TileX, position.TileY);
        }

        mover = Mover.Idle;
        ref Hero hero = ref world.Heroes.Get(entity);
        hero = hero.Stop(HeroStopReason.None) with { Activity = HeroActivity.Downed, LastStop = hero.LastStop };
        PartyRules.OnHeroDown(sim); // wave 5b: in a mode without an heir the chief's fall ends the party
        if (!world.Inventories.Has(entity))
        {
            return 0;
        }

        ref Inventory inventory = ref world.Inventories.Get(entity);
        ItemSlot[] backpack = [.. inventory.Backpack];
        int filled = backpack.Count(s => !s.IsEmpty);
        int lose = (int)((long)filled * sim.Content.Combat.HeroLossPermille / DamageFormula.PermilleBase);
        int lost = 0;
        for (int i = backpack.Length - 1; i >= 0 && lost < lose; i--)
        {
            if (backpack[i].IsEmpty)
            {
                continue;
            }

            world.Ledger.Add(LedgerFlow.Lost, backpack[i].Item, backpack[i].Count);
            sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "The downed hero lost {count} {item}",
                LogField.Of("count", backpack[i].Count), LogField.Of("item", sim.Content.Get(backpack[i].Item).Id));
            backpack[i] = default;
            lost++;
        }

        inventory = new Inventory(backpack, inventory.Equipment);
        return lost;
    }

    /// <summary>
    /// The downed hero rises (FR-HERO-09): idle on the first meeting tile next to the settlement center (where it lies
    /// without a center). The combat rules give it full health.
    /// </summary>
    public static void Revive(Simulation sim, GameWorld world, EntityId entity)
    {
        IReadOnlyList<int> meeting = Arrivals.MeetingTiles(sim);
        if (meeting.Count > 0)
        {
            int tile = meeting[0];
            sim.Positions.Get(entity) = Simulation.TileCenter(tile % world.Size, tile / world.Size);
        }

        world.Movers.Get(entity) = Mover.Idle;
        ref Hero hero = ref world.Heroes.Get(entity);
        hero = hero.Stop(hero.LastStop);
    }

    // True while the hero is down: it takes no orders (FR-HERO-09).
    private static bool IsDowned(GameWorld world, EntityId entity) =>
        world.Heroes.TryGet(entity, out Hero hero) && hero.Activity == HeroActivity.Downed;
}
