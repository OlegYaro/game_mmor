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
    /// Workers of the workshops and the mine by the building's "+" (wave 1b: it takes a free laborer only) and the automatic
    /// trades as they come (no farmers pinned to the fields) instead of planned trades.
    /// </summary>
    public bool Naive { get; init; }

    /// <summary>Wave 2b: calls the militia (<see cref="Core.Sim.CallMilitiaCommand"/>) once raiders are on the map.</summary>
    public bool Militia { get; init; }

    /// <summary>
    /// Step 3a (A1-03): a building the bot cannot afford goes up as a blueprint that takes its materials as they come
    /// (<see cref="BotContext.QueueBlueprints"/>), instead of waiting for them.
    /// </summary>
    public bool Blueprints { get; init; }

    /// <summary>
    /// Step 3a, wave 3а.3 (A1-09, AX28): a player who spends the treasury on the town's prosperity once it is ready for it — the well, a road
    /// from each storage to the center, the tavern, the market, the chapel, then paving those roads (see <see cref="SettlerStrategy"/>).
    /// </summary>
    public bool Amenities { get; init; }

    /// <summary>Iteration 2 (Б23): gives the city's defence to its commander («Доверить командиру») as soon as its battle opens.</summary>
    public bool DelegateDefence { get; init; }

    public bool Fields { get; init; } = true;

    /// <summary>Sawmill and stonecutter (lumber and blocks).</summary>
    public bool Workshops { get; init; } = true;

    public bool Mine { get; init; } = true;

    /// <summary>
    /// Wave 4 (SIM-009): the mine goes on the nearest vein farther than this many tiles from the center (0: the nearest vein), so
    /// it stays behind an outpost even once the town's land has grown.
    /// </summary>
    public int MineBeyondTiles { get; init; }

    /// <summary>Smelter and forge on swords.</summary>
    public bool IronChain { get; init; } = true;

    /// <summary>A forge on bows (lumber from the sawmill), for archers.</summary>
    public bool Bows { get; init; }

    public bool Barracks { get; init; } = true;

    public bool Walls { get; init; } = true;

    /// <summary>
    /// Step 3a, wave 3а.5 (A1-27): the wall ring goes up in one order (<see cref="Core.Sim.PlaceRingCommand"/>, one blueprint) instead of six
    /// segments a decision; the segments then fill only its gaps.
    /// </summary>
    public bool Ring { get; init; }

    /// <summary>Buys ore, ingots, swords and bows at every partner with the gold there is.</summary>
    public bool BuyMilitary { get; init; }

    /// <summary>Sells everything above a small reserve (else only the surplus of wood and stone).</summary>
    public bool SellAll { get; init; }

    public bool Raid { get; init; } = true;

    /// <summary>Soldiers before the own raid sets out.</summary>
    public int RaidSoldiers { get; init; } = 6;

    /// <summary>Earliest day of the own raid.</summary>
    public int RaidDay { get; init; } = 20;

    /// <summary>Wave 2: the own raid waits until the soldiers outnumber the nearest camp's garrison («ослабить, потом штурм»).</summary>
    public bool WaitForAWeakCamp { get; init; } = true;

    /// <summary>
    /// Step 4, wave 4.5 (A3-22, Р1): besides the swordsmen and archers the barracks train the levy's spearmen while the pool has recruits,
    /// up to the campaign's ceiling (<see cref="Core.Raids.CampaignRules.FighterCap"/>) and while the treasury holds three days of the army's pay.
    /// </summary>
    public bool LevyArmy { get; init; }

    /// <summary>Most swordsmen and archers kept.</summary>
    public int Guards { get; init; } = 10;

    public int Archers { get; init; } = 4;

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
    /// Step 4, wave 4.11 (A3-05): the orders of the siege days the campaign gives in its field camp before the first storm, one a siege day; an
    /// order refused (no gun to bombard) is skipped. Empty: the storm at once, as before.
    /// </summary>
    public IReadOnlyList<string> SiegeDays { get; init; } = [];

    /// <summary>
    /// Step 4, wave 4.12 (A3-09): against the orcs' stronghold the campaign takes the large train, builds these engines of the siege platform by its
    /// field camp first and gives <see cref="StrongholdSiegeDays"/> instead of <see cref="SiegeDays"/>. Empty: every camp alike, as before.
    /// </summary>
    public IReadOnlyList<string> StrongholdPlatform { get; init; } = [];

    /// <summary>Step 4, wave 4.12: the orders of the siege days before the storm of the stronghold (with <see cref="StrongholdPlatform"/>).</summary>
    public IReadOnlyList<string> StrongholdSiegeDays { get; init; } = [];

    /// <summary>
    /// Step 4, wave 4.14 (A3-33): in the storm of a stronghold the chief calls its chief out once the hall is surrounded and his chance is at least
    /// <c>campaign.json chiefHall.botDuelPermille</c>. False: never, as before.
    /// </summary>
    public bool ChiefDuel { get; init; }

    /// <summary>
    /// Wave 4a (Б13, Б14, 05_progression §6.3): the new engines of the town — a siege workshop (the town hall II) that builds the campaign's
    /// two mantlets and a ballista, which the campaign takes along with the ram. Without it (<c>ladder_no_engines</c>) the campaign has
    /// the ram only.
    /// </summary>
    public bool Engines { get; init; }

    /// <summary>
    /// Step 4, wave 4.17 (A3-29): an infirmary once the town stands with a barracks and 160 gold (the beds raise the wounded twice as fast as a
    /// home and none of them dies of the wounds there).
    /// </summary>
    public bool Infirmary { get; init; }

    /// <summary>
    /// Wave 4b (Г10, 05_progression §6.3): the new middle line of the ladder — the bot works its chain of goals in order (the scouts,
    /// the catapult's blueprint) and leaves the stronghold of the orcs for the Great Horde
    /// (<see cref="StrategyBase.SparesStronghold"/>). Each part has its own switch, so <c>ladder_no_X</c> is the same bot without one.
    /// </summary>
    public bool Ladder { get; init; }

    /// <summary>Wave 4b (Г3): a scout lodge, and its scouts sent to the nearest known camp whenever the report is missing or old.</summary>
    public bool Scouts { get; init; }

    /// <summary>Wave 4b (Г10, <c>war_only</c>): the bot builds nothing for the economy beyond what the war needs (no bread or specialists).</summary>
    public bool WarOnly { get; init; }

    /// <summary>Wave 5b (К28): the chief keeps the decrees on while the treasury affords them and holds the era's feast (see <see cref="SettlerStrategy"/>).</summary>
    public bool Edicts { get; init; }

    /// <summary>Wave 5b (Q2): the party's mode chosen on the first decision (null: the default, soft).</summary>
    public string? Mode { get; init; }

    /// <summary>Step 3a (UX-09, the probe of AX43): the steward's course the bot sets at the start (null: it leaves «ровно»).</summary>
    public string? Steward { get; init; }

    /// <summary>
    /// Wave 6 (step 4 wave 4.13: «Взять»): the campaign takes the camp instead of plundering and burning it; the camps already taken are no
    /// target, so each campaign goes for the next free one.
    /// </summary>
    public bool Take { get; init; }

    /// <summary>
    /// Step 4, wave 4.13 (A3-21, the plan: «design начал ходить в поход»): the bot that raids with its hero calls a campaign «Взять»
    /// (<see cref="Core.Raids.CampaignTactic.Auto"/>) instead when the nearest camp's card tells at least «равные силы» (P-294) and no raid of its
    /// is out; otherwise the raid as before.
    /// </summary>
    public bool TakeWhenEven { get; init; }

    /// <summary>Wave 6: what happens to the captives of a repelled raid (kept until they are let go by themselves, by default).</summary>
    public CaptivePolicy Captives { get; init; }

    /// <summary>
    /// Step 3b, wave 3б.9 (A2-17): a found stand of the orcs is burnt by a campaign (no engine, at most <c>standCampaignCap</c>) once its card tells
    /// at least «равные силы» (<see cref="StrategyBase.BurnTheStand"/>); the bot's own raid waits while it is out.
    /// </summary>
    public bool BurnsStands { get; init; }

    /// <summary>
    /// Step 3b, wave 3б.13 (A2-24): a found stand of the orcs that is not burnt yet gets a watcher — «Оставить наблюдать» — while a lodge has a scout to
    /// spare (<see cref="StrategyBase.WatchTheStand"/>; never a resident on his own).
    /// </summary>
    public bool WatchesStands { get; init; }

    /// <summary>Step 4, wave 4.15 (A3-04): reads «что взять» before a campaign and takes the train it names when larger (<see cref="StrategyBase.ReadsAdvice"/>).</summary>
    public bool ReadsAdvice { get; init; }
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

    /// <summary>Step 3b, wave 3б.6 (A2-21): sets a captive free with a scout behind it whenever one can go, the others free at once.</summary>
    Follow,
}

