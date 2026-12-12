using System.Text.Json.Serialization;
using Core.Entities;
using Core.Raids;
using Core.Sim;

namespace Core.Save;

/// <summary>
/// Serialized form of an <see cref="ISimCommand"/>, shared by saves and replays. The JSON object starts with a
/// <c>kind</c> property equal to <see cref="ISimCommand.Kind"/>, followed by the command's fields.
/// </summary>
/// <remarks>
/// To add a command: a sealed record deriving from <see cref="CommandDto"/>, a <see cref="JsonDerivedTypeAttribute"/>
/// line here with the command's <c>KindName</c>, and an arm in <see cref="FromCommand"/>. A test fails for any
/// <see cref="ISimCommand"/> in Core without a DTO. Kinds are never renamed; a changed payload is a format change.
/// A removed command's kind is never used again (<c>promote_archer</c>, <c>send_haulers</c>, <c>set_gather_enabled</c>,
/// <c>call_to_arms</c>, <c>hire_specialist</c>, <c>poach</c>, <c>trade_buy</c>, <c>trade_sell</c>, <c>issue_edict</c>; step 4 wave 4.1:
/// <c>command_move</c>, <c>command_attack</c>, <c>command_hold</c>, <c>command_release</c>, <c>command_follow</c>, <c>clear_squad</c>).
/// </remarks>
[JsonPolymorphic(
    TypeDiscriminatorPropertyName = KindProperty,
    UnknownDerivedTypeHandling = JsonUnknownDerivedTypeHandling.FailSerialization)]
[JsonDerivedType(typeof(SpawnMarkerCommandDto), SpawnMarkerCommand.KindName)]
[JsonDerivedType(typeof(DestroyEntityCommandDto), DestroyEntityCommand.KindName)]
[JsonDerivedType(typeof(RevealAllCommandDto), RevealAllCommand.KindName)]
[JsonDerivedType(typeof(MoveHeroCommandDto), MoveHeroCommand.KindName)]
[JsonDerivedType(typeof(GatherCommandDto), GatherCommand.KindName)]
[JsonDerivedType(typeof(StopHeroCommandDto), StopHeroCommand.KindName)]
[JsonDerivedType(typeof(GiveItemCommandDto), GiveItemCommand.KindName)]
[JsonDerivedType(typeof(PlaceBuildingCommandDto), PlaceBuildingCommand.KindName)]
[JsonDerivedType(typeof(CancelBuildingCommandDto), CancelBuildingCommand.KindName)]
[JsonDerivedType(typeof(UpgradeBuildingCommandDto), UpgradeBuildingCommand.KindName)]
[JsonDerivedType(typeof(UpgradeWallLineCommandDto), UpgradeWallLineCommand.KindName)]
[JsonDerivedType(typeof(MoveBuildingCommandDto), MoveBuildingCommand.KindName)]
[JsonDerivedType(typeof(DemolishBuildingCommandDto), DemolishBuildingCommand.KindName)]
[JsonDerivedType(typeof(ClearAreaCommandDto), ClearAreaCommand.KindName)]
[JsonDerivedType(typeof(BuildRoadCommandDto), BuildRoadCommand.KindName)]
[JsonDerivedType(typeof(PlaceRingCommandDto), PlaceRingCommand.KindName)]
[JsonDerivedType(typeof(SpawnResidentCommandDto), SpawnResidentCommand.KindName)]
[JsonDerivedType(typeof(DepositHeroItemsCommandDto), DepositHeroItemsCommand.KindName)]
[JsonDerivedType(typeof(AssignWorkerCommandDto), AssignWorkerCommand.KindName)]
[JsonDerivedType(typeof(OpenPointOfInterestCommandDto), OpenPointOfInterestCommand.KindName)]
[JsonDerivedType(typeof(UnitOrderCommandDto), UnitOrderCommand.KindName)]
[JsonDerivedType(typeof(SetAlarmCommandDto), SetAlarmCommand.KindName)]
[JsonDerivedType(typeof(HeroShelterCommandDto), HeroShelterCommand.KindName)]
[JsonDerivedType(typeof(DevSpawnUnitCommandDto), DevSpawnUnitCommand.KindName)]
[JsonDerivedType(typeof(DevRelationCommandDto), DevRelationCommand.KindName)]
[JsonDerivedType(typeof(DevForceRaidCommandDto), DevForceRaidCommand.KindName)]
[JsonDerivedType(typeof(DevStrongholdCommandDto), DevStrongholdCommand.KindName)]
[JsonDerivedType(typeof(DevKillCommandDto), DevKillCommand.KindName)]
[JsonDerivedType(typeof(CallMilitiaCommandDto), CallMilitiaCommand.KindName)]

