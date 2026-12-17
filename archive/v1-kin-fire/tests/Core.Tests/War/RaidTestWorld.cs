using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Sim;
using Core.Tests.Jobs;
using Core.Tests.Sim;

namespace Core.Tests.War;

/// <summary>
/// Helpers for the raid tests (slice C3): the small quiet settlement of the job tests (64², campfire and storage) with an
/// orc camp put into the faction table by hand (the small map has no generated site), and stepping until a party reaches
/// a state.
/// </summary>
internal static class RaidTestWorld
{
    /// <summary>The orcs' faction.</summary>
    public static byte Orc => CombatTestWorld.Orc;

    /// <summary>The humans' faction.</summary>
    public static byte Human => FactionIds.TryOfRace(SimTestData.Real, "human", out byte f) ? f : throw new InvalidOperationException("no humans");

    public static RaidBalanceDef Raids => SimTestData.Real.Raids;

    /// <summary>
    /// A quiet settlement (nobody arrives on their own; <paramref name="content"/> may change that) with a campfire, a storage
    /// holding some food, <paramref name="villagers"/> idle farmers
    /// and <paramref name="guards"/> idle guards, and an orc camp in the corner of the map farthest from the center. Without
    /// <paramref name="content"/> the data has no first raid's floor (<see cref="SimTestData.NoFirstRaidFloor"/>), so
    /// <see cref="EndGrace"/> ends every wait of a small town.
    /// </summary>
    public static (Simulation Sim, EntityId Storage) NewTown(int villagers = 3, int guards = 0, int garrison = 240, ContentCatalog? content = null)
    {
        (Simulation sim, EntityId storage) = JobTestWorld.NewSettlement(content ?? SimTestData.NoFirstRaidFloor);

        // Food for some days, so nobody leaves hungry in the longer tests.
        JobTestWorld.Fill(sim, storage, "berries", 200);
        for (int i = 0; i < villagers; i++)
        {
            JobTestWorld.SpawnIdle(sim, "farmer");
        }

        for (int i = 0; i < guards; i++)
        {
            JobTestWorld.SpawnIdle(sim, "guard");
        }

        AddCamp(sim, Orc, garrison);
        return (sim, storage);
    }

    /// <summary>
    /// Step 3b (VIS-25): a quiet 128² game of its own seed with a built campfire and storage near the hero and an orc camp in the corner farthest
    /// from the center: on 64² the land of the town reaches the camp's corner, so a raid there has no way to come along; here it has.
    /// </summary>
    public static (Simulation Sim, EntityId Storage) NewOpenTown(int villagers = 1)
    {
        Simulation sim = Simulation.CreateNewGame(Buildings.BuildingTestWorld.WithoutAutoWants(JobTestWorld.Quiet), new NewGameOptions(0x5A5E_0019, 128, Difficulty.Normal));
        Buildings.BuildingTestWorld.Build(sim, "campfire");
        EntityId storage = Buildings.BuildingTestWorld.Build(sim, "storage");
        for (int i = 0; i < villagers; i++)
        {
            JobTestWorld.SpawnIdle(sim, "farmer");
        }

        AddCamp(sim, Orc);
        EndGrace(sim);
        return (sim, storage);
    }

    /// <summary>Puts a camp of <paramref name="faction"/> into the table in the map corner farthest from the center; returns its number.</summary>
    public static int AddCamp(Simulation sim, byte faction, int garrison = 240, int level = 0)
    {
        GameWorld world = sim.World!;
        Territory territory = Construction.GetTerritory(sim)!.Value;
        int last = world.Size - 1;
        int x = territory.CenterX < world.Size / 2 ? last - 2 : 2;
        int y = territory.CenterY < world.Size / 2 ? last - 2 : 2;
        List<SettlementRecord> settlements = world.Factions.SettlementsList;
        int id = settlements.Count == 0 ? FactionTable.FirstSettlementId : settlements[^1].Id + 1;
        settlements.Add(new SettlementRecord(id, faction, x, y, level, garrison, 0, SettlementState.Strategic, FactionTable.Never, AssaultMode.None,
            FactionTable.Never));
        return id;
    }

    /// <summary>Ends the grace period now.</summary>
    public static void EndGrace(Simulation sim) => sim.World!.Factions.GraceUntilTick = 0;

    /// <summary>The only party in the table.</summary>
    public static PartyRecord Party(Simulation sim) => Assert.Single(sim.World!.Factions.Parties);

    /// <summary>Forces a raid of the orcs with <paramref name="points"/> points (0: the formula's) through the command and returns the party.</summary>
    public static PartyRecord ForceRaid(Simulation sim, int points = 0)
    {
        sim.Enqueue(new DevForceRaidCommand("orc", points));
        sim.Step();
        return Party(sim);
    }

    /// <summary>Steps until the party reaches <paramref name="state"/> (or is gone when null) and returns the ticks taken.</summary>
    public static int StepUntil(Simulation sim, PartyState? state, int limit = 30_000) => CombatTestWorld.StepUntil(sim,
        () => state is null ? sim.World!.Factions.Parties.Count == 0 || sim.World.Factions.Parties[0].State == PartyState.Returning
            : sim.World!.Factions.Parties.Count > 0 && sim.World.Factions.Parties[0].State == state, limit);

    /// <summary>The fighters of the party on the map.</summary>
    public static List<EntityId> Members(Simulation sim, PartyRecord party) => RaidTactics.MembersOf(sim.World!, party.Id);

    /// <summary>A fighter of <paramref name="unit"/> for the orcs on (<paramref name="x"/>, <paramref name="y"/>).</summary>
    public static EntityId Orcish(Simulation sim, string unit, int x, int y) => CombatTestWorld.Spawn(sim, unit, Orc, x, y);

    public static DefId Id(string id) => SimTestData.Real.TryGetId(id, out DefId def) ? def : throw new KeyNotFoundException(id);
}
