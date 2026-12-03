using Core.Buildings;
using Core.Content;
using Core.Entities;

namespace Core.Tests.Sim.Strategies;

/// <summary>Strategy 1: the hero stands; nothing is ever ordered.</summary>
internal sealed class IdleStrategy : StrategyBase
{
    public override string Name => "idle";

    public override string Description => "Ничего не делать: герой стоит, ни одной команды.";

    protected override void Decide(BotContext bot)
    {
    }
}

/// <summary>
/// What a settler strategy does (<see cref="SettlerStrategy"/>): the switches turn parts of the designed path off or on,
/// so one engine plays the design and the scenarios that look for shortcuts.
/// </summary>
internal sealed record SettlerOptions
{
    public required string Name { get; init; }

    public required string Description { get; init; }

    /// <summary>
    /// Workers of the workshops and the mine by the building's "+" (wave 1b: it takes a free laborer only) and the wants a third
    /// each (the old automatic pattern) instead of planned trades.
    /// </summary>
    public bool Naive { get; init; }

    /// <summary>The hero gathers after the founding (false: only the campfire, storage and first house by hand).</summary>
    public bool HeroWorks { get; init; } = true;

    /// <summary>"Everyone to arms" once raiders are on the map (hidden since wave 1a; kept for the replays and the comparison).</summary>
    public bool CallToArms { get; init; }

    /// <summary>Wave 2b: calls the militia (<see cref="Core.Sim.CallMilitiaCommand"/>) once raiders are on the map.</summary>
    public bool Militia { get; init; }

    /// <summary>Wave 2b: calls the militia as soon as a raid is announced (the alarm of the warning), not only once it is on the map.</summary>
    public bool MilitiaAtWarning { get; init; }

    /// <summary>Iteration 2 (Б23): gives the city's defence to its commander («Доверить командиру») as soon as its battle opens.</summary>
    public bool DelegateDefence { get; init; }

    public bool Fields { get; init; } = true;

    /// <summary>Sawmill and stonecutter (lumber and blocks).</summary>
    public bool Workshops { get; init; } = true;

    public bool Mine { get; init; } = true;

    /// <summary>Posts a soldier into the outpost's garrison (wave 4: without one a soldier of the barracks escorts the convoy).</summary>
    public bool PostOutpostSoldier { get; init; } = true;

    /// <summary>
    /// Wave 4 (SIM-009): the mine goes on the nearest vein farther than this many tiles from the center (0: the nearest vein), so
    /// it stays behind an outpost even once the town's land has grown.
    /// </summary>
    public int MineBeyondTiles { get; init; }

    /// <summary>
    /// Wave 4 (ECO-039, ECO-040): hires a smith and a healer when a partner offers them and the gold is there, puts the smith at
    /// the first forge and raises that forge to its second level.
    /// </summary>
    public bool UseSpecialists { get; init; } = true;

    /// <summary>Smelter and forge on swords.</summary>
    public bool IronChain { get; init; } = true;

    /// <summary>A forge on bows (lumber from the sawmill), for archers.</summary>
    public bool Bows { get; init; }

    public bool Barracks { get; init; } = true;

    public bool Walls { get; init; } = true;

    /// <summary>Buys ore, ingots, swords and bows at every partner with the gold there is.</summary>
    public bool BuyMilitary { get; init; }

    /// <summary>Sells everything above a small reserve (else only the surplus of wood and stone).</summary>
    public bool SellAll { get; init; }

    /// <summary>Hires every specialist a partner offers.</summary>
    public bool HireSpecialists { get; init; }

    /// <summary>Walks to the nearest human town's market every <see cref="MarketEveryDays"/> days to sell.</summary>
    public bool MarketTrips { get; init; }

    public int MarketEveryDays { get; init; } = 2;

    public bool Raid { get; init; } = true;

    /// <summary>Soldiers before the own raid sets out.</summary>
    public int RaidSoldiers { get; init; } = 6;

    /// <summary>Earliest day of the own raid.</summary>
    public int RaidDay { get; init; } = 20;

    /// <summary>Wave 2: the own raid waits until the soldiers outnumber the nearest camp's garrison («ослабить, потом штурм»).</summary>
    public bool WaitForAWeakCamp { get; init; } = true;

    /// <summary>Most swordsmen and archers kept.</summary>
    public int Guards { get; init; } = 10;

    public int Archers { get; init; } = 4;

