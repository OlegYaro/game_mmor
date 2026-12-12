using System.Globalization;
using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Sim;

namespace Game.Ui;

/// <summary>
/// The words of the campaign window (wave 5b-2, ADR 0029; 06_siege_research §3.5 «оценка сил словами», 07_critic_siege С19 «пока вас нет»):
/// before the march — the strength in words, the garrison as a range or counted, the walls, who goes and with how much food, who stays home,
/// whether a raid may come meanwhile and what would help; while out — the phase, the time to the next step, the food left. Godot-free (the
/// translation comes in as a function), so the tests read the same lines.
/// </summary>
public static class CampaignText
{
    /// <summary>The lines before the march on <paramref name="camp"/> with <paramref name="fighters"/>, translated by <paramref name="tr"/>.</summary>
    public static string Before(Simulation sim, SettlementRecord camp, IReadOnlyList<EntityId> fighters, Func<string, string> tr)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(fighters);
        ArgumentNullException.ThrowIfNull(tr);
        if (CampaignEstimate.Of(sim, camp.Id, fighters) is not { } e)
        {
            return string.Empty;
        }

        var lines = new List<string>
        {
            tr("ui.campaign.strength") + ": " + tr("ui.campaign.band." + BandName(e.Band)),
            e.Seen
                ? Format(tr("ui.campaign.garrison_seen"), e.GarrisonLow)
                : Format(tr("ui.campaign.garrison_guess"), e.GarrisonLow, e.GarrisonHigh),
            Defences(e, tr),
            Format(tr(e.Ram ? "ui.campaign.going_ram" : "ui.campaign.going"), e.Fighters, e.FoodDays),
            Format(tr("ui.campaign.stay_home"), e.StayHome) + " " + tr(e.RaidPossible ? "ui.campaign.raid_possible" : "ui.campaign.raid_unlikely"),
        };

        // «Что изменит» (06 §3.5): what would turn the words — a ram against a wall, more soldiers, the camp's war party away.
        var helps = new List<string>();
        if (e.Walled && !e.Ram)
        {
            helps.Add(tr("ui.campaign.help.ram"));
        }

        if (e.Band != StrengthBand.Advantage)
        {
            helps.Add(tr("ui.campaign.help.soldiers"));
        }

        helps.Add(tr(e.ArmyAway ? "ui.campaign.help.army_away_now" : "ui.campaign.help.army_away"));
        lines.Add(tr("ui.campaign.helps") + ": " + string.Join(", ", helps));

