namespace Core.Tests.Sim.Strategies;

/// <summary>
/// The design regression's thresholds (design audit, stage 1A), in one place so they are easy to tune. Two tiers, checked
/// over every seed of a strategy (<see cref="DesignAuditTests"/>):
/// <list type="bullet">
/// <item><b>Invariants</b>: obviously true of any working game; a violation fails the test.</item>
/// <item><b>Goals</b>: what docs/MVP.md promises a player who follows the design ("отбили набег орков → сами разграбили и
/// уничтожили лагерь"). On 01.11.2026 several are not met (findings SIM-xxx of docs/audit/sim_report.md); a violation is
/// printed and fails the test only with <c>DESIGN_AUDIT_STRICT=1</c>. Once the design is fixed, make them strict.</item>
/// </list>
/// When the design changes on purpose, change the number here and say why in docs/audit/sim_report.md.
/// </summary>
internal static class DesignAuditThresholds
{
    // ------------------------------------------------------------ invariants

    /// <summary>No run may crash or break an invariant (ledger, stacks, loads, population cap).</summary>
    public const int MaxBugsPerRun = 0;

    /// <summary>Doing nothing builds nothing and brings nobody: the idle run ends with this many residents at most.</summary>
    public const int IdleMaxPopulation = 0;

    /// <summary>Playing by design on peaceful (no raids), the settlement has at least this many residents on day 30 (the slowest seed had 14).</summary>
    public const int DesignPeacefulMinPopulationDay30 = 10;

    /// <summary>
    /// Playing by design, the village era (town hall) comes no later than this day (wave 1b: 2.3 on three seeds, 5.3 on 2002,
    /// whose second wanderer of the day waits for food that lasts; К9 aims at ~5; wave 5a: 6 → 9 since the village waits for the
    /// camp's cap and the chief's fame — a seed whose first wanderers roll badly reaches it on day 6–9, the mean stays ≤ 6).
    /// </summary>
    public const int DesignVillageByDay = 9;

    /// <summary>
    /// The novice who only follows the goals panel (<see cref="GuidedStrategy"/>) is a village by this day index (the HUD shows
    /// it as day + 1) on every seed of the audit. Wave 1a measured 3.3, 3.3, 3.3 and 8.3 under one wanderer a morning; wave 1b
    /// (a second roll at 15:00 at a good chance while the settlement is young, economy.json) measured 2.4, 3.8, 2.8 and 1.8 —
    /// the plan's "day ≤ 3".
    /// </summary>
    public const int NoviceVillageByDay = 3;

    /// <summary>The mean village day of the novice over the audit's seeds (wave 1a: 4.6; wave 1b: 2.7; the design bot: 2.5).</summary>
    public const double NoviceVillageMeanByDay = 3.5;

    /// <summary>
    /// Wave 1b (ECO-053, К12, 03_plan §B "склад полон > 3 дней подряд — 0"): a builder strategy (design, its variants, the
    /// novice, max_pop) never has its main storages full for more than this many days in a row (measured: at most 0).
    /// </summary>
    public const int MaxFullStorageDaysInARow = 3;

    /// <summary>
    /// Wave 1b (CTRL-002, "голод от «+» = 0"): the naive player who staffs by "+" and leaves the trades to thirds of wants never
    /// starves more days than this over a run unless a raid took the food (measured: 0.3 on average, one day after a raid stole
    /// 736 food on seed 3003). Counted only on days without lost items that day or the day before (a raid's theft).
    /// </summary>
    public const int NaiveMaxStarvingDaysWithoutTheft = 0;

    /// <summary>
    /// Wave 1b (ECO-001, 03_plan §B "доля простоя жителей < 30%"): playing by design on normal, the mean share (permille) of
    /// resident time with nothing to do — the idle time without the rest at a stock limit, which the player chose with "hold N"
    /// (that rest is reported apart, `idle_limit_permille`).
    /// </summary>
    public const int DesignMaxRealIdlePermille = 300;