    /// <summary>Wave 5a: the talent branch the chief prefers (null: the first talent offered).</summary>
    public string? TalentBranch { get; init; }

    /// <summary>Wave 5a (AP11): the smith forges the gear of every blueprint found, once the ingots and gold are spare.</summary>
    public bool ForgeGear { get; init; } = true;

    /// <summary>
    /// Wave 5b (the goal «conquer the orcs»): after a raid is done, another sets out once the soldiers are home a day and the
    /// nearest camp still stands — the plundered camp is destroyed by the next one, then the next camp.
    /// </summary>
    public bool RaidAgain { get; init; } = true;

    /// <summary>Wave 5b-1: the own raid takes a ram built at the barracks and storms the camp's gate with it.</summary>
    public bool RaidRam { get; init; }

    /// <summary>Wave 5b-1: at the camp half the raid's swordsmen carry a ladder to the weakest stretch of wall.</summary>
    public bool RaidLadders { get; init; }

    /// <summary>Wave 5b-2: the own raid is a campaign «одним действием», stormed the tactic's way (none: the raid of slice C6).</summary>
    public CampaignTactic Campaign { get; init; }

    /// <summary>Wave 4a (Б13): the campaign takes the barracks' ram, built before it sets out (a day or two of waiting at most).</summary>
    public bool CampaignRam { get; init; }

    /// <summary>
    /// Wave 4a (Б13, Б14, 05_progression §6.3): the new engines of the town — a siege workshop (the town hall II) that builds the campaign's
    /// two mantlets and a ballista, which the campaign takes along with the ram. Without it (<c>ladder_no_engines</c>) the campaign has
    /// the ram only.
    /// </summary>
    public bool Engines { get; init; }

    /// <summary>
    /// Wave 4b (Г10, 05_progression §6.3): the new middle line of the ladder — the bot works its chain of goals in order (the charter, the
    /// scouts, the stable, the tavern's purchases, the catapult's blueprint) and leaves the stronghold of the orcs for the Great Horde
    /// (<see cref="StrategyBase.SparesStronghold"/>). Each part has its own switch, so <c>ladder_no_X</c> is the same bot without one.
    /// </summary>
    public bool Ladder { get; init; }

    /// <summary>Wave 4b (Г2): the id of the charter the town hall takes as soon as the town comes («auto»: the first of the data; null: none).</summary>
    public string? Charter { get; init; }

    /// <summary>Wave 4b (Г3): a scout lodge, and its scouts sent to the nearest known camp whenever the report is missing or old.</summary>
    public bool Scouts { get; init; }

    /// <summary>Wave 4b (Г5): a stable, and its riders trained from the swordsmen while the gold is spare.</summary>
    public bool Stable { get; init; }

    /// <summary>Wave 4b (Г4): the tavern's rumours (while ruins stay unknown) and veterans, while the gold keeps a reserve.</summary>
    public bool Tavern { get; init; }

    /// <summary>Wave 4b (Г10, <c>war_only</c>): the bot builds nothing for the economy beyond what the war needs (no bread, tavern, chapel or specialists).</summary>
    public bool WarOnly { get; init; }

    /// <summary>Wave 5b (К28): the chief proclaims decrees when they pay (see <see cref="SettlerStrategy"/>).</summary>
    public bool Edicts { get; init; }

    /// <summary>Wave 5b (Q2): the party's mode chosen on the first decision (null: the default, soft).</summary>
    public string? Mode { get; init; }

    /// <summary>Wave 6: the party's goal chosen on the first decision (null: the default, «conquer the orcs»).</summary>
    public string? Goal { get; init; }

    /// <summary>
    /// Wave 6: the campaign subjugates the camp (the third aim, <c>subjugate</c>) instead of plundering and burning it; the camps that
    /// already pay tribute are no target, so each campaign goes for the next free one.
    /// </summary>
    public bool Subjugate { get; init; }

    /// <summary>Wave 6: hands over the goods a good neighbour's order asks for whenever the main storages hold them.</summary>
    public bool DeliverOrders { get; init; }

    /// <summary>Wave 6: what happens to the captives of a repelled raid (kept until they are let go by themselves, by default).</summary>
    public CaptivePolicy Captives { get; init; }
}

/// <summary>What a bot does with the captives of the raids it repelled (wave 6, К18).</summary>
internal enum CaptivePolicy
{
    /// <summary>Nothing: they eat until the hold runs out and go home without a bonus.</summary>
    Keep,

