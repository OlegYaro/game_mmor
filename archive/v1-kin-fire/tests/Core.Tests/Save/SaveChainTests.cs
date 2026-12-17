using System.Text;
using System.Text.Json.Nodes;
using Core.Entities;
using Core.Jobs;
using Core.Save;
using Core.Sim;
using Core.Tests.Jobs;
using static Core.Tests.Buildings.BuildingTestWorld;
using static Core.Tests.Jobs.JobTestWorld;

namespace Core.Tests.Save;

/// <summary>
/// Saves with a wheat field and a mine (FR-SAVE-02/04, FR-ECO-02): a mine's stock is saved in the tiles; a game saved in
/// the middle of the work continues exactly like the uninterrupted one; loads that do not fit the building are rejected.
/// (The pasture and its <c>workBonus</c> store left with format v8, P-42.)
/// </summary>
[Collection(Core.Tests.Buildings.BuildingTestWorld.Collection)]
public sealed class SaveChainTests
{
    private static readonly Lazy<byte[]> _chain = new(() => SaveGame.ToBytes(BuildChain(), new SaveWriteOptions(Indented: true)));

    /// <summary>A wheat field worked by a farmer and a mine by a miner; run until both carry part of a load.</summary>
    private static Simulation BuildChain()
    {
        (Simulation sim, _, EntityId mine) = MineJobTests.NewMine();
        Build(sim, "wheat_field");
        EntityId farmer = Spawn(sim, "farmer");
        EntityId miner = MineJobTests.SpawnMiner(sim);
        StepUntil(sim, () => JobOf(sim, farmer) is { Kind: JobKind.Farm, CarryCount: > 0 } && JobOf(sim, miner) is { Kind: JobKind.Mine, CarryCount: > 0 },
            60_000);
        Assert.True(sim.World!.Buildings.Has(mine));
        return sim;
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "FR-ECO-02")]
    [Trait("Req", "NFR-04")]
    public void SavesInTheMiddleOfTheFieldAndTheMineLoadIdenticallyAndContinueLikeTheUninterruptedGame()
    {
        SaveLoadResult first = SaveGame.Read(_chain.Value, Quiet);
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
    public void TheBodyHoldsTheFarmAndMineJobsAndNoWorkBonus()
    {
        JsonObject components = Body(_chain.Value)["components"]!.AsObject();
        Assert.False(components.ContainsKey("workBonus"));
        Assert.Contains(components["job"]!.AsArray(), j => (string?)j!["kind"] == "farm" && (string?)j["carryItem"] == "wheat");
        Assert.Contains(components["job"]!.AsArray(), j => (string?)j!["kind"] == "mine" && (string?)j["carryItem"] == "ore");
        Assert.Contains(components["resident"]!.AsArray().SelectMany(r => r!["priorities"]!.AsArray()), p => (string?)p!["job"] == "mine" && (int)p["priority"]! == 1);
    }

    [Theory]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "FR-ECO-02")]
    [InlineData("farmer carrying ore")]
    [InlineData("miner carrying wheat")]
    public void LoadsThatDoNotFitTheBuildingAreRejected(string damage)
    {
        SaveLoadResult result = SaveGame.Read(Damage(damage), Quiet);

        Assert.False(result.Succeeded, damage);
        Assert.Equal(SaveErrorKind.InvalidState, result.Error!.Kind);
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    public void AWorkBonusStoreIsNoLongerPartOfTheFormat()
    {
        SaveLoadResult result = SaveGame.Read(Edit(_chain.Value, body => body["components"]!["workBonus"] = new JsonArray()), Quiet);

        Assert.False(result.Succeeded);
        Assert.Equal(SaveErrorKind.CorruptBody, result.Error!.Kind);
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    public void TheUndamagedChainSaveLoads()
    {
        Assert.True(SaveGame.Read(_chain.Value, Quiet).Succeeded);
        Assert.True(SaveGame.Read(Edit(_chain.Value, _ => { }), Quiet).Succeeded);
    }

    private static byte[] Damage(string damage) => Edit(_chain.Value, body =>
    {
        JsonArray jobs = body["components"]!["job"]!.AsArray();
        switch (damage)
        {
            case "farmer carrying ore": jobs.First(j => (string?)j!["kind"] == "farm")!["carryItem"] = "ore"; break;
            case "miner carrying wheat": jobs.First(j => (string?)j!["kind"] == "mine")!["carryItem"] = "wheat"; break;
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