    /// <summary>
    /// Wave 5 (5-F2, docs/iteration2/_blockers.md W5F2-B4): the same on a map bigger than 512, where the bound above was set. Measured on
    /// 24.11.2026 (design, normal, 90 days, 4 seeds): 512 — 241–289; 1024 — 250–315; 2048 — 280–317 (the means 270, 284, 303): the bigger map
    /// adds about 30 ‰ of time with nothing to do at the same design (the farther stocks and fields), not a regression; 512 keeps 300.
    /// </summary>
    public const int DesignMaxRealIdleBigMapPermille = 330;

    /// <summary>
    /// Wave 2 (SIM-001, 03_plan §4 "дизайн отбивает ≥ 70% набегов"): playing by design on normal, the raids repelled (beaten,
    /// broken at the retreat line or gone without a stack) make at least this share (permille) of the raids that ended, over all
    /// seeds of the audit (before the wave: 0 of 79; wave 2, 60 days: 21 of 24).
    /// </summary>
    public const int DesignMinRepelledPermille = 700;

    /// <summary>
    /// Wave 2 (03_plan §4 "набеги, после которых голод, < 10%"): playing by design on normal, the raids after which the settlement
    /// starved within two days make at most this share (permille) of the raids that ended, over all seeds (wave 2: 0).
    /// </summary>
    public const int DesignMaxRaidHungerPermille = 100;

    /// <summary>
    /// Wave 2 (03_plan §4 "max_pop не лучше дизайна по стоимости"), wave 3 (AO14): playing by design, the settlement is worth at
    /// least this share (permille) of the same seed's "max_pop" run on every seed (wave 2 asked for 1000 on each; since the army is a
    /// pure cost (К8) the per-seed floor is 900 and "ahead" is counted over the seeds, DesignAheadOfNoArmySeedsPermille).
    /// </summary>
    public const int DesignWorthVsNoArmyFloorPermille = 900;

    /// <summary>
    /// Wave 3 (AO14, the coordinator's aim «на 100 днях ценность и население design ≥ max_pop хотя бы на 3 из 4 seed»): the share
    /// (permille) of the seeds of a difficulty where the design ends with at least max_pop's worth and residents. Measured after
    /// wave 3 (доработка): 100 days, worth 3 of 4 seeds (13.5–15.6 thousand against 13.2–14.5), residents 4 of 4 (88–95 against
    /// 75–80); 60 days, residents 61 against 54 on average.
    /// </summary>
    public const int DesignAheadOfNoArmySeedsPermille = 750;

    /// <summary>
    /// Wave 2b (SIM-011, 03_plan §D п. 3 «ополчение помогает, а не убивает»): design_call (the militia once raiders are on the
    /// map) loses at most this many residents other than soldiers per ended raid, in permille, over all seeds on normal — an
    /// invariant; for defend_militia (half the army, the militia at every warning) the same number is a goal. Measured after the
    /// calibration (withdraw at 600 ‰, Defense +3), 60 days: design_call 1 in 24 raids, defend_militia 5 in 24; 100 days:
    /// 7 in 56 and 15 in 57 (docs/audit/sim_report.md «Волна 2b»); «Все к оружию», now <c>design_arms</c>, 67 in 24 — before the
    /// wave about 23 a run.
    /// </summary>
    public const int MilitiaMaxCiviliansKilledPerRaidPermille = 250;

    /// <summary>
    /// Wave 2b (the brief: «исход не хуже design»): design_call (the militia) repels at least this share (permille) of the raids
    /// design repels and ends with at least this share of its residents, summed over the seeds on normal (wave 2b, 60 days:
    /// 22 against 18 raids, 211 against 204 residents; 100 days: 46 of 56 against 42 of 57, 310 against 273).
    /// </summary>
    public const int MilitiaVsDesignPermille = 950;

    /// <summary>
    /// Wave 3 (ECO-008, К11, the brief «ore_trade не быстрее design до первого мечника»): over the seeds on normal, the strategy
    /// that buys ore and sells swords gets its first guard on average no sooner than this share (permille) of the design's day.
    /// Before the wave: 7.6 against 7.7 (ore was cheaper to buy than to dig); wave 3: 11.8 against 10.5.
    /// </summary>
    public const int OreTradeFirstGuardVsDesignPermille = 1000;