    /// <summary>Sets every captive free at once (+8 with the faction, fading).</summary>
    Release,

    /// <summary>Hands every captive back for a ransom of the faction's gold whenever it can pay (else sets it free).</summary>
    Ransom,
}

/// <summary>
/// The settler bot (strategy 4, "by design", and the scenarios built on it): camp by hand (campfire, storage, house),
/// residents come and take the auto professions, fields for the farmers, houses ahead of the newcomers, the town hall at 4
/// residents (village), sawmill and stonecutter, barracks, then at 8 residents the iron chain (mine on the nearest vein, an
/// outpost first when it lies outside, smelter, forge on swords), a wall ring with corner towers and a gate at 10, swordsmen
/// as the swords come, archers up the towers, the town hall II at 16; professions by the residents window (farmers for
/// food, miners and craftsmen for the finished buildings, the rest lumberjacks); the surplus of wood and stone goes to the
/// caravans; once enough soldiers stand the hero leads them on the nearest orc camp (plunder, then destroy). The hero chops
/// wood or quarries stone up to a stock cap whenever it has nothing else to do. <see cref="SettlerOptions"/> switch parts.
/// </summary>
internal sealed partial class SettlerStrategy(SettlerOptions options) : StrategyBase
{
    // Wave 5a: the boards and blocks kept unsold cover the castle (the town hall III: 120 boards, 60 blocks).
    private static readonly Dictionary<string, int> _keepSurplus = new(StringComparer.Ordinal)
    {
        ["wood"] = 300, ["stone"] = 150, ["lumber"] = 140, ["stone_block"] = 80, ["ore"] = 100000, ["ingot"] = 100000, ["sword"] = 100000,
        ["bow"] = 100000, ["berries"] = 100000, ["vegetable"] = 100000, ["bread"] = 100000, ["wheat"] = 100000, ["flour"] = 100000,
    };

    private static readonly string[] _militaryGoods = ["sword", "bow", "ingot", "ore"];

    // The trades the wants share out, and the laborers (craftsmen, soldiers and specialists are placed by their buildings).
    private static readonly string[] _ordinary = ["lumberjack", "farmer", "stonemason", "miner", "builder"];

    private readonly SettlerOptions _o = options;
    private bool _founded;
    private long _lastMarketDay = -100;
    private int _ladderCampaigns;
    private int _strongholdTries;

    public override string Name => _o.Name;

    public override string Description => _o.Description;

    protected override string? TalentBranch => _o.TalentBranch;

    // Concept rework step 1 (Р5): the settlers press «Пойти по следу» in the letter of a raid's end.
    protected override bool FollowsTracks => true;