/// <summary>
/// The settler bot (strategy 4, "by design", and the scenarios built on it): camp by hand (campfire, storage, house),
/// residents come and take the auto professions, fields for the farmers, houses ahead of the newcomers, the town hall at 4
/// residents (village), sawmill and stonecutter, barracks, then at 8 residents the iron chain (mine on the nearest vein, an
/// outpost first when it lies outside, smelter, forge on swords), a wall ring with corner towers and a gate at 10, swordsmen
/// as the swords come, archers up the towers, the town hall II at 16; the trades come by themselves (step 2 wave 2.3в), the
/// bot pins farmers to the fields for the food and miners and craftsmen to their buildings; the surplus of wood and stone goes to the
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

    /// <summary>What the settlers keep unsold of each good (the probe of AX43 sells by the same table, <see cref="GuidedStrategy"/>).</summary>
    internal static IReadOnlyDictionary<string, int> KeepSurplus => _keepSurplus;

    private static readonly string[] _militaryGoods = ["sword", "bow", "ingot", "ore"];

    private readonly SettlerOptions _o = options;
    private bool _founded;
    private int _ladderCampaigns;
    private int _strongholdTries;
    private bool _takeCampaign;

    /// <summary>Step 4, wave 4.13: the campaigns «Взять» the raiding bot called instead of a raid (<see cref="SettlerOptions.TakeWhenEven"/>).</summary>
    public int TakeCampaigns { get; private set; }

    public override string Name => _o.Name;

    public override string Description => _o.Description;

    // Concept rework step 1 (Р5): the settlers press «Пойти по следу» in the letter of a raid's end — except the bot whose guide to the camp is
    // a captive set free (wave 3б.6, CaptivePolicy.Follow): its scout waits for the captive instead of going on the raid's trail first.
    protected override bool FollowsTracks => _o.Captives != CaptivePolicy.Follow;

    // Step 3b, wave 3б.8: the campaigners need the camp behind a stand explored when its garrison is low (LadderEnginesScenarioTests).
    protected override bool ScoutsTheStandsCamp => _o.Campaign != CampaignTactic.None;

    // Step 4, wave 4.11 (A3-05): the orders of the siege days before the storm.
    protected override IReadOnlyList<string> SiegeDays => _o.SiegeDays;

    // Step 4, wave 4.12 (A3-09): the siege platform against the stronghold.
    protected override IReadOnlyList<string> StrongholdPlatform => _o.StrongholdPlatform;

    protected override IReadOnlyList<string> StrongholdSiegeDays => _o.StrongholdSiegeDays;

    // Step 4, wave 4.14 (A3-33): the duel in the chief's hall.
    protected override bool ChiefDuel => _o.ChiefDuel;

    // Step 4, wave 4.15 (A3-04): «что взять» before the campaign.
    protected override bool ReadsAdvice => _o.ReadsAdvice;

    protected override void Decide(BotContext bot)
    {
        bot.QueueBlueprints = _o.Blueprints;
        if (_o.Steward is { } course && bot.World.StewardCourse != bot.Sim.Content.Steward.IndexOf(course))
        {
            bot.Enqueue(new Core.Sim.SetStewardCourseCommand(course)); // step 3a (AX43): the steward's course once, as the novice sets it
        }

        if (_o.Mode is { } mode && bot.Tick == 0)
        {
            bot.Enqueue(new Core.Sim.ChooseModeCommand(mode)); // wave 5b: the iron mode is chosen at the start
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
            KeepFood(bot);
        }

        KeepHousing(bot, spare: 2);
        KeepTownHall(bot);
        KeepStorage(bot);
        if (_o.Militia)
        {
            CallMilitiaOnRaid(bot);
        }

        if (_o.DelegateDefence)
        {
            DelegateDefence(bot);
        }

        bot.Plans = !_o.Naive;
        if (!_o.Naive)
        {
            // Wave 3: the farmers the food needs: everyone's meal and a newcomer's (soldiers eat more), times 1.4 for the winter
            // without harvest and the walks (a farmer brings 24 a day at base speed); while the settlement is small, just the meal.
            long meal = bot.FoodNeed + bot.Content.Economy.FoodPerResidentPerDay;
            int farmers = !_o.Fields || bot.Count("field") == 0 ? 1
                : Math.Max(1, (int)(((bot.Population < 6 ? meal : meal * 14 / 10) + 23) / 24));

            // Step 2 wave 2.3в: the wood and stone trades come by themselves (no "want N" for them any more); the player pins
            // farmers to the fields when the food needs more than the automatic want gives.
            KeepFarmers(bot, farmers);

            // Wave 3 (AL9): past the camp the harvest decides the newcomers; a planning player frees a craftsman for the fields
            // when the farmers lag and nobody is free (the least needed workshop first). Step 2 wave 2.3в: no longer for the forest
            // or the quarry — a freed hand goes where the automatic wants send it, not where the player would.
            if (bot.CountProfession("farmer") < farmers && bot.CountProfession("builder") == 0)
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

        // Step 3b, wave 3б.9 (A2-17): a found stand is burnt between the bot's own raids (never while one is out or the Horde comes).
        if (_o.BurnsStands && !raiding && !hordeComing && !StandCampaignOut)
        {
            BurnTheStand(bot);
        }

        if (_o.WatchesStands)
        {
            WatchTheStand(bot); // step 3b, wave 3б.13 (A2-24)
        }

        if (StandCampaignOut)
        {
            raiding = true;
        }
        else if (_o.Raid && (raiding || (RaidState == RaidStage.None && bot.Day >= _o.RaidDay && bot.Soldiers() >= _o.RaidSoldiers && !bot.AlarmOn
            && !hordeComing && CampWeakEnough(bot))))
        {
            // Step 4, wave 4.13 (A3-21): the raiding bot takes a camp its card calls at least even by a campaign instead (TakeWhenEven).
            if (RaidState == RaidStage.None)
            {
                _takeCampaign = _o.Campaign == CampaignTactic.None && _o.TakeWhenEven && TakeIsEven(bot);
            }

            if (_o.Campaign == CampaignTactic.None && !_takeCampaign)
            {
                RunRaid(bot, ram: _o.RaidRam, ladders: _o.RaidLadders);
            }
            else if (RaidState != RaidStage.None || !_o.CampaignRam
                || PrepareEngines(bot, rams: 1, mantlets: _o.Engines ? 2 : 0, ballistas: _o.Engines ? 1 : 0, catapults: _o.Engines && _o.Ladder ? 1 : 0))
            {
                bool starting = RaidState == RaidStage.None;
                RunCampaign(bot, _takeCampaign ? CampaignTactic.Auto : _o.Campaign, _o.Take || _takeCampaign);
                if (starting && _takeCampaign && RaidState == RaidStage.Marching)
                {
                    TakeCampaigns++;
                }

                if (starting && RaidState == RaidStage.Marching)
                {
                    _ladderCampaigns++;
                    _strongholdTries += Core.Factions.HordeRules.IsBeaten(bot.Sim) ? 1 : 0;
                }
            }

            raiding = RaidState is not RaidStage.None and not RaidStage.Done;
        }

        if (!_o.Naive)
        {
            KeepHolds(bot);
        }

        // Step 3a (A1-16): the wall ring goes over the trees (the residents clear its sites), the hero no longer clears its gaps.
        if (!raiding)
        {
            GrindNeed(bot);
        }
    }

    // Wave 5b (К28), step 2 wave 2.4b (CUT-08): a player who uses the decrees: each toggle goes on once the treasury holds a reserve
    // of 150 gold (the soldiers' pay) above a week of its price and off when the reserve runs out (never an unpaid morning); the
    // feast of a new era is held whenever it opens and its price leaves the reserve.
    private static void ProclaimEdicts(BotContext bot)
    {
        const int Reserve = 150;
        foreach (Core.Content.EdictDef edict in bot.Content.Chief.Edicts)
        {
            bool on = Core.Heroes.EdictRules.IsOn(bot.Sim, edict.Id);
            if (!on && Core.Heroes.EdictRules.Check(bot.Sim, edict.Id) == Core.Heroes.EdictRefusal.None && bot.Gold >= Reserve + (7 * edict.GoldPerDay))
            {
                bot.Enqueue(new Core.Sim.SetEdictCommand(edict.Id, true));
            }
            else if (on && bot.Gold < Reserve)
            {
                bot.Enqueue(new Core.Sim.SetEdictCommand(edict.Id, false));
            }
        }

        if (Core.Heroes.EdictRules.CheckFeast(bot.Sim) == Core.Heroes.EdictRefusal.None && bot.Gold >= Reserve + bot.Content.Chief.EraFeast.Gold)
        {
            bot.Enqueue(new Core.Sim.HoldFeastCommand());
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
    // Step 4, wave 4.13: the nearest camp (not a stand, explored) is worth a campaign «Взять» — its card with the default fighters tells at least
    // «равные силы» (P-294) and Core would call it.
    private bool TakeIsEven(BotContext bot)
    {
        if (!TryNearestCamp(bot, SparesStronghold, out Core.Factions.SettlementRecord camp) || camp.IsStand
            || bot.World.Fog.GetState(camp.X, camp.Y) == Core.Fog.FogState.Unknown)
        {
            return false;
        }

        List<Core.Entities.EntityId> fighters = Core.Raids.CampaignRules.DefaultFighters(bot.Sim, camp.Id);
        return fighters.Count > 0 && Core.Raids.CampaignEstimate.Of(bot.Sim, camp.Id, fighters) is { } estimate && estimate.Band >= Core.Raids.StrengthBand.Even
            && Core.Raids.CampaignRules.WhyNot(bot.Sim, camp.Id, Core.Factions.FactionNames.AssaultModes[(int)Core.Factions.AssaultMode.Take], default) is null;
    }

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
        return garrison <= fighters * (LadderWantsTwiceTheCamp(bot, camp) ? 15L : 30L) && !BeatenAndOutmatched(bot, camp);
    }

    // Step 3b, wave 3б.9: after a raid of the hero that was beaten, the next one waits until the campaign card of the default fighters tells at
    // least «равные силы» (as P-294). With the stands burnt the clan's raids lead the track to the camp again, and on 2048 seed 1001 design threw
    // its soldiers at the camp a day after each beaten raid: 28 killed, the town from 48 residents to 25 (full gauge: goal gap 10 days > 8.2).
    private static bool BeatenAndOutmatched(BotContext bot, Core.Factions.SettlementRecord camp) =>
        bot.World.FactionEvents.LastOrDefault(e => e.Kind == Core.Factions.FactionEventKind.PlayerRaidEnded)?.Reason == Core.Raids.PlayerRaidRules.Beaten
        && (Core.Raids.CampaignEstimate.Of(bot.Sim, camp.Id, Core.Raids.CampaignRules.DefaultFighters(bot.Sim, camp.Id)) is not { } estimate
            || estimate.Band < Core.Raids.StrengthBand.Even);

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
            // Wave 4b: the ladder's army (the machines' crews) outgrows the six places early; a second level at 28 residents.
            // Step 2 wave 2.9: the design's second level by the town's readiness (residents, gold and a week of pay) instead of the
            // fixed 50 residents and 400 gold (SecondBarracksLevelPays).
            if (_o.Ladder ? bot.Population >= 28 && bot.Gold >= 250 && bot.Soldiers() >= 6 : SecondBarracksLevelPays(bot))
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
                KeepMine(bot, beyond: _o.MineBeyondTiles);
            }

            if (_o.IronChain)
            {
                // Step 2 wave 2.9: the ingots of the swords still to forge and a reserve for the upgrades and engines, not the whole ore.
                Ensure(bot, "smelter");
                foreach (EntityId smelter in bot.Own("smelter"))
                {
                    if (BotQueries.IsActive(bot, smelter))
                    {
                        bot.Staff(smelter, 1);
                        bot.KeepWorkshopUpTo(smelter, "recipe_ingot", (2 * SwordsToForge(bot)) + IngotReserve - bot.Stored("ingot"));
                    }
                }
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
                        if (_o.IronChain && _o.Bows && i == 1)
                        {
                            // Wave 2: the second forge of the design makes the bows its archers lack, not the whole lumber.
                            bot.KeepWorkshopUpTo(forges[i], "recipe_bow", WantedArchers(bot) - bot.CountProfession("archer") - bot.Stored("bow"));
                        }
                        else if (_o.Bows && !_o.IronChain)
                        {
                            // Wave 3: a bow-only army makes the bows its archers lack (boards are arrows too, К10), not the whole lumber.
                            bot.KeepWorkshopUpTo(forges[i], "recipe_bow", WantedArchers(bot) - bot.CountProfession("archer") - bot.Stored("bow") + 1);
                        }
                        else
                        {
                            // Step 2 wave 2.9: the swords its swordsmen lack and a small reserve for the fallen, not the whole iron
                            // (183 swords made for 12 soldiers in 60 days; a stock the raiders came for, its goods wealth).
                            bot.KeepWorkshopUpTo(forges[i], "recipe_sword", SwordsToForge(bot));
                        }
                    }
                }
            }
        }

        // Step 2, wave 2.4b (CUT-13): the smith learns at the forge by itself; the bot only puts it at the first forge and raises
        // that forge to its second level (a war-only bot builds nothing for the economy beyond the war).
        if (!_o.WarOnly)
        {
            KeepSmith(bot);
        }

        // Wave 3 (V3 = A): bread for the winter (it keeps and feeds twice). The tavern and the chapel drew newcomers until step 2
        // (wave 2.2, CUT-07); they are buildings only now, so the bot no longer builds them.
        if (_o.Fields && bot.Population >= 10 && !_o.WarOnly)
        {
            KeepBread(bot);
        }

        // Wave 4a (Б13): the siege workshop as soon as the town hall II and the barracks stand (the materials are the campaign's wait).
        if (_o.Engines && bot.Count("barracks") > 0 && bot.Meets("siege_workshop"))
        {
            Ensure(bot, "siege_workshop");
        }

        if (_o.Walls && bot.Population >= 10)
        {
            BuildWallRing(bot, ring: _o.Ring);
        }

        // Step 3a, wave 3а.3: the comforts once the town stands (in the village the gold and the builders go to the army and the walls; the
        // well the town hall II asks for comes through KeepTownHall).
        if (_o.Amenities && bot.Era.Order >= 3)
        {
            KeepAmenities(bot);
        }

        // Wave 4b: the ladder's second barracks (the town era allows two) once the first is full — the Great Horde needs more than 12 soldiers.
        if (_o.Ladder && bot.Era.Order >= 3 && bot.Soldiers() >= 10 && bot.Gold >= 200)
        {
            Ensure(bot, "barracks", 2);
        }

        // Step 4, wave 4.17 (A3-29): the infirmary in the town once wounded lie at home (InfirmaryWounded of them), with gold to spare; the
        // ladder's only once the Great Horde is beaten off. Built on the town's first day design_ladder hard won 1 of 4 instead of 4 of 4, built
        // with the first wounded 5 of 8 seeds instead of 8 of 8 — and 8 of 8 with the same infirmary without beds or with none (1024/90, AX93).
        if (_o.Infirmary && bot.Era.Order >= 3 && bot.Count("barracks") > 0 && bot.Content.Combat.Wounded is { ShareOfFallenPermille: > 0 }
            && (!_o.Ladder || Core.Factions.HordeRules.Stage(bot.Sim) == Core.Factions.HordeStage.Beaten)
            && Core.Army.WoundedRules.CountAt(bot.Sim, Core.Army.WoundedPlace.Home) >= InfirmaryWounded && bot.Meets("infirmary") && bot.Gold >= 160)
        {
            Ensure(bot, "infirmary");
        }

        // A garrison of at most a quarter of the residents (swordsmen) and a sixth (archers): soldiers do not work (a town that arms half of
        // its residents for the Horde starves its taxes and its fields: measured on 24.11.2026, 1 resident left of 28).
        // Step 4, wave 4.5: the barracks hold 24/48/72 now; the swordsmen and archers stay the garrison the barracks of 6/12/18 gave, so the
        // bots' own raids start as measured before (with 10 soldiers at once `design` set out on day 20 and lost them five times in a row).
        // The levy's army grows on top of it with spearmen, from the town on: in the village their pay held the town back by eight days
        // (design_ladder, 1024, seed 1001: the town on day 22.6 instead of 14.6).
        Recruit(bot, WantedGuards(bot), WantedArchers(bot), OldPlacesFree(bot));
        if (_o.LevyArmy && bot.Era.Order >= 3)
        {
            TrainSpearmen(bot);
        }

        ManTowers(bot);
    }

    // The places of the barracks before wave 4.5: 6 a level.
    private const int OldPlacesPerLevel = 6;

    // Step 4, wave 4.17: the wounded lying at home at once that make the bot build its infirmary (one wounded after the first campaign on 512 had
    // design build it on day 16 and campaign three times instead of once: 4 residents fewer on seed 1001, AX26 1 of 4 instead of 2, AX93).
    private const int InfirmaryWounded = 2;

    // The places the bot's barracks would still have free with 6 a level (the soldiers up the towers have left theirs, as before).
    private static int OldPlacesFree(BotContext bot) =>
        bot.Own("barracks").Where(b => bot.World.Buildings.Get(b).State == BuildingState.Active)
            .Sum(b => Math.Max(0, (OldPlacesPerLevel * bot.World.Buildings.Get(b).Level) - Core.Jobs.JobBoard.GarrisonCount(bot.Sim, b)));

    // Step 4, wave 4.5 (A3-22): the levy's spearmen up to the campaign's ceiling, while the pool has recruits, the barracks places and the
    // treasury three days of the grown army's pay.
    private static void TrainSpearmen(BotContext bot)
    {
        if (bot.AlarmOn || bot.Content.Combat.Levy is not { } levy)
        {
            return;
        }

        int cap = Core.Raids.CampaignRules.FighterCap(bot.Sim);
        int wage = Core.Economy.FoodSupply.WagePerSoldier(bot.Sim);
        int army = bot.Soldiers();
        foreach (EntityId barracks in bot.Own("barracks"))
        {
            while (army < cap && bot.LevyPool > 0 && bot.Gold >= 3 * wage * (army + 1) && bot.Recruit(barracks, levy.Profession))
            {
                army++;
            }
        }
    }

    private int WantedGuards(BotContext bot) => Math.Min(_o.Guards, Math.Max(2, Townsfolk(bot) / 4));

    private int WantedArchers(BotContext bot) => Math.Min(_o.Archers, Math.Max(2, Townsfolk(bot) / 6));

    // The people the garrison is measured by: the residents and the swordsmen and archers among the servicemen (before wave 4.5 every soldier
    // was a resident, and the bots keep the garrison they kept then); the levy's spearmen are the army on top of it.
    private static int Townsfolk(BotContext bot)
    {
        int servicemen = Core.Army.LevyRules.Servicemen(bot.Sim);
        if (servicemen > 0 && bot.Content.Combat.Levy is { } levy)
        {
            servicemen -= bot.World.Levy.Servicemen.Count(s => bot.World.Residents.Has(s)
                && bot.Content.Get(bot.World.Residents.Get(s).Profession).Id == levy.Profession);
        }

        return bot.Population + servicemen;
    }

    // Swords kept for the swordsmen who fall (step 2 wave 2.9: a raid or a campaign costs one or two) and ingots for the forge's
    // and the gate's upgrades and the siege engines (at most 15 at once).
    private const int SwordReserve = 2;
    private const int IngotReserve = 20;

    // The swords a player still has forged: the swordsmen it wants and lacks, less the swords in store, plus the reserve.
    private int SwordsToForge(BotContext bot) =>
        Math.Max(0, WantedGuards(bot) - bot.CountProfession("guard") - bot.Stored("sword") + SwordReserve);

    // Step 2 wave 2.9: the barracks' second level once the town can fill it and pay for it — the barracks' places are full, the
    // garrison it wants fills the new ones and is at most a quarter of the residents (48 for 12 places), and the treasury holds the
    // upgrade and a week of the new places' pay. Earlier, twelve soldiers set out on the own raid while the camps' garrisons are still
    // within its «outnumber» rule and fall (measured: from 30 residents, days 29–39, 12–23 soldiers on 3 of 4 seeds on the map 512;
    // from 40 residents, seed 1001 of the full gauge lost 19 residents on days 37–42) — the campaign waits for step 4.
    private bool SecondBarracksLevelPays(BotContext bot)
    {
        BuildingDef barracks = bot.Def("barracks");
        if (barracks.Levels.Count < 2 || barracks.Levels[0].Garrison is null || barracks.Levels[1].Garrison is null)
        {
            return false;
        }

        // Step 4, wave 4.5: the bots count the places of the barracks before the wave (6 and 12), as in their garrison.
        int firstSlots = OldPlacesPerLevel;
        int secondSlots = 2 * OldPlacesPerLevel;
        int gold = barracks.Levels[1].Cost.Where(c => c.Item == Core.Economy.FoodSupply.TaxItem).Sum(c => c.Count);
        int pay = 7 * Core.Economy.FoodSupply.WagePerSoldier(bot.Sim) * (secondSlots - firstSlots);
        return bot.Soldiers() >= firstSlots && WantedGuards(bot) + WantedArchers(bot) >= secondSlots
            && Townsfolk(bot) >= secondSlots * 4 && bot.Gold >= gold + pay;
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

    // Gold a player keeps for wages and weapons before it pays for the forge's second level.
    private const int SpecialistReserve = 20;

    // Step 3a, wave 3а.3: gold a player keeps (a week of soldiers' pay and the barracks' upgrade) before it spends on the town's comforts.
    private const int AmenityReserve = 300;

    // Step 3a, wave 3а.3 (A1-09, AX28): what a reasonable player buys for the town with the gold it does not need — one thing a decision,
    // each once its price and the reserve are in the treasury. In the town: the well, a road from every storage to the center, the tavern.
    // In the fortress (the boards and blocks the castle asked for are free again): the market, the chapel, those roads paved (a block and
    // 2 gold a tile) and one more well for every eight houses. Earlier the boards and blocks of the market and the chapel would cost the
    // town hall III and the worth of the gauge (measured: worth against max_pop 731 ‰ at 30 days with them in the town, bound 750).
    private static void KeepAmenities(BotContext bot)
    {
        bool fortress = bot.Era.Order >= 4;
        foreach (string id in fortress ? _fortressAmenities : _townAmenities)
        {
            if (bot.Count(id) > 0 || !bot.Meets(id) || AdvisorAtLimit(bot, id))
            {
                continue;
            }

            if (bot.Gold >= CostOf(bot, id, Core.Economy.FoodSupply.TaxItem) + AmenityReserve && bot.CanAfford(id) && bot.TryPlace(id, 3, 14))
            {
                return;
            }

            if (id == "well")
            {
                return; // the well first: the others wait for it
            }
        }

        if (RoadFromStorage(bot, Core.Tiles.RoadClass.Road, 0) || (fortress && RoadFromStorage(bot, Core.Tiles.RoadClass.Paved, 600)))
        {
            return;
        }

        if (fortress && bot.Count("well") > 0 && bot.Count("well") < 1 + (bot.Count("house") / 8) && UnderConstruction(bot, "well") == 0
            && bot.Gold >= CostOf(bot, "well", Core.Economy.FoodSupply.TaxItem) + AmenityReserve && bot.CanAfford("well"))
        {
            bot.TryPlace("well", 6, 24);
        }
    }

    private static readonly string[] _townAmenities = ["well", "tavern"];

    private static readonly string[] _fortressAmenities = ["well", "tavern", "market", "chapel"];

    private static bool AdvisorAtLimit(BotContext bot, string id) => Game.Advice.AdvisorFixes.AtLimit(bot.Sim, id);

    private static int CostOf(BotContext bot, string id, string item) => bot.Def(id).Levels[0].Cost.Where(c => c.Item == item).Sum(c => c.Count);

    // A road of `kind` from the first finished storage without one by its door (of that class or better) to the center, when the class is
    // open, the whole line is paid for and `gold` more stays in the treasury besides the reserve. True when the order went out.
    private static bool RoadFromStorage(BotContext bot, Core.Tiles.RoadClass kind, int gold)
    {
        if (!Core.Buildings.BuiltRoads.IsAvailable(bot.Sim, kind) || bot.Gold < AmenityReserve + gold || Core.Buildings.Construction.CenterTile(bot.Sim) is not { } center)
        {
            return false;
        }

        foreach (EntityId storage in bot.Own("storage"))
        {
            Building b = bot.World.Buildings.Get(storage);
            if (b.State == BuildingState.Constructing)
            {
                continue;
            }

            (int w, int h) = Core.Buildings.Construction.FootprintOf(bot.Def("storage"), b.Rotation);
            if (Core.Buildings.Amenities.BestAround(bot.World, b.X, b.Y, w, h, built: true) >= kind)
            {
                continue;
            }

            int x = b.X + ((w - 1) / 2);
            int y = b.Y + ((h - 1) / 2);
            Core.Buildings.RoadPlan plan = Core.Buildings.BuiltRoads.Plan(bot.Sim, x, y, center.X, center.Y, area: false, kind, remove: false);
            if (plan.Laid > 0 && plan.OverBudget == 0)
            {
                bot.Enqueue(new Core.Sim.BuildRoadCommand(x, y, center.X, center.Y, kind));
                return true;
            }
        }

        return false;
    }

    private static string SmithId(BotContext bot) => bot.Content.Combat.Specialists?.Smith ?? "blacksmith";

    private void Trade(BotContext bot)
    {
        if (bot.Partner is null)
        {
            return;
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

        // Wave 3 (К15): food for the winter when the fields fall short of it before the first frost. Step 2 wave 2.9: the fields and
        // the stock first, the caravan last — on the eve of the winter or in it, and only what the stock and the harvest until the
        // frost leave short of the days to spring (food no longer rots in winter since wave 2.2; the old «below 9 days → 30 bread»
        // bought 3–6 thousand gold of bread a run at 18 apiece while the fields kept 8–12 days in store).
        if (WinterShortfall(bot) is > 0 and var shortfall && bot.Gold >= 200)
        {
            if (bot.Buy("bread", FoodItems(bot, "bread", shortfall)) == 0)
            {
                bot.Buy("vegetable", FoodItems(bot, "vegetable", shortfall));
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

    // Food units the stock and the harvest until the frost leave short of the days to spring, on the eve of the winter or in it
    // (0 at any other time, or when nothing is short).
    private static long WinterShortfall(BotContext bot)
    {
        int untilWinter = Core.Economy.Seasons.DaysUntilWinter(bot.Sim);
        if (untilWinter is < 0 or > 1)
        {
            return 0;
        }

        int toSpring = untilWinter == 0 ? Core.Economy.Seasons.DaysLeft(bot.Sim) : untilWinter + bot.Content.Time.DaysPerSeason;
        return Math.Max(0, (bot.FoodNeed * toSpring) - bot.Food - (Core.Economy.FoodSupply.HarvestPerDay(bot.Sim) * untilWinter));
    }

    // The items of `food` that cover `units` of food, at most 30 a deal (one decision's purchase, as before the wave).
    private static int FoodItems(BotContext bot, string food, long units)
    {
        int value = Math.Max(1, bot.Content.Get<ItemDef>(bot.Id(food)).FoodValue);
        return (int)Math.Min(30, (units + value - 1) / value);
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
}

/// <summary>Read helpers for the strategies.</summary>
internal static class BotQueries
{
    public static bool IsActive(BotContext bot, EntityId building) =>
        bot.World.Buildings.Has(building) && bot.World.Buildings.Get(building).State == BuildingState.Active;
}
