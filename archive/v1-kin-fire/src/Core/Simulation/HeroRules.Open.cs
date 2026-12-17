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
    /// chest, ruins or place of power on the tile (a kind without a loot table, a lair without places in the content counts
    /// as none), already opened (a place: already the player's), unreachable. A hero within <see cref="LootBalanceDef.OpenRange"/>
    /// opens a chest or ruins at once; otherwise it walks up to it first. Wave 4: a hero sent to a place of power walks up to
    /// <see cref="LairBalanceDef.ApproachRange"/> of it and fights its guard like any enemy; the place is taken when the guard
    /// falls (<see cref="LairRules"/>).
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
        bool lair = false;
        if (result == HeroOrderResult.Accepted && !TryFindOpenable(sim, world, x, y, out index))
        {
            lair = world.Pois.TryFind(x, y, out index) && LairSites.IsLair(sim, index);
            result = lair ? result : HeroOrderResult.NoPointOfInterest;
        }

        if (result == HeroOrderResult.Accepted && world.Pois.IsOpened(index))
        {
            result = HeroOrderResult.AlreadyOpened;
        }

        Mover mover = Mover.Idle;
        bool near = false;
        int range = lair ? LairSites.Balance(sim).ApproachRange : loot.OpenRange;
        if (result == HeroOrderResult.Accepted)
        {
            Position position = sim.Positions.Get(entity);
            near = Distance(position.TileX, position.TileY, x, y) <= range;
            if (!near)
            {
                result = Plan(sim, world, entity, world.Pathfinder.Grid.Index(x, y), range, sprint: false, out mover);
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
            if (lair)
            {
                // Wave 4: at the place already; the fight with its guard goes on by itself.
                hero = hero.Stop(HeroStopReason.Arrived) with { LastOrder = HeroOrderResult.Accepted };
                return;
            }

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

    // One tick of a hero sent to open a point: it opens the point once it has stopped within the open range. Sent to a place
    // of power, it stops when the place is taken or it has arrived (the fight is the combat system's).
    private static void UpdateOpening(Simulation sim, GameWorld world, EntityId entity, ref Hero hero)
    {
        int x = hero.TargetX;
        int y = hero.TargetY;
        if (world.Pois.TryFind(x, y, out int lair) && LairSites.IsLair(sim, lair))
        {
            if (world.Pois.IsOpened(lair))
            {
                hero = hero.Stop(HeroStopReason.Opened);
            }
            else if (!world.Movers.TryGet(entity, out Mover walking) || !walking.IsMoving)
            {
                hero = hero.Stop(HeroStopReason.Arrived);
            }

            return;
        }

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