    protected override void Decide(BotContext bot)
    {
        if (_o.Mode is { } mode && bot.Tick == 0)
        {
            bot.Enqueue(new Core.Sim.ChooseModeCommand(mode)); // wave 5b: the iron mode is chosen at the start
        }

        if (_o.Goal is { } goal && bot.Tick == 0)
        {
            bot.Enqueue(new Core.Sim.ChooseGoalCommand(goal)); // wave 6: «Замирить край» is chosen before its first milestone
        }

        if (_o.ForgeGear)
        {
            ForgeGear(bot);
        }

        if (_o.Edicts)
        {
            ProclaimEdicts(bot);
        }

        if (!FoundCamp(bot) || (bot.Count("house") == 0 && !_founded))
        {
            if (bot.HasCenter && bot.Count("storage") > 0)
            {
                bot.TryPlace("house", 3, 30);
                Grind(bot, "wood", 30);
            }

            return;
        }

        _founded = true;

        // Wave 5a: the next center waits for the chief's fame: the hero goes exploring (chests and ruins) before anything else.
        if (WaitsForFame(bot))
        {
            SeekFame(bot);
        }

        HandInFood(bot);
        if (_o.Fields)
        {
            KeepFood(bot, heroForages: _o.HeroWorks);
        }

        KeepHousing(bot, spare: 2);
        KeepTownHall(bot);
        KeepStorage(bot);
        if (_o.CallToArms)
        {
            CallToArmsOnRaid(bot);
        }

        if (_o.Militia || _o.MilitiaAtWarning)
        {
            CallMilitiaOnRaid(bot, atWarning: _o.MilitiaAtWarning);
        }

        if (_o.DelegateDefence)
        {
            DelegateDefence(bot);
        }

        bot.Plans = !_o.Naive;
        int workshops = ActiveCount(bot, "sawmill", "stonecutter", "smelter", "forge");
        int miners = ActiveCount(bot, "mine") * 2;
        if (!_o.Naive)
        {
            // Wave 3: the farmers the food needs: everyone's meal and a newcomer's (soldiers eat more), times 1.4 for the winter
            // without harvest and the walks (a farmer brings 24 a day at base speed); while the settlement is small, just the meal.
            long meal = bot.FoodNeed + bot.Content.Economy.FoodPerResidentPerDay;
            int farmers = !_o.Fields || bot.Count("field") == 0 ? 1
                : Math.Max(1, (int)(((bot.Population < 6 ? meal : meal * 14 / 10) + 23) / 24));

            // Wave 1b: the wants of the residents window. A planning player keeps a small pool of laborers (they build, unload
            // and help on the fields) and puts the rest of the gatherers on wood and stone (the holds: KeepHolds).
            int gatherers = _ordinary.Sum(bot.CountProfession);
            int pool = Math.Max(2, bot.Population / 10);
            int rest = Math.Max(2, gatherers - farmers - miners - pool);
            int lumberjacks = Math.Max(1, _o.HeroWorks ? rest * 3 / 5 : rest * 2 / 3);
            int stonemasons = Math.Max(1, rest - lumberjacks);
            KeepProfessions(bot, farmers, stonemasons, miners, workshops, lumberjacks);

            // Wave 3 (AL9): past the camp the harvest decides the newcomers; a planning player frees a craftsman for the fields
            // when the farmers lag and nobody is free (the least needed workshop first), and for the forest or the quarry when
            // wood or stone ran out.
            bool woodShort = bot.CountProfession("lumberjack") < lumberjacks && bot.Stored("wood") < 50;
            bool stoneShort = bot.CountProfession("stonemason") < stonemasons && bot.Stored("stone") < 30;
            if ((bot.CountProfession("farmer") < farmers || woodShort || stoneShort) && bot.CountProfession("builder") == 0)
            {
                foreach (string shop in new[] { "stonecutter", "sawmill", "smelter", "mill", "forge" })
                {
                    if (bot.Own(shop).FirstOrDefault(w => bot.Crew(w) > 0) is { } w && w != EntityId.None && bot.Unstaff(w))
                    {
                        break;
                    }
                }
            }
        }
        else
        {
            KeepNaiveWants(bot);
        }

        SparesStronghold = _o.Ladder;
        if (bot.Era.Order >= 2)
        {
            Village(bot);
            if (_o.Ladder)
            {
                Ladder(bot);
            }
        }

        Trade(bot);

        if (_o.DeliverOrders)
        {
            DeliverOrders(bot);
        }

        if (_o.Captives != CaptivePolicy.Keep)
        {
            HandleCaptives(bot, _o.Captives);
        }

        // Wave 5b: another raid once the last is a day home and a camp still stands (the plundered one is destroyed next).
        if (_o.Raid && _o.RaidAgain && RaidState == RaidStage.Done && RaidDoneTick >= 0 && bot.Tick - RaidDoneTick >= bot.TicksPerDay
            && TryNearestCamp(bot, SparesStronghold, out _))
        {
            ResetRaid();
        }

        bool raiding = RaidState is not RaidStage.None and not RaidStage.Done;
        // Wave 4b: a declared Horde keeps the army at home — a campaign out of the town is a town without its soldiers when 80 orcs come.
        bool hordeComing = _o.Ladder && Core.Factions.HordeRules.Stage(bot.Sim) is Core.Factions.HordeStage.Declared or Core.Factions.HordeStage.Marching;
        if (_o.Raid && (raiding || (RaidState == RaidStage.None && bot.Day >= _o.RaidDay && bot.Soldiers() >= _o.RaidSoldiers && !bot.AlarmOn
            && !hordeComing && CampWeakEnough(bot))))
        {
            if (_o.Campaign == CampaignTactic.None)
            {
                RunRaid(bot, ram: _o.RaidRam, ladders: _o.RaidLadders);
            }
            else if (RaidState != RaidStage.None || !_o.CampaignRam
                || PrepareEngines(bot, rams: 1, mantlets: _o.Engines ? 2 : 0, ballistas: _o.Engines ? 1 : 0, catapults: _o.Engines && _o.Ladder ? 1 : 0))
            {
                bool starting = RaidState == RaidStage.None;
                RunCampaign(bot, _o.Campaign, _o.Subjugate);
                if (starting && RaidState == RaidStage.Marching)
                {
                    _ladderCampaigns++;
                    _strongholdTries += Core.Factions.HordeRules.IsBeaten(bot.Sim) ? 1 : 0;
                }
            }

            raiding = RaidState is not RaidStage.None and not RaidStage.Done;
        }

        if (!raiding && _o.MarketTrips && (OnTownTrip || bot.Day - _lastMarketDay >= _o.MarketEveryDays))
        {
            _lastMarketDay = bot.Day;
            VisitTown(bot, SellAtMarket);
            return;
        }

        if (!_o.Naive)
        {
            KeepHolds(bot);
        }

        if (!raiding && _o.HeroWorks && RingGap is { } gap && !bot.AlarmOn && bot.Task is HeroTaskKind.None or HeroTaskKind.Gather
            && bot.Food >= bot.FoodNeed * 2 && !bot.ShortItems.Contains("wood"))
        {
            bot.Clear(gap.X, gap.Y); // wave 2: the gaps of the wall ring are where the raiders walk in
        }
        else if (!raiding && _o.HeroWorks)
        {
            GrindNeed(bot);
        }
    }

