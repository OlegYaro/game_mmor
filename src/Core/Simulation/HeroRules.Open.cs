using Core.Content;
using Core.Entities;
using Core.Heroes;
using Core.Loot;
using Core.WorldGen;

namespace Core.Sim;

/// <summary>The hero opening chests and ruins (K1): the order, walking up to the point and opening it.</summary>
internal static partial class HeroRules
{
    /// <summary>
    /// Executes <see cref="OpenPointOfInterestCommand"/>. Checked in this order: outside the map, unknown in the fog, no
    /// chest or ruins on the tile (a lair or a kind without a loot table counts as none), already opened, unreachable. A hero
    /// within <see cref="LootBalanceDef.OpenRange"/> opens the point at once; otherwise it walks up to it first.
    /// </summary>
    public static void OrderOpen(Simulation sim, int x, int y)
    {
        if (!TryGetHero(sim, OpenPointOfInterestCommand.KindName, out GameWorld? world, out EntityId entity))
        {
            return;
        }

        LootBalanceDef loot = sim.Content.Loot;
        HeroOrderResult result = CheckTarget(world, x, y);
        int index = -1;
        if (result == HeroOrderResult.Accepted && !TryFindOpenable(sim, world, x, y, out index))
        {
            result = HeroOrderResult.NoPointOfInterest;
        }
        else if (result == HeroOrderResult.Accepted && world.Pois.IsOpened(index))
        {
            result = HeroOrderResult.AlreadyOpened;
        }

        Mover mover = Mover.Idle;
        bool near = false;
        if (result == HeroOrderResult.Accepted)
        {
            Position position = sim.Positions.Get(entity);
            near = Distance(position.TileX, position.TileY, x, y) <= loot.OpenRange;
            if (!near)
            {
                result = Plan(sim, world, entity, world.Pathfinder.Grid.Index(x, y), loot.OpenRange, sprint: false, out mover);
            }
        }

        ref Hero hero = ref world.Heroes.Get(entity);
        if (Reject(sim, ref hero, result, OpenPointOfInterestCommand.KindName, x, y))
        {
            return;
        }

        if (near)
        {
            ref Mover current = ref world.Movers.Get(entity);
            current = current.Halt();
            hero = hero.Stop(HeroStopReason.Opened) with { LastOrder = HeroOrderResult.Accepted };
            LootRules.Open(sim, world, entity, index);
            return;
        }

        world.Movers.Get(entity) = mover;
        hero = hero with { Activity = HeroActivity.Opening, TargetX = x, TargetY = y, ActionTicks = 0, LastOrder = HeroOrderResult.Accepted };
        LogOrder(sim, OpenPointOfInterestCommand.KindName, x, y, mover);
    }

    /// <summary>
    /// The index of the chest or ruins on tile (<paramref name="x"/>, <paramref name="y"/>) that has a loot table; false for
    /// any other tile (no point, a lair).
    /// </summary>
    public static bool TryFindOpenable(Simulation sim, GameWorld world, int x, int y, out int index) =>
        world.Pois.TryFind(x, y, out index) && sim.Content.Loot.TableOf(WorldNames.ToName(world.Pois.Get(index).Kind)) is not null;

    // One tick of a hero sent to open a point: it opens the point once it has stopped within the open range.
    private static void UpdateOpening(Simulation sim, GameWorld world, EntityId entity, ref Hero hero)
    {
        int x = hero.TargetX;
        int y = hero.TargetY;
        if (!world.Movers.TryGet(entity, out Mover mover) || !world.Inventories.Has(entity) || !sim.Positions.TryGet(entity, out Position position)
            || !TryFindOpenable(sim, world, x, y, out int index) || world.Pois.IsOpened(index))
        {
            hero = hero.Stop(HeroStopReason.NoResource);
            return;
        }

        if (mover.IsMoving)
        {
            return; // still walking up to the point
        }

        if (Distance(position.TileX, position.TileY, x, y) > sim.Content.Loot.OpenRange)
        {
            hero = hero.Stop(HeroStopReason.PathBlocked);
            return;
        }

        hero = hero.Stop(HeroStopReason.Opened);
        LootRules.Open(sim, world, entity, index);
    }
}
