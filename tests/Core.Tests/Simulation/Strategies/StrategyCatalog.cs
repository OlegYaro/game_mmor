using Core.Sim;

namespace Core.Tests.Sim.Strategies;

/// <summary>Every strategy of the design audit with the difficulties it plays (stage 1A, docs/audit/sim_report.md).</summary>
internal static class StrategyCatalog
{
    private static readonly Difficulty[] _normal = [Difficulty.Normal];
    private static readonly Difficulty[] _all = [Difficulty.Normal, Difficulty.Hard, Difficulty.Peaceful];
    private static readonly Difficulty[] _normalPeaceful = [Difficulty.Normal, Difficulty.Peaceful];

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
            Description = "По задумке MVP: костёр→склад→дом→поля→ратуша→лесопилка/каменотёс→казарма→рудник(+аванпост)→плавильня→кузница→стена/башни→мечники→свой набег.",
        }, _all),
        Settler(new SettlerOptions
        {
            Name = "design_naive",
            Description = "Как design, но работников ставит кнопкой «+» у здания (игра берёт ближайшего свободного жителя, хоть фермера).",
            Naive = true,
        }, _normal),
        Settler(new SettlerOptions
        {
            Name = "design_nohero",
            Description = "Как design, но после костра, склада и дома герой ничего не добывает: вся работа на жителях.",
            HeroWorks = false,
        }, _normalPeaceful),
        Settler(new SettlerOptions
        {
            Name = "design_nopost",
            Description = "Как design, но не ставит солдата в гарнизон аванпоста (как игрок, который не знает, что конвою нужен солдат).",
            PostOutpostSoldier = false,
        }, _normal),
        Settler(new SettlerOptions
        {
            Name = "design_call",
            Description = "Как design, но при набеге зовёт «Все к оружию» (жители с дубинами встают рядом с солдатами).",
            CallToArms = true,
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