[JsonDerivedType(typeof(DevTestRaidCommandDto), DevTestRaidCommand.KindName)]
[JsonDerivedType(typeof(SetWorkshopRecipeCommandDto), SetWorkshopRecipeCommand.KindName)]
[JsonDerivedType(typeof(RecruitSoldierCommandDto), RecruitSoldierCommand.KindName)]
[JsonDerivedType(typeof(CommandStationCommandDto), CommandStationCommand.KindName)]
[JsonDerivedType(typeof(SetSquadCommandDto), SetSquadCommand.KindName)]
[JsonDerivedType(typeof(TradeCommandDto), TradeCommand.KindName)]
[JsonDerivedType(typeof(DevCaravanCommandDto), DevCaravanCommand.KindName)]
[JsonDerivedType(typeof(TravelCommandDto), TravelCommand.KindName)]
[JsonDerivedType(typeof(TravelCancelCommandDto), TravelCancelCommand.KindName)]
[JsonDerivedType(typeof(SetStockLimitCommandDto), SetStockLimitCommand.KindName)]
[JsonDerivedType(typeof(SetStewardCourseCommandDto), SetStewardCourseCommand.KindName)]
[JsonDerivedType(typeof(PinCommandDto), PinCommand.KindName)]
[JsonDerivedType(typeof(AssignResidentCommandDto), AssignResidentCommand.KindName)]
[JsonDerivedType(typeof(ChooseTalentCommandDto), ChooseTalentCommand.KindName)]
[JsonDerivedType(typeof(EquipGearCommandDto), EquipGearCommand.KindName)]
[JsonDerivedType(typeof(UnequipGearCommandDto), UnequipGearCommand.KindName)]
[JsonDerivedType(typeof(DevFameCommandDto), DevFameCommand.KindName)]
[JsonDerivedType(typeof(DevGearCommandDto), DevGearCommand.KindName)]
[JsonDerivedType(typeof(SetEdictCommandDto), SetEdictCommand.KindName)]
[JsonDerivedType(typeof(HoldFeastCommandDto), HoldFeastCommand.KindName)]
[JsonDerivedType(typeof(ChooseModeCommandDto), ChooseModeCommand.KindName)]
[JsonDerivedType(typeof(DevPartyCommandDto), DevPartyCommand.KindName)]
[JsonDerivedType(typeof(CommandLadderCommandDto), CommandLadderCommand.KindName)]
[JsonDerivedType(typeof(CommandBreachCommandDto), CommandBreachCommand.KindName)]
[JsonDerivedType(typeof(FitCauldronCommandDto), FitCauldronCommand.KindName)]
[JsonDerivedType(typeof(FitBallistaCommandDto), Core.Siege.Engines.FitBallistaCommand.KindName)]
[JsonDerivedType(typeof(BuildEngineCommandDto), BuildEngineCommand.KindName)]
[JsonDerivedType(typeof(CampaignSetCommandDto), CampaignSetCommand.KindName)]
[JsonDerivedType(typeof(CampaignOrderCommandDto), CampaignOrderCommand.KindName)]
[JsonDerivedType(typeof(ReleaseCampCommandDto), ReleaseCampCommand.KindName)]
[JsonDerivedType(typeof(CaptiveOrderCommandDto), CaptiveOrderCommand.KindName)]
[JsonDerivedType(typeof(PrepareBattleCommandDto), PrepareBattleCommand.KindName)]
[JsonDerivedType(typeof(BattleDelegateCommandDto), BattleDelegateCommand.KindName)]
[JsonDerivedType(typeof(GatherSquadCommandDto), GatherSquadCommand.KindName)]
[JsonDerivedType(typeof(SquadOrderCommandDto), SquadOrderCommand.KindName)]
[JsonDerivedType(typeof(Core.Raids.ScoutCommandDto), Core.Raids.ScoutCommand.KindName)]
[JsonDerivedType(typeof(Core.Raids.TrackRaidCommandDto), Core.Raids.TrackRaidCommand.KindName)]
[JsonDerivedType(typeof(Core.Raids.ScoutOrderCommandDto), Core.Raids.ScoutOrderCommand.KindName)]
[JsonDerivedType(typeof(ChooseScoutingCommandDto), ChooseScoutingCommand.KindName)]
public abstract record CommandDto
{
    /// <summary>JSON name of the discriminator property.</summary>
    public const string KindProperty = "kind";

    /// <summary>Creates the simulation command this DTO describes.</summary>
    /// <exception cref="ArgumentException">The DTO holds values the command rejects.</exception>
    public abstract ISimCommand ToCommand();

    // The save name of a road class (step 3a); a class without one is a bug of the sender.
    private static string RoadClassName(Core.Tiles.RoadClass kind) =>
        (uint)kind < (uint)Core.Tiles.TileStateNames.RoadClasses.Count
            ? Core.Tiles.TileStateNames.RoadClasses[(int)kind]
            : throw new NotSupportedException($"The road class {kind} has no save name.");