    // Wave 5b (К28): a player who uses the decrees: the call of the wanderers while houses stand empty and the gold is spare, the
    // feast while the town grows (the building speed and a pull on newcomers), martial law while the barracks drill and no tax is
    // needed, the watch when a raid is announced. Each only when its price leaves a reserve of 150 gold (the soldiers' pay).
    private static void ProclaimEdicts(BotContext bot)
    {
        bool Ready(string id) => Core.Heroes.EdictRules.Check(bot.Sim, id) == Core.Heroes.EdictRefusal.None
            && bot.Gold >= (bot.Content.Chief.EdictOf(id)?.Gold ?? 0) + 150;

        bool announced = bot.World.Factions.Parties.Any(p => p.Target == Core.Buildings.Building.PlayerSettlement
            && p.State is Core.Factions.PartyState.Marching or Core.Factions.PartyState.Engaged);
        if (announced && Ready("watch"))
        {
            bot.Enqueue(new Core.Sim.IssueEdictCommand("watch"));
        }
        else if (bot.FreePlaces >= 3 && Ready("call_wanderers"))
        {
            bot.Enqueue(new Core.Sim.IssueEdictCommand("call_wanderers"));
        }
        else if (bot.Population >= 10 && Ready("feast"))
        {
            bot.Enqueue(new Core.Sim.IssueEdictCommand("feast"));
        }
        else if (bot.Count("barracks") > 0 && bot.Soldiers() > 0 && bot.Soldiers() < 6 && Ready("martial_law"))
        {
            bot.Enqueue(new Core.Sim.IssueEdictCommand("martial_law"));
        }
    }

    // Wave 2 (03_plan §D п. 4, К17, «сначала ослабить, потом штурм»): the design's own raid waits until its soldiers outnumber
    // the camp's garrison (30 points an orc), which beaten raids bring down; the early raid of «early_raid» does not wait.
    // Wave 5b-2: a campaign counts the fighters it would take (the archers of the towers stay home), and a camp standing on the map is
    // judged by the garrison the player sees there, not by the points left in its record (AS1: after a plunder the camp stayed on the map
    // with a whole garrison, its record said «weak», and the bot stormed it again and again).
    // Night 25.11 (_blockers «Night 25.11: subjugate/ladder»): the siege engines of the campaign (wave 4a: they are among its default fighters)
    // are no soldiers that outnumber the garrison — counted as 30 points each, the ram, mantlets and ballista home from a campaign sent
    // ladder_engines on 6 campaigns on seed 4004 where ladder_no_engines with the same soldiers made 1 (P10 measured the bot's eagerness).
    private bool CampWeakEnough(BotContext bot)
    {
        if (!_o.WaitForAWeakCamp || !TryNearestCamp(bot, SparesStronghold, out Core.Factions.SettlementRecord camp))
        {
            return true;
        }

        int fighters = _o.Campaign == CampaignTactic.None ? bot.Soldiers()
            : Core.Raids.CampaignRules.DefaultFighters(bot.Sim).Count(f => !Core.Siege.SiegeWorks.IsEngine(bot.Sim, f));
        long garrison = camp.State == Core.Factions.SettlementState.Active
            ? Core.Factions.SettlementMaterializer.GarrisonOf(bot.Sim, bot.World, camp).Sum(f => (long)bot.Content.Get<UnitDef>(bot.World.Combatants.Get(f).Unit).Power)
            : camp.Garrison;
        return garrison <= fighters * (LadderWantsTwiceTheCamp(bot, camp) ? 15L : 30L);
    }

