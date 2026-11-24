using Core.Content;
using Core.Entities;
using Core.Logging;
using Core.Residents;
using Core.Sim;

namespace Core.Jobs;

internal static partial class JobRules
{
    /// <summary>
    /// Soldier <paramref name="soldier"/> becomes a rider (wave 4b, Г5, <see cref="Buildings.Stables"/>): it leaves the crew it is in (its
    /// barracks', or a post's), a running job ends with the change of profession, it takes the rider's profession <paramref name="rider"/> (keeping the trade it had before
    /// it was a soldier and its training) and joins the crew of the stable <paramref name="stable"/>, which becomes its home: the riders'
    /// barracks. No weapon changes hands: the swordsman keeps his sword. The caller checked the stable and the soldier.
    /// </summary>
    internal static void Remount(Simulation sim, GameWorld world, EntityId stable, EntityId soldier, ProfessionDef rider)
    {
        EntityId from = WorkCrews.WorkplaceOf(world, soldier);
        if (from != EntityId.None)
        {
            SetCrew(world, from, WorkCrews.Of(world, from).Where(w => w != soldier));
        }

        Resident before = world.Residents.Get(soldier);
        ChangeProfession(sim, world, soldier, rider);
        ref Resident changed = ref world.Residents.Get(soldier);
        changed = changed with { FormerProfession = before.FormerProfession, TrainCycles = before.TrainCycles, HomeBarracks = stable };
        SetCrew(world, stable, WorkCrews.Of(world, stable).Append(soldier));
        Wake(sim, world, soldier);
        Log(sim, LogLevel.Info, $"{soldier} leaves the crew of {from} and becomes a {rider.Id} of stable {stable}");
    }
}