    /// <summary>The DTO for <paramref name="command"/>.</summary>
    /// <exception cref="NotSupportedException">The command type has no DTO (a bug: see the remarks).</exception>
    public static CommandDto FromCommand(ISimCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        return command switch
        {
            SpawnMarkerCommand c => new SpawnMarkerCommandDto(c.Position.X, c.Position.Y),
            DestroyEntityCommand c => new DestroyEntityCommandDto(c.Entity.Index, c.Entity.Generation),
            RevealAllCommand => new RevealAllCommandDto(),
            MoveHeroCommand c => new MoveHeroCommandDto(c.X, c.Y, c.Sprint),
            GatherCommand c => new GatherCommandDto(c.X, c.Y),
            StopHeroCommand => new StopHeroCommandDto(),
            GiveItemCommand c => new GiveItemCommandDto(c.Item, c.Count),
            PlaceBuildingCommand c => new PlaceBuildingCommandDto(c.BuildingId, c.X, c.Y, c.Rotation),
            CancelBuildingCommand c => new CancelBuildingCommandDto(c.Building.Index, c.Building.Generation),
            UpgradeBuildingCommand c => new UpgradeBuildingCommandDto(c.Building.Index, c.Building.Generation),
            UpgradeWallLineCommand c => new UpgradeWallLineCommandDto(c.Building.Index, c.Building.Generation),
            MoveBuildingCommand c => new MoveBuildingCommandDto(c.Building.Index, c.Building.Generation, c.X, c.Y, c.Rotation),
            DemolishBuildingCommand c => new DemolishBuildingCommandDto(c.Building.Index, c.Building.Generation),
            ClearAreaCommand c => new ClearAreaCommandDto(c.X, c.Y, c.Width, c.Height, c.Cancel ? true : null),
            BuildRoadCommand c => new BuildRoadCommandDto(c.X0, c.Y0, c.X1, c.Y1, RoadClassName(c.Class), c.Area ? true : null, c.Remove ? true : null),
            PlaceRingCommand c => new PlaceRingCommandDto(c.X0, c.Y0, c.X1, c.Y1),
            SpawnResidentCommand c => new SpawnResidentCommandDto(c.Profession),
            DepositHeroItemsCommand c => new DepositHeroItemsCommandDto(c.Storage.Index, c.Storage.Generation),
            AssignWorkerCommand c => new AssignWorkerCommandDto(c.Building.Index, c.Building.Generation, c.Delta),
            OpenPointOfInterestCommand c => new OpenPointOfInterestCommandDto(c.X, c.Y),
            UnitOrderCommand c => new UnitOrderCommandDto(Indices(c.Units), Generations(c.Units), Combat.UnitOrderNames.Orders[(int)c.Order], c.Tile,
                c.Target.Index, c.Target.Generation),
            SetAlarmCommand c => new SetAlarmCommandDto(c.On),
            HeroShelterCommand c => new HeroShelterCommandDto(c.On),
            DevSpawnUnitCommand c => new DevSpawnUnitCommandDto(c.Unit, c.Faction, c.X, c.Y),
            DevRelationCommand c => new DevRelationCommandDto(c.Faction, c.Delta),
            DevForceRaidCommand c => new DevForceRaidCommandDto(c.Faction, c.Points),
            DevStrongholdCommand c => new DevStrongholdCommandDto(c.Settlement, c.Garrison),
            DevKillCommand c => new DevKillCommandDto(c.Entity.Index, c.Entity.Generation),
            CallMilitiaCommand c => new CallMilitiaCommandDto(c.On),

            DevTestRaidCommand c => new DevTestRaidCommandDto(c.Count, c.Side, c.Ram, string.IsNullOrEmpty(c.Habit) ? null : c.Habit, c.Catapults > 0 ? c.Catapults : null),
            SetWorkshopRecipeCommand c => new SetWorkshopRecipeCommandDto(c.Building.Index, c.Building.Generation, c.Recipe),
            RecruitSoldierCommand c => new RecruitSoldierCommandDto(c.Building.Index, c.Building.Generation, c.Resident.Index, c.Resident.Generation, c.Profession),
            CommandStationCommand c => new CommandStationCommandDto(Indices(c.Units), Generations(c.Units), c.Building.Index, c.Building.Generation),
            SetSquadCommand c => new SetSquadCommandDto(c.Number, Indices(c.Units), Generations(c.Units)),
            TradeCommand c => new TradeCommandDto(c.Item, c.Count),
            DevCaravanCommand => new DevCaravanCommandDto(),
            TravelCommand c => new TravelCommandDto(c.X, c.Y, Indices(c.Companions), Generations(c.Companions)),
            TravelCancelCommand => new TravelCancelCommandDto(),
            SetStockLimitCommand c => new SetStockLimitCommandDto(c.Limit, c.Hold),
            SetStewardCourseCommand c => new SetStewardCourseCommandDto(c.Course),
            PinCommand c => new PinCommandDto(c.Limit ?? string.Empty, c.Building.Index, c.Building.Generation, c.On),
            AssignResidentCommand c => new AssignResidentCommandDto(c.Building.Index, c.Building.Generation, c.Resident.Index, c.Resident.Generation),
            ChooseTalentCommand c => new ChooseTalentCommandDto(c.Talent),
            EquipGearCommand c => new EquipGearCommandDto(c.Gear, c.Slot),
            UnequipGearCommand c => new UnequipGearCommandDto(c.Slot),
            DevFameCommand c => new DevFameCommandDto(c.Amount),
            DevGearCommand c => new DevGearCommandDto(c.Gear),
            SetEdictCommand c => new SetEdictCommandDto(c.Edict, c.On),
            HoldFeastCommand => new HoldFeastCommandDto(),
            ChooseModeCommand c => new ChooseModeCommandDto(c.Mode),
            DevPartyCommand c => new DevPartyCommandDto(c.Action),
            CommandLadderCommand c => new CommandLadderCommandDto(Indices(c.Units), Generations(c.Units), c.WallTile),
            CommandBreachCommand c => new CommandBreachCommandDto(Indices(c.Units), Generations(c.Units), c.Gate.Index, c.Gate.Generation),
            FitCauldronCommand c => new FitCauldronCommandDto(c.Gate.Index, c.Gate.Generation),
            Core.Siege.Engines.FitBallistaCommand c => new FitBallistaCommandDto(c.Tower.Index, c.Tower.Generation),
            BuildEngineCommand c => new BuildEngineCommandDto(c.Building.Index, c.Building.Generation, c.Unit, c.Tile >= 0 ? c.Tile : null),
            CampaignSetCommand c => new CampaignSetCommandDto(c.Settlement, c.Mode, Indices(c.Units), Generations(c.Units), c.Militia,
                c.Wagon == WagonSize.None ? null : WagonRules.NameOf(c.Wagon), c.HeroRaid),
            CampaignOrderCommand c => new CampaignOrderCommandDto(c.Order, c.Tile),
            ReleaseCampCommand c => new ReleaseCampCommandDto(c.Settlement),
            CaptiveOrderCommand c => new CaptiveOrderCommandDto(c.Captive, Core.Raids.CaptiveOrderNames.Orders[(int)c.Order]),
            PrepareBattleCommand => new PrepareBattleCommandDto(),
            BattleDelegateCommand c => new BattleDelegateCommandDto(c.Theatre, c.Squad, c.On),
            GatherSquadCommand c => new GatherSquadCommandDto(c.Squad),
            SquadOrderCommand c => new SquadOrderCommandDto(c.Squad, Core.Combat.CombatNames.SquadOrders[(int)c.Order], c.Tile, c.Target, c.Building.Index,
                c.Building.Generation, c.Queue, c.Wing == Core.Combat.WingKind.None ? null : Core.Combat.CombatNames.Wings[(int)c.Wing]),
            Core.Raids.ScoutCommand c => new Core.Raids.ScoutCommandDto(c.Lodge.Index, c.Lodge.Generation, c.Settlement),
            Core.Raids.TrackRaidCommand => new Core.Raids.TrackRaidCommandDto(),
            Core.Raids.ScoutOrderCommand c => new Core.Raids.ScoutOrderCommandDto(c.Scout.Index, c.Scout.Generation, Core.Raids.ScoutOrderNames.Orders[(int)c.Order], c.Arg),
            ChooseScoutingCommand c => new ChooseScoutingCommandDto(c.Easy),
            _ => throw new NotSupportedException($"Command kind '{command.Kind}' ({command.GetType().Name}) has no CommandDto."),
        };
    }

    /// <summary>The slot indices of <paramref name="units"/>, in order.</summary>
    protected static int[] Indices(UnitSelection units) => units.Select(u => u.Index).ToArray();

    /// <summary>The generations of <paramref name="units"/>, in order.</summary>
    protected static int[] Generations(UnitSelection units) => units.Select(u => u.Generation).ToArray();

