using Core.Buildings;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Fog;
using Core.Raids;
using Core.Sim;
using Core.Tests.Factions;
using Core.Tests.Jobs;
using Core.Tests.Sim;
using static Core.Tests.Buildings.BuildingTestWorld;

namespace Core.Tests.War;

/// <summary>
/// The world of the captives who talk (concept rework step 3b, wave 3б.6): a game on the shared 512² map with a campfire, food in a storage and
/// a scout lodge on request; captives of a camp held by the player; the investigation of a raid of a camp; more camps of the orcs around the town
/// for the clues to cross out.
/// </summary>
internal static class CaptiveTalkWorld
{
    /// <summary>A new game; <paramref name="withLodge"/> builds a finished scout lodge. The camp is the first of the orcs (in the fog).</summary>
    public static (Simulation Sim, EntityId Lodge, SettlementRecord Camp) NewGame(ContentCatalog content, bool withLodge)
    {
        Simulation sim = Simulation.CreateNewGame(WithoutAutoWants(content),
            new NewGameOptions(FactionTestWorld.RealMap.Seed, FactionTestWorld.RealSize, Difficulty.Normal), null, FactionTestWorld.RealMap);
        Build(sim, "campfire");
        EntityId storage = Build(sim, "storage");
        JobTestWorld.Fill(sim, storage, "berries", 400);
        EntityId lodge = EntityId.None;
        if (withLodge)
        {
            (int x, int y) = SiegeTestWorld.FlatArea(sim, 4, 4);
            lodge = SiegeTestWorld.Fort(sim, sim.Content.Campaign.Scouting!.Building, x + 1, y + 1);
        }

        SettlementRecord camp = sim.World!.Factions.Settlements.First(s => s.Faction == CombatTestWorld.Orc);
        Assert.Equal(FogState.Unknown, sim.World.Fog.GetState(camp.X, camp.Y));
        return (sim, lodge, camp);
    }

    /// <summary>A captive of <paramref name="camp"/> held by the player, taken now.</summary>
    public static CaptiveRecord Hold(Simulation sim, SettlementRecord camp)
    {
        GameWorld world = sim.World!;
        Assert.True(sim.Content.TryGetId("orc_warrior", out DefId unit));
        var captive = new CaptiveRecord(world.Factions.NextCaptiveId++, FactionIds.Player, camp.Faction, Building.PlayerSettlement, unit, sim.Tick, camp.Id);
        world.Factions.CaptivesList.Add(captive);
        return captive;
    }

    /// <summary>The investigation of raid <paramref name="party"/> of <paramref name="camp"/>, opened now (no entry seen: no side).</summary>
    public static Investigation Open(Simulation sim, SettlementRecord camp, int party)
    {
        GameWorld world = sim.World!;
        SearchRules.Open(sim, world, new PartyRecord(party, camp.Faction, PartyKind.Raid, camp.Id, Building.PlayerSettlement, 60, [], PartyState.Marching, sim.Tick,
            sim.Tick, sim.Tick + 1000, sim.Tick, -1, 0, FactionTable.Never));
        return world.Investigations.All[^1];
    }

    /// <summary>
    /// A camp of the orcs added off the sites, <paramref name="lengthPermille"/> thousandths of the distance of <paramref name="from"/> from the town's
    /// center, turned from its direction by the angle of (<paramref name="cos"/>, <paramref name="sin"/>) in thousandths; its number is the first free
    /// one whose character is <paramref name="cunning"/> or not (<see cref="Interrogation.IsCunning"/>). It stands in the fog.
    /// </summary>
    public static SettlementRecord AddCamp(Simulation sim, SettlementRecord from, int cos, int sin, int lengthPermille, bool cunning)
    {
        GameWorld world = sim.World!;
        (int cx, int cy) = SearchRules.CenterOf(sim, world);
        long dx = from.X - cx;
        long dy = from.Y - cy;
        long rx = ((dx * cos) - (dy * sin)) / 1000;
        long ry = ((dx * sin) + (dy * cos)) / 1000;
        int last = world.Size - 3;
        int x = (int)Math.Clamp(cx + (rx * lengthPermille / 1000), 2, last);
        int y = (int)Math.Clamp(cy + (ry * lengthPermille / 1000), 2, last);
        Assert.Equal(FogState.Unknown, world.Fog.GetState(x, y));
        List<SettlementRecord> settlements = world.Factions.SettlementsList;
        int id = settlements.Max(r => r.Id) + 1;
        while (Interrogation.IsCunning(sim, id) != cunning)
        {
            id++;
        }

        var camp = new SettlementRecord(id, from.Faction, x, y, 0, 240, 0, SettlementState.Strategic, FactionTable.Never, AssaultMode.None, FactionTable.Never);
        settlements.Add(camp);
        return camp;
    }