    // Wave 5 (5-F2, _blockers W5F2-B2): on 1024 the ladder's campaigns after the first took nothing and cost 8–11 residents each (47 in 6
    // campaigns on seed 3003, none taken). After its first campaign (the town era's new kinds, P8) the ladder bot sets out again only with
    // twice the camp's strength, or against the stronghold a beaten Horde left weak (HordeRules: weakenPermille for weakenDays) — the final:
    // two tries, and a third that burns the stronghold the second plundered (seed 1001 took it so, in three campaigns).
    private bool LadderWantsTwiceTheCamp(BotContext bot, Core.Factions.SettlementRecord camp)
    {
        Core.Factions.HordeState horde = bot.World.Factions.Horde;
        bool weakStronghold = horde.Stage == Core.Factions.HordeStage.Beaten && camp.Id == horde.Stronghold && bot.Tick < horde.WeakUntilTick
            && (_strongholdTries < 2 || camp.State == Core.Factions.SettlementState.Plundered);
        return _o.Ladder && _ladderCampaigns > 0 && !weakStronghold;
    }

    // Wave 1b, the storage window's "hold N": twice the trade reserve, so the surplus goes to the caravans (gold for weapons).
    private static void KeepHolds(BotContext bot)
    {
        bot.SetHold("wood", _keepSurplus["wood"] * 2);
        bot.SetHold("stone", _keepSurplus["stone"] * 2);
    }

    private void Village(BotContext bot)
    {
        bool naive = _o.Naive;
        if (_o.Workshops || _o.Bows)
        {
            Ensure(bot, "sawmill");
            RunWorkshops(bot, "sawmill");
        }

        if (_o.Workshops)
        {
            Ensure(bot, "stonecutter");
            RunWorkshops(bot, "stonecutter");
        }

        if (_o.Barracks)
        {
            Ensure(bot, "barracks");

            // Wave 3: a town whose raids outgrow the six places of the barracks pays for the second level (12 places, 150 gold) —
            // the gold has somewhere to go and the garrison grows with the town (100 days: 7–11 raiders against 6 soldiers).
            // Wave 4b: the ladder's army (riders, veterans, machines' crews) outgrows the six places early; a second level at 28 residents.
            if (bot.Population >= (_o.Ladder ? 28 : 50) && bot.Gold >= (_o.Ladder ? 250 : 400) && bot.Soldiers() >= 6)
            {
                foreach (EntityId barracks in bot.Own("barracks"))
                {
                    if (BotQueries.IsActive(bot, barracks) && bot.World.Buildings.Get(barracks).Level == 1 && bot.Upgrade(barracks))
                    {
                        break;
                    }
                }
            }
        }

        if (bot.Population >= 8)
        {
            if (_o.Mine)
            {
                KeepMine(bot, staff: naive, postSoldier: _o.PostOutpostSoldier, beyond: _o.MineBeyondTiles);
            }

            if (_o.IronChain)
            {
                Ensure(bot, "smelter");
                RunWorkshops(bot, "smelter");
            }

            if (_o.IronChain || _o.Bows)
            {
                Ensure(bot, "forge", _o.IronChain && _o.Bows ? 2 : 1);
                List<EntityId> forges = bot.Own("forge");
                for (int i = 0; i < forges.Count; i++)
                {
                    if (BotQueries.IsActive(bot, forges[i]))
                    {
                        bot.Staff(forges[i], 1);

                        // A bow first when an outpost waits for a soldier and no sword is there (its convoy needs one).
                        bool bowForOutpost = i == 0 && OutpostNeedsSoldier && bot.Stored("sword") == 0 && bot.Stored("bow") == 0;
                        if (_o.IronChain && _o.Bows && i == 1 && !bowForOutpost)
                        {
                            // Wave 2: the second forge of the design makes the bows its archers lack, not the whole lumber.
                            int archers = Math.Min(_o.Archers, Math.Max(2, bot.Population / 6));
                            bot.KeepWorkshopUpTo(forges[i], "recipe_bow", archers - bot.CountProfession("archer") - bot.Stored("bow"));
                        }
                        else if (!bowForOutpost && _o.Bows && !_o.IronChain)
                        {
                            // Wave 3: a bow-only army makes the bows its archers lack (boards are arrows too, К10), not the whole lumber.
                            int archers = Math.Min(_o.Archers, Math.Max(2, bot.Population / 6));
                            bot.KeepWorkshopUpTo(forges[i], "recipe_bow", archers - bot.CountProfession("archer") - bot.Stored("bow") + 1);
                        }
                        else
                        {
                            bot.KeepWorkshop(forges[i], bowForOutpost || (_o.Bows && (!_o.IronChain || i == 1)) ? "recipe_bow" : "recipe_sword");
                        }
                    }
                }
            }
        }

        if (_o.UseSpecialists)
        {
            KeepSmith(bot);
        }

        // Wave 3 (V3 = A): bread for the winter (it keeps and feeds twice), a tavern and later a chapel for the newcomers (gold).
        if (_o.Fields && bot.Population >= 10 && !_o.WarOnly)
        {
            KeepBread(bot);
        }

        if (bot.Population >= 12 && bot.Gold >= 150 && !_o.WarOnly)
        {
            Ensure(bot, "tavern");
        }

        // Wave 4a (Б13): the siege workshop as soon as the town hall II and the barracks stand (the materials are the campaign's wait).
        if (_o.Engines && bot.Count("barracks") > 0 && bot.Meets("siege_workshop"))
        {
            Ensure(bot, "siege_workshop");
        }

        if (bot.Era.Order >= 3 && bot.Gold >= 400 && !_o.WarOnly)
        {
            Ensure(bot, "chapel");
        }

        if (_o.Walls && bot.Population >= 10)
        {
            BuildWallRing(bot);
        }

        // Wave 4b: the ladder's second barracks (the town era allows two) once the first is full — the Great Horde needs more than 12 soldiers.
        if (_o.Ladder && bot.Era.Order >= 3 && bot.Soldiers() >= 10 && bot.Gold >= 200)
        {
            Ensure(bot, "barracks", 2);
        }

        // A garrison of at most a quarter of the residents (swordsmen) and a sixth (archers): soldiers do not work (a town that arms half of
        // its residents for the Horde starves its taxes and its fields: measured on 24.11.2026, 1 resident left of 28).
        Recruit(bot, Math.Min(_o.Guards, Math.Max(2, bot.Population / 4)), Math.Min(_o.Archers, Math.Max(2, bot.Population / 6)));
        ManTowers(bot);
    }

