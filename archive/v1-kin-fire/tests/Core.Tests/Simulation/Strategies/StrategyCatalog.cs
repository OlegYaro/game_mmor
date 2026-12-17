using Core.Sim;

namespace Core.Tests.Sim.Strategies;

/// <summary>
/// Every strategy of the design audit with the difficulties it plays (stage 1A, docs/audit/sim_report.md). Step 2 wave 2.8 (STEP2-PLAN.md
/// row 27): fifteen bots are checked — the gauge's two (<see cref="StepTwoGauge.Strategies"/>) and the bots the invariants of the night audit
/// read (<see cref="DesignAuditTests"/>); the exploits and the with/without comparisons play in the night audit as a journal
/// (<see cref="StrategyEntry.Journal"/>), without thresholds of their own. The bots of cut systems and the duplicates went (the branch
/// variants of design, the bots without one element of the ladder for P9, design_nohero, defend_militia).
/// </summary>
internal static class StrategyCatalog
{
    private static readonly Difficulty[] _normal = [Difficulty.Normal];
    private static readonly Difficulty[] _all = [Difficulty.Normal, Difficulty.Hard, Difficulty.Peaceful];
    private static readonly Difficulty[] _normalPeaceful = [Difficulty.Normal, Difficulty.Peaceful];

    private static StrategyEntry Settler(SettlerOptions options, Difficulty[] difficulties, bool journal = false) =>
        new(options.Name, () => new SettlerStrategy(options), difficulties, journal);