        // Wave 6, step 4 wave 4.13: the second aim — what taking this camp gives (the income a day) and costs (the relation, the hold, the retake).
        lines.Add(FactionsText.TakeLine(sim, camp, tr));
        return string.Join('\n', lines);
    }

    /// <summary>The lines of the campaign <paramref name="party"/> out against <paramref name="camp"/>, translated by <paramref name="tr"/>.</summary>
    public static string Out(Simulation sim, GameWorld world, PartyRecord party, SettlementRecord camp, Func<string, string> tr)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(party);
        ArgumentNullException.ThrowIfNull(tr);
        string phase = PhaseKey(sim, party);
        string line = tr(phase) + " — " + tr("ui.player_raid.mode." + FactionNames.AssaultModes[(int)camp.AssaultMode]);
        if (party.Phase == CampaignPhase.Withdraw && party.Outcome != CampaignOutcome.None)
        {
            line += " (" + tr("ui.campaign.outcome." + CampaignRules.NameOf(party.Outcome)) + ")";
        }

        long due = party.Phase == CampaignPhase.March && CampaignRules.IsOffMap(sim, party) ? party.ArriveTick
            : party.Phase == CampaignPhase.Withdraw && party.ReturnTick != FactionTable.Never ? party.ReturnTick
            : FactionTable.Never;
        if (due != FactionTable.Never)
        {
            line += " — " + Format(tr("ui.campaign.due"), Clock(sim, due - sim.Tick));
        }

        var lines = new List<string> { line };
        if (party.Phase != CampaignPhase.Muster)
        {
            int residents = RaidTactics.MembersOf(world, party.Id).Count(m => world.Residents.Has(m) && sim.Entities.IsAlive(m));
            long perDay = (long)residents * sim.Content.Campaign.FoodPerFighterPerDay;
            long food = CampaignRules.FoodLeft(sim.Content, party);
            lines.Add(party.Train is not null ? Stripes(sim, tr) // step 4, wave 4.10: the train's stripes in words
                : party.HungryTick != FactionTable.Never ? tr("ui.campaign.hungry")
                : Format(tr("ui.campaign.food_left"), perDay <= 0 ? sim.Content.Campaign.SupplyDays : food / perDay, food));
        }

        if (party.Phase is CampaignPhase.Camp or CampaignPhase.March && CampaignEstimate.Of(sim, camp.Id, Living(sim, world, party)) is { } e)
        {
            lines.Add(tr("ui.campaign.strength") + ": " + tr("ui.campaign.band." + BandName(e.Band)));
        }

        return string.Join('\n', lines);
    }

    /// <summary>
    /// Iteration 2 (Б9, Б10, 03_combat_design §4.3): what is known of the camp's garrison — counted while in sight, a range with the age of
    /// the intel («≈ 6–10, видели 3 дн. назад»), or «неизвестно» with the range usual for a camp of its level — and its gate's level.
    /// </summary>
    public static string Intel(Simulation sim, CampaignEstimate e, Func<string, string> tr)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(e);
        ArgumentNullException.ThrowIfNull(tr);
        string garrison = e.Seen ? Format(tr("ui.campaign.garrison_seen"), e.GarrisonLow)
            : e.IntelAgeTicks < 0 ? Format(tr("ui.campaign.intel.unknown"), e.GarrisonLow, e.GarrisonHigh)
            : Format(tr("ui.campaign.intel.seen_days"), e.GarrisonLow, e.GarrisonHigh, e.IntelAgeTicks / Math.Max(1, sim.Calendar.TicksPerDay));
        string defences = Defences(e, tr);
        return garrison + "\n" + (e.GateLevel > 0 ? Format(tr("ui.campaign.intel.gate"), e.GateLevel) + ", " + defences : defences);
    }

    /// <summary>
    /// Step 3b, wave 3б.10 (AX54); step 4 wave 4.1 (AX54 (а), AX56 (б)): true when <paramref name="fighters"/> are named and nobody who
    /// would go can set the hall on fire — Core counts them (<see cref="CampaignRules.BurnersOf"/>: the melee fighters and the
    /// <paramref name="militia"/> villagers; the chief is a banner, AX64). The card of a march to burn then says «сжечь нечем» instead of promising an
    /// advantage; a warning, not a refusal.
    /// </summary>
    public static bool NoBurners(Simulation sim, IReadOnlyList<EntityId> fighters, int militia)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(fighters);
        return fighters.Count > 0 && CampaignRules.BurnersOf(sim, fighters, militia) == 0;
    }

    /// <summary>Iteration 2 (Б9): «что поможет» from the estimate's hints (<see cref="CampaignEstimate.Hints"/>), most useful first; empty without hints.</summary>
    public static string Hints(CampaignEstimate e, Func<string, string> tr)
    {
        ArgumentNullException.ThrowIfNull(e);
        ArgumentNullException.ThrowIfNull(tr);
        return e.Hints is { Count: > 0 } hints ? tr("ui.campaign.helps") + ": " + string.Join(", ", hints.Select(h => tr("ui.campaign.hint." + h))) : string.Empty;
    }

    /// <summary>
    /// Step 4, wave 4.10 (A3-19): the wagon train <paramref name="size"/> for <paramref name="fighters"/> fighters — «Обоз средний: еда на 6 дн.
    /// (144), осадный запас до 100, повозок 2»; empty without the train in the data.
    /// </summary>
    public static string Wagon(Simulation sim, WagonSize size, int fighters, Func<string, string> tr)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(tr);
        if (sim.Content.Campaign.Wagon?.SizeOf((int)size) is not { } def)
        {
            return string.Empty;
        }

        long food = (long)Math.Max(0, fighters) * sim.Content.Campaign.FoodPerFighterPerDay * def.FoodDays;
        return Format(tr("ui.campaign.wagon"), tr("ui.target.wagon." + WagonRules.NameOf(size)), def.FoodDays, food, def.Stock, WagonRules.WagonsFor(sim, fighters));
    }

    /// <summary>
    /// Step 4, wave 4.10 (A3-19): the two stripes of the army's banner in words — «Еда: 4,5 из 6 дн. · Запас: 60 из 100»; with hunger «Голод 5 ч»;
    /// empty without a campaign with a train.
    /// </summary>
    public static string Stripes(Simulation sim, Func<string, string> tr)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(tr);
        if (WagonRules.StripesOf(sim) is not { } s)
        {
            return string.Empty;
        }

        string food = s.HungryHours >= 0 ? Format(tr("ui.campaign.stripes.hungry"), s.HungryHours)
            : Format(tr("ui.campaign.stripes.food"), s.FoodTenths / 10, s.FoodTenths % 10, s.FoodDays);
        return food + " · " + Format(tr("ui.campaign.stripes.stock"), s.Stock, s.StockMax) + Stretchers(sim, tr);
    }

    /// <summary>
    /// Step 4, wave 4.17 (A3-29): « · Носилки: 3 из 12» — the wounded the wagons of the campaign out carry and their places; empty without a campaign
    /// or without places.
    /// </summary>
    public static string Stretchers(Simulation sim, Func<string, string> tr)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(tr);
        if (sim.World is not { } world || !CampaignRules.TryGet(world, out Core.Factions.PartyRecord party))
        {
            return string.Empty;
        }

        int places = Core.Army.WoundedRules.WagonPlaces(sim, party.Id);
        return places > 0 ? " · " + Format(tr("ui.campaign.stripes.wounded"), Core.Army.WoundedRules.InWagon(sim, party.Id), places) : string.Empty;
    }

    /// <summary>Iteration 2 (Б9, 03 §4.3 «72 еды на 3 дня»): the food the campaign takes and for how many days.</summary>
    public static string Food(CampaignEstimate e, Func<string, string> tr)
    {
        ArgumentNullException.ThrowIfNull(e);
        ArgumentNullException.ThrowIfNull(tr);
        return Format(tr("ui.campaign.food_need"), e.FoodNeed, e.FoodDays);
    }

    /// <summary>
    /// Iteration 2 (Б9, 03 §4.3 «≈ 9 ч игры (5,6 мин на ×1)»): a span of <paramref name="ticks"/> in game hours and in real minutes at ×1, to a tenth.
    /// </summary>
    public static string Travel(Simulation sim, long ticks, Func<string, string> tr)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(tr);
        long perHour = Math.Max(1, sim.Calendar.TicksPerDay / Core.Sim.Calendar.HoursPerDay);
        long hours = Math.Max(0, ticks + (perHour / 2)) / perHour;
        long tenths = Math.Max(0, ticks) * 10 / Math.Max(1, (long)sim.Content.Time.TicksPerSecond * 60);
        return Format(tr("ui.campaign.travel"), hours, string.Create(CultureInfo.InvariantCulture, $"{tenths / 10},{tenths % 10}"));
    }

    /// <summary>
    /// Iteration 2 (Б9, 03 §4.2): the muster at the banner — «Собрано 5 из 6, ждём «Имя» — 12 с», with the threat at home that holds it
    /// («выступим через 40 с» or «выступим, когда минует тревога»). <paramref name="nameOf"/> names a fighter that is late.
    /// </summary>
    public static string Muster(Simulation sim, CampaignMuster muster, Func<EntityId, string> nameOf, Func<string, string> tr)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(muster);
        ArgumentNullException.ThrowIfNull(nameOf);
        ArgumentNullException.ThrowIfNull(tr);
        int perSecond = Math.Max(1, sim.Content.Time.TicksPerSecond);
        string line = muster.Late.Count == 0 ? Format(tr("ui.army.muster.all"), muster.Gathered, muster.Total)
            : Format(tr("ui.army.muster.waiting"), muster.Gathered, muster.Total, nameOf(muster.Late[0]), (muster.TicksLeft + perSecond - 1) / perSecond);
        return muster.DepartsIn switch
        {
            0 => line,
            < 0 => line + "\n" + tr("ui.campaign.held.muster"),
            _ => line + "\n" + Format(tr("ui.army.muster.departs"), (muster.DepartsIn + perSecond - 1) / perSecond),
        };
    }

    /// <summary>
    /// Iteration 2 (Б11, 03 §4.2 «+4 ополченца: −4 работника на время похода, ≈ −180 зол. производства»): the price of the militia a campaign
    /// would take, or why none may go.
    /// </summary>
    public static string Militia(CampaignMilitia militia, Func<string, string> tr)
    {
        ArgumentNullException.ThrowIfNull(militia);
        ArgumentNullException.ThrowIfNull(tr);
        if (militia.Refusal is not null && militia.Villagers.Count == 0)
        {
            return tr("ui.army.militia.none." + militia.Refusal);
        }

        return militia.Villagers.Count == 0 ? Format(tr("ui.army.militia.room"), militia.Room)
            : Format(tr("ui.army.militia.price"), militia.Villagers.Count, militia.WorkGold, militia.Room);
    }

    /// <summary>
    /// Step 4, wave 4.15 (A3-04): the stages of a campaign on <paramref name="settlement"/> in one line — «✓ Разведка → ✗ Подготовка → [Осада] →
    /// Штурм»: ✓ met, ✗ passed without the goal, the stage now in brackets. Before the campaign (<paramref name="plan"/> null) the stage it would start
    /// at. Empty without the stages in the data.
    /// </summary>
    public static string StageStrip(Simulation sim, int settlement, CampaignPlan? plan, Func<string, string> tr)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(tr);
        if (sim.Content.Campaign.Stages is null)
        {
            return string.Empty;
        }

        CampaignStage now = plan?.Stage ?? CampaignPlanRules.PreviewStage(sim, settlement);
        return string.Join(" → ", CampaignPlanRules.StagesOf(sim, settlement).Select(s =>
        {
            string name = tr("ui.stage." + CampaignPlanRules.StageNames[(int)s]);
            return plan?.IsMet(s) == true ? "✓ " + name : plan?.IsMissed(s) == true ? "✗ " + name : s == now ? "[" + name + "]" : name;
        }));
    }

    /// <summary>
    /// Step 4, wave 4.15: the goal of the stage now — «Цель этапа: 1 дн. осады с приказом дня…», or «Все этапы позади: 3 из 4, слава +45»; empty
    /// without the stages in the data.
    /// </summary>
    public static string StageGoal(Simulation sim, int settlement, CampaignPlan? plan, Func<string, string> tr)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(tr);
        if (sim.Content.Campaign.Stages is not { } def)
        {
            return string.Empty;
        }

        CampaignStage now = plan?.Stage ?? CampaignPlanRules.PreviewStage(sim, settlement);
        return now switch
        {
            CampaignStage.Scouting => Format(tr("ui.stage.goal.scouting"), def.ScoutDetail, def.DetailLooks.Count, CampaignPlanRules.MockupOf(sim, settlement)?.Detail ?? 0),
            CampaignStage.Siege => Format(tr("ui.stage.goal.siege"), def.SiegeDays),
            CampaignStage.Done when plan is not null => Format(tr("ui.stage.goal.done"), System.Numerics.BitOperations.PopCount((uint)plan.Met),
                CampaignPlanRules.StagesOf(sim, settlement).Count, plan.Glory),
            CampaignStage.Preparation or CampaignStage.Storm or CampaignStage.Hall => tr("ui.stage.goal." + CampaignPlanRules.StageNames[(int)now]),
            _ => string.Empty,
        };
    }

    /// <summary>
    /// Step 4, wave 4.15: the camp's mock-up — «Макет лагеря (осмотров 2, подробность 2 из 3)», then what it knows («гарнизон ~6–9 · ворота ур. 1 · стены ур.
    /// 1 · башен 2 · котёл над воротами · стрелков 3») and what another look adds; «не разведан» without a look.
    /// </summary>
    public static string Mockup(CampMockup? mockup, Func<string, string> tr)
    {
        ArgumentNullException.ThrowIfNull(tr);
        if (mockup is not { Detail: > 0 } m)
        {
            return tr("ui.mockup.none");
        }

        var parts = new List<string>
        {
            Format(tr("ui.mockup.garrison"), m.GarrisonLow, m.GarrisonHigh),
            m.GateLevel > 0 ? Format(tr("ui.mockup.gate"), m.GateLevel) : tr("ui.mockup.no_gate"),
            m.WallLevel > 0 ? Format(tr("ui.mockup.walls"), m.WallLevel) : tr("ui.mockup.no_walls"),
        };
        if (m.Detail >= 2)
        {
            parts.Add(Format(tr("ui.mockup.towers"), m.Towers));
            if (m.Cauldron)
            {
                parts.Add(tr("ui.mockup.cauldron"));
            }

            parts.Add(Format(tr("ui.mockup.shooters"), m.Shooters));
        }

        if (m.Detail >= 3)
        {
            if (m.Weak >= 0)
            {
                parts.Add(Format(tr("ui.mockup.weak"), tr(Game.Battle.BattleModeRules.DirectionKey((CompassDirection)m.Weak))));
            }

            parts.Add(Format(tr("ui.mockup.engines"), m.Engines));
        }

        string text = Format(tr("ui.mockup.title"), m.Looks, m.Detail, m.MostDetail) + "\n" + string.Join(" · ", parts);
        return m.Detail < m.MostDetail && m.Detail < 3 ? text + "\n" + tr("ui.mockup.more." + (m.Detail + 1).ToString(CultureInfo.InvariantCulture)) : text;
    }

    /// <summary>
    /// Step 4, wave 4.15: «Что взять» in one line, each item with ✓ when the army has it and ✗ when not — «Что взять: ✗ таран или катапульту · ✓ лестниц 2
    /// (12 запаса) · ✗ обоз средний». <paramref name="wagon"/> is the train chosen (<see cref="WagonSize.None"/>: none). Empty without the advice.
    /// </summary>
    public static string Advice(Simulation sim, CampaignAdvice? advice, WagonSize wagon, Func<string, string> tr)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(tr);
        if (advice is null)
        {
            return string.Empty;
        }

        int stock = sim.Content.Campaign.Wagon?.SizeOf((int)wagon)?.Stock ?? 0;
        var parts = new List<string>();
        foreach (string item in advice.Items)
        {
            (bool have, string text) = item switch
            {
                CampaignPlanRules.LaddersItem => (stock >= advice.Stock, Format(tr("ui.take.ladders"), advice.Ladders, advice.Stock)),
                CampaignPlanRules.WagonItem => (wagon >= advice.Wagon, tr("ui.target.wagon." + WagonRules.NameOf(advice.Wagon))), // «Средний обоз»
                CampaignPlanRules.CauldronItem when advice.Mockup.Weak >= 0 => (false,
                    Format(tr("ui.take.cauldron_weak"), tr(Game.Battle.BattleModeRules.DirectionKey((CompassDirection)advice.Mockup.Weak)))),
                _ => (false, tr("ui.take." + item)),
            };
            bool note = item is CampaignPlanRules.CauldronItem or CampaignPlanRules.MantletsItem; // advice, nothing to tick
            parts.Add((note ? string.Empty : have ? "✓ " : "✗ ") + text);
        }

        if (advice.HasEngine && advice.Mockup.GateLevel > 0)
        {
            parts.Insert(0, "✓ " + tr("ui.take.engine"));
        }

        return parts.Count == 0 ? string.Empty : tr("ui.take.title") + ": " + string.Join(" · ", parts);
    }

    /// <summary>The translation key of the campaign's phase now.</summary>
    public static string PhaseKey(Simulation sim, PartyRecord party)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(party);
        return party.Phase switch
        {
            CampaignPhase.Muster => "ui.campaign.phase.muster",
            CampaignPhase.March when CampaignRules.IsOffMap(sim, party) => "ui.campaign.phase.trip",
            CampaignPhase.March => "ui.campaign.phase.walk",
            CampaignPhase.Camp => "ui.campaign.phase.camp",
            CampaignPhase.Assault => "ui.campaign.phase.assault",
            CampaignPhase.Withdraw when party.ReturnTick != FactionTable.Never => "ui.campaign.phase.home",
            _ => "ui.campaign.phase.withdraw",
        };
    }

    /// <summary>The save-style name of a strength band (<c>hopeless</c>, <c>risky</c>, <c>even</c>, <c>advantage</c>).</summary>
    public static string BandName(StrengthBand band) => band switch
    {
        StrengthBand.Advantage => "advantage",
        StrengthBand.Even => "even",
        StrengthBand.Risky => "risky",
        _ => "hopeless",
    };

    // A game time span as h:mm.
    private static string Clock(Simulation sim, long ticks)
    {
        long perHour = Math.Max(1, sim.Calendar.TicksPerDay / Core.Sim.Calendar.HoursPerDay);
        long minutes = Math.Max(0, ticks) * 60 / perHour;
        return string.Create(CultureInfo.InvariantCulture, $"{minutes / 60}:{minutes % 60:D2}");
    }

    private static string Defences(CampaignEstimate e, Func<string, string> tr)
    {
        var parts = new List<string> { tr(e.Walled ? "ui.campaign.walled" : "ui.campaign.open") };
        if (e.Towers > 0)
        {
            parts.Add(Format(tr("ui.campaign.towers"), e.Towers));
        }

        if (e.Cauldron)
        {
            parts.Add(tr("ui.campaign.cauldron"));
        }

        return string.Join(", ", parts);
    }

    private static List<EntityId> Living(Simulation sim, GameWorld world, PartyRecord party) =>
        [.. RaidTactics.MembersOf(world, party.Id).Where(m => m != world.HeroEntity && Core.Combat.CombatRules.IsAlive(sim, m))];

    private static string Format(string text, params object[] args) => string.Format(CultureInfo.InvariantCulture, text, args);
}
