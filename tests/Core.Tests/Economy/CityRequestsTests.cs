using System.Text;
using System.Text.Json.Nodes;
using Core.Buildings;
using Core.Content;
using Core.Determinism;
using Core.Economy;
using Core.Entities;
using Core.Save;
using Core.Sim;
using static Core.Tests.Buildings.BuildingTestWorld;
using static Core.Tests.Residents.ResidentTestWorld;

namespace Core.Tests.Economy;

/// <summary>
/// Step 3a, wave 3а.3 (A1-10 «Три просьбы горожан»): up to three simple wishes of the townsfolk, drawn from their own random stream,
/// fulfilled for a small reward when they come true, withdrawn quietly when they stay open too long; saved, loaded and hashed.
/// </summary>
[Collection(Core.Tests.Buildings.BuildingTestWorld.Collection)]
public sealed class CityRequestsTests
{
    private static readonly Lazy<ContentCatalog> _quiet = new(() => Content(null));
    private static readonly Lazy<ContentCatalog> _wellOnly = new(() => Content(["need_well"]));
    private static readonly Lazy<ContentCatalog> _none = new(() => Content([]));
    private static readonly string[] _allIds = ["need_well", "need_tavern", "need_market", "more_room", "food_stock", "road_to_storage"];

    [Fact]
    [Trait("Req", "FR-ECO-03")]
    public void NothingIsAskedBeforeTheVillage()
    {
        Simulation sim = NewResidentGame(_quiet.Value);
        Settle(sim, houses: 1);
        Xoshiro256State before = sim.Rng[RngStreamId.City].GetState();
        StepTo(sim, sim.Calendar.FirstTickOf(2, 0));
        Assert.Empty(sim.World!.OpenRequests);
        Assert.Equal(before, sim.Rng[RngStreamId.City].GetState());
    }

    [Fact]
    [Trait("Req", "FR-ECO-03")]
    [Trait("Req", "NFR-04")]
    public void OneRequestOpensALookUpToThreeFromItsOwnStreamAndTheSameSeedAsksTheSame()
    {
        Simulation sim = Village(_quiet.Value);
        Simulation twin = Village(_quiet.Value);
        Simulation without = Village(_none.Value);
        Xoshiro256State city = sim.Rng[RngStreamId.City].GetState();
        int open = sim.Content.CityRequests.Open;
        for (int look = 1; look <= open + 1; look++)
        {
            long tick = NextLook(sim);
            StepTo(sim, tick);
            StepTo(twin, tick);
            StepTo(without, tick);
            Assert.Equal(Math.Min(look, open), sim.World!.OpenRequests.Count);
        }

        Assert.Equal(open, sim.World!.OpenRequests.Select(r => r.Request).Distinct().Count());
        Assert.NotEqual(city, sim.Rng[RngStreamId.City].GetState());
        Assert.Equal(sim.World.OpenRequests, twin.World!.OpenRequests);
        Assert.Null(twin.ComputeHashes().FindFirstMismatch(sim.ComputeHashes()));

        // The other streams are not shifted: a game whose catalogue is empty draws the same everywhere else.
        Assert.Empty(without.World!.OpenRequests);
        foreach (RngStreamId id in Enum.GetValues<RngStreamId>().Where(s => s != RngStreamId.City))
        {
            Assert.Equal(without.Rng[id].GetState(), sim.Rng[id].GetState());
        }

        Assert.All(sim.World.OpenRequests, r => Assert.True(r.OpenedTick > 0));
        Assert.Equal(open, sim.World.EconomyEvents.Count(e => e.Kind == EconomyEventKind.RequestOpened));
    }

