using Core.Buildings;
using Core.Entities;
using Core.Sim;

namespace Core.Jobs;

/// <summary>
/// Residents of an outpost (P-58, <see cref="Outposts.HomeOf"/>): they gather and plant in the outpost's disc instead of the
/// center's territory and park next to the outpost instead of the center. Everyone else is unchanged.
/// </summary>
internal static partial class JobRules
{
    // The territory a resident gathers and plants in: its outpost's disc, or the center's territory.
    private static Territory? WorkTerritory(Simulation sim, GameWorld world, EntityId entity) =>
        Outposts.HomeOf(sim, world, entity, out Territory disc) != EntityId.None ? disc : Construction.GetTerritory(sim);

    // The building an idle resident parks next to: its outpost, or the center (None without a center).
    private static EntityId ParkingBuilding(Simulation sim, GameWorld world, EntityId entity)
    {
        EntityId outpost = Outposts.HomeOf(sim, world, entity, out _);
        return outpost != EntityId.None ? outpost : Construction.FindCenter(sim);
    }
}
