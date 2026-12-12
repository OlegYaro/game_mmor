using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Determinism;
using Core.Economy;
using Core.Entities;
using Core.Factions;
using Core.Fog;
using Core.Heroes;
using Core.Jobs;
using Core.Residents;
using Core.Siege;
using Core.Sim;
using Core.Tiles;
using Core.Trade;

namespace Core.Save;

/// <summary>
/// Maps <see cref="SimulationState"/> to the current save DTOs and back. Every member of the state must be handled
/// here or listed as excluded in the save guard test (ADR 0007).
/// </summary>
internal static class SaveMapper
{
    /// <summary>
    /// Stable save names of the RNG streams, indexed by <see cref="RngStreamId"/> value. Names, not enum
    /// <c>ToString()</c>, so renaming an enum member never changes the format. Append only.
    /// </summary>
    public static readonly IReadOnlyList<string> RngStreamNames =
        ["world_gen", "combat", "gathering", "ai", "storyteller", "factions", "loot", "raid", "city"];

    /// <summary>
    /// The first stream a save may lack (step 3a, wave 3а.3: the format changed in place, ADR 0040): a file written before it starts the
    /// stream fresh from the seed, as a new game does.
    /// </summary>
    private const int FirstOptionalStream = 8;

    /// <summary>
    /// Stable save names of <see cref="RevealerKind"/>, indexed by value (index 0, <see cref="RevealerKind.None"/>,
    /// is never saved). Append only.
    /// </summary>
    public static readonly IReadOnlyList<string> RevealerKindNames = ["none", "hero", "villager", "tower"];

    /// <summary>Stable save names of <see cref="HeroActivity"/>, indexed by value. Append only.</summary>
    public static readonly IReadOnlyList<string> HeroActivityNames = ["idle", "walking", "gathering", "opening", "sheltering", "sheltered", "downed", "travelling"];

    /// <summary>Stable save names of <see cref="HeroStopReason"/>, indexed by value. Append only.</summary>
    public static readonly IReadOnlyList<string> HeroStopReasonNames =
        ["none", "arrived", "stopped", "path_blocked", "backpack_full", "depleted", "no_resource", "opened"];

    /// <summary>Stable save names of <see cref="HeroOrderResult"/>, indexed by value. Append only.</summary>
    public static readonly IReadOnlyList<string> HeroOrderResultNames =
        ["none", "accepted", "outside_map", "unexplored", "impassable", "unreachable", "no_resource", "no_point_of_interest", "already_opened"];

    /// <summary>Stable save names of <see cref="ResidentState"/>, indexed by value. Append only.</summary>
    public static readonly IReadOnlyList<string> ResidentStateNames =
        ["arriving", "idle", "walking", "working", "leaving", "sheltering", "sheltered", "defending", "travelling"];

    /// <summary>Header of a state: the world's generator version for a game, the running generator's otherwise.</summary>
    public static SaveHeader ToHeader(SimulationState state, string codec) =>
        new(SaveFormat.CurrentVersion, GameVersion, state.World?.GeneratorVersion ?? SaveFormat.WorldGenVersion, state.Seed, codec);

    /// <summary>Largest inventory size a save may declare (a corrupt-file guard, far above any balance value).</summary>
    private const int MaxInventorySlots = 4096;

    /// <summary>Version of this build as written into headers.</summary>
    public static string GameVersion => CoreInfo.Version.ToString(3);

    /// <summary>Builds the body of a state; <paramref name="content"/> names the items (saves hold string ids).</summary>
    public static SaveBodyDto ToBody(SimulationState state, ContentCatalog content)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(content);
        if (state.RngStates.Count != RngStreamNames.Count)
        {
            throw new InvalidOperationException($"State has {state.RngStates.Count} RNG streams, the save format names {RngStreamNames.Count}.");
        }

        var rng = new RngStreamDto[state.RngStates.Count];
        for (int i = 0; i < rng.Length; i++)
        {
            Xoshiro256State s = state.RngStates[i];
            rng[i] = new RngStreamDto(RngStreamNames[i], s.S0, s.S1, s.S2, s.S3);
        }

        PositionEntryDto[] positions = state.Positions
            .Select(e => new PositionEntryDto(e.Entity.Index, e.Entity.Generation, e.Value.X, e.Value.Y))
            .ToArray();

        PendingCommandDto[] pending = state.PendingCommands
            .Select(p => new PendingCommandDto(p.ExecuteTick, p.Sequence, CommandDto.FromCommand(p.Command)))
            .ToArray();

        WorldState? world = state.World;
        RevealerEntryDto[] revealers = world is null
            ? []
            : world.Revealers.Select(e => new RevealerEntryDto(e.Entity.Index, e.Entity.Generation, RevealerKindName(e.Value.Kind))).ToArray();
        int tileCount = world is null ? 0 : world.MapSize * world.MapSize;
        int[] exploredRuns = world is null ? [] : FogRunLength.Encode(world.ExploredBits.ToArray(), tileCount);
        HeroEntryDto[] heroes = world is null ? [] : world.Heroes.Select(ToDto).ToArray();
        InventoryEntryDto[] inventories = world is null ? [] : world.Inventories.Select(e => ToDto(e, content)).ToArray();
        MoverEntryDto[] movers = world is null ? [] : world.Movers
            .Select(e => new MoverEntryDto(e.Entity.Index, e.Entity.Generation, e.Value.Goal, e.Value.GoalRange, e.Value.Path.ToArray(),
                e.Value.StepIndex, e.Value.StepProgress, e.Value.Sprint))
            .ToArray();

        BuildingEntryDto[] buildings = world is null ? [] : world.Buildings.Select(e => ToDto(e, content)).ToArray();
        ResidentEntryDto[] residents = world is null ? [] : world.Residents.Select(e => ToDto(e, content)).ToArray();
        JobEntryDto[] jobs = world is null ? [] : world.Jobs.Select(e => ToDto(e, content)).ToArray();
        WorkshopEntryDto[] workshops = world is null ? [] : world.Workshops
            .Select(e => new WorkshopEntryDto(e.Entity.Index, e.Entity.Generation, content.Get(e.Value.Recipe).Id, Slots(e.Value.Buffer.Backpack, content)))
            .ToArray();
        WorkCrewEntryDto[] crews = world is null ? [] : world.Crews
            .Select(e => new WorkCrewEntryDto(e.Entity.Index, e.Entity.Generation, e.Value.Workers.Select(w => w.Index).ToArray(),
                e.Value.Workers.Select(w => w.Generation).ToArray())).ToArray();
        ReservationsState reservations = world?.Reservations ?? ReservationsState.Empty;
        CombatantEntryDto[] combatants = world is null ? [] : world.Combatants.Select(e => ToDto(e, content)).ToArray();
        CombatOrderEntryDto[] orders = world is null ? [] : world.CombatOrders
            .Select(e => new CombatOrderEntryDto(e.Entity.Index, e.Entity.Generation, NameOf(CombatNames.OrderKinds, (int)e.Value.Kind, "combat order kind"),
                e.Value.Tile, e.Value.Target.Index, e.Value.Target.Generation, NameOf(CombatNames.Stances, (int)e.Value.Stance, "stance"), e.Value.IssuedTick,
                e.Value.ByPlayer))
            .ToArray();
        PartyMemberEntryDto[] members = world is null ? [] : world.PartyMembers
            .Select(e => new PartyMemberEntryDto(e.Entity.Index, e.Entity.Generation, e.Value.Party, NameOf(CombatNames.PartyRoles, (int)e.Value.Role, "party role")))
            .ToArray();
        DurabilityEntryDto[] durabilities = world is null ? [] : world.Durabilities
            .Select(e => new DurabilityEntryDto(e.Entity.Index, e.Entity.Generation, e.Value.Hp, e.Value.LastDamageTick)).ToArray();
        LadderEntryDto[] ladders = world is null ? [] : world.Ladders
            .Select(e => new LadderEntryDto(e.Entity.Index, e.Entity.Generation, e.Value.WallTile, e.Value.FootTile, e.Value.Hp, e.Value.Party,
                NameOf(CombatNames.LadderStates, (int)e.Value.State, "ladder state"), e.Value.StateTicks)).ToArray();