    /// <summary>The selection from two parallel arrays (as in <c>workCrew</c>).</summary>
    /// <exception cref="ArgumentException">The arrays differ in length.</exception>
    protected static UnitSelection Units(IReadOnlyList<int> indices, IReadOnlyList<int> generations)
    {
        ArgumentNullException.ThrowIfNull(indices);
        ArgumentNullException.ThrowIfNull(generations);
        if (indices.Count != generations.Count)
        {
            throw new ArgumentException($"An order names {indices.Count} unit indices but {generations.Count} generations.", nameof(generations));
        }

        return new UnitSelection(indices.Select((index, i) => new EntityId(index, generations[i])));
    }
}

/// <summary>
/// DTO of <see cref="UnitOrderCommand"/> (format v105, step 4 wave 4.1, without a bump: in place of <c>command_move</c>, <c>command_attack</c>,
/// <c>command_hold</c>, <c>command_release</c> and <c>command_follow</c>, ADR 0040). Fighters are two parallel arrays, as in <c>workCrew</c>.
/// </summary>
/// <param name="UnitIndices">Slot index of each fighter.</param>
/// <param name="UnitGenerations">Generation of each fighter, aligned with <paramref name="UnitIndices"/>.</param>
/// <param name="Order">The order's name (<see cref="Combat.UnitOrderNames.Orders"/>).</param>
/// <param name="Tile">The tile index of a move, or -1.</param>
/// <param name="TargetIndex">Target slot index (of an attack).</param>
/// <param name="TargetGeneration">Target generation.</param>
public sealed record UnitOrderCommandDto(IReadOnlyList<int> UnitIndices, IReadOnlyList<int> UnitGenerations, string Order, int Tile, int TargetIndex, int TargetGeneration)
    : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand()
    {
        int order = Combat.UnitOrderNames.Orders.ToList().IndexOf(Order);
        if (order < 0)
        {
            throw new ArgumentException($"Unknown unit order '{Order}'.", nameof(Order));
        }

        return new UnitOrderCommand(Units(UnitIndices, UnitGenerations), (Combat.UnitOrder)order, Tile, new EntityId(TargetIndex, TargetGeneration));
    }
}

/// <summary>DTO of <see cref="SetAlarmCommand"/> (since format v10).</summary>
/// <param name="On">True to raise the alarm.</param>
public sealed record SetAlarmCommandDto(bool On) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new SetAlarmCommand(On);
}

/// <summary>DTO of <see cref="HeroShelterCommand"/> (since format v10).</summary>
/// <param name="On">True to take shelter.</param>
public sealed record HeroShelterCommandDto(bool On) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new HeroShelterCommand(On);
}


/// <summary>DTO of <see cref="DevSpawnUnitCommand"/> (since format v10).</summary>
/// <param name="Unit">Unit id.</param>
/// <param name="Faction">Faction name.</param>
/// <param name="X">Tile column.</param>
/// <param name="Y">Tile row.</param>
public sealed record DevSpawnUnitCommandDto(string Unit, string Faction, int X, int Y) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new DevSpawnUnitCommand(Unit, Faction, X, Y);
}

/// <summary>DTO of <see cref="DevRelationCommand"/> (since format v10).</summary>
/// <param name="Faction">Faction name.</param>
/// <param name="Delta">Change of the relation.</param>
public sealed record DevRelationCommandDto(string Faction, int Delta) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new DevRelationCommand(Faction, Delta);
}

/// <summary>DTO of <see cref="DevForceRaidCommand"/> (since format v10).</summary>
/// <param name="Faction">Faction name.</param>
/// <param name="Points">Raid points; 0 for the formula's.</param>
public sealed record DevForceRaidCommandDto(string Faction, int Points) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new DevForceRaidCommand(Faction, Points);
}

/// <summary>DTO of <see cref="DevStrongholdCommand"/> (format v105, step 4 wave 4.14).</summary>
/// <param name="Settlement">The settlement's number.</param>
/// <param name="Garrison">Its garrison points.</param>
public sealed record DevStrongholdCommandDto(int Settlement, int Garrison) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new DevStrongholdCommand(Settlement, Garrison);
}

/// <summary>DTO of <see cref="SpawnMarkerCommand"/>.</summary>
/// <param name="X">X in 1/256 tile.</param>
/// <param name="Y">Y in 1/256 tile.</param>
public sealed record SpawnMarkerCommandDto(int X, int Y) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new SpawnMarkerCommand(new Position(X, Y));
}

/// <summary>DTO of <see cref="DestroyEntityCommand"/>.</summary>
/// <param name="Index">Entity slot index.</param>
/// <param name="Generation">Entity generation.</param>
public sealed record DestroyEntityCommandDto(int Index, int Generation) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new DestroyEntityCommand(new EntityId(Index, Generation));
}

/// <summary>DTO of <see cref="RevealAllCommand"/>: no fields, just the kind.</summary>
public sealed record RevealAllCommandDto : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new RevealAllCommand();
}

/// <summary>DTO of <see cref="MoveHeroCommand"/>.</summary>
/// <param name="X">Tile column.</param>
/// <param name="Y">Tile row.</param>
/// <param name="Sprint">Sprint while stamina lasts.</param>
public sealed record MoveHeroCommandDto(int X, int Y, bool Sprint) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new MoveHeroCommand(X, Y, Sprint);
}

/// <summary>DTO of <see cref="OpenPointOfInterestCommand"/> (since format v9).</summary>
/// <param name="X">Tile column of the point.</param>
/// <param name="Y">Tile row of the point.</param>
public sealed record OpenPointOfInterestCommandDto(int X, int Y) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new OpenPointOfInterestCommand(X, Y);
}

/// <summary>DTO of <see cref="GatherCommand"/>.</summary>
/// <param name="X">Tile column of the node.</param>
/// <param name="Y">Tile row of the node.</param>
public sealed record GatherCommandDto(int X, int Y) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new GatherCommand(X, Y);
}

/// <summary>DTO of <see cref="StopHeroCommand"/>: no fields, just the kind.</summary>
public sealed record StopHeroCommandDto : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new StopHeroCommand();
}

