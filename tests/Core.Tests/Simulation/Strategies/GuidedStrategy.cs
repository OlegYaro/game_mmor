using Core.Content;
using Core.Economy;
using Core.Residents;
using Core.Tests.Content;
using Game.Advice;

namespace Core.Tests.Sim.Strategies;

/// <summary>
/// "A novice who follows the hints" (wave 1a, docs/audit/03_plan.md §2.A "Как проверить"; step 2 wave 2.5: the advisor «Что мешает?»):
/// the bot reads the advisor (<see cref="Advisor"/>, the same logic the game shows) and does only what it says — the main problem first,
/// then the step of the way, and when the way has nothing ready the arc's next milestone — the way a newcomer who knows nothing else
/// would: a condition that names an item makes the hero gather it, a building is placed near the center as soon as it can be (the hero
/// gathers what the build menu says is missing), a free place means a house, food a field, room a storage; a problem the old panel did
/// not have is fixed by its «Исправить» (<see cref="AdvisorFixes"/>). Residents, eras, raids and soldiers it cannot make by hand; it waits
/// for them. It never looks at anything the advisor does not name. The metric of wave 1a: the day it becomes a village.
/// </summary>
internal sealed class GuidedStrategy : StrategyBase
{
    private static readonly Lazy<AdvisorFile> _data = new(() =>
        AdvisorFile.Parse(File.ReadAllText(Path.Combine(TestPaths.Data, AdvisorFile.Folder, AdvisorFile.FileName))));

    /// <summary>The advisor's data (the metrics of a run read the same advisor).</summary>
    internal static AdvisorFile Data => _data.Value;

    private readonly string? _course;
    private Advisor? _advisor;

    /// <summary>
    /// The novice; with <paramref name="stewardCourse"/> (step 3a, wave 3а.6, UX-09) it first turns the steward's switch to that course
    /// (one decision, as a player who reads «Староста» on the page «Люди» once) and then plays exactly as without it.
    /// </summary>
    /// <remarks>
    /// With <paramref name="sellsSurplus"/> (step 3a, the probe of AX43, a journal bot only) it also does the one thing the advisor never
    /// tells it and design does on every decision: it sells the caravan what lies above design's reserve
    /// (<see cref="SettlerStrategy.KeepSurplus"/>). Nothing else changes, so the difference to <c>novice_steward</c> is the gold of that
    /// trade — the measure of what holds the novice's town back.
    /// </remarks>
    public GuidedStrategy(string? stewardCourse = null, bool sellsSurplus = false) => (_course, _sells) = (stewardCourse, sellsSurplus);

    private readonly bool _sells;

    /// <summary>
    /// Step 3b, wave 3б.9: true for a novice who leaves the stands alone (the advisor's «burn_stand» unheeded) — the stand's own life of wave 3б.8
    /// is measured with it (<c>StandSimulationTests</c>: the second raid sets out from the first stand while nobody took it).
    /// </summary>
    public bool LeavesStands { get; init; }

    public override string Name => (_course, _sells) switch
    {
        (null, false) => "novice_hints",
        (null, true) => "novice_trade",
        (_, false) => "novice_steward",
        _ => "novice_steward_trade",
    };

    public override string Description => (_course, _sells) switch
    {
        (null, false) => "Новичок по подсказкам (волна 1a, шаг 2 волна 2.5): делает только то, что пишет советник «Что мешает?» — сначала главную помеху (её «Исправить»), потом шаг пути, потом веху летописи; герой добывает то, чего не хватает для названной постройки; остальное ждёт.",
        (null, true) => "Проба AX43 (шаг 3а, доделки): как novice_hints, но ещё продаёт каравану излишки сверх запаса design — единственное решение, которого советник новичку не подсказывает. Не бот мерки: показывает, что город новичка задерживает золото ратуши II.",
        (_, false) => $"Новичок по подсказкам со старостой (шаг 3а, волна 3а.6, UX-09): в начале ставит курс старосты «{_course}», дальше играет как novice_hints.",
        _ => $"Проба AX43 (шаг 3а, доделки): как novice_steward (курс «{_course}»), но ещё продаёт каравану излишки сверх запаса design. Не бот мерки.",
    };

    /// <summary>The problem, step or milestone the bot followed in its last decision (traces and tests).</summary>
    public string? Following { get; private set; }