    /// <summary>
    /// Wave 3 (ECO-013, SIM-006, К8, К13, the brief «золото к 60-му дню &lt; ~5000 при покупках &gt; 0»): playing by design on
    /// normal, every seed ends 60 days with less gold than this in the treasury and has spent gold at the market. Before the wave:
    /// 16 371 on average and nothing bought; wave 3: 750 on average, 5 440 bought (100 days: 3 364 on day 100).
    /// </summary>
    public const int DesignMaxGoldDay60 = 5000;

    /// <summary>
    /// Wave 3 (SIM-019, ECO-009, К11): the market remembers, so neither selling everything nor buying low and selling high pays.
    /// Over the seeds on normal the arbitrage bot sells for less than it buys, and the bot that sells everything to the market ends
    /// 60 days with at most this share (permille) of its gold before the wave (34 510; wave 3: 1 215, 35 ‰).
    /// </summary>
    public const int MarketSellerGoldVsBeforePermille = 200;

    /// <summary>The market seller's mean gold on day 60 before wave 3 (docs/audit/sim, wave 2b).</summary>
    public const int MarketSellerGoldBeforeWave3 = 34510;

    /// <summary>
    /// Wave 4 (SIM-009, 03_plan §F «первый меч через собственное производство не позже дня 22»): design, design_nopost (the mine behind
    /// an outpost without a garrison) and ore_trade forge their first sword by this day on every seed, and make ingots at all.
    /// </summary>
    public const int FirstOwnSwordByDay = 22;

    /// <summary>
    /// Wave 4 (SIM-021, 03_plan §G «poi_hunter золото + предметы с карты > лесной доход за 20 дней»): the days over which the map's
    /// gold and items (found_value of poi_hunter) beat the hero's forest work (net_worth of hero_solo), on the mean of the seeds.
    /// </summary>
    public const int MapVsForestDays = 20;

    /// <summary>Wave 4 (MOT-016, «доля точек интереса с пустым содержимым = 0»): points opened without a single find, in any run.</summary>
    public const int MaxEmptyPointsOfInterest = 0;

    /// <summary>
    /// Wave 4 (ECO-039, «кузнец … реально используется ботом»): the share (permille) of the design's seeds on normal where a smith
    /// works at a forge within 60 days (it is a find: a caravan's random offer the gold can pay, a town, a captive). Measured: 3 of 4.
    /// </summary>
    public const int DesignSmithSeedsPermille = 750;

    // ------------------------------------------------------------ goals (MVP promises; strict only with DESIGN_AUDIT_STRICT=1)

    /// <summary>Playing by design on normal, the settlement has at least this many residents on day 30 (wave 1b: measured 23–28).</summary>
    public const int GoalDesignMinPopulationDay30 = 20;

    /// <summary>Playing by design on normal, nobody leaves hungry more often than this over the run (wave 1b: measured 0).</summary>
    public const int GoalDesignMaxHungryDepartures = 0;



    /// <summary>Playing by design on normal, at least one raid is beaten (every raider dead) by the end of the run (60 days).</summary>
    public const int GoalDesignRaidsBeaten = 1;

    /// <summary>Playing by design, the own raid plunders an orc camp by the end of the run (60 days).</summary>
    public const bool GoalDesignPlundersACamp = true;

    /// <summary>
    /// Playing by design on normal, the settlement ends with at least this share (permille) of the population of the same
    /// seed's "max_pop" run (no army at all): an army must not cost more people than it saves (wave 2: 03_plan §4 "max_pop не
    /// лучше дизайна по жителям", raised from 800; measured 60 days 777–1000, 100 days 620–790 — the captives and the burning of
    /// the later waves are what makes a peaceful town pay, docs/open-questions.md).
    /// </summary>
    public const int GoalDesignPopulationVsNoArmyPermille = 1000;

    /// <summary>
    /// Wave 2 (03_plan §4 "разброс между seed < 30%"): playing by design on normal, the share of raids repelled differs between
    /// the seeds by at most this many permille, and the final population by at most this share of the largest.
    /// </summary>
    public const int GoalDesignSeedSpreadPermille = 300;

    /// <summary>
    /// Wave 2 (03_plan §4 "минимальные потери мирных при тревоге"): playing by design on normal, the residents other than soldiers
    /// killed during raids are at most this many per ended raid, in permille (wave 2, 60 days: at most 1 per run of 6 raids).
    /// </summary>
    public const int GoalDesignCiviliansKilledPerRaidPermille = 250;