/// <summary>DTO of <see cref="GiveItemCommand"/>.</summary>
/// <param name="Item">Item definition id.</param>
/// <param name="Count">Number of items.</param>
public sealed record GiveItemCommandDto(string Item, int Count) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new GiveItemCommand(Item, Count);
}

/// <summary>DTO of <see cref="PlaceBuildingCommand"/>.</summary>
/// <param name="Building">Building type id.</param>
/// <param name="X">Column of the footprint's top-left tile.</param>
/// <param name="Y">Row of the footprint's top-left tile.</param>
/// <param name="Rotation">Quarter turns.</param>
public sealed record PlaceBuildingCommandDto(string Building, int X, int Y, int Rotation) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new PlaceBuildingCommand(Building, X, Y, Rotation);
}

/// <summary>DTO of <see cref="CancelBuildingCommand"/>.</summary>
/// <param name="Index">Building entity slot index.</param>
/// <param name="Generation">Building entity generation.</param>
public sealed record CancelBuildingCommandDto(int Index, int Generation) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new CancelBuildingCommand(new EntityId(Index, Generation));
}

/// <summary>DTO of <see cref="UpgradeBuildingCommand"/>.</summary>
/// <param name="Index">Building entity slot index.</param>
/// <param name="Generation">Building entity generation.</param>
public sealed record UpgradeBuildingCommandDto(int Index, int Generation) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new UpgradeBuildingCommand(new EntityId(Index, Generation));
}

/// <summary>DTO of <see cref="UpgradeWallLineCommand"/>.</summary>
/// <param name="Index">Entity slot index of the chosen wall segment.</param>
/// <param name="Generation">Entity generation of the chosen wall segment.</param>
public sealed record UpgradeWallLineCommandDto(int Index, int Generation) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new UpgradeWallLineCommand(new EntityId(Index, Generation));
}

/// <summary>DTO of <see cref="MoveBuildingCommand"/>.</summary>
/// <param name="Index">Building entity slot index.</param>
/// <param name="Generation">Building entity generation.</param>
/// <param name="X">Column of the new top-left tile.</param>
/// <param name="Y">Row of the new top-left tile.</param>
/// <param name="Rotation">Quarter turns at the new place.</param>
public sealed record MoveBuildingCommandDto(int Index, int Generation, int X, int Y, int Rotation) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new MoveBuildingCommand(new EntityId(Index, Generation), X, Y, Rotation);
}

/// <summary>DTO of <see cref="DemolishBuildingCommand"/>.</summary>
/// <param name="Index">Building entity slot index.</param>
/// <param name="Generation">Building entity generation.</param>
public sealed record DemolishBuildingCommandDto(int Index, int Generation) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new DemolishBuildingCommand(new EntityId(Index, Generation));
}

/// <summary>DTO of <see cref="ClearAreaCommand"/> (step 3a).</summary>
/// <param name="X">Column of the area's top-left tile.</param>
/// <param name="Y">Row of the area's top-left tile.</param>
/// <param name="Width">Columns of the area.</param>
/// <param name="Height">Rows of the area.</param>
/// <param name="Cancel">True to take the marks away; null for marking.</param>
public sealed record ClearAreaCommandDto(int X, int Y, int Width, int Height, bool? Cancel = null) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new ClearAreaCommand(X, Y, Width, Height, Cancel ?? false);
}

/// <summary>DTO of <see cref="BuildRoadCommand"/> (step 3a, A1-18).</summary>
/// <param name="X0">Column of the first tile.</param>
/// <param name="Y0">Row of the first tile.</param>
/// <param name="X1">Column of the last tile.</param>
/// <param name="Y1">Row of the last tile.</param>
/// <param name="Class">The road class: <c>trail</c>, <c>road</c> or <c>paved</c>.</param>
/// <param name="Area">True for the rectangle; null for the line.</param>
/// <param name="Remove">True to take the built roads away; null for laying.</param>
public sealed record BuildRoadCommandDto(int X0, int Y0, int X1, int Y1, string Class, bool? Area = null, bool? Remove = null) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand()
    {
        int kind = Core.Tiles.TileStateNames.RoadClasses.ToList().IndexOf(Class ?? string.Empty);
        if (kind <= 0)
        {
            throw new ArgumentException($"Unknown road class '{Class}'.", nameof(Class));
        }

        return new BuildRoadCommand(X0, Y0, X1, Y1, (Core.Tiles.RoadClass)kind, Area ?? false, Remove ?? false);
    }
}

/// <summary>DTO of <see cref="PlaceRingCommand"/> (step 3a, wave 3а.5, A1-27).</summary>
/// <param name="X0">Column of the first corner.</param>
/// <param name="Y0">Row of the first corner.</param>
/// <param name="X1">Column of the opposite corner.</param>
/// <param name="Y1">Row of the opposite corner.</param>
public sealed record PlaceRingCommandDto(int X0, int Y0, int X1, int Y1) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new PlaceRingCommand(X0, Y0, X1, Y1);
}

/// <summary>DTO of <see cref="SpawnResidentCommand"/>.</summary>
/// <param name="Profession">Profession id; empty for the automatic pattern.</param>
public sealed record SpawnResidentCommandDto(string Profession) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new SpawnResidentCommand(Profession);
}

/// <summary>DTO of <see cref="DepositHeroItemsCommand"/>.</summary>
/// <param name="Index">Storage entity slot index.</param>
/// <param name="Generation">Storage entity generation.</param>
public sealed record DepositHeroItemsCommandDto(int Index, int Generation) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new DepositHeroItemsCommand(new EntityId(Index, Generation));
}

/// <summary>DTO of <see cref="AssignWorkerCommand"/>.</summary>
/// <param name="Index">Building entity slot index.</param>
/// <param name="Generation">Building entity generation.</param>
/// <param name="Delta">+1 to assign a resident, -1 to take the last assigned one off.</param>
public sealed record AssignWorkerCommandDto(int Index, int Generation, int Delta) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new AssignWorkerCommand(new EntityId(Index, Generation), Delta);
}

