using Core.Content;
using Core.Entities;
using Core.Raids;
using Core.Residents;
using Core.Sim;
using Core.Tests.Jobs;
using Core.Tests.Sim;
using static Core.Tests.War.RaidTestWorld;

namespace Core.Tests.War;

/// <summary>
/// The player's strength in raid points (27.10.2026, <see cref="EnemyScalingDef"/>): soldiers with their skill and the
/// forge, finished fortifications by level, the economy, the era, and the same number from the same state (after a save
/// and a load too).
/// </summary>
public sealed class PlayerStrengthTests
{
    private static ContentCatalog Data => SimTestData.Real;

    private static EnemyScalingDef Scaling => Data.Raids.ScalingRules;

    private static readonly int _melee = SkillNames.All.ToList().IndexOf("melee");

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void WithoutSoldiersOnlyTheEconomyCounts()
    {
        (Simulation sim, _) = NewTown(villagers: 3);
        PlayerStrengthReport report = PlayerStrength.Report(sim);
        int economy = (int)(RaidDecision.Wealth(sim) / Scaling.WealthPerPoint) + (3 * Scaling.PointsPerResident);
        Assert.Equal(new PlayerStrengthReport(0, 0, economy, 1000, economy), report);
        Assert.Equal(report.Total, PlayerStrength.Compute(sim));
        Assert.Equal(new PlayerStrengthReport(0, 0, 0, 1000, 0), PlayerStrength.Report(new Simulation(7, Data))); // no world
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    public void SoldiersCountWithTheirSkillAndTheForgeAndNotWhenLeaving()
    {
        (Simulation sim, _) = NewTown(villagers: 3, guards: 2);
        GameWorld world = sim.World!;
        int economy = PlayerStrength.Report(sim).Economy;
        EntityId[] guards = [.. world.Residents.Entities.ToArray().Where(e => Data.Get<ProfessionDef>(world.Residents.Get(e).Profession).Id == "guard")];
        Assert.Equal(2, guards.Length);
        foreach (EntityId guard in guards)
        {
            ref Resident r = ref world.Residents.Get(guard); // spawned residents start with some skill
            r = r with { Skills = r.Skills.With(_melee, 0) };
        }

        Assert.Equal(2 * Scaling.PointsPerSoldier, PlayerStrength.Report(sim).Soldiers);

        // A skill of 10: 20 × (1000 + 700) / 1000 = 34 for that soldier.
        ref Resident first = ref world.Residents.Get(guards[0]);
        first = first with { Skills = first.Skills.With(_melee, 10) };
        int skilled = Scaling.PointsPerSoldier * (1000 + (10 * Scaling.SkillPermille)) / 1000;
        Assert.Equal(skilled + Scaling.PointsPerSoldier, PlayerStrength.Report(sim).Soldiers);
        Assert.Equal(skilled + Scaling.PointsPerSoldier + economy, PlayerStrength.Compute(sim));

        // A forge of level 2 adds 2 × weaponTierPermille to every soldier.
        (int fx, int fy) = SiegeTestWorld.FlatArea(sim, 3, 3);
        SiegeTestWorld.Fort(sim, "forge", fx, fy, level: 2);
        long milli = ((long)Scaling.PointsPerSoldier * (1000 + (10 * Scaling.SkillPermille) + (2 * Scaling.WeaponTierPermille)))
            + ((long)Scaling.PointsPerSoldier * (1000 + (2 * Scaling.WeaponTierPermille)));
        Assert.Equal((int)(milli / 1000), PlayerStrength.Report(sim).Soldiers);

        // A leaving soldier is not counted.
        ref Resident second = ref world.Residents.Get(guards[1]);
        second = second with { State = ResidentState.Leaving };
        Assert.Equal((int)(Scaling.PointsPerSoldier * (1000L + (10 * Scaling.SkillPermille) + (2 * Scaling.WeaponTierPermille)) / 1000),
            PlayerStrength.Report(sim).Soldiers);
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    [Trait("Req", "FR-BUILD-07")]
    public void FinishedWallsGatesAndTowersCountByLevel()
    {
        (Simulation sim, _) = NewTown(villagers: 3);
        (int x, int y) = SiegeTestWorld.FlatArea(sim, 8, 4);
        SiegeTestWorld.Fort(sim, "wall", x, y);
        SiegeTestWorld.Fort(sim, "wall", x + 1, y, level: 2);
        SiegeTestWorld.Fort(sim, "gate", x + 2, y);
        SiegeTestWorld.Fort(sim, "tower", x + 4, y, level: 2);
        Assert.Equal(Scaling.WallPoints + (2 * Scaling.WallPoints) + Scaling.GatePoints + (2 * Scaling.TowerPoints), PlayerStrength.Report(sim).Fortifications);

        // A tower under construction counts nothing, an upgrading one its old level, stairs nothing.
        EntityId building = SiegeTestWorld.Fort(sim, "tower", x + 6, y, level: 2);
        ref Core.Buildings.Building tower = ref sim.World!.Buildings.Get(building);
        tower = tower with { State = Core.Buildings.BuildingState.Constructing };
        int before = PlayerStrength.Report(sim).Fortifications;
        tower = tower with { State = Core.Buildings.BuildingState.Upgrading };
        Assert.Equal(before + Scaling.TowerPoints, PlayerStrength.Report(sim).Fortifications);
        SiegeTestWorld.Fort(sim, "wall_stairs", x, y + 2);
        Assert.Equal(before + Scaling.TowerPoints, PlayerStrength.Report(sim).Fortifications);
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    [Trait("Req", "FR-TECH-03")]
    public void TheEraMultipliesTheStrength()
    {
        (Simulation sim, _) = NewTown(villagers: 3, guards: 4);
        PlayerStrengthReport first = PlayerStrength.Report(sim);
        Assert.Equal(1000, first.EraPermille);
        Assert.True(Data.TryGetId("village", out DefId village));
        sim.World!.ReachedEra = village;
        PlayerStrengthReport second = PlayerStrength.Report(sim);
        Assert.Equal(1000 + Scaling.EraPermille, second.EraPermille);
        Assert.Equal((first.Soldiers, first.Fortifications, first.Economy), (second.Soldiers, second.Fortifications, second.Economy));
        Assert.Equal((int)((long)(first.Soldiers + first.Economy) * second.EraPermille / 1000), second.Total);
        Assert.True(second.Total > first.Total);
    }

    [Fact]
    [Trait("Req", "FR-WAR-05")]
    [Trait("Req", "NFR-04")]
    public void TheStrengthIsTheSameFromTheSameStateAndAfterALoad()
    {
        (Simulation sim, _) = NewTown(villagers: 3, guards: 3);
        int strength = PlayerStrength.Compute(sim);
        Assert.Equal(strength, PlayerStrength.Compute(sim));
        Simulation loaded = Simulation.Restore(Data, sim.CaptureState());
        Assert.Equal(strength, PlayerStrength.Compute(loaded));
        Assert.Equal(PlayerStrength.Report(sim), PlayerStrength.Report(loaded));
    }
}