    public static IReadOnlyList<StrategyEntry> All { get; } =
    [
        // ------------------------------------------------------------ checked: the gauge and the invariants of the night audit

        new("novice_hints", () => new GuidedStrategy(), _normal),
        Settler(new SettlerOptions
        {
            Name = "design",
            Description = "По задумке MVP: костёр→склад→дом→поля→ратуша→лесопилка/каменотёс→казарма→рудник(+аванпост)→плавильня→кузницы (мечи и луки)→стена/башни→мечники и лучники на башнях→свой набег.",
            Bows = true, // wave 2: the towers of the design need archers, archers need bows (a second forge on bows)
            Blueprints = true, // step 3a (A1-03): a building short of materials goes up as a blueprint
            Amenities = true, // step 3a, wave 3а.3 (A1-09, AX28): the treasury goes to the well, roads, tavern, market, chapel and paving
            BurnsStands = true, // step 3b, wave 3б.9 (A2-17): a found stand is burnt once the army is up to its garrison
            WatchesStands = true, // step 3b, wave 3б.13 (A2-24): a scout of a lodge with room watches a found stand
            TakeWhenEven = true, // step 4, wave 4.13 (A3-21): a camp its card calls even is taken by a campaign instead of the hero's raid
            Infirmary = true, // step 4, wave 4.17 (A3-29): an infirmary in the town

            // Step 3a, wave 3а.5 (A1-27): no ring order — with it the quick gauge repelled 714 ‰ of the raids (857 ‰ when the ring waited for its
            // whole price, 571 ‰ with the towers first) against 1000 ‰ by segments: the ring's blueprints take the wood in order and the
            // town stands open longer (STEP3A-GAUGE.md, «Волна 3а.5»). The bot design_ring plays it in the journal.
        }, _all),
        new("idle", () => new IdleStrategy(), _normal),
        new("hero_solo", () => new HeroSoloStrategy(), _normal),
        Settler(new SettlerOptions
        {
            Name = "max_pop",
            Description = "Только рост: дома, поля, ратуша, лесопилка/каменотёс для ратуши II; без армии, стен и железа.",
            IronChain = false,
            Mine = false,
            Barracks = false,
            Walls = false,
            Raid = false,
        }, _normalPeaceful),
        Settler(new SettlerOptions
        {
            Name = "design_naive",
            Description = "Как design, но ничего не планирует: ремёсла приходят сами (шаг 2, волна 2.3в), фермеров к полям не закрепляет, работников мастерских и рудника ставит кнопкой «+» у здания (с волны 1b «+» берёт только разнорабочего).",
            Naive = true,
            Bows = true,
        }, _normal),
        Settler(new SettlerOptions
        {
            Name = "design_nopost",
            Description = "Как design, но рудник за дальним аванпостом (жила дальше 140 тайлов, вне земли и города), без гарнизона на посту: руду домой раз в сутки везёт повозка аванпоста (шаг 2, волна 2.4б; до неё — конвой с солдатом казармы, SIM-009).",
            MineBeyondTiles = 140,
            Bows = true,
        }, _normal),
        Settler(new SettlerOptions
        {
            Name = "design_edicts",
            Description = "Как design, но вождь держит оба указа включёнными (шаг 2, волна 2.4б): призыв странников и военное положение, пока в казне 150 зол. запаса сверх недели их цены (ниже запаса — выключает), и устраивает пир каждой новой эпохи.",
            Bows = true,
            Edicts = true,
        }, _normal),
        Settler(new SettlerOptions
        {
            Name = "design_call",
            Description = "Как design, но при набеге созывает ополчение (волна 2b вместо «Все к оружию»): треть жителей с вилами у постов, раненые уходят в укрытие.",
            Militia = true,
            Bows = true,
        }, _normal),
        Settler(new SettlerOptions
        {
            Name = "design_ladder",
            Description = "Волна 4b (Г10, 05_progression §6.3): design по новой лестнице — мастерская и машины, разведка следопытами, чертёж катапульты; Орда ждёт целую твердыню.",
            Bows = true,
            Campaign = CampaignTactic.Auto,
            CampaignRam = true,
            Engines = true,
            Ladder = true,
            Scouts = true,
            Guards = 24,
            Archers = 8,
            LevyArmy = true, // step 4, wave 4.5 (A3-22): the army grows out of the levy to the campaign's ceiling
            SiegeDays = ["blockade", "bombard"], // step 4, wave 4.11 (A3-05): a day of blockade, a day of bombardment (with a catapult), then the storm
            StrongholdPlatform = ["siege_trebuchet"], // step 4, wave 4.12 (A3-09): a trebuchet by the field camp before the stronghold
            StrongholdSiegeDays = ["bombard", "bombard"], // and two days of its stones on the towers
            ChiefDuel = true, // step 4, wave 4.14 (A3-33): the duel in the chief's hall from botDuelPermille on
            ReadsAdvice = true, // step 4, wave 4.15 (A3-04): «что взять» — the train the advice names
            Infirmary = true, // step 4, wave 4.17 (A3-29): an infirmary in the town
            BurnsStands = true, // step 3b, wave 3б.9 (A2-17)
            WatchesStands = true, // step 3b, wave 3б.13 (A2-24): its lodge has the scouts design lacks
        }, _all),
        Settler(new SettlerOptions
        {
            Name = "campaign_auto",
            Description = "Как design, но свой набег — поход одним действием (волна 5b-2): «Выступить» и, когда лагерь разбит, «Штурм!»; без лестниц, тарана и микро (07_critic_siege С22).",
            Bows = true,
            Campaign = CampaignTactic.Auto,
            SiegeDays = ["blockade", "bombard"], // step 4, wave 4.11 (A3-05)
            ReadsAdvice = true, // step 4, wave 4.15 (A3-04): «что взять» — the train the advice names
        }, _normal),
        Settler(new SettlerOptions
        {
            Name = "campaign_ladders",
            Description = "Как campaign_auto, но перед штурмом половина мечников похода несёт лестницу к самому слабому участку стены и лезет по ней, остальные штурмуют ворота (06_siege_research §7.3, как assault_ladders).",
            Bows = true,
            Campaign = CampaignTactic.Ladders,
            SiegeDays = ["blockade", "bombard"], // step 4, wave 4.11 (A3-05)
        }, _normal),
        Settler(new SettlerOptions
        {
            Name = "take_auto",
            Description = "«Взять» лагеря (волна 6 «подчинить»; шаг 4, волна 4.13): как campaign_auto, но лагерь не грабит, а берёт и отпускает пленных (заказы соседей вырезаны в шаге 2, волна 2.4а; цель «Замирить край» вырезана в шаге 2, волна 2.5: одна летопись).",
            Bows = true,
            Campaign = CampaignTactic.Auto,
            Take = true,
            Captives = CaptivePolicy.Release,
        }, _normal),
        Settler(new SettlerOptions
        {
            Name = "captives_release",
            Description = "Как captives_keep (design без своего набега), но отпускает каждого пленного после отбитого набега (волна 6: +8 к отношению с орками, а с людьми срабатывает связка).",
            Bows = true,
            Raid = false,
            Captives = CaptivePolicy.Release,
        }, _normal),
        Settler(new SettlerOptions
        {
            Name = "captives_keep",
            Description = "Контроль для captives_release (волна 6): как design, но без своего набега (иначе сожжённые лагери держат отношение с орками на дне) и пленных не трогает.",
            Bows = true,
            Raid = false,
        }, _normal),

        // ------------------------------------------------------------ journal: exploits and comparisons, no thresholds of their own

        new("greedy", () => new GreedyStrategy(), _normalPeaceful, Journal: true),

        // Step 3b, wave 3б.6 (A2-21): captives_release, but the first captive of a repelled raid goes home with a scout behind it (no raid trail first).
        Settler(new SettlerOptions
        {
            Name = "captives_follow",
            Description = "Как captives_release, но по следу набега не ходит: первого пленного держит, пока следопыт свободен, и отпускает его со следопытом следом (волна 3б.6, A2-21: «Отпустить и проследить»); без порогов.",
            Bows = true,
            Raid = false,
            Captives = CaptivePolicy.Follow,
        }, _normal) with { Journal = true },

        // Step 3a, wave 3а.6 (UX-09): the novice who turns the steward to «строить» and otherwise follows the hints; compared with design
        // (STEP3A-GAUGE.md, «Волна 3а.6»).
        new("novice_steward", () => new GuidedStrategy("build"), _normal, Journal: true),

        // Step 3a, the probes of AX43 (STEP3A-GAUGE.md, «Доделки 3а»): what holds the novice's town back. The novice with the steward who
        // also sells his surplus the way design does, and design with the steward on «строить».
        new("novice_trade", () => new GuidedStrategy(sellsSurplus: true), _normal, Journal: true),
        new("novice_steward_trade", () => new GuidedStrategy("build", sellsSurplus: true), _normal, Journal: true),
        Settler(new SettlerOptions
        {
            Name = "design_steward",
            Description = "Проба AX43 (шаг 3а, доделки): design с курсом старосты «строить» — те же решения, что у design, плюс рутина старосты.",
            Bows = true,
            Blueprints = true,
            Amenities = true,
            Steward = "build",
        }, _normal, journal: true),
        new("poi_hunter", () => new PoiHunterStrategy(), _normal, Journal: true),
        new("random", () => new RandomStrategy(), _normal, Journal: true),
        new("spam_house", () => new SpamStrategy("house", village: false), _normal, Journal: true),
        new("spam_field", () => new SpamStrategy("field", village: false), _normal, Journal: true),
        new("spam_storage", () => new SpamStrategy("storage", village: false), _normal, Journal: true),
        new("spam_sawmill", () => new SpamStrategy("sawmill", village: true), _normal, Journal: true),
        new("spam_tower", () => new SpamStrategy("tower", village: true), _normal, Journal: true),
        new("spam_wall", () => new SpamStrategy("wall", village: true), _normal, Journal: true),
        new("spam_guards", () => new SpamStrategy("guards", village: true), _normal, Journal: true),
        Settler(new SettlerOptions
        {
            Name = "ore_trade",
            Description = "Руда/слитки/мечи через торговлю: экономика как design, но без рудника; всё золото — на руду, слитки, мечи и луки у караванов.",
            Mine = false,
            BuyMilitary = true,
            SellAll = true,
        }, _normal, journal: true),
        Settler(new SettlerOptions
        {
            Name = "design_ring",
            Description = "Как design, но кольцо стен ставится одной командой «Кольцо» (шаг 3а, волна 3а.5, A1-27): всё кольцо — один чертёж в очереди; отрезки стены потом только закрывают проёмы.",
            Bows = true,
            Blueprints = true,
            Amenities = true,
            Ring = true,
        }, _normal, journal: true),
        Settler(new SettlerOptions
        {
            Name = "sell_all",
            Description = "Продать всё: экономика design, но каравану уходит всё сверх малого запаса.",
            SellAll = true,
        }, _normal, journal: true),
        Settler(new SettlerOptions
        {
            Name = "no_farms",
            Description = "Без полей: как design, но ни одного поля (еда — только собирательство фермеров).",
            Fields = false,
        }, _normal, journal: true),
        Settler(new SettlerOptions
        {
            Name = "bow_archers",
            Description = "Армия без железа: лесопилка + кузница на луках, лучники; без рудника и плавильни.",
            Mine = false,
            IronChain = false,
            Bows = true,
            Guards = 0,
            Archers = 12,
        }, _normal, journal: true),
        Settler(new SettlerOptions
        {
            Name = "turtle",
            Description = "Чистая оборона: стена, башни, ворота, казарма, лучники (луки) и купленные мечи; без рудника и своего набега.",
            Mine = false,
            IronChain = false,
            Bows = true,
            BuyMilitary = true,
            Raid = false,
            Archers = 12,
        }, _all, journal: true),
        Settler(new SettlerOptions
        {
            Name = "early_raid",
            Description = "Ранний набег: луки и купленные мечи, как только есть 3 бойца — герой ведёт их на ближайший лагерь орков.",
            Mine = false,
            IronChain = false,
            Bows = true,
            BuyMilitary = true,
            Walls = false,
            RaidSoldiers = 3,
            RaidDay = 0,
            WaitForAWeakCamp = false,
            Archers = 12,
        }, _normal, journal: true),
        Settler(new SettlerOptions
        {
            Name = "war_only",
            Description = "Сценарий 6 (03 §16, Б20): только война — ранний поход одним действием, луки и купленные мечи, ни хлеба, таверны, часовни, специалистов и стен; золото уходит на оружие.",
            Mine = false,
            IronChain = false,
            Bows = true,
            BuyMilitary = true,
            SellAll = true,
            Walls = false,
            WarOnly = true,
            Campaign = CampaignTactic.Auto,
            RaidSoldiers = 3,
            RaidDay = 0,
            WaitForAWeakCamp = false,
            Archers = 12,
        }, _normal, journal: true),
        Settler(new SettlerOptions
        {
            Name = "assault_ram",
            Description = "Как design, но перед своим походом строит таран у казармы (волна 5b-1), берёт его с собой и у лагеря шлёт на ворота.",
            Bows = true,
            RaidRam = true,
        }, _normal, journal: true),
        Settler(new SettlerOptions
        {
            Name = "assault_ladders",
            Description = "Как design, но у лагеря половина мечников несёт лестницу к самому слабому участку стены (волна 5b-1), остальные штурмуют как обычно.",
            Bows = true,
            RaidLadders = true,
        }, _normal, journal: true),
        Settler(new SettlerOptions
        {
            Name = "campaign_kite",
            Description = "Как campaign_auto, но «ударить → отойти в лагерь → вылечиться → снова»: при 40 % раненых — в лагерь, обратно на штурм, когда раненых нет, кончилась еда или прошло полдня (07_critic_siege С27).",
            Bows = true,
            Campaign = CampaignTactic.Kite,
        }, _normal, journal: true),
        Settler(new SettlerOptions
        {
            Name = "ladder_engines",
            Description = "Волна 4a (Б13, Б14): как campaign_auto, но поход берёт машины — таран казармы, два мантелета и баллисту осадной мастерской (ратуша II); ждёт их не дольше двух дней. Пара для ladder_no_engines (LadderEnginesScenarioTests).",
            Bows = true,
            Campaign = CampaignTactic.Auto,
            CampaignRam = true,
            Engines = true,
        }, _normal, journal: true),
        Settler(new SettlerOptions
        {
            Name = "ladder_no_engines",
            Description = "Волна 4a (05_progression §6.3): как ladder_engines без нового элемента лестницы: мастерской, мантелетов и баллисты нет, поход идёт с тараном казармы.",
            Bows = true,
            Campaign = CampaignTactic.Auto,
            CampaignRam = true,
        }, _normal, journal: true),
        Settler(new SettlerOptions
        {
            Name = "take_all",
            Description = "Сценарий 15 (итерация 2, Б20; шаг 4, волна 4.13: «Взять всех»): как take_auto, но лагерям ничего не даёт — ни отпущенных пленных, ни аванпостов у лагерей; клан приходит отбить каждый. "
                + "Выступает с 12-го дня: с волны 4a лагерь становится боевым к 20-му дню (очки роста), а боевой лагерь походом не берётся (_blockers W4A4-B3).",
            Bows = true,
            Campaign = CampaignTactic.Auto,
            Take = true,
            RaidDay = 12, // wave 4a (Г6): the camp grows into a warcamp by day 20 (200 growth points at 10 a day), before the old day 20 of the bot
        }, _normal, journal: true),
        Settler(new SettlerOptions
        {
            Name = "design_ransom",
            Description = "Как design, но возвращает каждого пленного за выкуп золотом его фракции (волна 6), если она платит; иначе отпускает.",
            Bows = true,
            Captives = CaptivePolicy.Ransom,
        }, _normal, journal: true),
        Settler(new SettlerOptions
        {
            Name = "design_iron",
            Description = "Как design, но в железном режиме (волна 5b, Q2): падение ратуши без жителей и гибель вождя в бою кончают партию.",
            Bows = true,
            Mode = "hard",
        }, _normal, journal: true),
        Settler(new SettlerOptions
        {
            Name = "defend_delegate",
            Description = "Как design, но оборону города с первой вести отдаёт командиру («Доверить командиру», Б23): посты тревоги, ополчение, если слабее, и стража на прорвавшихся; ни одного приказа в бою.",
            Bows = true,
            DelegateDefence = true,
        }, _normal, journal: true),
        Settler(new SettlerOptions
        {
            Name = "assault_delegate",
            Description = "Как campaign_auto, но у полевого лагеря бой отдаёт командиру («Доверить командиру», Б23): штурм он трубит сам, сломленное войско уводит домой; ни одного приказа в бою.",
            Bows = true,
            Campaign = CampaignTactic.Delegate,
        }, _normal, journal: true),
    ];

    /// <summary>The bots the thresholds read (not the journal's).</summary>
    public static IReadOnlyList<StrategyEntry> Checked { get; } = [.. All.Where(e => !e.Journal)];

    /// <summary>The entries whose names are in <paramref name="names"/> (comma separated; empty: all).</summary>
    public static IReadOnlyList<StrategyEntry> Select(string? names)
    {
        if (string.IsNullOrWhiteSpace(names))
        {
            return All;
        }

        HashSet<string> wanted = [.. names.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];
        return [.. All.Where(e => wanted.Contains(e.Name))];
    }
}