    [Fact]
    [Trait("Req", "FR-ECO-03")]
    public void AWishThatComesTrueIsPaidAndLeaves()
    {
        Simulation sim = Village(_wellOnly.Value);
        StepTo(sim, NextLook(sim));
        RequestState asked = Assert.Single(CityRequests.Open(sim));
        Assert.Equal(("need_well", 0L, 1L, false), (asked.Def.Id, asked.Current, asked.Target, asked.Met));

        Build(sim, "well");
        Assert.True(Assert.Single(CityRequests.Open(sim)).Met);
        int gold = sim.World!.Treasury;
        int fame = Core.Heroes.ChiefRules.Fame(sim);
        StepTo(sim, NextLook(sim));

        Assert.Empty(sim.World.OpenRequests); // fulfilled, and the well stands: nothing else to ask
        Assert.Equal(gold + asked.Def.Gold, sim.World.Treasury);
        Assert.Equal(fame + asked.Def.Fame, Core.Heroes.ChiefRules.Fame(sim));
        EconomyEvent done = sim.World.EconomyEvents.Last(e => e.Kind == EconomyEventKind.RequestFulfilled);
        Assert.Equal(("need_well", asked.Def.Gold, asked.Def.Fame), (done.Item, done.Amount, done.Lost));
    }