    // Concept rework step 1 (Р5): the letter of a raid's end says «пошли следопыта» with its button «Пойти по следу»: the novice presses it.
    protected override bool FollowsTracks => true;

    // Step 3b, wave 3б.14 (A2-07): the novice answers the scout at a fork «Решай сам».
    protected override bool LeavesTheForkToTheScout => true;

    protected override void Decide(BotContext bot)
    {
        _advisor ??= new Advisor(_data.Value);
        _advisor.Update(bot.Sim);
        Following = null;
        if (_course is not null && bot.World.StewardCourse != bot.Sim.Content.Steward.IndexOf(_course))
        {
            // Step 3a, wave 3а.6: the steward's course once, before anything else (the command runs in the next tick).
            bot.Enqueue(new Core.Sim.SetStewardCourseCommand(_course));
        }

        if (_sells)
        {
            SellSurplus(bot, SettlerStrategy.KeepSurplus); // the probe of AX43: design's trade, and nothing else of design
        }

        if (_advisor.Problem is { } problem && Follow(bot, problem.Conditions, problem))
        {
            Following = problem.Def.Id;
            return;
        }

        if (_advisor.Next is { } step && Follow(bot, step.Conditions, null))
        {
            Following = step.Def.Id;
            return;
        }

        if (_advisor.Next is null && _advisor.Arc is { } arc && FollowArc(bot, arc.Milestone))
        {
            Following = arc.Milestone.Id;
            return;
        }

        bot.Wait("hints_say_wait");
    }

    // Step 2 wave 2.5: the arc's next milestone once the way has nothing ready — a camp to find is scouted (after a raid, on its track), a
    // camp to punish or the stronghold to take is a campaign; a raid or the Horde to beat off, and the town, are waited for.
    private bool FollowArc(BotContext bot, MilestoneDef milestone)
    {
        switch (milestone.Kind)
        {
            case MilestoneKinds.CampFound:
                return ScoutACamp(bot);
            case MilestoneKinds.CampPlundered when milestone.Stands && Core.Raids.StandRules.Found(bot.Sim).Count > 0 && GoalTargetsAStand(bot):
                return true; // step 3b, wave 3б.9: «punish_camp» counts a stand burnt, and a stand found is the nearer deed
            case MilestoneKinds.CampPlundered or MilestoneKinds.StrongholdTaken:
                return GoalTargetsAnArmy(bot);
            default:
                bot.Wait("hint_arc_waits:" + milestone.Kind);
                return false;
        }
    }

    // Step 2 wave 2.5: «Исправить» of a problem the goals panel did not have — the command goes to the simulation, a building is placed
    // where the bot places every building, the hero gathers, a card that needs the player's pick is what «+» does by the bot's hands.
    private static bool PressFix(BotContext bot, ProblemState problem)
    {
        FixAction action = AdvisorFixes.Resolve(bot.Sim, problem);
        switch (action.Intent)
        {
            case FixIntent.Command:
                bot.Enqueue(action.Command!);
                return true;
            case FixIntent.Place:
                return Build(bot, action.Id!);
            case FixIntent.Gather:
                Grind(bot, action.Id!, 20);
                return true;
            case FixIntent.Select:
                return bot.World.Buildings.Has(action.Target) && bot.Staff(action.Target, bot.WorkSlots(action.Target), planned: false);
            default:
                return false;
        }
    }