    /// <summary>
    /// Wave 2b (03_plan §D «Как проверить: потери среди мирных при тревоге = 0 у design_call»): the residents other than soldiers
    /// killed in the raids of design_call (the militia) over all seeds on normal (wave 2b, 60 days: 1; 100 days: 7).
    /// </summary>
    public const int GoalMilitiaCiviliansKilled = 0;

    /// <summary>
    /// The hero alone (no residents) earns at most this share (permille) of the design settlement's net worth: residents must matter
    /// (wave 5a, SIM-004, К19: strict on every seed since the chief gathers at gatherPermille after the founding).
    /// </summary>
    public const int GoalHeroSoloWorthVsDesignPermille = 250;

    /// <summary>
    /// Wave 5a (К9: the village ~day 5 since the era is a gate): the mean village day of design over the audit's seeds on normal
    /// (the per-seed bound, <see cref="DesignVillageByDay"/>, covers a seed whose first wanderer comes late by the roll).
    /// </summary>
    public const double DesignVillageMeanByDay = 6;

    /// <summary>Wave 5a (К9): the town of design comes on the mean day within this window (the plan: ~day 25).</summary>
    public const double GoalDesignTownMeanFromDay = 18;

    /// <summary>Wave 5a (К9): …and no later than this mean day.</summary>
    public const double GoalDesignTownMeanByDay = 32;

    /// <summary>Wave 5a (К9): the fortress of design comes by this mean day over the seeds that reach it (the plan: ~day 50).</summary>
    public const double GoalDesignFortressMeanByDay = 60;

    /// <summary>
    /// Wave 5a (SIM-015, 03_plan §H «greedy в лагере растёт не быстрее, чем по таблице эпох»): a strategy that never builds a town hall
    /// stays at most at the camp's population cap (data/eras camp populationCap) — strict.
    /// </summary>
    public const int GreedyCampMaxPopulation = 4;

    /// <summary>
    /// Wave 5b (03_plan §2.K «поражение воспроизводимо ботом do_nothing», Q2): the hero who never founds a settlement loses the party to
    /// the ruin on every seed by this day (chief.json defeat: 4 days of founding + 4 empty days) — strict.
    /// </summary>
    public const int IdleDefeatByDay = 9;

    /// <summary>
    /// Wave 5b (03_plan §2.K «design достигает цели на ≥ 2 из 4 seed к дню 60–80»): design on normal wins its party (the default goal
    /// «conquer the orcs»: every orc camp of the map burnt) by this day…
    /// </summary>
    public const int DesignVictoryByDay = 80;

    /// <summary>…on at least this share (permille) of the seeds — strict.</summary>
    public const int DesignVictorySeedsPermille = 500;

    /// <summary>
    /// Wave 5 (5-F2, docs/iteration2/_blockers.md W5F2-B3): the bot the two numbers above are checked on. They were set in wave 5b on <c>design</c>
    /// (512, «burn every orc camp», won on days 30–32). Since 4b-3 «conquer the orcs» asks for the Great Horde beaten off and its stronghold taken
    /// (P-218); <c>design</c> neither campaigns nor calls the Horde up and wins on 0 of 4 seeds on 512 and on 1024 (90 days, 24.11.2026), so the bot
    /// that plays the whole ladder answers for the victory: <c>design_ladder</c> on 1024 won on days 54.6 and 57.4 (2 of 4). The numbers are kept.
    /// </summary>
    public const string DesignVictoryBot = "design_ladder";

    /// <summary>Wave 5b (Q2, the soft mode): design and its variants in the soft mode never lose the party (they are no failing play).</summary>
    public const bool DesignNeverLosesSoft = true;

    /// <summary>
    /// Wave 5b (К28: decrees «с видимой ценой» are a choice, not a must): design_edicts stays within this share (permille) of design by
    /// residents and worth over the seeds on normal, and proclaims decrees at all.
    /// </summary>
    public const int GoalEdictsSpreadPermille = 150;

    /// <summary>Wave 5a: the talents design leaves unchosen at the end of a run (one may wait for its next decision).</summary>
    public const int DesignMaxPendingTalents = 1;

