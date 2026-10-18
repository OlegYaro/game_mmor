using System.Text;
using System.Text.Json.Nodes;
using Core.Economy;
using Core.Entities;
using Core.Jobs;
using Core.Save;
using Core.Sim;
using Core.Tests.Jobs;
using static Core.Tests.Buildings.BuildingTestWorld;
using static Core.Tests.Jobs.JobTestWorld;

namespace Core.Tests.Save;

/// <summary>
/// Saves with pastures and mines (format v6, FR-SAVE-02/04, FR-ECO-02): the pasture's cycles and waiting hides are
/// saved in the <c>workBonus</c> store, a mine's stock in the tiles; a game saved in the middle of the work continues
/// exactly like the uninterrupted one; damaged bonuses are rejected.
/// </summary>
[Collection(Core.Tests.Buildings.BuildingTestWorld.Collection)]
public sealed class SaveChainTests
{
    private static readonly Lazy<byte[]> _grazing = new(() => SaveGame.ToBytes(BuildGrazing(), new SaveWriteOptions(Indented: true)));

    /// <summary>A pasture worked by a farmer and a mine by a miner; run until a hide waits at the pasture and the miner carries ore.</summary>
    private static Simulation BuildGrazing()
    {
        (Simulation sim, _, EntityId mine) = MineJobTests.NewMine();
        EntityId pasture = Build(sim, "pasture");
        EntityId farmer = Spawn(sim, "farmer");
        EntityId miner = MineJobTests.SpawnMiner(sim);
        StepUntil(sim, () => sim.World!.WorkBonuses.Get(pasture).Waiting > 0 && JobOf(sim, miner) is { Kind: JobKind.Mine, CarryCount: > 0 }
            && JobOf(sim, farmer).Kind == JobKind.Farm, 60_000);
        Assert.True(sim.World!.Buildings.Has(mine));
        return sim;
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "FR-ECO-02")]
    [Trait("Req", "NFR-04")]
    public void SavesInTheMiddleOfThePastureAndTheMineLoadIdenticallyAndContinueLikeTheUninterruptedGame()
    {
        SaveLoadResult first = SaveGame.Read(_grazing.Value, Quiet);
        Assert.True(first.Succeeded, first.Error?.Message);
        Simulation sim = first.Simulation!;
        var kinds = new HashSet<(JobKind, JobPhase)>();
        for (int round = 0; round < 10; round++)
        {
            byte[] bytes = SaveGame.ToBytes(sim);
            SaveLoadResult loaded = SaveGame.Read(bytes, Quiet);
            Assert.True(loaded.Succeeded, loaded.Error?.Message);
            Simulation copy = loaded.Simulation!;
            Assert.Equal(bytes, SaveGame.ToBytes(copy));
            Assert.Null(copy.ComputeHashes().FindFirstMismatch(sim.ComputeHashes()));

            for (int tick = 0; tick < 701; tick++)
            {
                sim.Step();
                copy.Step();
                kinds.UnionWith(sim.World!.Jobs.Values.ToArray().Select(j => (j.Kind, j.Phase)));
            }

            Assert.Null(copy.ComputeHashes().FindFirstMismatch(sim.ComputeHashes()));
        }

        Assert.Contains((JobKind.Mine, JobPhase.Working), kinds);
        Assert.Contains((JobKind.Farm, JobPhase.Working), kinds);
        Assert.Contains((JobKind.Deliver, JobPhase.ToStorage), kinds);
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "FR-ECO-02")]
    public void TheBodyHoldsThePastureBonusAndTheMineJob()
    {
        JsonObject components = Body(_grazing.Value)["components"]!.AsObject();
        JsonObject bonus = components["workBonus"]!.AsArray().Single()!.AsObject();
        Assert.Equal(["index", "generation", "cycles", "waiting"], bonus.Select(p => p.Key));
        Assert.True((int)bonus["waiting"]! > 0);
        JsonObject pasture = components["building"]!.AsArray().Single(b => (string?)b!["building"] == "pasture")!.AsObject();
        Assert.Equal(((int)pasture["index"]!, (int)pasture["generation"]!), ((int)bonus["index"]!, (int)bonus["generation"]!));
        Assert.Contains(components["job"]!.AsArray(), j => (string?)j!["kind"] == "mine" && (string?)j["carryItem"] == "ore");
        Assert.Contains(components["resident"]!.AsArray().SelectMany(r => r!["priorities"]!.AsArray()), p => (string?)p!["job"] == "mine" && (int)p["priority"]! == 1);
    }

    [Theory]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "FR-ECO-02")]
    [InlineData("bonus of the storage")]
    [InlineData("bonus without its component")]
    [InlineData("bonus of a pasture under construction")]
    [InlineData("negative cycles")]
    [InlineData("cycles at the period")]
    [InlineData("negative waiting")]
    [InlineData("more than a stack waiting")]
    [InlineData("farmer carrying ore")]
    [InlineData("miner carrying wool")]
    public void InconsistentBonusesAndMineJobsAreRejected(string damage)
    {
        SaveLoadResult result = SaveGame.Read(Damage(damage), Quiet);

        Assert.False(result.Succeeded, damage);
        Assert.Equal(SaveErrorKind.InvalidState, result.Error!.Kind);
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    public void TheUndamagedChainSaveLoads()
    {
        Assert.True(SaveGame.Read(_grazing.Value, Quiet).Succeeded);
        Assert.True(SaveGame.Read(Edit(_grazing.Value, _ => { }), Quiet).Succeeded);
    }

    private static byte[] Damage(string damage) => Edit(_grazing.Value, body =>
    {
        JsonObject components = body["components"]!.AsObject();
        JsonArray bonuses = components["workBonus"]!.AsArray();
        JsonObject bonus = bonuses[0]!.AsObject();
        JsonArray buildings = components["building"]!.AsArray();
        JsonObject pasture = buildings.Single(b => (string?)b!["building"] == "pasture")!.AsObject();
        JsonObject storage = buildings.Single(b => (string?)b!["building"] == "storage")!.AsObject();
        JsonArray jobs = components["job"]!.AsArray();
        switch (damage)
        {
            case "bonus of the storage":
                bonus["index"] = storage["index"]!.DeepClone();
                bonus["generation"] = storage["generation"]!.DeepClone();
                break;
            case "bonus without its component": bonuses.Clear(); break;
            case "bonus of a pasture under construction":
                pasture["state"] = "constructing";
                pasture["ticksLeft"] = 5;
                break;
            case "negative cycles": bonus["cycles"] = -1; break;
            case "cycles at the period": bonus["cycles"] = 3; break;
            case "negative waiting": bonus["waiting"] = -1; break;
            case "more than a stack waiting": bonus["waiting"] = 51; break;
            case "farmer carrying ore":
                JsonObject farm = jobs.First(j => (string?)j!["kind"] == "farm")!.AsObject();
                farm["carryItem"] = "ore";
                farm["carryCount"] = 2;
                break;
            case "miner carrying wool": jobs.First(j => (string?)j!["kind"] == "mine")!["carryItem"] = "wool"; break;
            default: throw new ArgumentOutOfRangeException(nameof(damage));
        }
    });

    private static JsonObject Body(byte[] indented)
    {
        int newline = Array.IndexOf(indented, (byte)'\n');
        return JsonNode.Parse(Encoding.UTF8.GetString(indented, newline + 1, indented.Length - newline - 1))!.AsObject();
    }

    private static byte[] Edit(byte[] indented, Action<JsonObject> edit)
    {
        int newline = Array.IndexOf(indented, (byte)'\n');
        JsonObject body = Body(indented);
        edit(body);
        return [.. indented.AsSpan(0, newline + 1), .. Encoding.UTF8.GetBytes(body.ToJsonString())];
    }
}