    /// <summary>The tile <paramref name="tiles"/> tiles from the town's center towards <paramref name="camp"/>.</summary>
    public static int Toward(Simulation sim, SettlementRecord camp, int tiles)
    {
        GameWorld world = sim.World!;
        (int cx, int cy) = SearchRules.CenterOf(sim, world);
        long dx = camp.X - cx;
        long dy = camp.Y - cy;
        long length = Math.Max(1, Raids.RaidParty.ISqrt((dx * dx) + (dy * dy)));
        return ((cy + (int)(dy * tiles / length)) * world.Size) + cx + (int)(dx * tiles / length);
    }

    /// <summary>The data where every trail is read (no loss of scouts, any ground alike) and a captive notices the tail with <paramref name="notice"/>.</summary>
    public static ContentCatalog Sure(int notice) => SimTestData.WithFiles(
        ("balance/campaign.json", json => json.Replace("\"lossPermille\": 100", "\"lossPermille\": 0", StringComparison.Ordinal)
            .Replace("\"gatheringLossPermille\": 400", "\"gatheringLossPermille\": 0", StringComparison.Ordinal)
            .Replace("\"trackLaborerLossPermille\": 250", "\"trackLaborerLossPermille\": 0", StringComparison.Ordinal)
            .Replace("\"terrain\": { \"meadow\": 1000, \"forest\": 900, \"mountain\": 750, \"stone\": 800, \"wasteland\": 950, \"ford\": 600 }",
                "\"terrain\": { \"meadow\": 1000, \"forest\": 1000, \"mountain\": 1000, \"stone\": 1000, \"wasteland\": 1000, \"ford\": 1000 }", StringComparison.Ordinal)),
        ("balance/raids.json", json => json.Replace("\"retreatBonus\": 100", "\"retreatBonus\": 1000", StringComparison.Ordinal)),
        ("balance/captives.json", json => json.Replace("\"noticePermille\": 100", "\"noticePermille\": " + notice, StringComparison.Ordinal)
            .Replace("\"cunningNoticePermille\": 400", "\"cunningNoticePermille\": " + notice, StringComparison.Ordinal)));

    /// <summary>Steps until <paramref name="done"/> holds (at most two game weeks).</summary>
    public static void StepUntil(Simulation sim, Func<bool> done)
    {
        long end = sim.Tick + (sim.Calendar.TicksPerDay * 14);
        while (!done())
        {
            Assert.True(sim.Tick < end, $"still waiting at tick {sim.Tick}");
            sim.Step();
        }
    }

    /// <summary>The index of <paramref name="camp"/> among the places of <paramref name="investigation"/>.</summary>
    public static int IndexOf(GameWorld world, Investigation investigation, SettlementRecord camp) =>
        investigation.Candidates.ToList().IndexOf(SearchRules.KeyOf(world, camp));

    /// <summary>The investigation <paramref name="id"/> as it is now.</summary>
    public static Investigation Now(GameWorld world, int id) => world.Investigations.All.Single(i => i.Id == id);

    /// <summary>True when <paramref name="told"/> within <paramref name="band"/> thousandths holds <paramref name="truth"/> (as the search reads a distance).</summary>
    public static bool Holds(long truth, long told, long band) => Math.Abs(truth - told) * 1000 <= told * band;
}