    // Acts on the first unmet condition it can act on; false when there is nothing to do for it by hand. The conditions of the goals
    // panel keep their old helpers (the novice's measure moves only where the advisor differs); a problem of a new kind presses its fix.
    private bool Follow(BotContext bot, IReadOnlyList<ConditionState> conditions, ProblemState? problem)
    {
        foreach (ConditionState c in conditions)
        {
            if (c.Met)
            {
                continue;
            }

            switch (c.Condition.Kind)
            {
                case AdviceConditionKind.Trade or AdviceConditionKind.EnemyNear or AdviceConditionKind.Prosperity when problem is not null:
                    // Step 3a, wave 3а.3: «мало достатка» — its «Исправить» places the well or the market, or lays the road it names.
                    return PressFix(bot, problem);
                case AdviceConditionKind.Item:
                    Grind(bot, c.Condition.Id!, (int)Math.Max(1, c.Target - c.Current));
                    return true;
                case AdviceConditionKind.Building when c.Condition.Id == "mine":
                    // Concept rework 1b («iron_chain»): "a mine stands on an ore vein; beyond your land an outpost goes first" — the hint's
                    // words, done the way the design bot does them. A map without a vein in reach leaves the step to the next condition.
                    if (NearestVein(bot) is not { } vein || Math.Max(Math.Abs(vein.X - bot.CenterTile.X), Math.Abs(vein.Y - bot.CenterTile.Y)) > MineReach)
                    {
                        continue;
                    }

                    KeepMine(bot, MineReach);
                    return true;
                case AdviceConditionKind.Building:
                    // Wave 3: "town hall II" is the next level of the one that stands (the inspector's Upgrade), not a second hall.
                    return c.Condition.Level > 1 && bot.Count(c.Condition.Id!) > 0 ? UpgradeOne(bot, c.Condition.Id!) : Build(bot, c.Condition.Id!);
                case AdviceConditionKind.FreePlaces:
                    return Build(bot, "house");
                case AdviceConditionKind.FoodDays:
                    // "Food runs short — lay out a field": a field when there is none or the farmers outnumber two per field (the
                    // panel's title asks for one), then the hero picks berries and hands them in.
                    if (UnderConstruction(bot, "field") == 0 && bot.Count("field") < Math.Max(1, (bot.CountProfession("farmer") + 1) / 2)
                        && Build(bot, "field"))
                    {
                        return true;
                    }

                    HandInFood(bot, atLeast: 10);
                    Grind(bot, "berries", 20);
                    return true;
                case AdviceConditionKind.Workers:
                    // "click the field and press +".
                    foreach (Core.Entities.EntityId building in bot.Own(c.Condition.Id!))
                    {
                        if (bot.Staff(building, 1))
                        {
                            return true;
                        }
                    }

                    bot.Wait("hint_no_free_worker");
                    return false;
                case AdviceConditionKind.Places:
                    // "The farmers need more fields": the work place of the trade the hint names.
                    return Build(bot, c.Condition.Id == "farmer" ? "field" : c.Condition.Id!);
                case AdviceConditionKind.StorageBelow:
                    return Build(bot, "storage");
                case AdviceConditionKind.BelowLimit:
                    // Wave 3: "upgrade the houses": the era allows no more of them.
                    return UpgradeOne(bot, c.Condition.Id!);
                case AdviceConditionKind.Harvest or AdviceConditionKind.WinterFood:
                    // Wave 3: "more farmers, and fields for them" — a farmer more by a field's "+" while the fields have a free place
                    // (step 2 wave 2.3в: no want to raise), else a field while the era allows one; in winter the fields sleep and
                    // nothing helps by hand.
                    if (!Core.Economy.Seasons.FieldsGrow(bot.Sim))
                    {
                        continue;
                    }

                    int farmers = bot.CountProfession("farmer");
                    int places = bot.Own("field").Sum(bot.WorkSlots);
                    if (farmers < places && farmers >= Wants.WantOf(bot.Sim, bot.Content.Labor.WantIndexOf("farmer")) && KeepFarmers(bot, farmers + 1))
                    {
                        return true;
                    }

                    if (farmers >= places && Build(bot, "field"))
                    {
                        return true;
                    }

                    continue;
                case AdviceConditionKind.Firewood:
                    // Wave 3: "firewood for the winter" (step 2 wave 2.3в: the lumberjacks come by themselves, no want to raise; the
                    // novice leaves the hold as it is, like before): the hero chops.
                    Grind(bot, "wood", (int)Math.Max(10, c.Target - c.Current));
                    return true;
                case AdviceConditionKind.Militia:
                    // Concept rework 1b: "the orcs are at the walls — the raid panel's «Militia»", once per alarm.
                    CallMilitiaOnRaid(bot);
                    return true;
                case AdviceConditionKind.Guarded:
                    // Wave 3 (AO14): "one guard or archer is enough" after a raid that met no soldier.
                    return GetSoldier(bot, 1);
                case AdviceConditionKind.Soldiers:
                    // Wave 3: "a fighter needs a weapon (a sword from the forge or a bow); recruit at the barracks with +" — the
                    // caravan sells no weapons before the town, so the novice makes a bow (boards in the forge).
                    return GetSoldier(bot, (int)(c.Target - c.Current));
                case AdviceConditionKind.Scouted:
                    // Wave 4b (Г8): "a scout lodge and «Разведать» on a camp of the map" — or the hero walks to the camp.
                    if (ScoutACamp(bot))
                    {
                        return true;
                    }

                    continue;
                case AdviceConditionKind.CampTaken:
                    // Wave 4b (Г8): "take a camp with a campaign": six soldiers, then «Выступить» and «Штурм!» as the panel says.
                    if (GoalTargetsAnArmy(bot))
                    {
                        return true;
                    }

                    continue;
                case AdviceConditionKind.StandTaken:
                    // Step 3b, wave 3б.9 (A2-17, «burn_stand»): "a small army without engines; march once the card says «равные силы»".
                    if (GoalTargetsAStand(bot))
                    {
                        return true;
                    }

                    continue;
                case AdviceConditionKind.Blueprint:
                    // Wave 4b (Г8): "the blueprint lies in the ruins, or a friend sells it": the hero opens ruins and chests.
                    if (SeekFame(bot, maxTiles: 400))
                    {
                        return true;
                    }

                    continue;
                default:
                    // Residents, an era, raids: nothing to do by hand; the next condition may still be.
                    continue;
            }
        }

        return false;
    }