/// <summary>DTO of <see cref="DevKillCommand"/> (format v10, added by slice C2: older saves never hold it).</summary>
/// <param name="Index">Slot index of the fighter.</param>
/// <param name="Generation">Generation of the fighter.</param>
public sealed record DevKillCommandDto(int Index, int Generation) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new DevKillCommand(new EntityId(Index, Generation));
}


/// <summary>DTO of <see cref="CallMilitiaCommand"/> (format v23, added in wave 2b without a bump: older saves never hold it).</summary>
/// <param name="On">True to call the militia, false to dismiss it.</param>
public sealed record CallMilitiaCommandDto(bool On) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new CallMilitiaCommand(On);
}


/// <summary>DTO of <see cref="DevTestRaidCommand"/> (format v11, added 24.10.2026 without a bump: older saves never hold it).</summary>
/// <param name="Count">Fighters.</param>
/// <param name="Side">n, e, s, w or auto.</param>
/// <param name="Ram">True to add a ram.</param>
/// <param name="Habit">The raid's habit (wave 2b, added without a bump: written only when given, absent reads as none).</param>
/// <param name="Catapults">Catapults of the raid (added without a bump: written only when above 0, absent reads as 0).</param>
public sealed record DevTestRaidCommandDto(int Count, string Side, bool Ram,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Habit = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Catapults = null) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new DevTestRaidCommand(Count, Side, Ram, Habit ?? string.Empty, Catapults ?? 0);
}

/// <summary>DTO of <see cref="SetWorkshopRecipeCommand"/> (since format v13, 24.10.2026).</summary>
/// <param name="Index">Workshop slot index.</param>
/// <param name="Generation">Workshop generation.</param>
/// <param name="Recipe">Recipe id.</param>
public sealed record SetWorkshopRecipeCommandDto(int Index, int Generation, string Recipe) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new SetWorkshopRecipeCommand(new EntityId(Index, Generation), Recipe);
}

/// <summary>DTO of <see cref="SetStockLimitCommand"/> (since format v22, wave 1b; it replaced v13's <c>set_gather_enabled</c>).</summary>
/// <param name="Limit">Stock limit id.</param>
/// <param name="Hold">The hold: -1 no limit, 0 make none.</param>
public sealed record SetStockLimitCommandDto(string Limit, int Hold) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new SetStockLimitCommand(Limit, Hold);
}

/// <summary>DTO of <see cref="SetStewardCourseCommand"/> (step 3a, wave 3а.6, UX-09; the format changed in place, ADR 0040).</summary>
/// <param name="Course">The course id.</param>
public sealed record SetStewardCourseCommandDto(string Course) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new SetStewardCourseCommand(Course ?? string.Empty);
}

/// <summary>DTO of <see cref="PinCommand"/> (step 3a, wave 3а.6, UX-09).</summary>
/// <param name="Limit">Stock limit id, or empty for a building.</param>
/// <param name="Index">Building slot index (0 for a limit).</param>
/// <param name="Generation">Building generation (0 for a limit).</param>
/// <param name="On">True to pin, false to unpin.</param>
public sealed record PinCommandDto(string Limit, int Index, int Generation, bool On) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new PinCommand(Limit ?? string.Empty, new EntityId(Index, Generation), On);
}

/// <summary>DTO of <see cref="AssignResidentCommand"/> (since format v22, wave 1b).</summary>
/// <param name="Index">Building slot index.</param>
/// <param name="Generation">Building generation.</param>
/// <param name="ResidentIndex">Slot index of the resident.</param>
/// <param name="ResidentGeneration">Generation of the resident.</param>
public sealed record AssignResidentCommandDto(int Index, int Generation, int ResidentIndex, int ResidentGeneration) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new AssignResidentCommand(new EntityId(Index, Generation), new EntityId(ResidentIndex, ResidentGeneration));
}

/// <summary>DTO of <see cref="RecruitSoldierCommand"/> (since format v14, 25.10.2026).</summary>
/// <param name="Index">Garrison building slot index.</param>
/// <param name="Generation">Garrison building generation.</param>
/// <param name="ResidentIndex">Slot index of the resident.</param>
/// <param name="ResidentGeneration">Generation of the resident.</param>
/// <param name="Profession">The role's profession id.</param>
public sealed record RecruitSoldierCommandDto(int Index, int Generation, int ResidentIndex, int ResidentGeneration, string Profession) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() =>
        new RecruitSoldierCommand(new EntityId(Index, Generation), new EntityId(ResidentIndex, ResidentGeneration), Profession);
}

/// <summary>DTO of <see cref="CommandStationCommand"/> (since format v14, 25.10.2026).</summary>
/// <param name="UnitIndices">Slot index of each fighter.</param>
/// <param name="UnitGenerations">Generation of each fighter.</param>
/// <param name="Index">Tower or wall slot index.</param>
/// <param name="Generation">Tower or wall generation.</param>
public sealed record CommandStationCommandDto(IReadOnlyList<int> UnitIndices, IReadOnlyList<int> UnitGenerations, int Index, int Generation) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new CommandStationCommand(Units(UnitIndices, UnitGenerations), new EntityId(Index, Generation));
}

/// <summary>DTO of <see cref="SetSquadCommand"/> (since format v14, 25.10.2026).</summary>
/// <param name="Number">Squad number, 1 to 9.</param>
/// <param name="UnitIndices">Slot index of each fighter.</param>
/// <param name="UnitGenerations">Generation of each fighter.</param>
public sealed record SetSquadCommandDto(int Number, IReadOnlyList<int> UnitIndices, IReadOnlyList<int> UnitGenerations) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new SetSquadCommand(Number, Units(UnitIndices, UnitGenerations));
}

/// <summary>DTO of <see cref="GatherSquadCommand"/> (since format v25, iteration 2 Б7).</summary>
/// <param name="Squad">The squad's id.</param>
public sealed record GatherSquadCommandDto(int Squad) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new GatherSquadCommand(Squad);
}