    // Wave 4 (ECO-039): the smith works at the first forge (its craftsman makes room), and that forge goes up to its second level.
    private static void KeepSmith(BotContext bot)
    {
        EntityId smith = bot.World.Residents.Entities.ToArray().FirstOrDefault(r => bot.Content.Get(bot.World.Residents.Get(r).Profession).Id == SmithId(bot));
        List<EntityId> forges = bot.Own("forge");
        if (smith == EntityId.None || forges.Count == 0 || !BotQueries.IsActive(bot, forges[0]))
        {
            return;
        }

        EntityId forge = forges[0];
        if (!Core.Jobs.WorkCrews.Of(bot.World, forge).Contains(smith))
        {
            if (bot.Crew(forge) >= bot.WorkSlots(forge))
            {
                bot.Unstaff(forge);
            }
            else
            {
                bot.Assign(forge, smith);
            }

            return;
        }

        if (bot.World.Buildings.Get(forge).Level == 1 && bot.Gold >= SpecialistReserve)
        {
            bot.Upgrade(forge);
        }
    }

    // Gold a player keeps for wages and weapons before it pays for a specialist or the forge's second level.
    private const int SpecialistReserve = 20;

    private static string SmithId(BotContext bot) => bot.Content.Combat.Specialists?.Smith ?? "blacksmith";

    // Wave 4 (ECO-039): a smith once there is a forge, a healer once there are soldiers, while the gold keeps its reserve.
    private static void HireNeededSpecialists(BotContext bot, Core.Trade.TradePartner partner)
    {
        // A mouth more only while the food lasts — a winter's worth when the winter is near (a planning player does not hire into a
        // hungry winter).
        int toWinter = Core.Economy.Seasons.DaysUntilWinter(bot.Sim);
        int days = toWinter is >= 0 and <= 7 ? 12 : 4;
        if (bot.Content.Combat.Specialists is not { } work || bot.Food < bot.FoodNeed * days)
        {
            return;
        }

        // The healer first: the raids come before the forge's second level pays.
        foreach ((string profession, bool needed) in new[] { (work.Healer, bot.Soldiers() >= 2), (work.Smith, bot.Count("forge") > 0) })
        {
            if (needed && bot.CountProfession(profession) == 0 && partner.Specialists.Any(s => bot.Content.Get(s).Id == profession)
                && Core.Trade.TradeRules.CheckHire(bot.Sim, profession, out int price) == Core.Trade.TradeRefusal.None && bot.Gold >= price + SpecialistReserve
                && bot.Hire(profession))
            {
                return;
            }
        }
    }

