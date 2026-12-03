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

        // The goals panel and the answers to orders (wave 1a).
        new("goal_tick", 1, false, 0.2, 0.6, GoalTick, -4),
        new("goal_chime", 1, false, 1.2, 2.2, GoalChime, -3),
        new("order_ack", 1, false, 0.1, 0.4, OrderAck, -6),
        new("rumour_drums", 1, false, 2.6, 4.0, RumourDrums, -3),

        // The militia (wave 2b).
        new("militia_muster", 1, false, 2.2, 3.4, MilitiaMuster, -2),
        new("militia_home", 1, false, 1.2, 2.2, MilitiaHome, -4),

        // The seasons and the feasts (wave 3).
        new("winter_gust", 1, false, 2.6, 3.6, WinterGust, -3),
        new("cold_shiver", 1, false, 1.0, 2.0, ColdShiver, -5),
        new("feast", 1, false, 2.2, 3.4, Feast, -3),

        // The places of power (wave 4).
        new("wolf_howl", 1, false, 3.6, 4.8, WolfHowl, -4),
        new("place_taken", 1, false, 2.2, 3.4, PlaceTaken, -2),

        // The chief (wave 5a).
        new("chief_rise", 1, false, 2.6, 4.0, ChiefRise, -2),
        new("gear_on", 1, false, 0.5, 1.2, GearOn, -4),

        // The party (wave 5b).
        new("edict_seal", 1, false, 1.6, 3.0, EdictSeal, -3),
        new("party_victory", 1, false, 7, 9.5, PartyVictory, -1),
        new("party_defeat", 1, false, 5.5, 8.5, PartyDefeat, -2),
        new("setback_crash", 1, false, 3.2, 5, SetbackCrash, -2),

        // The assault both ways (wave 5b-1).
        new("ram_hit", 3, false, 1.5, 1.9, RamHit, -2),
        new("stone_drop", 3, false, 0.7, 1.2, StoneDrop, -3),
        new("oil_pour", 1, false, 2.2, 3.0, OilPour, -3),
        new("ladder_fall", 2, false, 1.4, 2.0, LadderFall, -3),
        new("ram_ready", 1, false, 2.2, 3.0, RamReady, -3),
        new("ram_break", 1, false, 2.0, 2.8, RamBreak, -2),

        // The siege engines (wave 4a).
        new("bolt_shot", 2, false, 0.9, 1.4, BoltShot, -3),
        new("catapult_hit", 2, false, 1.9, 2.4, CatapultHit, -2),
        new("wall_collapse", 1, false, 2.8, 3.8, WallCollapse, -2),

        // The thin campaign (wave 5b-2).
        new("campaign_muster", 1, false, 3.2, 4.2, CampaignMuster, -2),
        new("campaign_march", 1, false, 3.0, 3.8, CampaignMarch, -3),
        new("campaign_camp", 1, false, 2.6, 3.3, CampaignCamp, -4),
        new("campaign_storm", 1, false, 2.4, 3.3, CampaignStorm, -1),
        new("campaign_retreat", 1, false, 2.6, 3.7, CampaignRetreat, -3),
        new("hut_collapse", 2, false, 2.2, 3.0, HutCollapse, -3),

        // The living world (wave 6): subjugation, tribute, captives, orders, the ally's guards.
        new("camp_subjugated", 1, false, 3.0, 4.2, CampSubjugated, -2),
        new("tribute_paid", 1, false, 1.2, 2.0, TributePaid, -3),
        new("captive_freed", 1, false, 1.9, 2.8, CaptiveFreed, -3),
        new("order_new", 1, false, 1.5, 2.4, OrderNew, -3),
        new("ally_arrive", 1, false, 2.6, 3.6, AllyArrive, -3),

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

        // The show of the battle (iteration 2, Б3): a blow that lands, the din of a melee, a volley, the battle cry, the horn of a rout.
        new("blow_thud", 3, false, 0.25, 0.45, BlowThud, -3),
        new("melee_din", 2, false, 2.0, 2.9, MeleeDin, -4),
        new("bow_volley", 2, false, 0.6, 0.9, BowVolley, -3),
        new("battle_cry", 2, false, 1.4, 2.2, BattleCry, -3),
        new("horn_rout", 1, false, 1.8, 2.8, HornRout, -2),

        // The living town and the fight by ear (VIS-36, Q23): crowds, horses, carts, a blaze, the horns of our own kin.
        new("amb_crowd_yard", 1, true, 15.9, 16.1, AmbCrowdYard, -3),
        new("amb_crowd_market", 1, true, 15.9, 16.1, AmbCrowdMarket, -3),
        new("amb_crowd_square", 1, true, 15.9, 16.1, AmbCrowdSquare, -3),
        new("crowd_cheer", 2, false, 3.0, 3.8, CrowdCheer, -3),
        new("crowd_wail", 1, false, 4.8, 5.6, CrowdWail, -4),
        new("crowd_prayer", 1, false, 5.6, 6.5, CrowdPrayer, -4),
        new("horse_snort", 3, false, 0.8, 1.1, HorseSnort, -4),
        new("horse_neigh", 2, false, 1.8, 2.4, HorseNeigh, -4),
        new("hooves_trot", 2, false, 2.2, 2.7, HoovesTrot, -4),
        new("cart_creak", 3, false, 1.1, 1.5, CartCreak, -4),
        new("fire_blaze_loop", 1, true, 11.9, 12.1, FireBlazeLoop, -3),
        new("horn_kin", 1, false, 3.2, 3.8, HornKin, -2),
        new("horn_muster", 1, false, 3.2, 3.8, HornMuster, -2),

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