/// <summary>DTO of <see cref="SquadOrderCommand"/> (since format v25, iteration 2 Б7).</summary>
/// <param name="Squad">The squad's id.</param>
/// <param name="Order">The order's name (<see cref="Core.Combat.CombatNames.SquadOrders"/>, not <c>none</c>).</param>
/// <param name="Tile">The tile of a hold or a retreat, or -1.</param>
/// <param name="Target">The enemy squad's id, or 0.</param>
/// <param name="BuildingIndex">Slot index of the wall or tower, or -1.</param>
/// <param name="BuildingGeneration">Generation of the wall or tower.</param>
/// <param name="Queue">True when queued behind the current order (Shift).</param>
/// <param name="Wing">Step 4 wave 4.6: the wing the order goes to (<see cref="Core.Combat.CombatNames.Wings"/>, not <c>none</c>); absent: the squad alone.</param>
public sealed record SquadOrderCommandDto(int Squad, string Order, int Tile, int Target, int BuildingIndex, int BuildingGeneration, bool Queue, string? Wing = null)
    : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand()
    {
        int kind = Core.Combat.CombatNames.SquadOrders.ToList().IndexOf(Order);
        if (kind <= 0)
        {
            throw new ArgumentException($"Unknown squad order '{Order}'.", nameof(Order));
        }

        int wing = Wing is null ? 0 : Core.Combat.CombatNames.Wings.ToList().IndexOf(Wing);
        if (wing < 0 || (Wing is not null && wing == 0))
        {
            throw new ArgumentException($"Unknown wing '{Wing}'.", nameof(Wing));
        }

        return new SquadOrderCommand(Squad, (Core.Combat.SquadOrderKind)kind, Tile, Target, new EntityId(BuildingIndex, BuildingGeneration), Queue,
            (Core.Combat.WingKind)wing);
    }
}

/// <summary>DTO of <see cref="TradeCommand"/> (since format v104, step 2 wave 2.4б, CUT-12: in place of <c>trade_buy</c> and <c>trade_sell</c>).</summary>
/// <param name="Item">Item id.</param>
/// <param name="Count">How many to buy (positive) or sell (negative).</param>
public sealed record TradeCommandDto(string Item, int Count) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new TradeCommand(Item, Count);
}

/// <summary>DTO of <see cref="DevCaravanCommand"/> (since format v18, 29.10.2026).</summary>
public sealed record DevCaravanCommandDto : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new DevCaravanCommand();
}

/// <summary>DTO of <see cref="PrepareBattleCommand"/> (iteration 2, Б21; format v24 without a bump: older saves never hold it).</summary>
public sealed record PrepareBattleCommandDto : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new PrepareBattleCommand();
}

/// <summary>DTO of <see cref="BattleDelegateCommand"/> (iteration 2, Б23; format v25 without a bump: older saves never hold it).</summary>
/// <param name="Theatre">The battle's id.</param>
/// <param name="Squad">0 for the whole battle, else the player's squad's id.</param>
/// <param name="On">True to give it to the commander, false to take the battle back.</param>
public sealed record BattleDelegateCommandDto(int Theatre, int Squad, bool On) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new BattleDelegateCommand(Theatre, Squad, On);
}

/// <summary>DTO of <see cref="TravelCommand"/> (since format v21, 29.10.2026).</summary>
/// <param name="X">Target column.</param>
/// <param name="Y">Target row.</param>
/// <param name="CompanionIndices">Entity index of each companion.</param>
/// <param name="CompanionGenerations">Generation of each companion, aligned with <paramref name="CompanionIndices"/>.</param>
public sealed record TravelCommandDto(int X, int Y, IReadOnlyList<int> CompanionIndices, IReadOnlyList<int> CompanionGenerations) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new TravelCommand(X, Y, Units(CompanionIndices, CompanionGenerations));
}

/// <summary>DTO of <see cref="TravelCancelCommand"/> (since format v21, 29.10.2026).</summary>
public sealed record TravelCancelCommandDto : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new TravelCancelCommand();
}

/// <summary>DTO of <see cref="ChooseTalentCommand"/> (since format v24, wave 5a).</summary>
/// <param name="Talent">Talent id.</param>
public sealed record ChooseTalentCommandDto(string Talent) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new ChooseTalentCommand(Talent ?? string.Empty);
}

/// <summary>DTO of <see cref="EquipGearCommand"/> (since format v24, wave 5a).</summary>
/// <param name="Gear">Gear id.</param>
/// <param name="Slot">Equipment slot index.</param>
public sealed record EquipGearCommandDto(string Gear, int Slot) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new EquipGearCommand(Gear ?? string.Empty, Slot);
}

/// <summary>DTO of <see cref="UnequipGearCommand"/> (since format v24, wave 5a).</summary>
/// <param name="Slot">Equipment slot index.</param>
public sealed record UnequipGearCommandDto(int Slot) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new UnequipGearCommand(Slot);
}

/// <summary>DTO of <see cref="DevFameCommand"/> (since format v24, wave 5a).</summary>
/// <param name="Amount">Fame.</param>
public sealed record DevFameCommandDto(int Amount) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new DevFameCommand(Amount);
}

/// <summary>DTO of <see cref="DevGearCommand"/> (since format v24, wave 5a).</summary>
/// <param name="Gear">Gear id.</param>
public sealed record DevGearCommandDto(string Gear) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new DevGearCommand(Gear ?? string.Empty);
}

/// <summary>DTO of <see cref="SetEdictCommand"/> (format v104, step 2 wave 2.4b, CUT-08).</summary>
/// <param name="Edict">Decree id.</param>
/// <param name="On">On or off.</param>
public sealed record SetEdictCommandDto(string Edict, bool On) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new SetEdictCommand(Edict ?? string.Empty, On);
}

/// <summary>DTO of <see cref="HoldFeastCommand"/> (format v104, step 2 wave 2.4b).</summary>
public sealed record HoldFeastCommandDto : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new HoldFeastCommand();
}

/// <summary>DTO of <see cref="ChooseModeCommand"/> (format v24, wave 5b).</summary>
/// <param name="Mode">Mode id.</param>
public sealed record ChooseModeCommandDto(string Mode) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new ChooseModeCommand(Mode ?? string.Empty);
}

/// <summary>DTO of <see cref="ChooseScoutingCommand"/> (concept rework step 1, format v25 without a bump: a new command kind).</summary>
/// <param name="Easy">True: «лёгкая разведка».</param>
public sealed record ChooseScoutingCommandDto(bool Easy) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new ChooseScoutingCommand(Easy);
}

