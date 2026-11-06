using System.Text.Json;
using Core.Battle;
using Core.Combat;
using Core.Entities;
using Core.Factions;
using Core.Residents;
using Core.Save;
using Core.Sim;

namespace Core.Tests.Battle;

/// <summary>
/// Helpers for the battle theatre's tests (iteration 2, Б21): stepping with the <c>battle</c> system — until step 3a-1 lists it in
/// <c>Simulation.cs</c>, after each tick the helper runs it itself, as it will run after the fight —, opening the city's defence at the
/// raid's warning as step 3a-2 will, and a save that carries the theatres' block the way the save's tail block of step 3a-2 will.
/// </summary>
internal static class BattleTestWorld
{
    /// <summary>True when the simulation runs the <c>battle</c> system itself.</summary>
    public static bool Wired(Simulation sim) => sim.Systems.Any(s => s.Name == BattleSystem.SystemName);

    /// <summary>Runs <paramref name="ticks"/> ticks with the <c>battle</c> system.</summary>
    public static void Step(Simulation sim, int ticks = 1)
    {
        bool wired = Wired(sim);
        for (int i = 0; i < ticks; i++)
        {
            sim.Step();
            if (!wired)
            {
                BattleRules.Update(sim);
            }
        }
    }

    /// <summary>Steps to tick <paramref name="tick"/>.</summary>
    public static void StepTo(Simulation sim, long tick)
    {
        while (sim.Tick < tick)
        {
            Step(sim);
        }
    }

    /// <summary>Steps until <paramref name="done"/> (checked before each tick); returns the ticks taken.</summary>
    public static int StepUntil(Simulation sim, Func<bool> done, int limit = 20_000)
    {
        for (int i = 0; i < limit; i++)
        {
            if (done())
            {
                return i;
            }

            Step(sim);
        }

        Assert.Fail($"condition not met within {limit} ticks (tick {sim.Tick})");
        return limit;
    }

    /// <summary>The only theatre (fails without exactly one).</summary>
    public static BattleTheatre Theatre(Simulation sim) => Assert.Single(BattleRules.Theatres(sim.World!));

    /// <summary>The villagers of the town (not soldiers, not leaving).</summary>
    public static EntityId[] Villagers(Simulation sim) =>
        [.. sim.World!.Residents.Entities.ToArray().Where(e => Combatants.IsVillager(sim, e))];

    /// <summary>True when the resident is in a shelter or walking to one.</summary>
    public static bool Sheltering(Simulation sim, EntityId resident) =>
        sim.World!.Residents.Get(resident).State is ResidentState.Sheltering or ResidentState.Sheltered;

    /// <summary>
    /// A raid of the orcs on the quiet town of <see cref="War.RaidTestWorld.NewTown"/>, with the city's defence opened one tick before
    /// its warning (as the raid's warning will open it, step 3a-2).
    /// </summary>
    public static (Simulation Sim, EntityId Storage, PartyRecord Party, BattleTheatre Theatre) DefenceAtWarning(int villagers, int guards, int archers = 0,
        int points = 60, int arrows = 0)
    {
        (Simulation sim, EntityId storage) = War.RaidTestWorld.NewTown(villagers: villagers, guards: guards);
        for (int i = 0; i < archers; i++)
        {
            Jobs.JobTestWorld.SpawnIdle(sim, "archer");
        }

        if (arrows > 0)
        {
            Jobs.JobTestWorld.Fill(sim, storage, "lumber", arrows);
        }

        PartyRecord party = War.RaidTestWorld.ForceRaid(sim, points);
        StepTo(sim, party.WarnTick - 1);
        BattleTheatre theatre = Assert.IsType<BattleTheatre>(BattleRules.OpenDefense(sim, party.Id));
        return (sim, storage, party, theatre);
    }

    /// <summary>
    /// Saves <paramref name="sim"/>, its theatres' block through JSON as its own block, and loads both into a new simulation (the tail
    /// block of format v24 that step 3a-2 wires into the save does exactly this).
    /// </summary>
    public static Simulation SaveAndLoad(Simulation sim)
    {
        byte[] bytes = SaveGame.ToBytes(sim);
        string block = JsonSerializer.Serialize(sim.World!.Combat.Battles.Write(sim.Content));
        SaveLoadResult loaded = SaveGame.Read(bytes, sim.Content);
        Assert.True(loaded.Succeeded, loaded.Error?.Message);
        Simulation copy = loaded.Simulation!;
        Assert.Null(BattleTheatreState.Read(copy, JsonSerializer.Deserialize<BattleTheatresDto>(block)));
        Assert.Null(copy.ComputeHashes().FindFirstMismatch(sim.ComputeHashes()));
        return copy;
    }
}