    /// <summary>
    /// Wave 5a («нет доминирующего таланта»): the design variants that prefer one branch stay within this share (permille) of design
    /// by residents, worth and repelled raids over the seeds on normal.
    /// </summary>
    public const int GoalBranchSpreadPermille = 100;

    // ------------------------------------------------------------ wave 5b-1: the assault both ways (ADR 0028, 06_siege_research §7.3)

    /// <summary>
    /// М2, the anti-calculator in the form of 07_critic_siege С24 (<see cref="War.SiegeStandTests"/>): with the same forces against three
    /// camps (palisade, war camp with towers and a cauldron, garrison away), the best tactic (storm the gate with the ram, ladders at the
    /// weakest stretch, both) differs in at least this many camps — strict.
    /// </summary>
    public const int SiegeMinDistinctBestTactics = 2;

    /// <summary>М2 (С24): no tactic trails the best one by more than this share of wins (permille) in every camp — strict.</summary>
    public const int SiegeMaxTacticLagPermille = 400;

    /// <summary>
    /// М3: of the ladders the player sets up, at least this share (permille) is climbed (less: the ladders are useless)…
    /// </summary>
    public const int SiegeMinLadderClimbedPermille = 400;

    /// <summary>…and at most this share (more: the stones and the push mean nothing) — strict.</summary>
    public const int SiegeMaxLadderClimbedPermille = 800;

    /// <summary>М6 (С29: measured where the camp has no cauldron): the ram strikes the gate in at least this share (permille) of the storms — strict.</summary>
    public const int SiegeMinRamReachesGatePermille = 800;

    /// <summary>
    /// М1 at the stand (Q7-3 «взять ослабленный лагерь небольшим отрядом»): with the best tactic the camp whose war party is away is taken in at
    /// least this share (permille) of the runs — strict.
    /// </summary>
    public const int SiegeWeakenedCampTakenPermille = 500;

    /// <summary>
    /// М4 (CON-032 «команды что-то меняют», <see cref="War.SiegeStandTests"/>): against the same raid with a ram and ladders the active defense
    /// (a cauldron over the gate, a sortie against the ram, guards up to the ladders' tops) loses at most this share (permille) of the
    /// defenders the passive one (posts only) loses — strict. Iteration 2 (Б1, step 3a-4, PROGRESS-3a-notes): 600 → 700 — the gate of 2×1 tiles
    /// holds two raiders in front of it and the escort no longer crowds one tile there, so the cauldron and the sortie meet fewer of them
    /// (active 166 ‰ against passive 249 ‰, the gate broken 0/6 against 6/6).
    /// </summary>
    public const int SiegeActiveDefenseMaxLossPermille = 700;

    /// <summary>
    /// 06_plan Б13, Б14 (поток 3a-4, <see cref="War.CampaignStandTests"/>): the campaign of the stand with the barracks' ram takes the full first-level
    /// camp (240 points) by «Штурм!» alone in at least this share (permille) of the runs; without a machine the full camp is not meant to fall
    /// easily (ROI ≈ 0.35), the weakened one falls without it (<see cref="CampaignWeakenedStormPermille"/>).
    /// </summary>
    public const int CampaignFullCampWithRamPermille = 500;

    /// <summary>
    /// М1 in the bot (06_siege_research §7.3, Q7-3): the own storm with a ram (assault_ram) and with ladders (assault_ladders) plunders an orc
    /// camp by this day…
    /// </summary>
    public const int SiegeOwnStormCampByDay = 40;

    /// <summary>…on at least this share (permille) of the seeds on normal — strict.</summary>
    public const int SiegeOwnStormSeedsPermille = 500;

    // ------------------------------------------------------------ wave 5b-2: the thin campaign (ADR 0029, 06_siege_research §7.3, 07_critic_siege)

    /// <summary>
    /// М1 for the campaign (06_siege_research §7.3): the campaign «одним действием» (campaign_auto, campaign_ladders) plunders an orc camp
    /// by this day…
    /// </summary>
    public const int CampaignTakesCampByDay = 40;

    /// <summary>…on at least this share (permille) of the seeds on normal, for each of the two — strict.</summary>
    public const int CampaignTakesCampSeedsPermille = 500;