/// <summary>DTO of <see cref="DevPartyCommand"/> (format v24, wave 5b).</summary>
/// <param name="Action">Action.</param>
public sealed record DevPartyCommandDto(string Action) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new DevPartyCommand(Action ?? string.Empty);
}

/// <summary>DTO of <see cref="CommandLadderCommand"/> (format v24, wave 5b-1, without a bump: older saves never hold it).</summary>
/// <param name="UnitIndices">Slot index of each fighter.</param>
/// <param name="UnitGenerations">Generation of each fighter.</param>
/// <param name="WallTile">Tile index of the enemy wall.</param>
public sealed record CommandLadderCommandDto(IReadOnlyList<int> UnitIndices, IReadOnlyList<int> UnitGenerations, int WallTile) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new CommandLadderCommand(Units(UnitIndices, UnitGenerations), WallTile);
}

/// <summary>DTO of <see cref="CommandBreachCommand"/> (format v24, wave 5b-1, without a bump).</summary>
/// <param name="UnitIndices">Slot index of each fighter.</param>
/// <param name="UnitGenerations">Generation of each fighter.</param>
/// <param name="Index">Gate slot index.</param>
/// <param name="Generation">Gate generation.</param>
public sealed record CommandBreachCommandDto(IReadOnlyList<int> UnitIndices, IReadOnlyList<int> UnitGenerations, int Index, int Generation) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new CommandBreachCommand(Units(UnitIndices, UnitGenerations), new EntityId(Index, Generation));
}

/// <summary>DTO of <see cref="FitCauldronCommand"/> (format v24, wave 5b-1, without a bump).</summary>
/// <param name="Index">Gate slot index.</param>
/// <param name="Generation">Gate generation.</param>
public sealed record FitCauldronCommandDto(int Index, int Generation) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new FitCauldronCommand(new EntityId(Index, Generation));
}

/// <summary>DTO of <see cref="Core.Siege.Engines.FitBallistaCommand"/> (format v25, wave 4a, a new command kind without a bump).</summary>
/// <param name="Index">Tower slot index.</param>
/// <param name="Generation">Tower generation.</param>
public sealed record FitBallistaCommandDto(int Index, int Generation) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new Core.Siege.Engines.FitBallistaCommand(new EntityId(Index, Generation));
}

/// <summary>DTO of <see cref="BuildEngineCommand"/> (format v24, wave 5b-1, without a bump).</summary>
/// <param name="Index">Building slot index.</param>
/// <param name="Generation">Building generation.</param>
/// <param name="Unit">The engine's unit id.</param>
/// <param name="Tile">Step 4, wave 4.12 (A3-09): the siege platform's site, written only for a work of the platform (a file without it reads as -1).</param>
public sealed record BuildEngineCommandDto(int Index, int Generation, string Unit,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Tile = null) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new BuildEngineCommand(new EntityId(Index, Generation), Unit ?? string.Empty, Tile ?? -1);
}

/// <summary>DTO of <see cref="CampaignSetCommand"/> (format v24, wave 5b-2, without a bump: older saves never hold it).</summary>
/// <param name="Settlement">Settlement number.</param>
/// <param name="Mode"><c>plunder</c> or <c>take</c> (step 4, wave 4.13); <c>none</c> with <paramref name="HeroRaid"/>.</param>
/// <param name="UnitIndices">Slot index of each fighter (empty: the default ones).</param>
/// <param name="UnitGenerations">Generation of each fighter.</param>
/// <param name="Militia">Iteration 2 (Б11): villagers that go too; written only when above 0 (a command without it reads as none).</param>
/// <param name="Wagon">
/// Step 4, wave 4.10 (A3-19): the wagon train's size (<c>small</c>, <c>medium</c>, <c>large</c>); written only with a train (a command without it reads
/// as none). An unknown name reads as none and the command is refused by the data's sizes when it names one the data lacks.
/// </param>
/// <param name="HeroRaid">Step 4, wave 4.13: the hero's own raid (the former <c>set_raid_mode</c>); written only when set.</param>
public sealed record CampaignSetCommandDto(int Settlement, string Mode, IReadOnlyList<int> UnitIndices, IReadOnlyList<int> UnitGenerations,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int Militia = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Wagon = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool HeroRaid = false) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() =>
        new CampaignSetCommand(Settlement, Mode ?? string.Empty, Units(UnitIndices, UnitGenerations), Militia, WagonRules.Parse(Wagon), HeroRaid);
}

/// <summary>DTO of <see cref="CampaignOrderCommand"/> (format v24, wave 5b-2, without a bump).</summary>
/// <param name="Order"><c>assault</c>, <c>camp</c> or <c>withdraw</c>.</param>
/// <param name="Tile">Tile index for <c>camp</c>; -1 otherwise.</param>
public sealed record CampaignOrderCommandDto(string Order, int Tile) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new CampaignOrderCommand(Order ?? string.Empty, Tile);
}

/// <summary>DTO of <see cref="ReleaseCampCommand"/> (format v24, wave 6, without a bump: older saves never hold it).</summary>
/// <param name="Settlement">Settlement number.</param>
public sealed record ReleaseCampCommandDto(int Settlement) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new ReleaseCampCommand(Settlement);
}

/// <summary>
/// DTO of <see cref="CaptiveOrderCommand"/> (format v105, step 3b wave 3б.6, without a bump: in place of <c>captive_release</c> and
/// <c>captive_ransom</c>, ADR 0040).
/// </summary>
/// <param name="Captive">Captive number.</param>
/// <param name="Order">The order's name (<see cref="Core.Raids.CaptiveOrderNames.Orders"/>).</param>
public sealed record CaptiveOrderCommandDto(int Captive, string Order) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand()
    {
        int order = Core.Raids.CaptiveOrderNames.Orders.ToList().IndexOf(Order);
        if (order < 0)
        {
            throw new ArgumentException($"Unknown captive order '{Order}'.", nameof(Order));
        }

        return new CaptiveOrderCommand(Captive, (Core.Raids.CaptiveOrder)order);
    }
}
