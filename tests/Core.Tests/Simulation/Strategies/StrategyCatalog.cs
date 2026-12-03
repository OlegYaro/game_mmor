using Core.Sim;

namespace Core.Tests.Sim.Strategies;

/// <summary>Every strategy of the design audit with the difficulties it plays (stage 1A, docs/audit/sim_report.md).</summary>
internal static class StrategyCatalog
{
    private static readonly Difficulty[] _normal = [Difficulty.Normal];
    private static readonly Difficulty[] _all = [Difficulty.Normal, Difficulty.Hard, Difficulty.Peaceful];
    private static readonly Difficulty[] _normalPeaceful = [Difficulty.Normal, Difficulty.Peaceful];

    // Wave 4b (Г10): the bot of the new ladder, the base of design_ladder, its charter variants and the bots without one element.
    private static readonly SettlerOptions _ladder = new()
    {
        Name = "design_ladder",
        Description = string.Empty,
        Bows = true,
        Campaign = CampaignTactic.Auto,
        CampaignRam = true,
        Engines = true,
        Ladder = true,
        Charter = "auto",
        Scouts = true,
        Stable = true,
        Tavern = true,
        Guards = 24,
        Archers = 8,
    };

    private static StrategyEntry Settler(SettlerOptions options, Difficulty[] difficulties) =>
        new(options.Name, () => new SettlerStrategy(options), difficulties);