    /// <summary>
    /// 07_critic_siege С22: campaign_auto («Выступить» and «Штурм!» only, no micro) takes a weakened camp on at least this share (permille)
    /// of the seeds on normal (≥ 1 of 4) — strict.
    /// </summary>
    public const int CampaignAutoSeedsPermille = 250;

    /// <summary>
    /// 07_critic_siege С27 at the stand (<see cref="War.CampaignStandTests"/>, 6 runs, the same forces against the same camp): the strike-and-heal
    /// loop (campaign_kite) loses at least this share (permille) of the soldiers the plain storm (campaign_auto) loses — falling back to heal is
    /// no free lunch — strict…
    /// </summary>
    public const int CampaignKiteMinLossPermille = 800;

    /// <summary>…and takes the camp in at most this many runs more than the plain storm (printed as a goal: AT1).</summary>
    public const int CampaignKiteMaxLeadRuns = 0;

    /// <summary>
    /// С27 as the plan words it (06_siege_research §7.3): campaign_kite takes no more camps than campaign_ladders — at the stand and in the bot
    /// (printed as a goal: under the ladder rules of wave 5b-1 the ladders alone trail at a palisade, AS6).
    /// </summary>
    public const bool GoalCampaignKiteNoBetterThanLadders = true;

    /// <summary>
    /// С22 at the stand: «Штурм!» alone takes a camp whose garrison is halved (beaten raids, a war party away) in at least this share (permille)
    /// of the runs — strict.
    /// </summary>
    public const int CampaignWeakenedStormPermille = 500;

    /// <summary>М13 (NFR-02): a campaign of the most fighters storming a camp keeps the tick's 99th percentile at or under this many milliseconds (Release).</summary>
    public const double CampaignTickP99Milliseconds = 8.0;

    // ------------------------------------------------------------ wave 4b: the ladder (05_progression §6.4 P1–P14, 06_plan Г10)
    // Printed as GOAL MISSED while the number is out of reach (the measured values are in docs/iteration2/PROGRESS-4b-notes.md, «Поток 4b-5»);
    // P5, P8, P9, P12 and P14 are strict (a violation fails the audit). The numbers are the plan's, not fitted to the runs.

    /// <summary>P1 (goal): the longest wait between two goals of the schedule on days 0–12, in days.</summary>
    public const double LadderMaxGoalGapEarlyDays = 1.0;

    /// <summary>P2 (goal): the same on days 12–60.</summary>
    public const double LadderMaxGoalGapLateDays = 2.0;

    /// <summary>P3 (goal): days without an action of the bot on days 0–12 …</summary>
    public const int LadderMaxEmptyDaysEarly = 1;

    /// <summary>… and on days 12–60.</summary>
    public const int LadderMaxEmptyDaysLate = 4;

    /// <summary>P4 (goal): the share (permille) of the hero's decisions spent resting with the stocks full («hero_rests_stock_full»).</summary>
    public const int LadderMaxHeroIdlePermille = 250;

    /// <summary>P5 (strict): the goals panel's middle line is empty in this many decisions of a run (the party not won).</summary>
    public const int LadderMaxEmptyMiddleDecisions = 0;

    /// <summary>P6 (goal): the treasury on day 60 and on day 90.</summary>
    public const int LadderMaxGoldDay60 = 1500;

    /// <summary>P6 (goal): the treasury on day 90.</summary>
    public const int LadderMaxGoldDay90 = 2500;

    /// <summary>P7 (goal): the share (permille) of the gold income that flows into the new sinks (lodge, workshop, stable, rumours, veterans, riders).</summary>
    public const int LadderMinNewSinksPermille = 400;

    /// <summary>P8 (strict): in the campaigns of the town era a new kind of unit (mantlet, ballista, catapult, rider) is used on this share (permille) of the seeds.</summary>
    public const int LadderNewKindSeedsPermille = 750;

    /// <summary>P9 (strict): design_ladder ends 90 days with at least this share (permille) of the residents and the worth of each «ladder_no_X» over the seeds.</summary>
    public const int LadderNoTaxPermille = 850;

    /// <summary>
    /// P9 is read on this day: the one before the earliest day of the Great Horde (<c>chief.json horde.minDay</c> 45). The «not a tax» test asks what an
    /// element costs the economy; after the Horde's day the outcome is the Horde's (a sack halves the town), not the element's.
    /// </summary>
    public const int LadderNoTaxDay = 44;

