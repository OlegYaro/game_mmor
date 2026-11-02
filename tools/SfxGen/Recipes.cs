namespace SfxGen;

/// <summary>
/// Every sound SfxGen renders (ADR 0017), in the order of the table in <c>docs/audit/_atm_2_audio.md</c> §7. The ids are the
/// file names under <c>src/Game/audio/</c> and the ids of <c>data/audio/sounds.json</c>; lengths are checked by <c>sfxgen check</c>.
/// </summary>
public static partial class Recipes
{
    /// <summary>All recipes.</summary>
    public static IReadOnlyList<Recipe> All { get; } =
    [
        // Alarm, threat and triumph.
        new("bell_alarm", 1, false, 4, 6.5, BellAlarm),
        new("horn_raid", 1, false, 4, 6.5, HornRaid),
        new("drums_war_loop", 1, true, 9.9, 10.1, DrumsWarLoop, -2),
        new("drone_threat_loop", 1, true, 19.9, 20.1, DroneThreatLoop, -3),
        new("fanfare_era", 1, false, 7, 10, FanfareEra),
        new("stinger_victory", 1, false, 4.5, 6.5, StingerVictory),

        // Interface and signals of the settlement.
        new("ui_click", 1, false, 0.05, 0.2, UiClick, -3),
        new("ui_error", 1, false, 0.2, 0.6, UiError, -2),
        new("build_place", 1, false, 0.4, 1.2, BuildPlace),
        new("build_done", 1, false, 1.5, 2.6, BuildDone),
        new("coins", 1, false, 0.6, 1.2, Coins, -2),
        new("resident_arrived", 1, false, 1.5, 2.4, ResidentArrived, -2),
        new("resident_killed", 1, false, 4, 5.5, ResidentKilled),
        new("food_warning", 1, false, 2, 3, FoodWarning, -2),
        new("caravan_bells", 1, false, 2.4, 3.2, CaravanBells, -2),

        // Work.
        new("chop_wood", 4, false, 0.4, 0.8, ChopWood),
        new("pick_stone", 4, false, 0.5, 0.9, PickStone),
        new("anvil", 3, false, 1.3, 2.0, Anvil),
        new("hammer_wood", 3, false, 0.3, 0.6, HammerWood),
        new("saw", 2, false, 1.3, 1.9, SawWood),
        new("farm_hoe", 3, false, 0.3, 0.5, FarmHoe),
        new("tree_fall", 1, false, 3.5, 4.5, TreeFall),
        new("gate_broken", 1, false, 2.8, 3.6, GateBroken),

        // Steps (hero close up).
        new("step_grass", 4, false, 0.2, 0.3, (rng, _) => Step(rng, "grass"), -3),
        new("step_stone", 4, false, 0.2, 0.3, (rng, _) => Step(rng, "stone"), -3),
        new("step_wood", 4, false, 0.2, 0.3, (rng, _) => Step(rng, "wood"), -3),

        // Fight.
        new("sword_clash", 3, false, 0.6, 1.1, SwordClash),
        new("bow_shot", 2, false, 0.4, 0.6, BowShot, -2),

        // Ambience.
        new("fire_loop", 1, true, 11.9, 12.1, FireLoop, -3),
        new("amb_wind", 1, true, 19.9, 20.1, AmbWind, -3),
        new("amb_meadow_day", 1, true, 19.9, 20.1, AmbMeadowDay, -3),
        new("amb_forest_day", 1, true, 23.9, 24.1, AmbForestDay, -3),
        new("amb_night", 1, true, 19.9, 20.1, AmbNight, -3),
        new("amb_water", 1, true, 15.9, 16.1, AmbWater, -3),
        new("amb_village", 1, true, 15.9, 16.1, AmbVillage, -3),
        new("spot_birds", 3, false, 1.5, 2.2, SpotBirds, -3),
    ];
}