    [Fact]
    [Trait("Req", "FR-ECO-03")]
    public void AWishAlreadyTrueIsNeverAskedAndAnOldOneIsWithdrawnQuietly()
    {
        Simulation sim = Village(Content(["more_room", "need_well"]));
        int free = Core.Residents.Housing.TotalFreePlaces(sim);
        CityRequestDef room = sim.Content.CityRequests.Requests.Single(r => r.Id == "more_room");
        Assert.True(free >= room.Count); // the houses stand empty: more room is no wish
        StepTo(sim, NextLook(sim));
        Assert.Equal("need_well", sim.Content.CityRequests.Requests[Assert.Single(sim.World!.OpenRequests).Request].Id);

        // Open for the data's days without a well: withdrawn at the look after, and not drawn again in the same look (no other candidate).
        long expiry = (long)sim.Content.CityRequests.ExpireDays * sim.Calendar.TicksPerDay;
        long opened = sim.World.OpenRequests[0].OpenedTick;
        while (sim.Tick < opened + expiry)
        {
            StepTo(sim, NextLook(sim));
        }

        Assert.Empty(sim.World.OpenRequests);
        Assert.Equal(0, sim.World.EconomyEvents.Count(e => e.Kind == EconomyEventKind.RequestFulfilled));
        StepTo(sim, NextLook(sim));
        Assert.Single(sim.World.OpenRequests); // asked again later
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    public void OpenRequestsSurviveASaveAndTheGameGoesOnTheSame()
    {
        Simulation sim = Village(_quiet.Value);
        StepTo(sim, NextLook(sim));
        StepTo(sim, NextLook(sim));
        Assert.Equal(2, sim.World!.OpenRequests.Count);
        byte[] first = SaveGame.ToBytes(sim);

        SaveLoadResult loaded = SaveGame.Read(first, _quiet.Value);

        Assert.True(loaded.Succeeded, loaded.Error?.Message);
        Simulation restored = loaded.Simulation!;
        Assert.Equal(sim.World.OpenRequests, restored.World!.OpenRequests);
        Assert.Equal(first, SaveGame.ToBytes(restored));
        long until = NextLook(NextLook(sim) + 1, sim) + 1;
        StepTo(sim, until);
        StepTo(restored, until);
        Assert.Equal(sim.World.OpenRequests, restored.World.OpenRequests);
        Assert.Null(restored.ComputeHashes().FindFirstMismatch(sim.ComputeHashes()));
    }

    [Theory]
    [Trait("Req", "FR-SAVE-02")]
    [InlineData("an unknown request")]
    [InlineData("a request twice")]
    [InlineData("opened in the future")]
    [InlineData("too many")]
    public void DamagedRequestsAreRejected(string damage)
    {
        byte[] bytes = Edit(SavedWithRequests(), body =>
        {
            JsonArray requests = body["settlement"]!["requests"]!.AsArray();
            switch (damage)
            {
                case "an unknown request": requests[0]!["request"] = "need_dragon"; break;
                case "a request twice": requests.Add(requests[0]!.DeepClone()); break;
                case "opened in the future": requests[0]!["openedTick"] = 1_000_000_000; break;
                case "too many":
                    foreach (string id in _allIds)
                    {
                        requests.Add(new JsonObject { ["request"] = id, ["openedTick"] = 1 });
                    }

                    break;
                default: throw new ArgumentOutOfRangeException(nameof(damage));
            }
        });

        Assert.False(SaveGame.Read(bytes, _quiet.Value).Succeeded, damage);
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    public void AFileWithoutRequestsAndWithoutTheirStreamLoadsWithNone()
    {
        byte[] without = Edit(SavedWithRequests(), body =>
        {
            body["settlement"]!.AsObject().Remove("requests");
            JsonArray rng = body["rng"]!.AsArray();
            rng.Remove(rng.Single(s => s!["stream"]!.GetValue<string>() == "city"));
        });

        SaveLoadResult loaded = SaveGame.Read(without, _quiet.Value);

        Assert.True(loaded.Succeeded, loaded.Error?.Message);
        Assert.Empty(loaded.Simulation!.World!.OpenRequests);
        Assert.Equal(new Xoshiro256StarStar(RngStreams.DeriveSeed(loaded.Simulation.Seed, RngStreamId.City)).GetState(), loaded.Simulation.Rng[RngStreamId.City].GetState());
    }

    // The real data without arrivals and auto wants; the requests' catalogue cut to `only` (null: all of it).
    private static ContentCatalog Content(string[]? only) => WithoutAutoWants(Core.Tests.Sim.SimTestData.WithFiles(
        ("balance/economy.json", NoArrivals),
        ("balance/city_requests.json", json =>
        {
            JsonObject root = JsonNode.Parse(json)!.AsObject();
            JsonArray requests = root["items"]![0]!["requests"]!.AsArray();
            root["items"]![0]!["requests"] = new JsonArray([.. requests.Where(r => only is null || only.Contains(r!["id"]!.GetValue<string>())).Select(r => r!.DeepClone())]);
            root["items"]![0]!["expireDays"] = 2; // the edit must change the file, and two days keep the test short
            return root.ToJsonString();
        })));

    // A village (the era reached) with a campfire, a storage and two houses; nobody lives there yet.
    private static Simulation Village(ContentCatalog content)
    {
        Simulation sim = NewResidentGame(content);
        sim.Enqueue(new RevealAllCommand());
        sim.Step();
        Settle(sim, houses: 2);
        Build(sim, "storage");
        Assert.True(sim.Content.TryGetId("village", out DefId village));
        sim.World!.ReachedEra = village;
        return sim;
    }

    // The tick of the next look at the requests after the current one.
    private static long NextLook(Simulation sim) => NextLook(sim.Tick + 1, sim);

    private static long NextLook(long from, Simulation sim)
    {
        int every = sim.Content.CityRequests.EveryHours;
        CalendarDate at = sim.Calendar.At(from);
        for (long day = at.Day; ; day++)
        {
            for (int hour = 0; hour < Calendar.HoursPerDay; hour += every)
            {
                long tick = sim.Calendar.FirstTickOf(day, hour);
                if (tick >= from)
                {
                    return tick;
                }
            }
        }
    }

    private static byte[] SavedWithRequests()
    {
        Simulation sim = Village(_quiet.Value);
        StepTo(sim, NextLook(sim));
        Assert.Single(sim.World!.OpenRequests);
        return SaveGame.ToBytes(sim, new SaveWriteOptions(Indented: true));
    }

    private static byte[] Edit(byte[] indented, Action<JsonObject> edit)
    {
        int newline = Array.IndexOf(indented, (byte)'\n');
        JsonObject body = JsonNode.Parse(Encoding.UTF8.GetString(indented, newline + 1, indented.Length - newline - 1))!.AsObject();
        edit(body);
        return [.. indented.AsSpan(0, newline + 1), .. Encoding.UTF8.GetBytes(body.ToJsonString())];
    }
}