    private void Trade(BotContext bot)
    {
        if (bot.Partner is not { Closed: Core.Trade.TradeRefusal.None } partner)
        {
            return;
        }

        if (_o.UseSpecialists && !_o.HireSpecialists)
        {
            HireNeededSpecialists(bot, partner);
        }

        if (_o.HireSpecialists)
        {
            foreach (DefId specialist in partner.Specialists)
            {
                if (bot.Hire(bot.Content.Get(specialist).Id))
                {
                    break;
                }
            }
        }

        if (_o.SellAll)
        {
            SellAllButReserve(bot);
        }
        else
        {
            SellSurplus(bot, _keepSurplus);
        }

        if (_o.BuyMilitary)
        {
            BuyMilitaryGoods(bot);
        }

        // Wave 3 (К15): food for the winter when the fields fall short of it before the first frost (bread keeps, vegetables rot).
        int untilWinter = Core.Economy.Seasons.DaysUntilWinter(bot.Sim);
        if (untilWinter is >= 0 and <= 7 && bot.Food < bot.FoodNeed * 9 && bot.Gold >= 200)
        {
            if (bot.Buy("bread", 30) == 0)
            {
                bot.Buy("vegetable", 30);
            }
        }

        // Wave 3: what a build of this decision lacks, bought while the treasury has a reserve (the caravan as the way out).
        foreach (string item in new[] { "stone_block", "lumber", "stone", "wood" })
        {
            if (bot.ShortItems.Contains(item) && bot.Gold >= 300)
            {
                bot.Buy(item, 20);
            }
        }
    }

    // Wave 3 (V3 = A): a wheat field, a mill and a bakery, each staffed, once the village feeds itself.
    private static void KeepBread(BotContext bot)
    {
        if (!bot.Meets("wheat_field") || !bot.Meets("mill") || !bot.Meets("bakery"))
        {
            return;
        }

        Ensure(bot, "wheat_field");
        Ensure(bot, "mill");
        Ensure(bot, "bakery");
        RunWorkshops(bot, "mill");
        RunWorkshops(bot, "bakery");
    }

    // Swords and bows always; ingots only with a forge on swords, ore only with a smelter (else they would only lie in the
    // storage; wave 4: the turtle's forge makes bows and bought ingots for nothing).
    private void BuyMilitaryGoods(BotContext bot)
    {
        foreach (string item in _militaryGoods)
        {
            bool useful = item switch
            {
                "ore" => bot.Count("smelter") > 0,
                "ingot" => bot.Count("forge") > 0 && _o.IronChain,
                _ => true,
            };
            if (useful)
            {
                bot.Buy(item, 1000);
            }
        }
    }

    // Everything but a small building reserve and the food the hold keeps (wave 3: ten days, enough for a winter) goes to the partner.
    private static void SellAllButReserve(BotContext bot)
    {
        long food = bot.FoodNeed * 10;
        var keep = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["wood"] = 100, ["stone"] = 50, ["lumber"] = 40, ["stone_block"] = 20, ["ore"] = 100000, ["ingot"] = 100000, ["sword"] = 100000,
            ["bow"] = 100000, ["wheat"] = 40, ["flour"] = 20, ["berries"] = (int)Math.Min(100000, food), ["vegetable"] = (int)Math.Min(100000, food),
            ["bread"] = (int)Math.Min(100000, food),
        };
        SellSurplus(bot, keep);
    }

    private bool SellAtMarket(BotContext bot)
    {
        if (_o.BuyMilitary)
        {
            BuyMilitaryGoods(bot);
        }

        SellAllButReserve(bot);
        return true;
    }
}

/// <summary>Read helpers for the strategies.</summary>
internal static class BotQueries
{
    public static bool IsActive(BotContext bot, EntityId building) =>
        bot.World.Buildings.Has(building) && bot.World.Buildings.Get(building).State == BuildingState.Active;
}