        return new SaveBodyDto(
            state.Tick,
            rng,
            new EntitiesDto(state.Entities.Generations.ToArray(), state.Entities.Alive.ToArray()),
            new ComponentsDto(positions, revealers, heroes, inventories, movers, buildings, residents, jobs, workshops, crews, combatants, orders,
                members, durabilities, ladders),
            new CommandQueueDto(state.NextCommandSequence, pending),
            new GameDto(DifficultyNames.ToName(state.Difficulty), world?.MapSize ?? 0, world?.MapHash ?? 0),
            new FogDto(exploredRuns),
            ToDto(world?.Tiles ?? TileChangesState.Empty),
            ToDto(world, content),
            new JobsDto(
                reservations.Reservations.Select(r => new ReservationDto(NameOf(ReservationManager.LayerNames, (int)r.Target.Layer, "reservation layer"),
                    r.Target.Index, r.Target.Generation, r.Holder.Index, r.Holder.Generation, ItemName(content, r.Item), r.Amount)).ToArray(),
                reservations.Bans.Select(b => new JobBanDto(b.Holder.Index, b.Holder.Generation,
                    NameOf(ReservationManager.LayerNames, (int)b.Target.Layer, "reservation layer"), b.Target.Index, b.Target.Generation, b.UntilTick)).ToArray()),
            new PoisDto(world is null ? [] : world.OpenedPois.ToArray()),
            ToDto(world?.Factions ?? FactionTable.Empty, content),
            ToDto(world?.Combat ?? CombatState.Empty, content),
            ToDto(world?.Chief ?? new Heroes.ChiefState().Snapshot(), content));
    }

    /// <summary>The chief with nothing earned: what a v23 save and a save without a world hold (format v24).</summary>
    public static ChiefDto DefaultChief { get; } = new(0, [], [], [], -1, 0, 0, [], Heroes.ChiefState.DefaultMode, 0, "none", -1);

    // Frame K-3 (format v24): the chief by ids.
    private static ChiefDto ToDto(Heroes.ChiefSnapshot chief, ContentCatalog content) => new(
        chief.Fame,
        chief.Talents.Select(t => content.Get(t).Id).ToArray(),
        chief.Armory.Select(g => content.Get(g).Id).ToArray(),
        chief.Wounds.Select(w => new PlaceWoundDto(w.Point, w.LostPoints, w.UntilTick)).ToArray(),
        chief.BigDealDay,
        chief.BigDeals,
        chief.TrophiesGiven,
        chief.Edicts.ToArray(),
        chief.Mode,
        chief.Milestone,
        chief.Outcome,
        chief.OutcomeTick,
        chief.RuinSinceTick == -1 ? null : chief.RuinSinceTick,
        chief.Setbacks == 0 ? null : chief.Setbacks,
        chief.EasyScouting ? true : null,
        chief.FeastUntilTick == -1 ? null : chief.FeastUntilTick,
        chief.Trophies is { } trophies
            ? new WarTrophiesDto([.. trophies.CampBanners], trophies.ChiefBanners, [.. trophies.FreeEngines.Select(e => content.Get(e).Id)], [.. trophies.Techs])
            : null);

    // The saved chief: ids must name the content's kinds (the simulation checks the rest on restore).
    private static Heroes.ChiefSnapshot ToChief(ChiefDto? dto, ContentCatalog content)
    {
        NotNull(dto, "chief");
        DefId Id(string? id, string what) => id is not null && content.TryGetId(id, out DefId found) ? found : throw new InvalidDataException($"Unknown {what} '{id}'.");
        return new Heroes.ChiefSnapshot(
            dto.Fame,
            (dto.Talents ?? throw new InvalidDataException("The chief has no talents list.")).Select(t => Id(t, "talent")).ToArray(),
            (dto.Armory ?? throw new InvalidDataException("The chief has no armory.")).Select(g => Id(g, "gear")).ToArray(),
            (dto.Wounds ?? throw new InvalidDataException("The chief has no wounds list.")).Select(w =>
            {
                NotNull(w, "place wound");
                return new Heroes.PlaceWound(w.Point, w.LostPoints, w.UntilTick);
            }).ToArray(),
            dto.BigDealDay,
            dto.BigDeals,
            dto.Trophies,
            (dto.Edicts ?? throw new InvalidDataException("The chief has no edicts list.")).Select(e =>
                e ?? throw new InvalidDataException("An edict has no id.")).ToArray(),
            dto.Mode ?? throw new InvalidDataException("The chief has no mode."),
            dto.Milestone,
            dto.Outcome ?? throw new InvalidDataException("The chief has no outcome."),
            dto.OutcomeTick,
            dto.RuinTick ?? -1,
            dto.Setbacks ?? 0,
            dto.EasyScouting ?? false,
            dto.FeastUntil ?? -1,
            dto.WarTrophies is { } trophies
                ? new Heroes.WarTrophies(
                    [.. (trophies.CampBanners ?? throw new InvalidDataException("The trophies have no camp banners."))],
                    trophies.ChiefBanners,
                    [.. (trophies.FreeEngines ?? throw new InvalidDataException("The trophies have no arsenal.")).Select(e => Id(e, "engine"))],
                    [.. (trophies.Techs ?? throw new InvalidDataException("The trophies have no technologies.")).Select(t => t ?? throw new InvalidDataException("A technology has no id."))])
                : null);
    }

    private static CombatantEntryDto ToDto(ComponentEntry<Combatant> entry, ContentCatalog content)
    {
        Combatant c = entry.Value;
        string[] flags = CombatNames.CombatantFlags.Where((_, bit) => ((int)c.Flags & (1 << bit)) != 0).ToArray();
        return new CombatantEntryDto(entry.Entity.Index, entry.Entity.Generation, content.Get(c.Unit).Id, FactionIds.NameOf(content, c.Faction), c.Hp,
            c.Cooldown, c.Target.Index, c.Target.Generation, c.NextThinkTick, c.LastDamageTick, flags);
    }

    private static FactionsDto ToDto(FactionTableState table, ContentCatalog content) => new(
        table.GraceUntilTick,
        table.States.Select(s => new FactionStateDto(FactionIds.NameOf(content, s.Faction), s.Anger, s.CycleThreshold, s.CooldownUntilTick, s.LastRaidEndTick,
            s.AdaptPermille)).ToArray(),
        table.Relations.Select(r => new RelationPairDto(FactionIds.NameOf(content, r.A), FactionIds.NameOf(content, r.B),
            r.Modifiers.Select(m => new RelationModifierDto(content.Get(m.Reason).Id, m.Param, m.Delta, m.CreatedTick)).ToArray())).ToArray(),
        table.Settlements.Select(s => new SettlementRecordDto(s.Id, FactionIds.NameOf(content, s.Faction), s.X, s.Y,
            FactionIds.RaceOf(content, s.Faction).SettlementLevels[s.Level].Id, s.Garrison, s.Treasury,
            NameOf(FactionNames.SettlementStates, (int)s.State, "settlement state"), s.StateUntilTick,
            NameOf(FactionNames.AssaultModes, (int)s.AssaultMode, "assault mode"), s.PlunderEndTick, s.Might,
            s.HasSubjugationDefaults ? null : new SubjugationDto(s.SubjugatedSinceTick, s.TributePaid),
            s.HasStandDefaults ? null : new StandDto(NameOf(FactionNames.SettlementKinds, (int)s.Kind, "settlement kind"), s.Owner, s.LeaveTick))).ToArray(),
        table.Parties.Select(p => new PartyDto(p.Id, FactionIds.NameOf(content, p.Faction), NameOf(FactionNames.PartyKinds, (int)p.Kind, "party kind"),
            p.Source, p.Target, p.Points, p.Composition.Select(c => new UnitCountDto(content.Get(c.Unit).Id, c.Count)).ToArray(),
            NameOf(FactionNames.PartyStates, (int)p.State, "party state"), p.DecisionTick, p.DepartTick, p.ArriveTick, p.WarnTick, p.EntryTile,
            p.InitialCount, p.ReturnTick, NameOf(Raids.RaidHabits.Names, (int)p.Habit, "raid habit"), p.AssaultTile, p.SoldiersLost, p.ResidentsLost,
            p.GoldTaken, p.StacksTaken, p.FallenList.Select(c => new UnitCountDto(content.Get(c.Unit).Id, c.Count)).ToArray(),
            NameOf(FactionNames.CampaignPhases, (int)p.Phase, "campaign phase"), p.PhaseTick, p.CampTile,
            p.SupplyList.Select(g => new CaravanGoodsDto(content.Get(g.Item).Id, g.Count)).ToArray(), p.Wagon == EntityId.None ? -1 : p.Wagon.Index,
            p.Wagon.Generation,
            p.HasCampaignDefaults ? null : new CampaignDto(NameOf(FactionNames.CampaignOutcomes, (int)p.Outcome, "campaign outcome"), p.FoodTaken,
                p.Slain, p.AutoRetreatOff, p.HungryTick), p.Booked ? true : null,
            p.Assault is not { } assault ? null : new AssaultDto(assault.Fronts.Select(f => new AssaultFrontDto(f.Tile, Siege.Assault.AssaultTactics.NameOf(f.Tactic))).ToArray(),
                assault.SinceTick, assault.ReviewTick, assault.ReviewCount, assault.Ladders, assault.Switches),
            p.ApproachTile >= 0 ? p.ApproachTile : null, p.Tier > 0 ? Raids.RaidTiers.IdOf(content, p.Tier) : null, p.Seized > 0 ? p.Seized : null,
            p.Train is not { } train ? null : new WagonTrainDto(Raids.WagonRules.NameOf(train.Size), train.Wagons, train.Hp, train.FoodDays, train.SiegeStock,
                train.Nights, train.Deserted, train.Lost, train.CartList.Select(c => c.Index).ToArray(), train.CartList.Select(c => c.Generation).ToArray(),
                train.Hungry),
            p.Siege is not { } siege ? null : new SiegeDaysDto(siege.OrderDay, Raids.SiegeDayRules.NameOf(siege.Order), siege.Mine, siege.Morale, siege.Garrison,
                siege.Starved, siege.Spotted, siege.Days, siege.Surrendered),
            p.Platform is not { } platform ? null : new SiegePlatformDto(platform.Works.Select(w => new PlatformWorkDto(content.Get(w.Unit).Id, w.Tile, w.Progress,
                w.IsBuilt ? w.Engine.Index : -1, w.Engine.Generation, w.Goal, w.BridgeList.Select(b => b.Index).ToArray(),
                w.BridgeList.Select(b => b.Generation).ToArray())).ToArray(), platform.Ruined),
            p.Plan is not { } plan ? null : Raids.CampaignPlanRules.ToDto(plan))).ToArray(),
        table.NextPartyId,
        table.CaravanList.Select(c => new CaravanDto(c.Id, FactionIds.NameOf(content, c.Faction), c.Source,
            NameOf(CaravanNames.States, (int)c.State, "caravan state"), c.DepartTick, c.ArriveTick, c.LeaveTick, c.Tile)).ToArray(),
        table.NextCaravanId,
        table.NextCaravanTick,
        table.TradeBonusDay,
        table.TradeBonusCount,
        table.Travel is { } t
            ? [new TravelDto(t.StartTick, t.ArriveTick, t.StartTile, t.TargetTile, t.Members.Select(m => m.Index).ToArray(),
                t.Members.Select(m => m.Generation).ToArray(), t.Route.ToArray())]
            : [],
        table.CaptiveList.Select(c => new CaptiveDto(c.Id, FactionIds.NameOf(content, c.Holder), FactionIds.NameOf(content, c.Origin), c.Settlement,
            content.Get(c.Unit).Id, c.TakenTick, c.Source > 0 ? c.Source : null,
            c.Way != Raids.InterrogationWay.None ? Raids.CaptiveOrderNames.Ways[(int)c.Way] : null,
            c.AnswerTick != FactionTable.Never ? c.AnswerTick : null,
            c.IsAbducted
                ? new AbductedDto(c.Resident.Index, c.Resident.Generation, c.Party, c.Carrier == EntityId.None ? null : c.Carrier.Index,
                    c.Carrier == EntityId.None ? null : c.Carrier.Generation)
                : null)).ToArray(),
        table.NextCaptiveId,
        table.LastRaid is { } r
            ? new LastRaidDto(r.Source, FactionIds.NameOf(content, r.Faction), r.EntryTile, r.EndTick, NameOf(LastRaidNames.Outcomes, (int)r.Outcome, "raid outcome"),
                r.Fallen, r.Fled > 0 ? r.Fled : null)
            : null);

    private static CombatDto ToDto(CombatSnapshot combat, ContentCatalog content) => new(
        new AlarmDto(combat.Alarm.On, NameOf(CombatNames.AlarmReasons, (int)combat.Alarm.Reason, "alarm reason"), combat.Alarm.SinceTick, combat.Alarm.QuietSinceTick),
        combat.Projectiles.Select(p => new ProjectileDto(p.Id, p.Shooter.Index, p.Shooter.Generation, p.Target.Index, p.Target.Generation, p.FromTile,
            p.ImpactTick, p.Attack, p.DamageMin, p.DamageMax, p.TargetTile, p.Splash)).ToArray(),
        combat.NextProjectileId,
        combat.SquadList.Select(s => new SquadDto(s.Id, FactionIds.NameOf(content, s.Faction), s.Party, s.Number, NameOf(CombatNames.SquadRoles, (int)s.Role, "squad role"),
            NameOf(CombatNames.Formations, (int)s.Formation, "formation"), s.Facing, s.Members.Select(u => u.Index).ToArray(), s.Members.Select(u => u.Generation).ToArray(),
            ToDto(s.Order), s.Morale, NameOf(CombatNames.MoraleStates, (int)s.State, "morale state"), s.StartCount, s.StateTick, s.TurnFacing, s.TurnTick,
            s.ChargedTick, s.StruckTick, s.ChargeTick, s.Queue.Select(ToDto).ToArray(),
            s.Wing == WingKind.None ? null : NameOf(CombatNames.Wings, (int)s.Wing, "wing"), s.Stars == 0 ? null : s.Stars, s.Battles == 0 ? null : s.Battles,
            s.Kills == 0 ? null : s.Kills, s.Title, s.Hunted == 0 ? null : s.Hunted, s.BannerLost ? true : null, s.Origin == 0 ? null : s.Origin)).ToArray(),
        combat.NextSquadId,
        combat.BurningList.Select(b => new BurningDto(b.Building.Index, b.Building.Generation, b.StartTick, b.UntilTick)).ToArray(),
        combat.Militia is { } m
            ? new MilitiaDto(m.StartTick, m.UntilTick, m.Called, m.Members.Select(e => e.Index).ToArray(), m.Members.Select(e => e.Generation).ToArray())
            : null,
        combat.CauldronList.Count == 0 ? null : combat.CauldronList.Select(c => new CauldronDto(c.Gate.Index, c.Gate.Generation, c.ReadyTick, c.LastPourTick)).ToArray(),
        combat.EngineList.Count == 0 ? null : combat.EngineList.Select(o => new EngineOrderDto(o.Building.Index, o.Building.Generation, content.Get(o.Unit).Id, o.ReadyTick)).ToArray());

    private static SquadOrderDto ToDto(SquadOrder order) => new(NameOf(CombatNames.SquadOrders, (int)order.Kind, "squad order"), order.Tile, order.TargetSquad,
        order.TargetBuilding.Index, order.TargetBuilding.Generation, order.Waypoint, order.IssuedTick);

    private static SquadOrder ToSquadOrder(SquadOrderDto? dto)
    {
        NotNull(dto, "squad order");
        return new SquadOrder((SquadOrderKind)ValueOf(CombatNames.SquadOrders, dto.Kind, "squad order"), dto.Tile, dto.TargetSquad,
            new EntityId(dto.BuildingIndex, dto.BuildingGeneration), dto.Waypoint, dto.IssuedTick);
    }

    private static ResidentEntryDto ToDto(ComponentEntry<Resident> entry, ContentCatalog content)
    {
        Resident r = entry.Value;
        // In job kind value order; Deliver never has a priority (WorkPriorities), so it is never written.
        var priorities = new List<WorkPriorityDto>();
        for (int k = 1; k <= JobKinds.Count; k++)
        {
            int priority = JobKinds.IsWorkType((JobKind)k) ? r.Priorities.Get((JobKind)k) : 0;
            if (priority > 0)
            {
                priorities.Add(new WorkPriorityDto(JobKinds.NameOf((JobKind)k), priority));
            }
        }

        return new ResidentEntryDto(entry.Entity.Index, entry.Entity.Generation, ResidentRules.NameOf(content, r), content.Get(r.Profession).Id,
            r.Skills.ToArray(), r.Home.Index, r.Home.Generation, NameOf(ResidentStateNames, (int)r.State, "resident state"), priorities,
            r.FormerProfession == default ? string.Empty : content.Get(r.FormerProfession).Id, r.TrainCycles,
            r.HomeBarracks.Index, r.HomeBarracks.Generation);
    }

    private static JobEntryDto ToDto(ComponentEntry<ResidentJob> entry, ContentCatalog content)
    {
        ResidentJob j = entry.Value;
        return new JobEntryDto(entry.Entity.Index, entry.Entity.Generation, NameOf(JobKinds.Names, (int)j.Kind, "job kind"),
            NameOf(JobKinds.PhaseNames, (int)j.Phase, "job phase"), j.Building.Index, j.Building.Generation, j.TargetTile, j.Storage.Index,
            j.Storage.Generation, j.GoalTile, j.WorkLeft, ItemName(content, j.CarryItem), j.CarryCount, j.NextThinkTick, j.IdleLooks,
            j.FelledTrees, j.ReplantTile);
    }

    // An item id, or the empty string for none.
    private static string ItemName(ContentCatalog content, DefId item) => item == default ? string.Empty : content.Get(item).Id;

    private static HeroEntryDto ToDto(ComponentEntry<Hero> entry)
    {
        Hero h = entry.Value;
        return new HeroEntryDto(entry.Entity.Index, entry.Entity.Generation, h.Attack, h.Defense, h.Health, h.Stamina,
            NameOf(HeroActivityNames, (int)h.Activity, "hero activity"), h.TargetX, h.TargetY, h.ActionTicks,
            NameOf(HeroStopReasonNames, (int)h.LastStop, "hero stop reason"), NameOf(HeroOrderResultNames, (int)h.LastOrder, "hero order result"));
    }

    // The non-empty slots with their slot numbers.
    private static ItemSlotDto[] Slots(IReadOnlyList<ItemSlot> slots, ContentCatalog content) => slots
        .Select((slot, i) => (slot, i))
        .Where(p => !p.slot.IsEmpty)
        .Select(p => new ItemSlotDto(p.i, content.Get(p.slot.Item).Id, p.slot.Count))
        .ToArray();

    private static InventoryEntryDto ToDto(ComponentEntry<Inventory> entry, ContentCatalog content)
    {
        Inventory inventory = entry.Value;
        return new InventoryEntryDto(entry.Entity.Index, entry.Entity.Generation, inventory.Backpack.Count, Slots(inventory.Backpack, content),
            inventory.Equipment.Count, Slots(inventory.Equipment, content));
    }

    private static BuildingEntryDto ToDto(ComponentEntry<Building> entry, ContentCatalog content)
    {
        Building b = entry.Value;
        return new BuildingEntryDto(entry.Entity.Index, entry.Entity.Generation, content.Get(b.Def).Id, b.Level,
            NameOf(Construction.StateNames, (int)b.State, "building state"), b.TicksLeft, b.X, b.Y, b.Rotation, b.TargetX, b.TargetY,
            b.TargetRotation, b.Settlement, b.Discount);
    }

    private static TilesDto ToDto(TileChangesState tiles) => new(
        tiles.Resources.Select(c => new ResourceChunkDto(c.ChunkX, c.ChunkY, c.Mask.ToArray(), c.Amounts.ToArray())).ToArray(),
        tiles.Occupancy.Select(c => new OccupancyChunkDto(c.ChunkX, c.ChunkY, c.Mask.ToArray(),
            c.Owners.Select(o => o.Index).ToArray(), c.Owners.Select(o => o.Generation).ToArray())).ToArray(),
        tiles.Flora.Select(c => new FloraChunkDto(c.ChunkX, c.ChunkY, c.Mask.ToArray(),
            c.States.Select(f => NameOf(TileStateNames.Flora, (int)f, "flora state")).ToArray(), c.Ticks.ToArray(), c.Stocks.ToArray())).ToArray(),
        tiles.Walks.Select(c => new WalkChunkDto(c.ChunkX, c.ChunkY, c.Mask.ToArray(), c.Counters.ToArray(), c.Ticks.ToArray(),
            c.Classes.Select(r => NameOf(TileStateNames.RoadClasses, (int)r, "road class")).ToArray())).ToArray(),
        tiles.Roads is { Count: > 0 } roads
            ? roads.Select(c => new RoadChunkDto(c.ChunkX, c.ChunkY, c.Mask.ToArray(),
                c.Classes.Select(r => NameOf(TileStateNames.RoadClasses, (int)r, "road class")).ToArray())).ToArray()
            : null);

    /// <summary>Builds the simulation state from a parsed header and body; <paramref name="content"/> resolves the item ids.</summary>
    /// <exception cref="InvalidDataException">The body is structurally invalid (null entries, unknown names, items or RNG streams).</exception>
    public static SimulationState ToState(SaveHeader header, SaveBodyDto body, ContentCatalog content)
    {
        ArgumentNullException.ThrowIfNull(header);
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(content);

        var rng = new Xoshiro256State[RngStreamNames.Count];
        var seen = new bool[rng.Length];
        foreach (RngStreamDto? stream in body.Rng)
        {
            NotNull(stream, "rng entry");
            int index = IndexOf(RngStreamNames, stream.Stream);
            if (index < 0)
            {
                throw new InvalidDataException($"Unknown RNG stream '{stream.Stream}'.");
            }

            if (seen[index])
            {
                throw new InvalidDataException($"RNG stream '{stream.Stream}' appears twice.");
            }

            seen[index] = true;
            rng[index] = new Xoshiro256State(stream.S0, stream.S1, stream.S2, stream.S3);
        }

        for (int i = FirstOptionalStream; i < rng.Length; i++)
        {
            if (!seen[i])
            {
                rng[i] = new Xoshiro256StarStar(RngStreams.DeriveSeed(header.Seed, (RngStreamId)i)).GetState();
                seen[i] = true;
            }
        }

        int missing = Array.IndexOf(seen, false);
        if (missing >= 0)
        {
            throw new InvalidDataException($"RNG stream '{RngStreamNames[missing]}' is missing.");
        }

        var positions = new ComponentEntry<Position>[body.Components.Position.Count];
        for (int i = 0; i < positions.Length; i++)
        {
            PositionEntryDto? p = body.Components.Position[i];
            NotNull(p, "position entry");
            positions[i] = new ComponentEntry<Position>(new EntityId(p.Index, p.Generation), new Position(p.X, p.Y));
        }

        var pending = new PendingCommand[body.Commands.Pending.Count];
        for (int i = 0; i < pending.Length; i++)
        {
            PendingCommandDto? p = body.Commands.Pending[i];
            NotNull(p, "pending command");
            pending[i] = new PendingCommand(p.ExecuteTick, p.Sequence, p.Command.ToCommand());
        }

        if (!DifficultyNames.TryParse(body.Game.Difficulty, out Difficulty difficulty))
        {
            throw new InvalidDataException($"Unknown difficulty '{body.Game.Difficulty}'.");
        }

        return new SimulationState(
            header.Seed,
            body.Tick,
            rng,
            new EntityRegistryState(body.Entities.Generations.ToArray(), body.Entities.Alive.ToArray()),
            positions,
            body.Commands.NextSequence,
            pending,
            difficulty,
            ToWorld(header, body, content));
    }

    private static WorldState? ToWorld(SaveHeader header, SaveBodyDto body, ContentCatalog content)
    {
        int size = body.Game.MapSize;
        ComponentsDto components = body.Components;
        if (size == 0)
        {
            if (body.Game.MapHash != 0 || body.Fog.ExploredRuns.Count != 0 || components.Revealer.Count != 0 || components.Hero.Count != 0
                || components.Inventory.Count != 0 || components.Mover.Count != 0 || components.Building.Count != 0 || body.Tiles.Resources.Count != 0
                || body.Tiles.Occupancy.Count != 0 || body.Tiles.Flora.Count != 0 || body.Tiles.Walks.Count != 0 || (body.Tiles.Roads?.Count ?? 0) != 0
                || components.Resident.Count != 0 || body.Settlement.ReachedEra.Length != 0
                || components.Job.Count != 0 || components.Workshop.Count != 0 || components.WorkCrew.Count != 0
                || body.Jobs.Reservations.Count != 0 || body.Jobs.Bans.Count != 0 || body.Settlement.DaysWithoutFood != 0
                || body.Settlement.LastLeaveDay != Sim.GameWorld.NoLeaveDay || body.Settlement.Treasury != 0 || body.Settlement.StockLimits.Count != 0
                || (body.Settlement.Carts?.Count ?? 0) != 0 || (body.Settlement.Blueprints?.Count ?? 0) != 0 || (body.Settlement.ClearOrders?.Count ?? 0) != 0
                || (body.Settlement.Requests?.Count ?? 0) != 0 || body.Settlement.Steward is not null
                || body.Pois.Opened.Count != 0
                || components.Combatant.Count != 0 || components.CombatOrder.Count != 0 || components.PartyMember.Count != 0
                || components.Durability.Count != 0 || components.Ladder.Count != 0 || !IsEmpty(body.Factions)
                || !IsEmpty(body.Combat) || !IsDefault(body.Chief))
            {
                throw new InvalidDataException(
                    "A save without a world (mapSize 0) must have mapHash 0, no fog runs, components of the world, tile changes, reached era, jobs, food state, opened points, factions or combat.");
            }

            return null;
        }

        if (size < 0 || size > WorldGen.WorldGenRequest.MaxSize)
        {
            throw new InvalidDataException($"Map size {size} is out of range.");
        }

        var revealers = new ComponentEntry<Revealer>[body.Components.Revealer.Count];
        for (int i = 0; i < revealers.Length; i++)
        {
            RevealerEntryDto? r = body.Components.Revealer[i];
            NotNull(r, "revealer entry");
            int kind = IndexOf(RevealerKindNames, r.Kind);
            if (kind <= 0)
            {
                throw new InvalidDataException($"Unknown revealer kind '{r.Kind}'.");
            }

            revealers[i] = new ComponentEntry<Revealer>(new EntityId(r.Index, r.Generation), new Revealer((RevealerKind)kind));
        }

        ulong[] explored = FogRunLength.Decode(body.Fog.ExploredRuns, size * size);
        return new WorldState(size, header.WorldGenVersion, body.Game.MapHash, explored, revealers,
            components.Hero.Select(ToHero).ToArray(),
            components.Inventory.Select(i => ToInventory(i, content)).ToArray(),
            components.Mover.Select(ToMover).ToArray(),
            components.Building.Select(b => ToBuilding(b, content)).ToArray(),
            ToTiles(body.Tiles),
            components.Resident.Select(r => ToResident(r, content)).ToArray(),
            ToEra(body.Settlement.ReachedEra, content),
            components.Job.Select(j => ToJob(j, content)).ToArray(),
            ToReservations(body.Jobs, content),
            body.Settlement.DaysWithoutFood,
            body.Settlement.LastLeaveDay,
            components.Workshop.Select(w => ToWorkshop(w, content)).ToArray(),
            components.WorkCrew.Select(ToWorkCrew).ToArray(),
            body.Pois.Opened.ToArray(),
            components.Combatant.Select(c => ToCombatant(c, content)).ToArray(),
            components.CombatOrder.Select(ToCombatOrder).ToArray(),
            components.PartyMember.Select(ToPartyMember).ToArray(),
            components.Durability.Select(ToDurability).ToArray(),
            components.Ladder.Select(ToLadder).ToArray(),
            ToFactions(body.Factions, content),
            ToCombat(body.Combat, content),
            ToLabor(body.Settlement, content),
            ToChief(body.Chief, content),
            ToCarts(body.Settlement, content),
            ToBlueprints(body.Settlement),
            body.Settlement.ClearOrders?.ToArray(),
            ToRequests(body.Settlement, content),
            ToSteward(body.Settlement, content));
    }

    // Step 3a, wave 3а.6 (UX-09): the steward's course and pins by id (their shape is checked on restore, StewardRules.Restore).
    private static Economy.StewardState? ToSteward(SettlementDto settlement, ContentCatalog content)
    {
        if (settlement.Steward is not { } saved)
        {
            return null;
        }

        NotNull(saved.Course, "steward course");
        int course = content.Steward.IndexOf(saved.Course);
        if (course < 0)
        {
            throw new InvalidDataException($"Unknown steward course '{saved.Course}'.");
        }

        var limits = new int[saved.Limits?.Count ?? 0];
        for (int i = 0; i < limits.Length; i++)
        {
            string? id = saved.Limits![i];
            NotNull(id, "pinned limit");
            limits[i] = content.Labor.LimitIndexOf(id);
            if (limits[i] < 0)
            {
                throw new InvalidDataException($"Unknown pinned stock limit '{id}'.");
            }
        }

        IReadOnlyList<int> indices = saved.BuildingIndices ?? [];
        IReadOnlyList<int> generations = saved.BuildingGenerations ?? [];
        if (indices.Count != generations.Count)
        {
            throw new InvalidDataException("The pinned buildings' indices and generations differ in length.");
        }

        return new Economy.StewardState(course, limits, [.. indices.Select((index, i) => new EntityId(index, generations[i]))]);
    }

    // Step 3a: the sites waiting to start (their shape is checked on restore, Blueprints.Restore).
    private static Buildings.Blueprint[]? ToBlueprints(SettlementDto settlement)
    {
        if (settlement.Blueprints is not { } saved)
        {
            return null;
        }

        var blueprints = new Buildings.Blueprint[saved.Count];
        for (int i = 0; i < blueprints.Length; i++)
        {
            BlueprintDto? b = saved[i];
            NotNull(b, "blueprint");
            NotNull(b.Paid, "blueprint paid");
            blueprints[i] = new Buildings.Blueprint(new EntityId(b.Index, b.Generation), b.Paid.ToArray(), b.Ring ?? 0);
        }

        return blueprints;
    }

    // A chief with nothing earned (a save without a world holds only this).
    private static bool IsDefault(ChiefDto? chief) =>
        chief is not null && chief.Fame == 0 && (chief.Talents?.Count ?? 0) == 0 && (chief.Armory?.Count ?? 0) == 0
        && (chief.Wounds?.Count ?? 0) == 0 && chief.BigDealDay == -1 && chief.BigDeals == 0
        && chief.Trophies == 0 && (chief.Edicts?.Count ?? 0) == 0 && chief.Mode == Heroes.ChiefState.DefaultMode && chief.Milestone == 0
        && chief.Outcome == "none" && chief.OutcomeTick == -1 && chief.RuinTick is null && chief.Setbacks is null && chief.EasyScouting is null
        && chief.FeastUntil is null && chief.WarTrophies is null;

    // Wave 1b: the treasury and the holds in data order.
    private static SettlementDto ToDto(WorldState? world, ContentCatalog content)
    {
        if (world is null)
        {
            return new SettlementDto(string.Empty, 0, Sim.GameWorld.NoLeaveDay, 0, [], []);
        }

        LaborBalanceDef labor = content.Labor;
        LaborState state = world.Labor;
        return new SettlementDto(content.Get(world.ReachedEra).Id, world.DaysWithoutFood, world.LastLeaveDay, state.Treasury,
            state.Holds.Select((hold, i) => new StockLimitDto(labor.StockLimits[i].Id, hold)).ToArray(),
            (world.Carts ?? []).Select(c => new OutpostCartDto(c.Outpost.Index, c.Outpost.Generation, c.Storage.Index, c.Storage.Generation, c.DepartTick,
                c.ArriveTick, c.Path.ToArray(), c.Load.Select(l => new CartLoadDto(content.Get(l.Item).Id, l.Count)).ToArray())).ToArray(),
            world.Blueprints is { Count: > 0 } blueprints
                ? blueprints.Select(b => new BlueprintDto(b.Building.Index, b.Building.Generation, b.Paid.ToArray(), b.Ring == 0 ? null : b.Ring)).ToArray()
                : null,
            world.ClearOrders is { Count: > 0 } orders ? orders.ToArray() : null,
            world.Requests is { Count: > 0 } requests
                ? requests.Select(r => new CityRequestDto(content.CityRequests.Requests[r.Request].Id, r.OpenedTick)).ToArray()
                : null,
            world.Steward is { } steward
                ? new StewardDto(content.Steward.Courses[steward.Course].Id,
                    steward.Limits.Count > 0 ? steward.Limits.Select(l => labor.StockLimits[l].Id).ToArray() : null,
                    steward.Buildings.Count > 0 ? steward.Buildings.Select(b => b.Index).ToArray() : null,
                    steward.Buildings.Count > 0 ? steward.Buildings.Select(b => b.Generation).ToArray() : null)
                : null);
    }

    // Step 3a, wave 3а.3: the townsfolk's open requests by id (their shape is checked on restore, CityRequests.Restore).
    private static Economy.OpenRequest[]? ToRequests(SettlementDto settlement, ContentCatalog content)
    {
        if (settlement.Requests is not { } saved)
        {
            return null;
        }

        var requests = new Economy.OpenRequest[saved.Count];
        for (int i = 0; i < requests.Length; i++)
        {
            CityRequestDto? r = saved[i];
            NotNull(r, "request");
            NotNull(r.Request, "request id");
            int index = content.CityRequests.IndexOf(r.Request);
            if (index < 0)
            {
                throw new InvalidDataException($"Unknown request '{r.Request}'.");
            }

            requests[i] = new Economy.OpenRequest(index, r.OpenedTick);
        }

        return requests;
    }

    // Step 2 wave 2.4б: the outposts' carts (their shape is checked on restore, OutpostCarts.Restore).
    private static Economy.OutpostCart[] ToCarts(SettlementDto settlement, ContentCatalog content)
    {
        NotNull(settlement.Carts, "carts");
        var carts = new Economy.OutpostCart[settlement.Carts.Count];
        for (int i = 0; i < carts.Length; i++)
        {
            OutpostCartDto? c = settlement.Carts[i];
            NotNull(c, "cart");
            NotNull(c.Path, "cart path");
            NotNull(c.Load, "cart load");
            carts[i] = new Economy.OutpostCart(new EntityId(c.OutpostIndex, c.OutpostGeneration), new EntityId(c.StorageIndex, c.StorageGeneration), c.DepartTick,
                c.ArriveTick, c.Path.ToArray(), c.Load.Select(l =>
                {
                    NotNull(l, "cart goods");
                    return new ItemSlot(ToItem(l.Item, content), l.Count);
                }).ToArray());
        }

        return carts;
    }

    // The saved holds in data order: a limit the file does not name keeps the data's default (a limit added to the data after
    // the save); one the data does not know is rejected.
    private static LaborState ToLabor(SettlementDto settlement, ContentCatalog content)
    {
        LaborBalanceDef labor = content.Labor;
        int[] holds = labor.StockLimits.Select(l => l.Hold).ToArray();
        foreach (StockLimitDto? limit in settlement.StockLimits)
        {
            NotNull(limit, "stock limit");
            int index = labor.LimitIndexOf(limit.Limit ?? string.Empty);
            holds[index >= 0 ? index : throw new InvalidDataException($"Unknown stock limit '{limit.Limit}'.")] = limit.Hold;
        }

        return new LaborState(settlement.Treasury, holds);
    }


    // The empty forms of a save without a world (and of a game before its table is set up).
    private static bool IsEmpty(FactionsDto factions) =>
        factions.GraceUntilTick == FactionTable.NotSetUp && factions.States.Count == 0 && factions.Relations.Count == 0 && factions.Settlements.Count == 0
        && factions.Parties.Count == 0 && factions.NextPartyId == FactionTable.FirstPartyId && factions.Caravans.Count == 0
        && factions.NextCaravanId == FactionTable.FirstCaravanId && factions.NextCaravanTick == FactionTable.Never && factions.TradeBonusDay == FactionTable.Never
        && factions.TradeBonusCount == 0 && factions.Travels.Count == 0
        && factions.Captives.Count == 0 && factions.NextCaptiveId == FactionTable.FirstCaptiveId && factions.LastRaid is null;

    private static bool IsEmpty(CombatDto combat) =>
        combat.Alarm is { On: false, SinceTick: -1, QuietSinceTick: -1 } && combat.Alarm.Reason == CombatNames.AlarmReasons[(int)AlarmReason.None]
        && combat.Projectiles.Count == 0 && combat.NextProjectileId == CombatState.FirstProjectileId && combat.Squads.Count == 0
        && combat.NextSquadId == CombatState.FirstSquadId && combat.Burning.Count == 0 && combat.Militia is null && combat.Cauldrons is null && combat.EngineOrders is null;

    private static ComponentEntry<Combatant> ToCombatant(CombatantEntryDto? dto, ContentCatalog content)
    {
        NotNull(dto, "combatant entry");
        int flags = 0;
        int previous = -1;
        foreach (string? name in dto.Flags)
        {
            int bit = IndexOf(CombatNames.CombatantFlags, name ?? string.Empty);
            if (bit <= previous)
            {
                throw new InvalidDataException($"Combatant flag '{name}' is unknown, repeated or out of order.");
            }

            previous = bit;
            flags |= 1 << bit;
        }

        return new ComponentEntry<Combatant>(new EntityId(dto.Index, dto.Generation), new Combatant(ToDef<UnitDef>(dto.Unit, content, "unit"),
            ToFaction(dto.Faction, content), dto.Hp, dto.Cooldown, new EntityId(dto.TargetIndex, dto.TargetGeneration), dto.NextThinkTick,
            dto.LastDamageTick, (CombatantConditions)flags));
    }

    private static ComponentEntry<CombatOrder> ToCombatOrder(CombatOrderEntryDto? dto)
    {
        NotNull(dto, "combat order entry");
        return new ComponentEntry<CombatOrder>(new EntityId(dto.Index, dto.Generation), new CombatOrder(
            (CombatOrderKind)ValueOf(CombatNames.OrderKinds, dto.Kind, "combat order kind"), dto.Tile, new EntityId(dto.TargetIndex, dto.TargetGeneration),
            (CombatStance)ValueOf(CombatNames.Stances, dto.Stance, "stance"), dto.IssuedTick, dto.ByPlayer));
    }

    private static ComponentEntry<PartyMember> ToPartyMember(PartyMemberEntryDto? dto)
    {
        NotNull(dto, "party member entry");
        return new ComponentEntry<PartyMember>(new EntityId(dto.Index, dto.Generation),
            new PartyMember(dto.Party, (PartyRole)ValueOf(CombatNames.PartyRoles, dto.Role, "party role")));
    }

    private static ComponentEntry<Durability> ToDurability(DurabilityEntryDto? dto)
    {
        NotNull(dto, "durability entry");
        return new ComponentEntry<Durability>(new EntityId(dto.Index, dto.Generation), new Durability(dto.Hp, dto.LastDamageTick));
    }

    private static ComponentEntry<Ladder> ToLadder(LadderEntryDto? dto)
    {
        NotNull(dto, "ladder entry");
        return new ComponentEntry<Ladder>(new EntityId(dto.Index, dto.Generation), new Ladder(dto.WallTile, dto.FootTile, dto.Hp, dto.Party,
            (LadderState)ValueOf(CombatNames.LadderStates, dto.State, "ladder state"), dto.StateTicks));
    }

    private static FactionTableState ToFactions(FactionsDto dto, ContentCatalog content)
    {
        var states = new FactionState[dto.States.Count];
        for (int i = 0; i < states.Length; i++)
        {
            FactionStateDto? s = dto.States[i];
            NotNull(s, "faction state");
            states[i] = new FactionState(ToFaction(s.Faction, content), s.Anger, s.CycleThreshold, s.CooldownUntilTick, s.LastRaidEndTick, s.AdaptPermille);
        }

        var relations = new RelationPair[dto.Relations.Count];
        for (int i = 0; i < relations.Length; i++)
        {
            RelationPairDto? r = dto.Relations[i];
            NotNull(r, "relation pair");
            relations[i] = new RelationPair(ToFaction(r.A, content), ToFaction(r.B, content), r.Modifiers.Select(m =>
            {
                NotNull(m, "relation modifier");
                return new RelationModifier(ToDef<RelationModifierDef>(m.Reason, content, "relation reason"), m.Param, m.Delta, m.CreatedTick);
            }).ToArray());
        }

        var settlements = new SettlementRecord[dto.Settlements.Count];
        for (int i = 0; i < settlements.Length; i++)
        {
            SettlementRecordDto? s = dto.Settlements[i];
            NotNull(s, "settlement");
            byte faction = ToFaction(s.Faction, content);
            int level = faction == FactionIds.Player ? -1 : FactionIds.RaceOf(content, faction).LevelIndexOf(s.Level);
            if (level < 0)
            {
                throw new InvalidDataException($"Settlement {s.Id} has level '{s.Level}', which faction '{s.Faction}' does not have.");
            }

            settlements[i] = new SettlementRecord(s.Id, faction, s.X, s.Y, level, s.Garrison, s.Treasury,
                (SettlementState)ValueOf(FactionNames.SettlementStates, s.State, "settlement state"), s.StateUntilTick,
                (AssaultMode)ValueOf(FactionNames.AssaultModes, s.AssaultMode, "assault mode"), s.PlunderEndTick, s.Might,
                s.Subjugation?.SinceTick ?? FactionTable.Never, s.Subjugation?.TributePaid ?? 0,
                s.Stand is { } stand ? (SettlementKind)ValueOf(FactionNames.SettlementKinds, stand.Kind, "settlement kind") : SettlementKind.Camp,
                s.Stand?.Owner ?? 0, s.Stand?.LeaveTick ?? FactionTable.Never);
        }

        var parties = new PartyRecord[dto.Parties.Count];
        for (int i = 0; i < parties.Length; i++)
        {
            PartyDto? p = dto.Parties[i];
            NotNull(p, "party");
            parties[i] = new PartyRecord(p.Id, ToFaction(p.Faction, content), (PartyKind)ValueOf(FactionNames.PartyKinds, p.Kind, "party kind"), p.Source,
                p.Target, p.Points, p.Composition.Select(c =>
                {
                    NotNull(c, "party unit");
                    return new PartyUnitCount(ToDef<UnitDef>(c.Unit, content, "unit"), c.Count);
                }).ToArray(),
                (PartyState)ValueOf(FactionNames.PartyStates, p.State, "party state"), p.DecisionTick, p.DepartTick, p.ArriveTick, p.WarnTick, p.EntryTile,
                p.InitialCount, p.ReturnTick, (Raids.RaidHabit)ValueOf(Raids.RaidHabits.Names, p.Habit, "raid habit"), p.AssaultTile, p.SoldiersLost,
                p.ResidentsLost, p.GoldTaken, p.StacksTaken,
                (p.Fallen ?? throw new InvalidDataException("Party has no fallen list.")).Select(c =>
                {
                    NotNull(c, "party fallen");
                    return new PartyUnitCount(ToDef<UnitDef>(c.Unit, content, "unit"), c.Count);
                }).ToArray(),
                (CampaignPhase)ValueOf(FactionNames.CampaignPhases, p.Phase, "campaign phase"), p.PhaseTick, p.CampTile,
                (p.Supplies ?? throw new InvalidDataException("Party has no supplies list.")).Select(g =>
                {
                    NotNull(g, "party supply");
                    return new CaravanGoods(ToDef<ItemDef>(g.Item, content, "item"), g.Count);
                }).ToArray(),
                p.WagonIndex < 0 ? EntityId.None : new EntityId(p.WagonIndex, p.WagonGeneration));
            if (p.Campaign is { } campaign)
            {
                parties[i] = parties[i] with
                {
                    Outcome = (CampaignOutcome)ValueOf(FactionNames.CampaignOutcomes, campaign.Outcome, "campaign outcome"),
                    FoodTaken = campaign.FoodTaken,
                    Slain = campaign.Slain,
                    AutoRetreatOff = campaign.AutoRetreatOff,
                    HungryTick = campaign.HungryTick,
                };
            }

            if (p.Booked is { } booked)
            {
                parties[i] = parties[i] with { Booked = booked };
            }

            if (p.ApproachTile is { } approach)
            {
                parties[i] = parties[i] with { ApproachTile = approach };
            }

            if (p.Tier is { } tier)
            {
                int step = Raids.RaidTiers.NumberOf(content, tier);
                parties[i] = parties[i] with { Tier = step > 0 ? step : throw new InvalidDataException($"Unknown raid step '{tier}'.") };
            }

            if (p.Seized is { } seized)
            {
                parties[i] = parties[i] with { Seized = seized };
            }

            if (p.Train is { } train)
            {
                // Step 4, wave 4.10 (A3-19): the campaign's wagon train; FactionTable.Check judges the numbers.
                Raids.WagonSize size = Raids.WagonRules.Parse(train.Size);
                if (size == Raids.WagonSize.None || train.CartIndices is null || train.CartGenerations is null || train.CartIndices.Count != train.CartGenerations.Count)
                {
                    throw new InvalidDataException($"The wagon train of party {p.Id} is invalid.");
                }

                parties[i] = parties[i] with
                {
                    Train = new Raids.WagonTrain(size, train.Wagons, train.Hp, train.FoodDays, train.SiegeStock, train.Nights, train.Deserted, train.Lost,
                        train.CartIndices.Zip(train.CartGenerations, (index, generation) => new EntityId(index, generation)).ToArray(), train.Hungry),
                };
            }

            if (p.Siege is { } siege)
            {
                // Step 4, wave 4.11 (A3-05): the campaign's days of the siege; FactionTable.Check judges the numbers.
                if (!Raids.SiegeDayRules.TryParse(siege.Order, out Raids.SiegeOrder order))
                {
                    throw new InvalidDataException($"Unknown siege order '{siege.Order}' of party {p.Id}.");
                }

                parties[i] = parties[i] with
                {
                    Siege = new Raids.SiegeDays(siege.OrderDay, order, siege.Mine, siege.Morale, siege.Garrison, siege.Starved, siege.Spotted, siege.Days,
                        siege.Surrendered),
                };
            }

            if (p.Platform is { } platform)
            {
                // Step 4, wave 4.12 (A3-09): the campaign's siege platform; FactionTable.Check judges the numbers.
                NotNull(platform.Works, "platform works");
                parties[i] = parties[i] with
                {
                    Platform = new Raids.SiegePlatform(platform.Works.Select(w =>
                    {
                        NotNull(w, "platform work");
                        if (!content.TryGetId(w.Unit ?? string.Empty, out DefId unit) || w.BridgeIndices is null || w.BridgeGenerations is null
                            || w.BridgeIndices.Count != w.BridgeGenerations.Count)
                        {
                            throw new InvalidDataException($"The siege platform of party {p.Id} is invalid.");
                        }

                        return new Raids.PlatformWork(unit, w.Tile, w.Progress, w.EngineIndex < 0 ? EntityId.None : new EntityId(w.EngineIndex, w.EngineGeneration), w.Goal,
                            w.BridgeIndices.Count == 0 ? null : w.BridgeIndices.Zip(w.BridgeGenerations, (index, generation) => new EntityId(index, generation)).ToArray());
                    }).ToArray(), platform.Ruined),
                };
            }

            if (p.Plan is { } plan)
            {
                // Step 4, wave 4.15 (A3-04): the campaign's stages; FactionTable.Check judges the numbers.
                parties[i] = parties[i] with
                {
                    Plan = Raids.CampaignPlanRules.FromDto(plan) ?? throw new InvalidDataException($"The stages of party {p.Id} are invalid."),
                };
            }

            if (p.Assault is { } assault)
            {
                NotNull(assault.Fronts, "assault fronts");
                parties[i] = parties[i] with
                {
                    Assault = new AssaultRecord(assault.Fronts.Select(f =>
                    {
                        NotNull(f, "assault front");
                        return Siege.Assault.AssaultTactics.TryParse(f.Tactic, out Siege.Assault.AssaultTactic tactic) && tactic != Siege.Assault.AssaultTactic.None
                            ? new AssaultFrontPick(f.Tile, tactic)
                            : throw new InvalidDataException($"Unknown assault tactic '{f.Tactic}'.");
                    }).ToArray(), assault.SinceTick, assault.ReviewTick, assault.ReviewCount, assault.Ladders, assault.Switches),
                };
            }
        }

        NotNull(dto.Caravans, "caravans");
        var caravans = new CaravanRecord[dto.Caravans.Count];
        for (int i = 0; i < caravans.Length; i++)
        {
            CaravanDto? c = dto.Caravans[i];
            NotNull(c, "caravan");
            caravans[i] = new CaravanRecord(c.Id, ToFaction(c.Faction, content), c.Source, (CaravanState)ValueOf(CaravanNames.States, c.State, "caravan state"),
                c.DepartTick, c.ArriveTick, c.LeaveTick, c.Tile);
        }

        NotNull(dto.Travels, "travels");
        if (dto.Travels.Count > 1)
        {
            throw new InvalidDataException($"The factions' table has {dto.Travels.Count} travelling parties; at most one travels.");
        }

        Travel.TravelRecord? travel = null;
        if (dto.Travels.Count == 1)
        {
            TravelDto? t = dto.Travels[0];
            NotNull(t, "travel");
            NotNull(t.MemberIndices, "travel member indices");
            NotNull(t.MemberGenerations, "travel member generations");
            NotNull(t.Route, "travel route");
            if (t.MemberIndices.Count != t.MemberGenerations.Count)
            {
                throw new InvalidDataException($"The travelling party names {t.MemberIndices.Count} member indices but {t.MemberGenerations.Count} generations.");
            }

            travel = new Travel.TravelRecord(t.StartTick, t.ArriveTick, t.StartTile, t.TargetTile,
                t.MemberIndices.Select((index, i) => new EntityId(index, t.MemberGenerations[i])).ToArray(), t.Route.ToArray());
        }

        NotNull(dto.Captives, "captives");
        var captives = new CaptiveRecord[dto.Captives.Count];
        for (int i = 0; i < captives.Length; i++)
        {
            CaptiveDto? c = dto.Captives[i];
            NotNull(c, "captive");
            captives[i] = new CaptiveRecord(c.Id, ToFaction(c.Holder, content), ToFaction(c.Origin, content), c.Settlement, ToDef<UnitDef>(c.Unit, content, "unit"),
                c.TakenTick, c.Source ?? 0, c.Way is null ? Raids.InterrogationWay.None : (Raids.InterrogationWay)ValueOf(Raids.CaptiveOrderNames.Ways, c.Way, "captive's way"),
                c.AnswerTick ?? FactionTable.Never);
            if (c.Abducted is { } a)
            {
                if (a.CarrierIndex.HasValue != a.CarrierGeneration.HasValue)
                {
                    throw new InvalidDataException($"Captive {c.Id} names a carrier's index without its generation, or the other way round.");
                }

                captives[i] = captives[i] with
                {
                    Resident = new EntityId(a.ResidentIndex, a.ResidentGeneration),
                    Carrier = a.CarrierIndex is { } carrier ? new EntityId(carrier, a.CarrierGeneration!.Value) : EntityId.None,
                    Party = a.Party,
                };
            }
        }

        LastRaidRecord? lastRaid = dto.LastRaid is { } last
            ? new LastRaidRecord(last.Source, ToFaction(last.Faction, content), last.EntryTile, last.EndTick,
                (RaidOutcome)ValueOf(LastRaidNames.Outcomes, last.Outcome, "raid outcome"), last.Fallen, last.Fled ?? 0)
            : null;
        return new FactionTableState(dto.GraceUntilTick, states, relations, settlements, parties, dto.NextPartyId, caravans, dto.NextCaravanId,
            dto.NextCaravanTick, dto.TradeBonusDay, dto.TradeBonusCount, travel, captives, dto.NextCaptiveId, lastRaid);
    }

    private static CombatSnapshot ToCombat(CombatDto dto, ContentCatalog content)
    {
        NotNull(dto.Alarm, "alarm");
        var projectiles = new Projectile[dto.Projectiles.Count];
        for (int i = 0; i < projectiles.Length; i++)
        {
            ProjectileDto? p = dto.Projectiles[i];
            NotNull(p, "projectile");
            projectiles[i] = new Projectile(p.Id, new EntityId(p.ShooterIndex, p.ShooterGeneration), new EntityId(p.TargetIndex, p.TargetGeneration),
                p.FromTile, p.ImpactTick, p.Attack, p.DamageMin, p.DamageMax, p.TargetTile, p.Splash);
        }

        var alarm = new AlarmState(dto.Alarm.On, (AlarmReason)ValueOf(CombatNames.AlarmReasons, dto.Alarm.Reason, "alarm reason"), dto.Alarm.SinceTick,
            dto.Alarm.QuietSinceTick);
        NotNull(dto.Squads, "squads");
        var squads = new SquadRecord[dto.Squads.Count];
        for (int i = 0; i < squads.Length; i++)
        {
            SquadDto? s = dto.Squads[i];
            NotNull(s, "squad");
            NotNull(s.UnitIndices, "squad unit indices");
            NotNull(s.UnitGenerations, "squad unit generations");
            NotNull(s.Queue, "squad queue");
            if (s.UnitIndices.Count != s.UnitGenerations.Count)
            {
                throw new InvalidDataException($"Squad {s.Id} names {s.UnitIndices.Count} unit indices but {s.UnitGenerations.Count} generations.");
            }

            if (s.Facing is < 0 or > byte.MaxValue || s.TurnFacing is < 0 or > byte.MaxValue)
            {
                throw new InvalidDataException($"Squad {s.Id} faces {s.Facing} or turns to {s.TurnFacing}.");
            }

            squads[i] = new SquadRecord(s.Id, ToFaction(s.Faction, content), s.Party, s.Number, (SquadType)ValueOf(CombatNames.SquadRoles, s.Role, "squad role"),
                (FormationKind)ValueOf(CombatNames.Formations, s.Formation, "formation"), (byte)s.Facing,
                s.UnitIndices.Select((index, k) => new EntityId(index, s.UnitGenerations[k])).ToArray(), ToSquadOrder(s.Order), s.Morale,
                (MoraleState)ValueOf(CombatNames.MoraleStates, s.State, "morale state"), s.StartCount, s.StateTick, (byte)s.TurnFacing, s.TurnTick, s.ChargedTick,
                s.StruckTick, s.ChargeTick, s.Queue.Select(ToSquadOrder).ToArray())
            {
                Wing = s.Wing is null ? WingKind.None : (WingKind)ValueOf(CombatNames.Wings, s.Wing, "wing"),
                Stars = s.Stars ?? 0,
                Battles = s.Battles ?? 0,
                Kills = s.Kills ?? 0,
                Title = s.Title,
                Hunted = s.Hunted ?? 0,
                BannerLost = s.BannerLost ?? false,
                Origin = s.Origin ?? 0,
            };
        }

        NotNull(dto.Burning, "burning buildings");
        var burning = new BurningRecord[dto.Burning.Count];
        for (int i = 0; i < burning.Length; i++)
        {
            BurningDto? b = dto.Burning[i];
            NotNull(b, "burning building");
            burning[i] = new BurningRecord(new EntityId(b.Index, b.Generation), b.StartTick, b.UntilTick);
        }

        MilitiaState? militia = null;
        if (dto.Militia is { } m)
        {
            NotNull(m.MemberIndices, "militia member indices");
            NotNull(m.MemberGenerations, "militia member generations");
            if (m.MemberIndices.Count != m.MemberGenerations.Count)
            {
                throw new InvalidDataException($"The militia names {m.MemberIndices.Count} member indices but {m.MemberGenerations.Count} generations.");
            }

            militia = new MilitiaState(m.StartTick, m.UntilTick, m.Called, m.MemberIndices.Select((index, k) => new EntityId(index, m.MemberGenerations[k])).ToArray());
        }

        CauldronRecord[]? cauldrons = dto.Cauldrons?.Select(c =>
        {
            NotNull(c, "cauldron");
            return new CauldronRecord(new EntityId(c.Index, c.Generation), c.ReadyTick, c.LastPourTick);
        }).ToArray();
        EngineOrder[]? engines = dto.EngineOrders?.Select(o =>
        {
            NotNull(o, "engine order");
            return new EngineOrder(new EntityId(o.Index, o.Generation),
                content.TryGetId(o.Unit, out DefId unit) && content.Get(unit) is UnitDef ? unit : throw new InvalidDataException($"Unknown engine unit '{o.Unit}'."), o.ReadyTick);
        }).ToArray();
        return new CombatSnapshot(alarm, projectiles, dto.NextProjectileId, squads, burning, militia, cauldrons is { Length: > 0 } ? cauldrons : null,
            engines is { Length: > 0 } ? engines : null, dto.NextSquadId);
    }

    private static byte ToFaction(string name, ContentCatalog content) =>
        FactionIds.TryParse(content, name, out byte faction) ? faction : throw new InvalidDataException($"Unknown faction '{name}'.");

    private static DefId ToDef<T>(string id, ContentCatalog content, string what)
        where T : class, IContentDef =>
        content.TryGetId(id, out DefId def) && content.Get(def) is T ? def : throw new InvalidDataException($"Unknown {what} '{id}'.");

    // The restore checks the members against the residents and the building.
    private static ComponentEntry<WorkCrew> ToWorkCrew(WorkCrewEntryDto? dto)
    {
        NotNull(dto, "work crew entry");
        if (dto.WorkerIndices.Count != dto.WorkerGenerations.Count)
        {
            throw new InvalidDataException($"Work crew of building {dto.Index} has {dto.WorkerIndices.Count} worker indices but {dto.WorkerGenerations.Count} generations.");
        }

        return new ComponentEntry<WorkCrew>(new EntityId(dto.Index, dto.Generation),
            new WorkCrew(dto.WorkerIndices.Select((index, i) => new EntityId(index, dto.WorkerGenerations[i]))));
    }

    // The buffer's size follows from the recipe (WorkshopRules.BufferFor); the restore checks the rest.
    private static ComponentEntry<Workshop> ToWorkshop(WorkshopEntryDto? dto, ContentCatalog content)
    {
        NotNull(dto, "workshop entry");
        if (!content.TryGetId(dto.Recipe, out DefId recipe) || content.Get(recipe) is not RecipeDef def)
        {
            throw new InvalidDataException($"Unknown recipe '{dto.Recipe}'.");
        }

        Inventory buffer = new(ToSlots(WorkshopRules.BufferFor(content, def).Backpack.Count, dto.Buffer, content), []);
        return new ComponentEntry<Workshop>(new EntityId(dto.Index, dto.Generation), new Workshop(recipe, buffer));
    }

    private static ComponentEntry<ResidentJob> ToJob(JobEntryDto? dto, ContentCatalog content)
    {
        NotNull(dto, "job entry");
        return new ComponentEntry<ResidentJob>(new EntityId(dto.Index, dto.Generation), new ResidentJob(
            (JobKind)ValueOf(JobKinds.Names, dto.Kind, "job kind"), (JobPhase)ValueOf(JobKinds.PhaseNames, dto.Phase, "job phase"),
            new EntityId(dto.BuildingIndex, dto.BuildingGeneration), dto.TargetTile, new EntityId(dto.StorageIndex, dto.StorageGeneration),
            dto.GoalTile, dto.WorkLeft, ToItem(dto.CarryItem, content), dto.CarryCount, dto.NextThinkTick, dto.IdleLooks,
            dto.FelledTrees, dto.ReplantTile));
    }

    private static ReservationsState ToReservations(JobsDto jobs, ContentCatalog content)
    {
        var reservations = new Reservation[jobs.Reservations.Count];
        for (int i = 0; i < reservations.Length; i++)
        {
            ReservationDto? r = jobs.Reservations[i];
            NotNull(r, "reservation");
            var target = new ReservationTarget((ReservationLayer)ValueOf(ReservationManager.LayerNames, r.Layer, "reservation layer"), r.Index, r.Generation);
            reservations[i] = new Reservation(target, new EntityId(r.HolderIndex, r.HolderGeneration), ToItem(r.Item, content), r.Amount);
        }

        var bans = new JobBan[jobs.Bans.Count];
        for (int i = 0; i < bans.Length; i++)
        {
            JobBanDto? b = jobs.Bans[i];
            NotNull(b, "job ban");
            var target = new ReservationTarget((ReservationLayer)ValueOf(ReservationManager.LayerNames, b.Layer, "reservation layer"), b.Index, b.Generation);
            bans[i] = new JobBan(new EntityId(b.HolderIndex, b.HolderGeneration), target, b.UntilTick);
        }

        return new ReservationsState(reservations, bans);
    }

    // An item id, or default for the empty string.
    private static DefId ToItem(string item, ContentCatalog content)
    {
        if (item.Length == 0)
        {
            return default;
        }

        return content.TryGetId(item, out DefId id) && content.Get(id) is ItemDef ? id : throw new InvalidDataException($"Unknown item '{item}'.");
    }

    private static DefId ToEra(string id, ContentCatalog content) =>
        content.TryGetId(id, out DefId era) && content.Get(era) is EraDef ? era : throw new InvalidDataException($"Unknown era '{id}'.");

    private static ComponentEntry<Resident> ToResident(ResidentEntryDto? dto, ContentCatalog content)
    {
        NotNull(dto, "resident entry");
        int name = content.TryGet(ResidentRules.NameListId, out NameListDef names) ? IndexOf(names.Names, dto.Name) : -1;
        if (name < 0)
        {
            throw new InvalidDataException($"Unknown resident name '{dto.Name}'.");
        }

        if (!content.TryGetId(dto.Profession, out DefId profession) || content.Get(profession) is not ProfessionDef)
        {
            throw new InvalidDataException($"Unknown profession '{dto.Profession}'.");
        }

        SkillSet skills;
        try
        {
            skills = SkillSet.From(dto.Skills.ToArray());
        }
        catch (ArgumentException ex)
        {
            throw new InvalidDataException($"Resident skills are invalid: {ex.Message}", ex);
        }

        var priorities = default(WorkPriorities);
        JobKind previous = JobKind.None;
        foreach (WorkPriorityDto? entry in dto.Priorities)
        {
            NotNull(entry, "work priority");
            if (!JobKinds.TryParseWorkType(entry.Job, out JobKind kind) || kind <= previous || entry.Priority is < 1 or > WorkPriorities.Max)
            {
                throw new InvalidDataException($"Work priority '{entry.Job}' {entry.Priority} is not a work type, repeated, out of order or out of range.");
            }

            previous = kind;

            // A priority for a job type the profession may not take is dropped (27.10.2026: fields are for farmers only;
            // a save made before that gives every other profession the field at priority 4). The job board never gave such
            // a job anyway, so nothing else changes; a job in hand finishes.
            if (WorkPriorities.Allows(content.Get<ProfessionDef>(profession), kind))
            {
                priorities = priorities.With(kind, entry.Priority);
            }
        }

        DefId former = default;
        if (dto.FormerProfession.Length > 0 && (!content.TryGetId(dto.FormerProfession, out former) || content.Get(former) is not ProfessionDef))
        {
            throw new InvalidDataException($"Unknown former profession '{dto.FormerProfession}'.");
        }

        return new ComponentEntry<Resident>(new EntityId(dto.Index, dto.Generation), new Resident(name, profession, skills,
            new EntityId(dto.HomeIndex, dto.HomeGeneration), (ResidentState)ValueOf(ResidentStateNames, dto.State, "resident state"), priorities)
        {
            FormerProfession = former,
            TrainCycles = dto.TrainCycles,
            HomeBarracks = new EntityId(dto.HomeBarracksIndex, dto.HomeBarracksGeneration),
        });
    }

    private static ComponentEntry<Building> ToBuilding(BuildingEntryDto? dto, ContentCatalog content)
    {
        NotNull(dto, "building entry");
        if (!content.TryGetId(dto.Building, out DefId def) || content.Get(def) is not BuildingDef)
        {
            throw new InvalidDataException($"Unknown building '{dto.Building}'.");
        }

        return new ComponentEntry<Building>(new EntityId(dto.Index, dto.Generation), new Building(def, dto.Level,
            (BuildingState)ValueOf(Construction.StateNames, dto.State, "building state"), dto.TicksLeft, dto.X, dto.Y, dto.Rotation,
            dto.TargetX, dto.TargetY, dto.TargetRotation, dto.Settlement, dto.Discount));
    }

    private static ComponentEntry<Hero> ToHero(HeroEntryDto? h)
    {
        NotNull(h, "hero entry");
        return new ComponentEntry<Hero>(new EntityId(h.Index, h.Generation), new Hero(h.Attack, h.Defense, h.Health, h.Stamina,
            (HeroActivity)ValueOf(HeroActivityNames, h.Activity, "hero activity"), h.TargetX, h.TargetY, h.ActionTicks,
            (HeroStopReason)ValueOf(HeroStopReasonNames, h.LastStop, "hero stop reason"),
            (HeroOrderResult)ValueOf(HeroOrderResultNames, h.LastOrder, "hero order result")));
    }

    private static ComponentEntry<Inventory> ToInventory(InventoryEntryDto? dto, ContentCatalog content)
    {
        NotNull(dto, "inventory entry");
        return new ComponentEntry<Inventory>(new EntityId(dto.Index, dto.Generation),
            new Inventory(ToSlots(dto.BackpackSize, dto.Backpack, content), ToSlots(dto.EquipmentSize, dto.Equipment, content, gear: true)));
    }

    // Backpack and buffer slots hold items; equipment slots (wave 5a, format v24) hold one piece of gear each.
    private static ItemSlot[] ToSlots(int size, IReadOnlyList<ItemSlotDto> saved, ContentCatalog content, bool gear = false)
    {
        if (size < 0 || size > MaxInventorySlots)
        {
            throw new InvalidDataException($"Inventory size {size} is out of range.");
        }

        var slots = new ItemSlot[size];
        int previous = -1;
        foreach (ItemSlotDto? slot in saved)
        {
            NotNull(slot, "inventory slot");
            if (slot.Slot <= previous || slot.Slot >= size || slot.Count <= 0)
            {
                throw new InvalidDataException($"Inventory slot {slot.Slot} ({slot.Count} {slot.Item}) is out of order, out of range or empty.");
            }

            if (!content.TryGetId(slot.Item, out DefId item) || (gear ? content.Get(item) is not GearDef || slot.Count != 1 : content.Get(item) is not ItemDef))
            {
                throw new InvalidDataException(gear ? $"Unknown gear '{slot.Item}' or more than one piece in a slot." : $"Unknown item '{slot.Item}'.");
            }

            previous = slot.Slot;
            slots[slot.Slot] = new ItemSlot(item, slot.Count);
        }

        return slots;
    }

    private static ComponentEntry<Mover> ToMover(MoverEntryDto? m)
    {
        NotNull(m, "mover entry");
        return new ComponentEntry<Mover>(new EntityId(m.Index, m.Generation),
            new Mover(m.Goal, m.GoalRange, m.Path.ToArray(), m.StepIndex, m.StepProgress, m.Sprint));
    }

    private static TileChangesState ToTiles(TilesDto tiles)
    {
        var resources = new ResourceChunkState[tiles.Resources.Count];
        for (int i = 0; i < resources.Length; i++)
        {
            ResourceChunkDto? c = tiles.Resources[i];
            NotNull(c, "resource chunk");
            resources[i] = new ResourceChunkState(c.X, c.Y, c.Mask.ToArray(), c.Amounts.ToArray());
        }

        var occupancy = new OccupancyChunkState[tiles.Occupancy.Count];
        for (int i = 0; i < occupancy.Length; i++)
        {
            OccupancyChunkDto? c = tiles.Occupancy[i];
            NotNull(c, "occupancy chunk");
            if (c.OwnerIndices.Count != c.OwnerGenerations.Count)
            {
                throw new InvalidDataException("An occupancy chunk has different numbers of owner indices and generations.");
            }

            occupancy[i] = new OccupancyChunkState(c.X, c.Y, c.Mask.ToArray(),
                c.OwnerIndices.Zip(c.OwnerGenerations, (index, generation) => new EntityId(index, generation)).ToArray());
        }

        var flora = new FloraChunkState[tiles.Flora.Count];
        for (int i = 0; i < flora.Length; i++)
        {
            FloraChunkDto? c = tiles.Flora[i];
            NotNull(c, "flora chunk");
            flora[i] = new FloraChunkState(c.X, c.Y, c.Mask.ToArray(),
                c.States.Select(name => (FloraState)ValueOf(TileStateNames.Flora, name ?? string.Empty, "flora state")).ToArray(), c.Ticks.ToArray(), c.Stocks.ToArray());
        }

        var walks = new WalkChunkState[tiles.Walks.Count];
        for (int i = 0; i < walks.Length; i++)
        {
            WalkChunkDto? c = tiles.Walks[i];
            NotNull(c, "walk chunk");
            walks[i] = new WalkChunkState(c.X, c.Y, c.Mask.ToArray(), c.Counters.ToArray(), c.Ticks.ToArray(),
                c.Classes.Select(name => (RoadClass)ValueOf(TileStateNames.RoadClasses, name ?? string.Empty, "road class")).ToArray());
        }

        RoadChunkState[]? roads = null;
        if (tiles.Roads is { } savedRoads)
        {
            roads = new RoadChunkState[savedRoads.Count];
            for (int i = 0; i < roads.Length; i++)
            {
                RoadChunkDto? c = savedRoads[i];
                NotNull(c, "road chunk");
                NotNull(c.Mask, "road chunk mask");
                NotNull(c.Classes, "road chunk classes");
                roads[i] = new RoadChunkState(c.X, c.Y, c.Mask.ToArray(),
                    c.Classes.Select(name => (RoadClass)ValueOf(TileStateNames.RoadClasses, name ?? string.Empty, "road class")).ToArray());
            }
        }

        return new TileChangesState(resources, occupancy, flora, walks, roads);
    }

    private static string NameOf(IReadOnlyList<string> names, int value, string what) =>
        (uint)value < (uint)names.Count ? names[value] : throw new InvalidOperationException($"The {what} {value} has no save name.");

    private static int ValueOf(IReadOnlyList<string> names, string name, string what)
    {
        int value = IndexOf(names, name);
        return value >= 0 ? value : throw new InvalidDataException($"Unknown {what} '{name}'.");
    }

    private static string RevealerKindName(RevealerKind kind) =>
        kind != RevealerKind.None && (int)kind < RevealerKindNames.Count
            ? RevealerKindNames[(int)kind]
            : throw new InvalidOperationException($"Revealer kind {(int)kind} has no save name.");

    private static int IndexOf(IReadOnlyList<string> names, string name)
    {
        for (int i = 0; i < names.Count; i++)
        {
            if (string.Equals(names[i], name, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }

    // System.Text.Json does not apply nullable annotations to collection elements, so null array items get here.
    private static void NotNull<T>([System.Diagnostics.CodeAnalysis.NotNull] T? value, string what)
        where T : class
    {
        if (value is null)
        {
            throw new InvalidDataException($"A {what} is null.");
        }
    }
}
