using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Jobs;
using Core.Residents;
using Core.Sim;

namespace Core.Raids;

/// <summary>The player's strength by part (<see cref="PlayerStrength.Report"/>); all in raid points, the era in thousandths.</summary>
/// <param name="Soldiers">Points of the soldiers with their skill and the forge.</param>
/// <param name="Fortifications">Points of the finished walls, gates and towers.</param>
/// <param name="Economy">Points of the wealth and the residents.</param>
/// <param name="EraPermille">Multiplier of the era, in thousandths (1000 in the first era).</param>
/// <param name="Total">The strength: the parts summed and multiplied by the era.</param>
public readonly record struct PlayerStrengthReport(int Soldiers, int Fortifications, int Economy, int EraPermille, int Total);

/// <summary>
/// The player's strength in raid points (27.10.2026, <see cref="EnemyScalingDef"/>): what the enemies measure themselves
/// against. Counted from the state whenever asked (once per game hour by the factions), nothing is stored:
/// <c>(soldiers + fortifications + economy) × era / 1000</c>, every division dropping its fraction once at the end of
/// its part. A soldier is a resident of a soldier's profession that is not leaving; its skill is its profession's; the
/// forge level is that of the best finished forge of the settlement (<see cref="WeaponTiers.ForgeLevel"/>). A
/// fortification counts when finished (an upgrading one at its old level). The hero is not counted: he shelters in a
/// raid.
/// </summary>
public static class PlayerStrength
{
    private const int Permille = 1000;

    /// <summary>The player's strength in raid points; 0 without a world.</summary>
    public static int Compute(Simulation sim) => Report(sim).Total;

    /// <summary>The player's strength by part (see the class remarks); all zero without a world.</summary>
    public static PlayerStrengthReport Report(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return new PlayerStrengthReport(0, 0, 0, Permille, 0);
        }

        ContentCatalog content = sim.Content;
        EnemyScalingDef scaling = content.Raids.ScalingRules;
        long soldiers = Soldiers(sim, world, content, scaling);
        long fortifications = Fortifications(world, content, scaling);
        long economy = (RaidDecision.Wealth(sim) / scaling.WealthPerPoint) + ((long)scaling.PointsPerResident * world.Residents.Count);
        int era = Permille + (scaling.EraPermille * Math.Max(0, Construction.CurrentEra(sim).Order - 1));
        long total = (soldiers + fortifications + economy) * era / Permille;
        return new PlayerStrengthReport(Clamp(soldiers), Clamp(fortifications), Clamp(economy), era, Clamp(total));
    }

    // Σ pointsPerSoldier × (1000 + skillPermille × skill + weaponTierPermille × forge) over the soldiers, divided once.
    private static long Soldiers(Simulation sim, GameWorld world, ContentCatalog content, EnemyScalingDef scaling)
    {
        int forge = WeaponTiers.ForgeLevel(sim, Building.PlayerSettlement);
        long milli = 0;
        Span<Resident> residents = world.Residents.Values;
        for (int i = 0; i < residents.Length; i++)
        {
            Resident resident = residents[i];
            ProfessionDef profession = content.Get<ProfessionDef>(resident.Profession);
            if (resident.State == ResidentState.Leaving || !WorkPriorities.IsSoldier(profession))
            {
                continue;
            }

            int skill = IndexOf(SkillNames.All, profession.Skill);
            int level = skill < 0 ? 0 : resident.Skills.Get(skill);
            milli += (long)scaling.PointsPerSoldier * (Permille + ((long)scaling.SkillPermille * level) + ((long)scaling.WeaponTierPermille * forge));
        }

        return milli / Permille;
    }

    // Walls, gates and towers of the player that are finished, by their working level.
    private static long Fortifications(GameWorld world, ContentCatalog content, EnemyScalingDef scaling)
    {
        long points = 0;
        Span<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < buildings.Length; i++)
        {
            Building building = buildings[i];
            if (building.Settlement != Building.PlayerSettlement)
            {
                continue;
            }

            int level = building.State switch
            {
                BuildingState.Active or BuildingState.Moving => building.Level,
                BuildingState.Upgrading => building.Level - 1,
                _ => 0,
            };
            BuildingDef def = Construction.DefOf(content, building);
            if (level <= 0 || level > def.Levels.Count || def.Levels[level - 1].Defense is not { } defense)
            {
                continue;
            }

            points += (long)level * (defense.Kind switch
            {
                "wall" => scaling.WallPoints,
                "gate" => scaling.GatePoints,
                "tower" => scaling.TowerPoints,
                _ => 0,
            });
        }

        return points;
    }

    private static int Clamp(long value) => (int)Math.Clamp(value, 0, int.MaxValue);

    private static int IndexOf(IReadOnlyList<string> names, string name)
    {
        for (int i = 0; i < names.Count; i++)
        {
            if (string.Equals(names[i], name, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }
}
