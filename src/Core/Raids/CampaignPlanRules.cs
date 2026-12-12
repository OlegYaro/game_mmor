using Core.Buildings;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Heroes;
using Core.Logging;
using Core.Save;
using Core.Sim;

namespace Core.Raids;

/// <summary>
/// The campaign by stages (concept rework step 4, wave 4.15, A3-04; <c>campaign.json stages</c>): Разведка → Подготовка → Осада → Штурм → Зал вождя.
/// </summary>
/// <remarks>
/// <para><b>The plan.</b> A campaign called while the data have stages carries a <see cref="CampaignPlan"/>. Its stage changes by itself with the state
/// (<see cref="Update"/>, every tick of the campaign): while it musters it is at «Разведка» until the camp's mock-up reaches
/// <see cref="CampaignStagesDef.ScoutDetail"/>, then at «Подготовка». When it sets out both are settled — met (their fame given) or missed: the scouting by
/// the mock-up then, the preparation by what went (a train when the data have trains, an engine when the camp has a gate). «Осада» is met by
/// <see cref="CampaignStagesDef.SiegeDays"/> siege days with an order or a surrender, and missed once the storm begins or the army turns home without them.
/// «Штурм» is met once the walls are passed — a gate or wall of the camp broken, its garrison fallen, a surrender, the camp plundered, burnt or taken —
/// and missed when the army turns home before. «Зал вождя» (a stronghold only) is met once its chief fell or yielded, and missed when he fled or the army turned home
/// first (the chief's fate passes the walls either way). Fame is given only for a
/// stage met (<see cref="ChiefRules.AddFame"/>, deed <see cref="ChiefDeeds.CampaignStage"/>), so a campaign that fails keeps what its stages earned,
/// and calling a muster off earns nothing.</para>
/// <para><b>The mock-up</b> (<see cref="MockupOf"/>) is the player's intel of the camp by detail: the looks at it (<see cref="IntelRecord.Looks"/>)
/// reach <see cref="CampaignStagesDef.DetailLooks"/> — the garrison, gate and walls first, then the towers, cauldron and shooters, then the weak side of
/// the wall and the engines. <b>«Что взять»</b> (<see cref="Advise"/>) is a pure function of the mock-up and the fighters that would go.</para>
/// <para>Integers only, nothing rolls.</para>
/// </remarks>
public static class CampaignPlanRules
{
    /// <summary>Item of «what to take»: look at the camp again — the mock-up is short of the scouting's detail.</summary>
    public const string ScoutItem = "scout";

    /// <summary>Item: the camp has a gate and no engine goes — a ram.</summary>
    public const string RamItem = "ram";

    /// <summary>Item: ladders for the walls (<see cref="CampaignAdvice.Ladders"/>, their stock <see cref="CampaignAdvice.Stock"/>).</summary>
    public const string LaddersItem = "ladders";

    /// <summary>Item: many shooters on the walls — mantlets against the arrows.</summary>
    public const string MantletsItem = "mantlets";

    /// <summary>Item: a cauldron over the gate — go over the walls (on the weak side when it is known).</summary>
    public const string CauldronItem = "cauldron";

    /// <summary>Item: the train of <see cref="CampaignAdvice.Wagon"/>.</summary>
    public const string WagonItem = "wagon";

    /// <summary>Item: the army is too weak for the camp — more fighters.</summary>
    public const string MoreFightersItem = "more_fighters";

    /// <summary>Log category.</summary>
    public const string LogCategory = "campaign";

    /// <summary>Save names of <see cref="CampaignStage"/> (snake_case, indexed by value, append only).</summary>
    public static IReadOnlyList<string> StageNames { get; } = ["none", "scouting", "preparation", "siege", "storm", "hall", "done"];

    // The stages in order (the hall only for a stronghold).
    private static readonly CampaignStage[] _order = [CampaignStage.Scouting, CampaignStage.Preparation, CampaignStage.Siege, CampaignStage.Storm, CampaignStage.Hall];

    /// <summary>The stages of a campaign on <paramref name="settlement"/>: the five, or four when its hall has no chief.</summary>
    public static IReadOnlyList<CampaignStage> StagesOf(Simulation sim, int settlement)
    {
        ArgumentNullException.ThrowIfNull(sim);
        bool hall = sim.World is { } world && StrategicSettlements.TryGet(world, settlement, out SettlementRecord camp) && ChiefHallRules.IsChiefLevel(sim.Content, camp);
        return hall ? _order : _order[..^1];
    }