    // Wave 4b (Г8, «scout_camp»): a scout lodge (the village era), then its scout to the nearest camp the map shows; a camp the fog still
    // hides is walked to by the hero (its sight counts as a report too). Concept rework step 1 (Р5, the panel's words): after a raid, «Пойти
    // по следу» first, and the raid's camp is waited for. False when nothing can be done now (no camp, no lodge yet).
    private bool ScoutACamp(BotContext bot)
    {
        if (Core.Raids.Scouting.TrackSource(bot.Sim) is var source and not 0)
        {
            FollowTheTrack(bot, source);
            bot.Wait("hint_track_out");
            return true;
        }

        if (!TryNearestCamp(bot, out Core.Factions.SettlementRecord camp))
        {
            return false;
        }

        if (bot.Count("scout_lodge") == 0)
        {
            return Build(bot, "scout_lodge");
        }

        if (Core.Raids.Scouting.IsKnownCamp(bot.Sim, camp.Id))
        {
            foreach (Core.Entities.EntityId lodge in bot.Own("scout_lodge"))
            {
                if (BotQueries.IsActive(bot, lodge) && Core.Raids.Scouting.WhyNot(bot.Sim, lodge, camp.Id) is null)
                {
                    bot.Enqueue(new Core.Raids.ScoutCommand(lodge, camp.Id));
                    return true;
                }
            }

            bot.Wait("hint_scout_out");
            return true;
        }

        if (bot.Task == HeroTaskKind.None && bot.HeroFree && !bot.AlarmOn)
        {
            bot.ExploreTo(camp.X, camp.Y, 20);
        }

        return true;
    }

    // Wave 4b (Г8, «take_warcamp»; the arc's «punish_camp» and «take_stronghold»): a few soldiers, then the campaign of the first camp the
    // player sees, one after another. Step 3a wave 3а.3б (AX14): only while the camp's card tells the strength at least «равные силы».
    private bool GoalTargetsAnArmy(BotContext bot)
    {
        if (bot.Soldiers() < 6)
        {
            return GetSoldier(bot, 6 - bot.Soldiers());
        }

        if (RaidState == RaidStage.Done && bot.Tick - RaidDoneTick >= bot.TicksPerDay)
        {
            ResetRaid();
        }

        if (RaidState == RaidStage.None && TooWeakToMarch(bot))
        {
            return false;
        }

        RunCampaign(bot, CampaignTactic.Auto);
        return true;
    }

    // Step 3b, wave 3б.9 (A2-17, «burn_stand»): six soldiers, then the campaign on the found stand once its card says «равные силы»
    // (StrategyBase.BurnTheStand); while it is out, the novice waits for it. False when no stand is found or the army is too weak for it.
    private bool GoalTargetsAStand(BotContext bot)
    {
        if (StandCampaignOut)
        {
            bot.Wait("hint_stand_campaign_out");
            return true;
        }

        if (LeavesStands || Core.Raids.StandRules.Found(bot.Sim).Count == 0 || RaidState is not RaidStage.None and not RaidStage.Done)
        {
            return false;
        }

        if (bot.Soldiers() < 6)
        {
            return GetSoldier(bot, 6 - bot.Soldiers());
        }

        return BurnTheStand(bot);
    }