    public static IReadOnlyList<StrategyEntry> All { get; } =
    [
        new("idle", () => new IdleStrategy(), _normal),
        new("trade_only", () => new TradeOnlyStrategy(), _normal),
        new("hero_solo", () => new HeroSoloStrategy(), _normal),
        new("greedy", () => new GreedyStrategy(), _normalPeaceful),
        Settler(new SettlerOptions
        {
            Name = "design",
            Description = "По задумке MVP: костёр→склад→дом→поля→ратуша→лесопилка/каменотёс→казарма→рудник(+аванпост)→плавильня→кузницы (мечи и луки)→стена/башни→мечники и лучники на башнях→свой набег.",
            Bows = true, // wave 2: the towers of the design need archers, archers need bows (a second forge on bows)
        }, _all),
        Settler(new SettlerOptions
        {
            Name = "design_warlord",
            Description = "Как design, но вождь берёт таланты ветки «Полководец», когда она в выборе (волна 5a: нет доминирующего таланта).",
            Bows = true,
            TalentBranch = "warlord",
        }, _normal),
        Settler(new SettlerOptions
        {
            Name = "design_steward",
            Description = "Как design, но вождь берёт таланты ветки «Хозяин», когда она в выборе.",
            Bows = true,
            TalentBranch = "steward",
        }, _normal),
        Settler(new SettlerOptions
        {
            Name = "design_wanderer",
            Description = "Как design, но вождь берёт таланты ветки «Странник», когда она в выборе.",
            Bows = true,
            TalentBranch = "wanderer",
        }, _normal),
        Settler(new SettlerOptions
        {
            Name = "design_edicts",
            Description = "Как design, но вождь объявляет указы, когда они окупаются (волна 5b): призыв странников при пустых домах, праздник в растущем городе, военное положение, пока казарма учит, дозор по вести о набеге; всегда с запасом 150 зол.",
            Bows = true,
            Edicts = true,
        }, _normal),
        Settler(new SettlerOptions
        {
            Name = "assault_ram",
            Description = "Как design, но перед своим походом строит таран у казармы (волна 5b-1), берёт его с собой и у лагеря шлёт на ворота.",
            Bows = true,
            RaidRam = true,
        }, _normal),
        Settler(new SettlerOptions
        {
            Name = "assault_ladders",
            Description = "Как design, но у лагеря половина мечников несёт лестницу к самому слабому участку стены (волна 5b-1), остальные штурмуют как обычно.",
            Bows = true,
            RaidLadders = true,
        }, _normal),
        Settler(new SettlerOptions
        {
            Name = "campaign_auto",
            Description = "Как design, но свой набег — поход одним действием (волна 5b-2): «Выступить» и, когда лагерь разбит, «Штурм!»; без лестниц, тарана и микро (07_critic_siege С22).",
            Bows = true,
            Campaign = CampaignTactic.Auto,
        }, _normal),
        Settler(new SettlerOptions
        {
            Name = "ladder_engines",
            Description = "Волна 4a (Б13, Б14): как campaign_auto, но поход берёт машины — таран казармы, два мантелета и баллисту осадной мастерской (ратуша II); ждёт их не дольше двух дней. Образец для ladder_no_engines (тест правила 1, P9/P10).",
            Bows = true,
            Campaign = CampaignTactic.Auto,
            CampaignRam = true,
            Engines = true,
        }, _normal),
        Settler(new SettlerOptions
        {
            Name = "ladder_no_engines",
            Description = "Волна 4a (P9/P10, 05_progression §6.3): как ladder_engines без нового элемента лестницы: мастерской, мантелетов и баллисты нет, поход идёт с тараном казармы.",
            Bows = true,
            Campaign = CampaignTactic.Auto,
            CampaignRam = true,
        }, _normal),
        Settler(_ladder with
        {
            Name = "design_ladder",
            Description = "Волна 4b (Г10, 05_progression §6.3): design по новой лестнице — мастерская и машины, грамота, разведка следопытами, конюшня и всадники, слухи и ветераны таверны, чертёж катапульты; Орда ждёт целую твердыню.",
        }, _all),
        Settler(_ladder with
        {
            Name = "design_bastion",
            Description = "Как design_ladder с грамотой «Крепкие стены» (P11: грамоты не доминируют).",
            Charter = "sturdy_walls",
        }, _normal),
        Settler(_ladder with
        {
            Name = "design_raider",
            Description = "Как design_ladder с грамотой «Вольные дружины» (P11: грамоты не доминируют).",
            Charter = "free_companies",
        }, _normal),
        Settler(_ladder with
        {
            Name = "ladder_no_machines",
            Description = "Тест правила 1 (P9/P10): как design_ladder без машин — ни мастерской, ни мантелетов, баллисты и катапульты; поход идёт с тараном казармы.",
            Engines = false,
        }, _normal),
        Settler(_ladder with
        {
            Name = "ladder_no_stable",
            Description = "Тест правила 1 (P9/P10): как design_ladder без конюшни и всадников.",
            Stable = false,
        }, _normal),
        Settler(_ladder with
        {
            Name = "ladder_no_scouts",
            Description = "Тест правила 1 (P9/P10): как design_ladder без хижины следопытов (разведка только глазами героя).",
            Scouts = false,
        }, _normal),
        Settler(_ladder with
        {
            Name = "ladder_no_tavern",
            Description = "Тест правила 1 (P9/P10): как design_ladder без слухов и ветеранов таверны (таверна как жильё остаётся).",
            Tavern = false,
        }, _normal),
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
            UseSpecialists = false,
            WarOnly = true,
            Campaign = CampaignTactic.Auto,
            RaidSoldiers = 3,
            RaidDay = 0,
            WaitForAWeakCamp = false,
            Archers = 12,
        }, _normal),
        Settler(new SettlerOptions
        {
            Name = "campaign_ladders",
            Description = "Как campaign_auto, но перед штурмом половина мечников похода несёт лестницу к самому слабому участку стены и лезет по ней, остальные штурмуют ворота (06_siege_research §7.3, как assault_ladders).",
            Bows = true,
            Campaign = CampaignTactic.Ladders,
        }, _normal),
        Settler(new SettlerOptions
        {
            Name = "campaign_kite",
            Description = "Как campaign_auto, но «ударить → отойти в лагерь → вылечиться → снова»: при 40 % раненых — в лагерь, обратно на штурм, когда раненых нет, кончилась еда или прошло полдня (07_critic_siege С27).",
            Bows = true,
            Campaign = CampaignTactic.Kite,
        }, _normal),
        Settler(new SettlerOptions
        {
            Name = "subjugate_auto",
            Description = "Цель «Замирить край» (волна 6): как campaign_auto, но лагерь не грабит, а подчиняет; сдаёт заказы соседей-людей, чтобы держать отношения от 50, и отпускает пленных.",
            Bows = true,
            Campaign = CampaignTactic.Auto,
            Subjugate = true,
            Goal = "pacify_realm",
            DeliverOrders = true,
            Captives = CaptivePolicy.Release,
        }, _normal),
        Settler(new SettlerOptions
        {
            Name = "subjugate_all",
            Description = "Сценарий 15 (итерация 2, Б20): как subjugate_auto, но лагеря не держит — ни заказов соседей, ни отпущенных пленных, ни аванпостов у лагерей; дань без удержания гаснет. "
                + "Выступает с 12-го дня: с волны 4a лагерь становится боевым к 20-му дню (очки роста), а боевой лагерь походом не берётся (_blockers W4A4-B3).",
            Bows = true,
            Campaign = CampaignTactic.Auto,
            Subjugate = true,
            Goal = "pacify_realm",
            RaidDay = 12, // wave 4a (Г6): the camp grows into a warcamp by day 20 (200 growth points at 10 a day), before the old day 20 of the bot
        }, _normal),
        Settler(new SettlerOptions
        {
            Name = "orders_helper",
            Description = "Как design, но отдаёт товар по каждому заказу соседей-людей, пока он есть на главном складе (волна 6).",
            Bows = true,
            DeliverOrders = true,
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
        Settler(new SettlerOptions
        {
            Name = "design_ransom",
            Description = "Как design, но возвращает каждого пленного за выкуп золотом его фракции (волна 6), если она платит; иначе отпускает.",
            Bows = true,
            Captives = CaptivePolicy.Ransom,
        }, _normal),
        Settler(new SettlerOptions
        {
            Name = "design_iron",
            Description = "Как design, но в железном режиме (волна 5b, Q2): падение ратуши без жителей и гибель вождя в бою кончают партию.",
            Bows = true,
            Mode = "hard",
        }, _normal),
        Settler(new SettlerOptions
        {
            Name = "design_naive",
            Description = "Как design, но профессии не планирует: «хочу» по трети жителей на лесорубов, фермеров и каменщиков (как прежний автошаблон), работников мастерских и рудника ставит кнопкой «+» у здания (с волны 1b «+» берёт только разнорабочего).",
            Naive = true,
            Bows = true,
        }, _normal),
        Settler(new SettlerOptions
        {
            Name = "design_nohero",
            Description = "Как design, но после костра, склада и дома герой ничего не добывает: вся работа на жителях.",
            HeroWorks = false,
            Bows = true,
        }, _normalPeaceful),
        Settler(new SettlerOptions
        {
            Name = "design_nopost",
            Description = "Как design, но рудник за аванпостом (жила дальше 140 тайлов, вне земли и города) и без своего гарнизона на посту: с волны 4 конвой ведёт солдат казармы (SIM-009).",
            PostOutpostSoldier = false,
            MineBeyondTiles = 140,
            Bows = true,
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
            Name = "design_arms",
            Description = "Как design, но при набеге зовёт скрытое «Все к оружию» (все жители с дубинами у постов): для сравнения с ополчением (SIM-011).",
            CallToArms = true,
            Bows = true,
        }, _normal),
        Settler(new SettlerOptions
        {
            Name = "defend_militia",
            Description = "Оборона ополчением: как design, но вдвое меньше солдат (5 мечников, 2 лучника) и ополчение по каждой вести о набеге.",
            MilitiaAtWarning = true,
            Bows = true,
            Guards = 5,
            Archers = 2,
        }, _normal),
        Settler(new SettlerOptions
        {
            Name = "defend_delegate",
            Description = "Как design, но оборону города с первой вести отдаёт командиру («Доверить командиру», Б23): посты тревоги, ополчение, если слабее, и стража на прорвавшихся; ни одного приказа в бою.",
            Bows = true,
            DelegateDefence = true,
        }, _normal),
        Settler(new SettlerOptions
        {
            Name = "assault_delegate",
            Description = "Как campaign_auto, но у полевого лагеря бой отдаёт командиру («Доверить командиру», Б23): штурм он трубит сам, сломленное войско уводит домой; ни одного приказа в бою.",
            Bows = true,
            Campaign = CampaignTactic.Delegate,
        }, _normal),
        new("spam_house", () => new SpamStrategy("house", village: false), _normal),
        new("spam_field", () => new SpamStrategy("field", village: false), _normal),
        new("spam_storage", () => new SpamStrategy("storage", village: false), _normal),
        new("spam_sawmill", () => new SpamStrategy("sawmill", village: true), _normal),
        new("spam_tower", () => new SpamStrategy("tower", village: true), _normal),
        new("spam_wall", () => new SpamStrategy("wall", village: true), _normal),
        new("spam_guards", () => new SpamStrategy("guards", village: true), _normal),
        new("random", () => new RandomStrategy(), _normal),
        Settler(new SettlerOptions
        {
            Name = "ore_trade",
            Description = "Руда/слитки/мечи через торговлю: экономика как design, но без рудника; всё золото — на руду, слитки, мечи и луки у караванов.",
            Mine = false,
            BuyMilitary = true,
            SellAll = true,
        }, _normal),
        Settler(new SettlerOptions
        {
            Name = "bow_archers",
            Description = "Армия без железа: лесопилка + кузница на луках, лучники; без рудника и плавильни.",
            Mine = false,
            IronChain = false,
            Bows = true,
            Guards = 0,
            Archers = 12,
        }, _normal),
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
        }, _all),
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
        }, _normal),
        Settler(new SettlerOptions
        {
            Name = "sell_all",
            Description = "Продать всё: экономика design, но каравану уходит всё сверх малого запаса.",
            SellAll = true,
        }, _normal),
        Settler(new SettlerOptions
        {
            Name = "market_seller",
            Description = "Рынок города: design + раз в 2 дня герой ходит на рынок ближайшего города людей продавать всё (рынок пополняется каждый день).",
            SellAll = true,
            MarketTrips = true,
        }, _normal),
        Settler(new SettlerOptions
        {
            Name = "no_farms",
            Description = "Без полей: как design, но ни одного поля (еда — только собирательство фермеров).",
            Fields = false,
        }, _normal),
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
            Name = "specialists",
            Description = "Специалисты: design + нанимает каждого специалиста каравана (лекарь, кузнец, бронник).",
            HireSpecialists = true,
        }, _normal),
        new("novice_hints", () => new GuidedStrategy(), _normal),
        new("arbitrage", () => new ArbitrageStrategy(), _normal),
        new("poi_hunter", () => new PoiHunterStrategy(), _normal),
    ];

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