    /// <summary>The stage a campaign on <paramref name="settlement"/> would start at now (before it is called): «Разведка» until the mock-up is detailed enough.</summary>
    public static CampaignStage PreviewStage(Simulation sim, int settlement)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.Content.Campaign.Stages is { } def && (MockupOf(sim, settlement)?.Detail ?? 0) >= def.ScoutDetail ? CampaignStage.Preparation : CampaignStage.Scouting;
    }

    /// <summary>
    /// The mock-up of <paramref name="settlement"/> from the player's intel (see the class remarks); null for a settlement unknown or without a layout.
    /// Without the stages in the data every look tells all.
    /// </summary>
    public static CampMockup? MockupOf(Simulation sim, int settlement)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || !StrategicSettlements.TryGet(world, settlement, out SettlementRecord camp)
            || SettlementMaterializer.TemplateOf(sim.Content, camp) is not { } template)
        {
            return null;
        }

        CampaignStagesDef? def = sim.Content.Campaign.Stages;
        bool known = world.Factions.Intel.TryGet(FactionIds.Player, settlement, out IntelRecord record);
        int looks = known ? Math.Max(record.Looks, record.GarrisonKnown ? 1 : 0) : 0;
        int most = def?.DetailLooks.Count ?? 3;
        int detail = def is null ? (looks > 0 ? most : 0) : def.DetailOf(looks);
        (int low, int high) = detail >= 1 ? Intel.GarrisonNow(sim, record) : (-1, -1);
        bool first = detail >= 1;
        bool second = detail >= 2;
        bool third = detail >= 3;
        return new CampMockup(settlement, looks, detail, most, low, high, first ? record.GateLevel : -1, first ? record.WallLevel : -1, second ? record.Towers : -1,
            second && record.Cauldron, second ? record.Shooters : -1, third ? WeakSide(sim.Content, template) : -1, third ? record.EnginesSeen.Count : 0);
    }

    /// <summary>
    /// «Что взять» for a campaign on <paramref name="settlement"/> with <paramref name="fighters"/> (see the class remarks); null without the stages in the
    /// data or for a settlement without a mock-up.
    /// </summary>
    public static CampaignAdvice? Advise(Simulation sim, int settlement, IReadOnlyList<EntityId> fighters)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(fighters);
        if (sim.Content.Campaign.Stages is not { } def || MockupOf(sim, settlement) is not { } mockup)
        {
            return null;
        }

        var items = new List<string>();
        if (mockup.Detail < def.ScoutDetail)
        {
            items.Add(ScoutItem);
        }

        bool engine = fighters.Any(f => Siege.SiegeWorks.IsEngine(sim, f));
        if (mockup.GateLevel > 0 && !engine)
        {
            items.Add(RamItem);
        }

        int ladders = 0;
        int stock = 0;
        if (mockup.Walled && def.MostLadders > 0 && sim.Content.Siege.LadderCost is { Count: > 0 } cost)
        {
            ladders = Math.Clamp((Math.Max(0, mockup.GarrisonHigh) + def.FightersPerLadder - 1) / def.FightersPerLadder, 1, def.MostLadders);
            stock = ladders * WagonRules.StockCost(sim, cost);
            items.Add(LaddersItem);
        }

        int hint = sim.Content.Campaign.Estimate.HintShooters;
        if (hint > 0 && mockup.Shooters >= hint)
        {
            items.Add(MantletsItem);
        }

        if (mockup.Cauldron)
        {
            items.Add(CauldronItem);
        }

        WagonSize wagon = WagonFor(sim.Content, def.AdviceFoodDays, stock);
        if (wagon != WagonSize.None)
        {
            items.Add(WagonItem);
        }

        StrengthBand band = CampaignEstimate.Of(sim, settlement, fighters)?.Band ?? StrengthBand.Hopeless;
        if (band <= StrengthBand.Risky)
        {
            items.Add(MoreFightersItem);
        }

        return new CampaignAdvice(mockup, items, ladders, stock, wagon, engine, band);
    }

    /// <summary>The plan a campaign called now starts with; null without the stages in the data (the campaign then has none, as before).</summary>
    internal static CampaignPlan? Begin(Simulation sim, int settlement) =>
        sim.Content.Campaign.Stages is null ? null : new CampaignPlan(PreviewStage(sim, settlement));

    /// <summary>The stages of the player's campaign at index <paramref name="index"/>, every tick of the campaign (see the class remarks).</summary>
    internal static void Update(Simulation sim, GameWorld world, int index)
    {
        PartyRecord party = world.Factions.PartiesList[index];
        if (party.Plan is not { } plan || sim.Content.Campaign.Stages is not { } def)
        {
            return;
        }

        if (party.Phase == CampaignPhase.Muster)
        {
            CampaignStage preview = PreviewStage(sim, party.Target);
            if (preview != plan.Stage)
            {
                world.Factions.PartiesList[index] = party with { Plan = plan with { Stage = preview } };
            }

            return;
        }

        CampaignPlan before = plan;
        bool fighting = party.Phase is CampaignPhase.Assault or CampaignPhase.Withdraw;
        bool home = party.Phase == CampaignPhase.Withdraw;
        if (!plan.IsSettled(CampaignStage.Scouting))
        {
            plan = Settle(sim, world, party, plan, CampaignStage.Scouting, (MockupOf(sim, party.Target)?.Detail ?? 0) >= def.ScoutDetail, def.ScoutingGlory);
        }

        if (!plan.IsSettled(CampaignStage.Preparation))
        {
            plan = Settle(sim, world, party, plan, CampaignStage.Preparation, Prepared(sim, party), def.PreparationGlory);
        }

        if (!plan.IsSettled(CampaignStage.Siege))
        {
            bool met = party.Siege is { } siege && ((def.SiegeDays > 0 && siege.Days >= def.SiegeDays) || siege.Surrendered);
            if (met || fighting)
            {
                plan = Settle(sim, world, party, plan, CampaignStage.Siege, met, def.SiegeGlory);
            }
        }

        bool found = StrategicSettlements.TryGet(world, party.Target, out SettlementRecord camp);
        bool hall = found && ChiefHallRules.IsChiefLevel(sim.Content, camp);
        ChiefFate fate = hall ? world.Factions.ChiefHalls.Of(party.Target).Fate : ChiefFate.None;
        if (!plan.IsSettled(CampaignStage.Storm) && fighting)
        {
            bool met = fate != ChiefFate.None || WallsPassed(sim, world, party, found ? camp : null);
            if (met || home)
            {
                plan = Settle(sim, world, party, plan, CampaignStage.Storm, met, def.StormGlory);
            }
        }

        if (hall && !plan.IsSettled(CampaignStage.Hall) && fighting && (fate != ChiefFate.None || home))
        {
            // The chief fallen or yielded meets the hall; fled, his banner is lost and the stage passes without its goal.
            plan = Settle(sim, world, party, plan, CampaignStage.Hall, fate is ChiefFate.Fallen or ChiefFate.Yielded, def.HallGlory);
        }

        plan = plan with { Stage = Current(plan, hall) };
        if (!plan.Equals(before))
        {
            world.Factions.PartiesList[index] = world.Factions.PartiesList[index] with { Plan = plan };
        }
    }

    /// <summary>The save record of <paramref name="plan"/>.</summary>
    public static CampaignPlanDto ToDto(CampaignPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        return new CampaignPlanDto(StageNames[(int)plan.Stage], [.. _order.Where(plan.IsMet).Select(s => StageNames[(int)s])],
            [.. _order.Where(plan.IsMissed).Select(s => StageNames[(int)s])], plan.Glory);
    }

    /// <summary>The plan of save record <paramref name="dto"/>; null for an unknown stage or a stage named twice (the numbers are checked by the table).</summary>
    public static CampaignPlan? FromDto(CampaignPlanDto dto)
    {
        ArgumentNullException.ThrowIfNull(dto);
        int stage = IndexOf(dto.Stage);
        int met = 0;
        int missed = 0;
        foreach (string name in dto.Met ?? [])
        {
            int s = IndexOf(name);
            if (s < (int)CampaignStage.Scouting || s > (int)CampaignStage.Hall || (met & (1 << s)) != 0)
            {
                return null;
            }

            met |= 1 << s;
        }

        foreach (string name in dto.Missed ?? [])
        {
            int s = IndexOf(name);
            if (s < (int)CampaignStage.Scouting || s > (int)CampaignStage.Hall || (missed & (1 << s)) != 0)
            {
                return null;
            }

            missed |= 1 << s;
        }

        return stage < 0 ? null : new CampaignPlan((CampaignStage)stage, met, missed, dto.Glory);
    }

    // The stage met (its fame, an event and a log line) or missed.
    private static CampaignPlan Settle(Simulation sim, GameWorld world, PartyRecord party, CampaignPlan plan, CampaignStage stage, bool met, int glory)
    {
        if (!met)
        {
            sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "The campaign ({id}) passes the stage {stage} without its goal", LogField.Of("id", party.Id),
                LogField.Of("stage", StageNames[(int)stage]));
            return plan with { Missed = plan.Missed | CampaignPlan.Bit(stage) };
        }

        ChiefRules.AddFame(sim, glory, ChiefDeeds.CampaignStage);
        world.AddCampaignEvent(sim.Tick, CampaignEventKind.StageMet, party.Target, StageNames[(int)stage], party.CampTile, glory);
        sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "The campaign ({id}) meets the stage {stage}: +{glory} fame", LogField.Of("id", party.Id),
            LogField.Of("stage", StageNames[(int)stage]), LogField.Of("glory", glory));
        return plan with { Met = plan.Met | CampaignPlan.Bit(stage), Glory = (int)Math.Min(int.MaxValue, (long)plan.Glory + Math.Max(0, glory)) };
    }

    // The first stage not settled yet (the hall only for a stronghold), or Done.
    private static CampaignStage Current(CampaignPlan plan, bool hall)
    {
        foreach (CampaignStage stage in _order)
        {
            if ((hall || stage != CampaignStage.Hall) && !plan.IsSettled(stage))
            {
                return stage;
            }
        }

        return CampaignStage.Done;
    }

    // The preparation when the army set out: a train (when the data have trains) and an engine when the mock-up knows of a gate.
    private static bool Prepared(Simulation sim, PartyRecord party)
    {
        bool train = sim.Content.Campaign.Wagon is null || party.Train is not null;
        bool gate = (MockupOf(sim, party.Target)?.GateLevel ?? 0) > 0;
        bool engine = party.Composition.Any(c => sim.Content.Get(c.Unit) is UnitDef { Engine: not null });
        return train && (!gate || engine);
    }

    // The walls passed: the camp plundered, burnt or taken, a surrender, its garrison fallen, or a gate or wall of it broken.
    private static bool WallsPassed(Simulation sim, GameWorld world, PartyRecord party, SettlementRecord? target)
    {
        if (party.Outcome is CampaignOutcome.Plundered or CampaignOutcome.Destroyed or CampaignOutcome.Subjugated || party.Siege?.Surrendered == true)
        {
            return true;
        }

        if (target is not { } camp || camp.State != SettlementState.Active)
        {
            return false;
        }

        if (camp.PlunderEndTick != FactionTable.Never)
        {
            return true;
        }

        ReadOnlySpan<EntityId> owners = world.Durabilities.Entities;
        Span<Siege.Durability> values = world.Durabilities.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (values[i].Hp == 0 && world.Buildings.TryGet(owners[i], out Building b) && b.Settlement == camp.Id
                && Construction.DefOf(sim.Content, b).Levels[0].Defense?.Kind is "gate" or "wall" or "tower")
            {
                return true;
            }
        }

        return false;
    }

    // The side of the camp's wall with the fewest towers (a tower counts two, the gate one), as a compass direction; -1 without walls.
    private static int WeakSide(ContentCatalog content, SettlementTemplateDef template)
    {
        Span<int> score = stackalloc int[4]; // north, east, south, west
        Span<bool> walled = stackalloc bool[4];
        foreach (TemplateBuildingDef entry in template.Buildings)
        {
            if (!content.TryGetId(entry.Building, out DefId id) || content.Get(id) is not BuildingDef def || entry.Level < 1 || entry.Level > def.Levels.Count
                || def.Levels[entry.Level - 1].Defense?.Kind is not { } kind || (entry.Dx == 0 && entry.Dy == 0))
            {
                continue;
            }

            int side = Math.Abs(entry.Dx) >= Math.Abs(entry.Dy) ? (entry.Dx > 0 ? 1 : 3) : (entry.Dy > 0 ? 2 : 0);
            walled[side] |= kind is "wall" or "gate";
            score[side] += kind == "tower" ? 2 : kind == "gate" ? 1 : 0;
        }

        int weak = -1;
        for (int side = 0; side < 4; side++)
        {
            if (walled[side] && (weak < 0 || score[side] < score[weak]))
            {
                weak = side;
            }
        }

        return weak < 0 ? -1 : weak * 2; // CompassDirection: north 0, east 2, south 4, west 6
    }

    // The smallest train with food for `days` and stock for `stock`; the largest when none has both; None without trains.
    private static WagonSize WagonFor(ContentCatalog content, int days, int stock)
    {
        if (content.Campaign.Wagon is not { } wagon)
        {
            return WagonSize.None;
        }

        WagonSize largest = WagonSize.None;
        for (int size = (int)WagonSize.Small; size <= (int)WagonSize.Large; size++)
        {
            if (wagon.SizeOf(size) is not { } def)
            {
                continue;
            }

            largest = (WagonSize)size;
            if (def.FoodDays >= days && def.Stock >= stock)
            {
                return (WagonSize)size;
            }
        }

        return largest;
    }

    private static int IndexOf(string? name)
    {
        for (int i = 0; i < StageNames.Count; i++)
        {
            if (string.Equals(StageNames[i], name, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }
}
