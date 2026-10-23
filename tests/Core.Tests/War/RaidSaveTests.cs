using Core.Combat;
using Core.Content;
using Core.Determinism;
using Core.Factions;
using Core.Save;
using Core.Sim;
using Core.Tests.Jobs;
using static Core.Tests.War.RaidTestWorld;

namespace Core.Tests.War;

/// <summary>
/// Raids and saves (slice C3, NFR-04, FR-SAVE-04): a save while the party marches, while it storms the town and while it
/// retreats with its loot loads byte for byte and goes on tick for tick like the run without the save; two runs of a raid
/// give the same hashes.
/// </summary>
public sealed class RaidSaveTests
{
    private const int Tail = 1500;

    [Theory]
    [Trait("Req", "NFR-04")]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "FR-WAR-05")]
    [InlineData(PartyState.Marching, 0)]
    [InlineData(PartyState.Engaged, 30)]
    [InlineData(PartyState.Retreating, 40)]
    public void ASaveDuringTheRaidGoesOnLikeTheRunWithoutIt(PartyState state, int ticksInto)
    {
        Simulation sim = NewRaid();
        StepUntil(sim, state);
        sim.Step(ticksInto);
        Assert.Equal(state, Party(sim).State);
        if (state == PartyState.Engaged)
        {
            Assert.Contains(Members(sim, Party(sim)), m => sim.World!.Movers.Get(m).IsMoving);
        }

        byte[] bytes = SaveGame.ToBytes(sim);
        ContentCatalog content = sim.Content;
        SaveLoadResult loaded = SaveGame.Read(bytes, content);
        Assert.True(loaded.Succeeded, loaded.Error?.Message);
        Simulation copy = loaded.Simulation!;
        Assert.Equal(bytes, SaveGame.ToBytes(copy));
        Assert.Equal(sim.World!.Factions.CaptureState(), copy.World!.Factions.CaptureState());

        for (int i = 0; i < Tail; i++)
        {
            sim.Step();
            copy.Step();
            SubsystemHashes a = sim.ComputeHashes();
            SubsystemHashes b = copy.ComputeHashes();
            Assert.True(a.FindFirstMismatch(b) is null, $"Tick {sim.Tick}: {a.FindFirstMismatch(b)} differs after the load.");
        }
    }

    [Fact]
    [Trait("Req", "NFR-04")]
    public void TwoRunsOfARaidGiveTheSameHashes()
    {
        Simulation a = NewRaid();
        Simulation b = NewRaid();
        for (int i = 0; i < 5000; i++)
        {
            a.Step();
            b.Step();
        }

        Assert.Null(a.ComputeHashes().FindFirstMismatch(b.ComputeHashes()));
        Assert.Contains(a.World!.FactionEvents, e => e.Kind == FactionEventKind.RaidArrived);
    }

    // A town with two guards and wood in the storage; a forced orc raid of 150 points is on its way.
    private static Simulation NewRaid()
    {
        (Simulation sim, Core.Entities.EntityId storage) = NewTown(villagers: 2, guards: 2);
        JobTestWorld.Fill(sim, storage, "wood", 120);
        ForceRaid(sim, 150);
        return sim;
    }
}
