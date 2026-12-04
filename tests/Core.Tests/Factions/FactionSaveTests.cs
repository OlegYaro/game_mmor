using Core.Factions;
using Core.Save;
using Core.Sim;
using static Core.Tests.Factions.FactionTestWorld;

namespace Core.Tests.Factions;

/// <summary>The factions' table goes through a save in the middle of a day and runs on exactly as without it (M4 C1, NFR-04).</summary>
public sealed class FactionSaveTests
{
    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "NFR-04")]
    [Trait("Req", "FR-FAC-02")]
    public void ASaveInTheMiddleOfADayContinuesLikeTheDirectRun()
    {
        Simulation direct = NewRealGame();
        direct.Step(5000);
        Assert.True(RelationRules.Add(direct, FactionIds.Player, Orc, Id("subjugate_camp"), 3));
        direct.Enqueue(new DevRelationCommand("orc", 30));
        StepTo(direct, (9L * TicksPerDay) + 4321);

        byte[] bytes = SaveGame.ToBytes(direct);
        SaveLoadResult result = SaveGame.Read(bytes, Data);
        Assert.True(result.Succeeded, result.Error?.Message);
        Simulation loaded = result.Simulation!;
        Assert.Equal(bytes, SaveGame.ToBytes(loaded));
        Assert.Equal(direct.World!.Factions.CaptureState(), loaded.World!.Factions.CaptureState());

        // Across the tenth day (the settlements grow) and many hours (modifiers fade, treasuries fill).
        StepTo(direct, (11L * TicksPerDay) + 77);
        StepTo(loaded, (11L * TicksPerDay) + 77);
        Assert.Null(loaded.ComputeHashes().FindFirstMismatch(direct.ComputeHashes()));
        Assert.Equal(direct.World.Factions.CaptureState(), loaded.World.Factions.CaptureState());
        Assert.All(loaded.World.Factions.Settlements, s => Assert.Equal(s.Faction == Orc ? 0 : 1, s.Level)); // wave 2: the camp grows on day 32
        Assert.Equal(-80 - 16 + 30, RelationRules.Get(loaded, FactionIds.Player, Orc));   // the camp's subjugation is at 445923/540000 of its −20, rounded towards zero
        Assert.Equal(20 - 15, RelationRules.Get(loaded, FactionIds.Player, Human));
    }

    [Fact]
    [Trait("Req", "NFR-04")]
    public void TwoRunsOfTheSameGameGiveTheSameHash()
    {
        static Simulation Run()
        {
            Simulation sim = NewRealGame();
            sim.Enqueue(new DevRelationCommand("orc", 25));
            sim.Step(3 * TicksPerDay);
            sim.Enqueue(new DevRelationCommand("human", -7));
            StepTo(sim, 12L * TicksPerDay);
            return sim;
        }

        Simulation a = Run();
        Simulation b = Run();
        Assert.Equal(a.ComputeHashes().Combined, b.ComputeHashes().Combined);
        Assert.True(a.ComputeHashes().TryGetHash(Simulation.FactionsHashName, out ulong hash));

        // The hash sees the table: another shift is another factions hash.
        Simulation other = NewRealGame();
        other.Enqueue(new DevRelationCommand("orc", 24));
        other.Step(3 * TicksPerDay);
        other.Enqueue(new DevRelationCommand("human", -7));
        StepTo(other, 12L * TicksPerDay);
        Assert.Equal(Simulation.FactionsHashName, other.ComputeHashes().FindFirstMismatch(a.ComputeHashes()));
        Assert.True(other.ComputeHashes().TryGetHash(Simulation.FactionsHashName, out ulong otherHash));
        Assert.NotEqual(hash, otherHash);
    }
}