    /// <summary>Step 3a wave 3а.3б (AX14): the days the novice held a campaign back because the camp's card told less than <see cref="MarchBand"/>.</summary>
    public int DaysHeldBack { get; private set; }

    /// <summary>
    /// Step 3a wave 3а.3б (AX14): the strength in words the novice marches on — the one the advisor's war plan asks for (the
    /// <c>army_strength</c> condition of <c>take_warcamp</c>'s <c>when</c> in data/ui/advisor.json: «равные силы»).
    /// </summary>
    public static Core.Raids.StrengthBand MarchBand => (Core.Raids.StrengthBand)Data.Steps.SelectMany(s => s.When ?? [])
        .First(c => c.Kind == AdviceConditionKind.ArmyStrength).Count;

    private long _heldBackDay = -1;
    private Core.Raids.StrengthBand? _heldBackBand;

    // Step 3a wave 3а.3б (AX14): before «Выступить» the camp's card tells the strength in words (CampaignEstimate with the default
    // fighters: the target card's «Силы: …» and «Что поможет: ещё бойцы»). A novice who reads it marches on «равные силы» or «перевес»
    // only; on «опасно» or «безнадёжно» he waits for the army to grow (the advisor's «Дальше» no longer offers the war camp then either).
    // Before, the bot marched with any six soldiers, lost them, recruited six more and marched again: 11–21 lost campaigns in 90 days.
    private bool TooWeakToMarch(BotContext bot)
    {
        if (!TryNearestCamp(bot, out Core.Factions.SettlementRecord camp)
            || Core.Raids.CampaignEstimate.Of(bot.Sim, camp.Id, Core.Raids.CampaignRules.DefaultFighters(bot.Sim)) is not { } estimate
            || estimate.Band >= MarchBand)
        {
            _heldBackBand = null;
            return false;
        }

        if (_heldBackDay != bot.Day)
        {
            _heldBackDay = bot.Day;
            DaysHeldBack++;
        }

        if (_heldBackBand != estimate.Band)
        {
            _heldBackBand = estimate.Band;
            bot.Note($"campaign: held back on day {bot.Day}, the card of camp {camp.Id} says {estimate.Band} with {estimate.Fighters} fighters");
        }

        bot.Wait("hint_army_weak:" + estimate.Band);
        return true;
    }

    // Upgrades the lowest-level finished building of the type whose next level the settlement may build; the hero gathers what is
    // missing for it. False when none can go up (the next era is what helps then).
    private static bool UpgradeOne(BotContext bot, string id)
    {
        Core.Content.BuildingDef def = bot.Def(id);
        Core.Entities.EntityId best = Core.Entities.EntityId.None;
        int bestLevel = int.MaxValue;
        foreach (Core.Entities.EntityId b in bot.Own(id))
        {
            Core.Buildings.Building building = bot.World.Buildings.Get(b);
            if (building.State == Core.Buildings.BuildingState.Active && building.Level < def.Levels.Count && building.Level < bestLevel
                && Core.Buildings.Construction.MeetsRequirements(bot.Sim, def.Levels[building.Level]))
            {
                (best, bestLevel) = (b, building.Level);
            }
        }

        if (best == Core.Entities.EntityId.None)
        {
            bot.Wait("hint_no_upgrade:" + id);
            return false;
        }

        if (bot.Upgrade(best))
        {
            return true;
        }

        string missing = bot.Missing(id, bestLevel + 1);
        if (missing.Length == 0 || missing == Core.Economy.FoodSupply.TaxItem)
        {
            bot.Wait("hint_upgrade_waits:" + id);
            return false;
        }

        // The Upgrade button names what is missing; boards and blocks come from the workshop the build menu says makes them.
        if (WorkshopOf(missing) is { } workshop)
        {
            return Make(bot, workshop);
        }

        Grind(bot, missing, def.Levels[bestLevel].Cost.First(c => c.Item == missing).Count - bot.Stock(missing) + 5);
        return true;
    }