    /// <summary>P11 (goal): the residents and the worth of any two charters' bots differ by at most this share (permille) on every seed.</summary>
    public const int LadderCharterSpreadPermille = 150;

    /// <summary>P12 (strict): the nearest camp is a war camp (level 2) from this day …</summary>
    public const int LadderWarcampFromDay = 18;

    /// <summary>… and no later than this day, on every seed.</summary>
    public const int LadderWarcampByDay = 32;

    /// <summary>P12 (strict): the nearest camp is a stronghold no sooner than this day …</summary>
    public const int LadderStrongholdFromDay = 36;

    /// <summary>… and no later than this day, on every seed.</summary>
    public const int LadderStrongholdByDay = 55;

    /// <summary>P12 (strict): the AI's raid has a siege engine by this day on at least this share (permille) of the seeds (03 scenario 10).</summary>
    public const int LadderRamInRaidByDay = 40;

    /// <summary>P12/P13: the share (permille) of the seeds on which design_ladder gets to the Great Horde (declared by day 90) — the exit of wave 4b.</summary>
    public const int LadderReachesHordeSeedsPermille = 750;

    /// <summary>P13 (goal): the share (permille) of the seeds on which design_ladder beats the Horde off.</summary>
    public const int LadderBeatsHordeSeedsPermille = 750;

    // ------------------------------------------------------------ wave 6: the living world (ADR 0030, plan «Замирить край»)

    /// <summary>
    /// Wave 6 (plan «Проверка»): the bot that chooses «Замирить край» (subjugate_auto) wins the party — every orc camp subjugated or burnt,
    /// one of them subjugated, the humans' relation at 50 — by this day…
    /// </summary>
    public const int PacifyRealmByDay = 60;

    /// <summary>
    /// …on at least this share (permille) of the seeds on normal (2 of 4) — strict. Measured on 05.11.2026 (60 days, 4 seeds): 4 of 4, on days
    /// 31.6, 29.5, 29.8 and 31.1, by one campaign each (seed 4004: the first came to nothing). The map has one orc camp, and the state milestone
    /// «all camps pacified» takes the earlier ones with it (<c>PartyRules.CheckState</c>), so the party is won with the camp, before the humans'
    /// relation reaches 50 (day 57, 35, 49 and never).
    /// </summary>
    public const int PacifyRealmSeedsPermille = 500;

    /// <summary>
    /// Wave 6 (К18): captives_release (design without its own raid, every captive set free) ends 60 days with a better relation with the orcs
    /// than captives_keep (the same bot that keeps them) on the mean of the seeds — by at least this many points — strict. Measured (60 days,
    /// mean of 4 seeds): −57 against −80 (3 to 9 captives set free, +8 each, fading over 40 days); against design it is −100 (the own raids burn
    /// the camps). The price: the link «friend of evil» takes the humans' relation down — 13, 17, −3 and 21 against 32–33 when the captives are
    /// kept.
    /// </summary>
    public const int CaptivesReleaseMinRelationGain = 1;

    /// <summary>
    /// Wave 6 (§E п. 6, К35): orders_helper (design that hands the goods over) ends 60 days with a better relation with the humans than design on
    /// the mean of the seeds — by at least this many points — strict. Measured (60 days, mean of 4 seeds): 55.8 against 32.3 (design fails all its
    /// 6–7 orders, −3 each, and ends at 31–33; with the orders it loses nothing else but the ingots of seed 4004: 41 residents against 49).
    /// </summary>
    public const int OrdersHelperMinRelationGain = 1;

    /// <summary>Wave 6: orders_helper completes at least this many orders on every seed of the audit — strict (measured 5, 5, 6 and 2 of 6–7 given).</summary>
    public const int OrdersHelperMinDone = 1;

    /// <summary>
    /// Wave 6: a subjugated camp that stood at least this many days pays tribute (gold in the ledger flow Tribute) in every run — strict. Measured:
    /// 435–465 gold in about 30 days from one camp. Invariants beside it, counted in every run: no party decided by a camp after its subjugation
    /// (0 in all 424 runs), the gold never negative, no more orders closed than given.
    /// </summary>
    public const int TributeAfterDays = 2;
}