    private static bool GetSoldier(BotContext bot, int missing)
    {
        if (bot.Count("barracks") == 0)
        {
            return Build(bot, "barracks");
        }

        Core.Entities.EntityId barracks = bot.Own("barracks")[0];
        if (bot.Stored("sword") > 0 && bot.Recruit(barracks, "guard"))
        {
            return true;
        }

        if (bot.Stored("bow") > 0 && bot.Recruit(barracks, "archer"))
        {
            return true;
        }

        if (bot.Count("forge") == 0)
        {
            return Build(bot, "forge");
        }

        if (bot.Stored("lumber") < 3)
        {
            return Make(bot, "sawmill");
        }

        foreach (Core.Entities.EntityId forge in bot.Own("forge"))
        {
            if (bot.World.Buildings.Get(forge).State == Core.Buildings.BuildingState.Active)
            {
                bot.Staff(forge, 1, planned: false);
                bot.KeepWorkshopUpTo(forge, "recipe_bow", Math.Max(1, missing - bot.Stored("bow"))); // the bows the line asks for, no more
            }
        }

        return true;
    }

    // How full the storages may be before the novice makes room for a workshop's product (the storage-full warning of the panel).
    private const int StorageFullPermille = 900;

    // The farthest vein (tiles from the center) the novice walks to for the mine of «iron_chain» (the design bot's reach).
    private const int MineReach = 220;

    private static string? WorkshopOf(string item) => item switch
    {
        "lumber" => "sawmill",
        "stone_block" => "stonecutter",
        _ => null,
    };

    // A workshop that stands gets a worker; without one it is built first.
    private static bool Make(BotContext bot, string workshop)
    {
        if (bot.Count(workshop) == 0)
        {
            return Build(bot, workshop);
        }

        // The workshop puts what it makes into a storage: with the storages full the storage window says "build or upgrade one".
        if (StorageFill.Capture(bot.Sim) is { Capacity: > 0 } fill && fill.Permille >= StorageFullPermille && Build(bot, "storage"))
        {
            return true;
        }

        foreach (Core.Entities.EntityId shop in bot.Own(workshop))
        {
            if (bot.World.Buildings.Get(shop).State == Core.Buildings.BuildingState.Active)
            {
                bot.Staff(shop, 1, planned: false); // it works by itself up to the data's hold of its product (step 2 wave 2.3в)
            }
        }

        // The workshop's input (the wood of the boards, the stone of the blocks) must lie in a storage: the hero hands in what it
        // carries, or brings more while the stock is low.
        foreach (Core.Content.ItemAmountDef input in bot.Content.RecipesOf(workshop).Take(1).SelectMany(r => r.Inputs))
        {
            if (bot.Stored(input.Item) < input.Count * 10 && bot.Backpack(input.Item) > 0)
            {
                if (bot.Task == HeroTaskKind.None && bot.HeroFree)
                {
                    bot.DepositAll();
                }
            }
            else if (bot.Stock(input.Item) < input.Count * 10)
            {
                Grind(bot, input.Item, input.Count * 20);
            }
        }

        return true;
    }

    // Places the building when the build menu lets it; otherwise the hero gathers what the menu says is missing. A building under
    // construction is waited for (the goal ticks off once it stands).
    private static bool Build(BotContext bot, string id)
    {
        if (UnderConstruction(bot, id) > 0)
        {
            bot.Wait("hint_building:" + id);
            return true;
        }

        if (!bot.Meets(id))
        {
            bot.Wait("hint_requirement:" + id);
            return false;
        }

        // Wave 3: at the era's limit the build menu says so and the house panel says "upgrade".
        if (Core.Buildings.Construction.EraLimitOf(bot.Sim, bot.Def(id)) is >= 0 and var limit && Core.Buildings.Construction.CountOwned(bot.Sim, id) >= limit)
        {
            return UpgradeOne(bot, id);
        }

        if (!bot.CanAfford(id))
        {
            // The build menu names what is missing; boards and blocks come from the workshop it says makes them (concept rework 1b:
            // the chapel of the town's ladder asks for blocks).
            string missing = bot.Missing(id);
            if (WorkshopOf(missing) is { } workshop)
            {
                return Make(bot, workshop);
            }

            Grind(bot, missing, bot.Def(id).Levels[0].Cost.First(c => c.Item == missing).Count - bot.Stock(missing) + 5);
            return true;
        }

        bot.TryPlace(id, bot.HasCenter ? 3 : 2, bot.HasCenter ? 30 : 12, bot.HasCenter ? null : bot.HeroTile);
        return true;
    }
}
