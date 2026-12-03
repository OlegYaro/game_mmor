using System.Text.Json.Serialization;
using Core.Entities;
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
/// A removed command's kind is never used again: <c>promote_archer</c> (format v11 to v13) is gone since v14
/// (25.10.2026), <see cref="SaveMigrationV13ToV14"/> drops it from the saved queue.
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
[JsonDerivedType(typeof(SpawnResidentCommandDto), SpawnResidentCommand.KindName)]
[JsonDerivedType(typeof(SetWorkPriorityCommandDto), SetWorkPriorityCommand.KindName)]
[JsonDerivedType(typeof(SetProfessionCommandDto), SetProfessionCommand.KindName)]
[JsonDerivedType(typeof(SetStorageFilterCommandDto), SetStorageFilterCommand.KindName)]
[JsonDerivedType(typeof(DepositHeroItemsCommandDto), DepositHeroItemsCommand.KindName)]
[JsonDerivedType(typeof(SetWorkshopOrderCommandDto), SetWorkshopOrderCommand.KindName)]
[JsonDerivedType(typeof(AssignWorkerCommandDto), AssignWorkerCommand.KindName)]
[JsonDerivedType(typeof(OpenPointOfInterestCommandDto), OpenPointOfInterestCommand.KindName)]
[JsonDerivedType(typeof(CommandMoveCommandDto), CommandMoveCommand.KindName)]
[JsonDerivedType(typeof(CommandAttackCommandDto), CommandAttackCommand.KindName)]
[JsonDerivedType(typeof(CommandHoldCommandDto), CommandHoldCommand.KindName)]
[JsonDerivedType(typeof(CommandReleaseCommandDto), CommandReleaseCommand.KindName)]
[JsonDerivedType(typeof(CommandFollowCommandDto), CommandFollowCommand.KindName)]
[JsonDerivedType(typeof(SetAlarmCommandDto), SetAlarmCommand.KindName)]
[JsonDerivedType(typeof(HeroShelterCommandDto), HeroShelterCommand.KindName)]
[JsonDerivedType(typeof(SetRaidModeCommandDto), SetRaidModeCommand.KindName)]
[JsonDerivedType(typeof(DevSpawnUnitCommandDto), DevSpawnUnitCommand.KindName)]
[JsonDerivedType(typeof(DevRelationCommandDto), DevRelationCommand.KindName)]
[JsonDerivedType(typeof(DevForceRaidCommandDto), DevForceRaidCommand.KindName)]
[JsonDerivedType(typeof(DevKillCommandDto), DevKillCommand.KindName)]
[JsonDerivedType(typeof(SetGarrisonCommandDto), SetGarrisonCommand.KindName)]
[JsonDerivedType(typeof(CallToArmsCommandDto), CallToArmsCommand.KindName)]
[JsonDerivedType(typeof(CallMilitiaCommandDto), CallMilitiaCommand.KindName)]

[JsonDerivedType(typeof(DevTestRaidCommandDto), DevTestRaidCommand.KindName)]
[JsonDerivedType(typeof(SetWorkshopRecipeCommandDto), SetWorkshopRecipeCommand.KindName)]
[JsonDerivedType(typeof(RecruitSoldierCommandDto), RecruitSoldierCommand.KindName)]
[JsonDerivedType(typeof(CommandStationCommandDto), CommandStationCommand.KindName)]
[JsonDerivedType(typeof(SetSquadCommandDto), SetSquadCommand.KindName)]
[JsonDerivedType(typeof(ClearSquadCommandDto), ClearSquadCommand.KindName)]
[JsonDerivedType(typeof(TradeBuyCommandDto), TradeBuyCommand.KindName)]
[JsonDerivedType(typeof(TradeSellCommandDto), TradeSellCommand.KindName)]
[JsonDerivedType(typeof(HireSpecialistCommandDto), HireSpecialistCommand.KindName)]
[JsonDerivedType(typeof(DevCaravanCommandDto), DevCaravanCommand.KindName)]
[JsonDerivedType(typeof(PoachCommandDto), PoachCommand.KindName)]
[JsonDerivedType(typeof(TravelCommandDto), TravelCommand.KindName)]
[JsonDerivedType(typeof(TravelCancelCommandDto), TravelCancelCommand.KindName)]
[JsonDerivedType(typeof(SetStockLimitCommandDto), SetStockLimitCommand.KindName)]
[JsonDerivedType(typeof(SetWantCommandDto), SetWantCommand.KindName)]
[JsonDerivedType(typeof(AssignResidentCommandDto), AssignResidentCommand.KindName)]
[JsonDerivedType(typeof(ChooseTalentCommandDto), ChooseTalentCommand.KindName)]
[JsonDerivedType(typeof(EquipGearCommandDto), EquipGearCommand.KindName)]
[JsonDerivedType(typeof(UnequipGearCommandDto), UnequipGearCommand.KindName)]
[JsonDerivedType(typeof(ForgeGearCommandDto), ForgeGearCommand.KindName)]
[JsonDerivedType(typeof(DevFameCommandDto), DevFameCommand.KindName)]
[JsonDerivedType(typeof(DevGearCommandDto), DevGearCommand.KindName)]
[JsonDerivedType(typeof(IssueEdictCommandDto), IssueEdictCommand.KindName)]
[JsonDerivedType(typeof(ChooseGoalCommandDto), ChooseGoalCommand.KindName)]
[JsonDerivedType(typeof(ChooseModeCommandDto), ChooseModeCommand.KindName)]
[JsonDerivedType(typeof(DevPartyCommandDto), DevPartyCommand.KindName)]
[JsonDerivedType(typeof(CommandLadderCommandDto), CommandLadderCommand.KindName)]
[JsonDerivedType(typeof(CommandBreachCommandDto), CommandBreachCommand.KindName)]
[JsonDerivedType(typeof(FitCauldronCommandDto), FitCauldronCommand.KindName)]
[JsonDerivedType(typeof(FitBallistaCommandDto), Core.Siege.Engines.FitBallistaCommand.KindName)]
[JsonDerivedType(typeof(BuyEngineBlueprintCommandDto), Core.Siege.Engines.BuyEngineBlueprintCommand.KindName)]
[JsonDerivedType(typeof(BuildEngineCommandDto), BuildEngineCommand.KindName)]
[JsonDerivedType(typeof(CampaignSetCommandDto), CampaignSetCommand.KindName)]
[JsonDerivedType(typeof(CampaignOrderCommandDto), CampaignOrderCommand.KindName)]
[JsonDerivedType(typeof(CommandRazeCommandDto), CommandRazeCommand.KindName)]
[JsonDerivedType(typeof(ReleaseCampCommandDto), ReleaseCampCommand.KindName)]
[JsonDerivedType(typeof(CaptiveReleaseCommandDto), CaptiveReleaseCommand.KindName)]
[JsonDerivedType(typeof(CaptiveRansomCommandDto), CaptiveRansomCommand.KindName)]
[JsonDerivedType(typeof(OrderDeliverCommandDto), OrderDeliverCommand.KindName)]
[JsonDerivedType(typeof(Core.Economy.SetWorkshopKeepCommandDto), SetWorkshopKeepCommand.KindName)]
[JsonDerivedType(typeof(PrepareBattleCommandDto), PrepareBattleCommand.KindName)]
[JsonDerivedType(typeof(BattleDelegateCommandDto), BattleDelegateCommand.KindName)]
[JsonDerivedType(typeof(GatherSquadCommandDto), GatherSquadCommand.KindName)]
[JsonDerivedType(typeof(SquadOrderCommandDto), SquadOrderCommand.KindName)]
[JsonDerivedType(typeof(ChooseCharterCommandDto), Core.Buildings.ChooseCharterCommand.KindName)]
[JsonDerivedType(typeof(BuyRumourCommandDto), Core.Economy.BuyRumourCommand.KindName)]
[JsonDerivedType(typeof(HireVeteranCommandDto), Core.Economy.HireVeteranCommand.KindName)]
[JsonDerivedType(typeof(Core.Raids.ScoutCommandDto), Core.Raids.ScoutCommand.KindName)]
[JsonDerivedType(typeof(Core.Buildings.TrainRiderCommandDto), Core.Buildings.TrainRiderCommand.KindName)]
[JsonDerivedType(typeof(Core.Raids.TrackRaidCommandDto), Core.Raids.TrackRaidCommand.KindName)]
[JsonDerivedType(typeof(ChooseScoutingCommandDto), ChooseScoutingCommand.KindName)]
public abstract record CommandDto
{
    /// <summary>JSON name of the discriminator property.</summary>
    public const string KindProperty = "kind";

    /// <summary>Creates the simulation command this DTO describes.</summary>
    /// <exception cref="ArgumentException">The DTO holds values the command rejects.</exception>
    public abstract ISimCommand ToCommand();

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
            SpawnResidentCommand c => new SpawnResidentCommandDto(c.Profession),
            SetWorkPriorityCommand c => new SetWorkPriorityCommandDto(c.Resident.Index, c.Resident.Generation, c.JobType, c.Priority),
            SetProfessionCommand c => new SetProfessionCommandDto(c.Resident.Index, c.Resident.Generation, c.Profession),
            SetStorageFilterCommand c => new SetStorageFilterCommandDto(c.Storage.Index, c.Storage.Generation, c.Categories),
            DepositHeroItemsCommand c => new DepositHeroItemsCommandDto(c.Storage.Index, c.Storage.Generation),
            SetWorkshopOrderCommand c => new SetWorkshopOrderCommandDto(c.Building.Index, c.Building.Generation, c.Count),
            AssignWorkerCommand c => new AssignWorkerCommandDto(c.Building.Index, c.Building.Generation, c.Delta),
            OpenPointOfInterestCommand c => new OpenPointOfInterestCommandDto(c.X, c.Y),
            CommandMoveCommand c => new CommandMoveCommandDto(Indices(c.Units), Generations(c.Units), c.X, c.Y),
            CommandAttackCommand c => new CommandAttackCommandDto(Indices(c.Units), Generations(c.Units), c.Target.Index, c.Target.Generation),
            CommandHoldCommand c => new CommandHoldCommandDto(Indices(c.Units), Generations(c.Units)),
            CommandReleaseCommand c => new CommandReleaseCommandDto(Indices(c.Units), Generations(c.Units)),
            CommandFollowCommand c => new CommandFollowCommandDto(Indices(c.Units), Generations(c.Units)),
            SetAlarmCommand c => new SetAlarmCommandDto(c.On),
            HeroShelterCommand c => new HeroShelterCommandDto(c.On),
            SetRaidModeCommand c => new SetRaidModeCommandDto(c.Settlement, c.Mode),
            DevSpawnUnitCommand c => new DevSpawnUnitCommandDto(c.Unit, c.Faction, c.X, c.Y),
            DevRelationCommand c => new DevRelationCommandDto(c.Faction, c.Delta),
            DevForceRaidCommand c => new DevForceRaidCommandDto(c.Faction, c.Points),
            DevKillCommand c => new DevKillCommandDto(c.Entity.Index, c.Entity.Generation),
            SetGarrisonCommand c => new SetGarrisonCommandDto(c.Building.Index, c.Building.Generation, c.Target, c.AutoRecruit),
            CallToArmsCommand c => new CallToArmsCommandDto(c.On),
            CallMilitiaCommand c => new CallMilitiaCommandDto(c.On),

            DevTestRaidCommand c => new DevTestRaidCommandDto(c.Count, c.Side, c.Ram, string.IsNullOrEmpty(c.Habit) ? null : c.Habit, c.Catapults > 0 ? c.Catapults : null),
            SetWorkshopRecipeCommand c => new SetWorkshopRecipeCommandDto(c.Building.Index, c.Building.Generation, c.Recipe),
            RecruitSoldierCommand c => new RecruitSoldierCommandDto(c.Building.Index, c.Building.Generation, c.Resident.Index, c.Resident.Generation, c.Profession),
            CommandStationCommand c => new CommandStationCommandDto(Indices(c.Units), Generations(c.Units), c.Building.Index, c.Building.Generation),
            SetSquadCommand c => new SetSquadCommandDto(c.Number, Indices(c.Units), Generations(c.Units)),
            ClearSquadCommand c => new ClearSquadCommandDto(c.Number),
            TradeBuyCommand c => new TradeBuyCommandDto(c.Item, c.Count),
            TradeSellCommand c => new TradeSellCommandDto(c.Item, c.Count),
            HireSpecialistCommand c => new HireSpecialistCommandDto(c.Profession),
            DevCaravanCommand => new DevCaravanCommandDto(),
            PoachCommand c => new PoachCommandDto(c.Profession),
            TravelCommand c => new TravelCommandDto(c.X, c.Y, Indices(c.Companions), Generations(c.Companions)),
            TravelCancelCommand => new TravelCancelCommandDto(),
            SetStockLimitCommand c => new SetStockLimitCommandDto(c.Limit, c.Hold),
            SetWantCommand c => new SetWantCommandDto(c.Profession, c.Count),
            AssignResidentCommand c => new AssignResidentCommandDto(c.Building.Index, c.Building.Generation, c.Resident.Index, c.Resident.Generation),
            ChooseTalentCommand c => new ChooseTalentCommandDto(c.Talent),
            EquipGearCommand c => new EquipGearCommandDto(c.Gear, c.Slot),
            UnequipGearCommand c => new UnequipGearCommandDto(c.Slot),
            ForgeGearCommand c => new ForgeGearCommandDto(c.Gear),
            DevFameCommand c => new DevFameCommandDto(c.Amount),
            DevGearCommand c => new DevGearCommandDto(c.Gear, c.Blueprint),
            IssueEdictCommand c => new IssueEdictCommandDto(c.Edict),
            ChooseGoalCommand c => new ChooseGoalCommandDto(c.Goal),
            ChooseModeCommand c => new ChooseModeCommandDto(c.Mode),
            DevPartyCommand c => new DevPartyCommandDto(c.Action),
            CommandLadderCommand c => new CommandLadderCommandDto(Indices(c.Units), Generations(c.Units), c.WallTile),
            CommandBreachCommand c => new CommandBreachCommandDto(Indices(c.Units), Generations(c.Units), c.Gate.Index, c.Gate.Generation),
            FitCauldronCommand c => new FitCauldronCommandDto(c.Gate.Index, c.Gate.Generation),
            Core.Siege.Engines.FitBallistaCommand c => new FitBallistaCommandDto(c.Tower.Index, c.Tower.Generation),
            Core.Siege.Engines.BuyEngineBlueprintCommand c => new BuyEngineBlueprintCommandDto(c.Unit, c.Seller),
            BuildEngineCommand c => new BuildEngineCommandDto(c.Building.Index, c.Building.Generation, c.Unit),
            CampaignSetCommand c => new CampaignSetCommandDto(c.Settlement, c.Mode, Indices(c.Units), Generations(c.Units), c.Militia),
            CampaignOrderCommand c => new CampaignOrderCommandDto(c.Order, c.Tile),
            CommandRazeCommand c => new CommandRazeCommandDto(Indices(c.Units), Generations(c.Units), c.Building.Index, c.Building.Generation),
            ReleaseCampCommand c => new ReleaseCampCommandDto(c.Settlement),
            CaptiveReleaseCommand c => new CaptiveReleaseCommandDto(c.Captive),
            CaptiveRansomCommand c => new CaptiveRansomCommandDto(c.Captive),
            OrderDeliverCommand c => new OrderDeliverCommandDto(c.Faction),
            SetWorkshopKeepCommand c => new Core.Economy.SetWorkshopKeepCommandDto(c.Building.Index, c.Building.Generation, c.Count),
            PrepareBattleCommand => new PrepareBattleCommandDto(),
            BattleDelegateCommand c => new BattleDelegateCommandDto(c.Theatre, c.Squad, c.On),
            GatherSquadCommand c => new GatherSquadCommandDto(c.Squad),
            SquadOrderCommand c => new SquadOrderCommandDto(c.Squad, Core.Combat.CombatNames.SquadOrders[(int)c.Order], c.Tile, c.Target, c.Building.Index,
                c.Building.Generation, c.Queue),
            Core.Buildings.ChooseCharterCommand c => new ChooseCharterCommandDto(c.Charter),
            Core.Economy.BuyRumourCommand c => new BuyRumourCommandDto(c.Tavern.Index, c.Tavern.Generation),
            Core.Economy.HireVeteranCommand c => new HireVeteranCommandDto(c.Tavern.Index, c.Tavern.Generation),
            Core.Raids.ScoutCommand c => new Core.Raids.ScoutCommandDto(c.Lodge.Index, c.Lodge.Generation, c.Settlement),
            Core.Buildings.TrainRiderCommand c => new Core.Buildings.TrainRiderCommandDto(c.Stable.Index, c.Stable.Generation, c.Swordsman.Index,
                c.Swordsman.Generation),
            Core.Raids.TrackRaidCommand => new Core.Raids.TrackRaidCommandDto(),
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

/// <summary>DTO of <see cref="CommandMoveCommand"/> (since format v10). Fighters are two parallel arrays, as in <c>workCrew</c>.</summary>
/// <param name="UnitIndices">Slot index of each fighter.</param>
/// <param name="UnitGenerations">Generation of each fighter, aligned with <paramref name="UnitIndices"/>.</param>
/// <param name="X">Tile column.</param>
/// <param name="Y">Tile row.</param>
public sealed record CommandMoveCommandDto(IReadOnlyList<int> UnitIndices, IReadOnlyList<int> UnitGenerations, int X, int Y) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new CommandMoveCommand(Units(UnitIndices, UnitGenerations), X, Y);
}

/// <summary>DTO of <see cref="CommandAttackCommand"/> (since format v10).</summary>
/// <param name="UnitIndices">Slot index of each fighter.</param>
/// <param name="UnitGenerations">Generation of each fighter.</param>
/// <param name="TargetIndex">Target slot index.</param>
/// <param name="TargetGeneration">Target generation.</param>
public sealed record CommandAttackCommandDto(IReadOnlyList<int> UnitIndices, IReadOnlyList<int> UnitGenerations, int TargetIndex, int TargetGeneration) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new CommandAttackCommand(Units(UnitIndices, UnitGenerations), new EntityId(TargetIndex, TargetGeneration));
}

/// <summary>DTO of <see cref="CommandHoldCommand"/> (since format v10).</summary>
/// <param name="UnitIndices">Slot index of each fighter.</param>
/// <param name="UnitGenerations">Generation of each fighter.</param>
public sealed record CommandHoldCommandDto(IReadOnlyList<int> UnitIndices, IReadOnlyList<int> UnitGenerations) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new CommandHoldCommand(Units(UnitIndices, UnitGenerations));
}

/// <summary>DTO of <see cref="CommandReleaseCommand"/> (since format v10).</summary>
/// <param name="UnitIndices">Slot index of each fighter.</param>
/// <param name="UnitGenerations">Generation of each fighter.</param>
public sealed record CommandReleaseCommandDto(IReadOnlyList<int> UnitIndices, IReadOnlyList<int> UnitGenerations) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new CommandReleaseCommand(Units(UnitIndices, UnitGenerations));
}

/// <summary>DTO of <see cref="CommandFollowCommand"/> (since format v10).</summary>
/// <param name="UnitIndices">Slot index of each fighter.</param>
/// <param name="UnitGenerations">Generation of each fighter.</param>
public sealed record CommandFollowCommandDto(IReadOnlyList<int> UnitIndices, IReadOnlyList<int> UnitGenerations) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new CommandFollowCommand(Units(UnitIndices, UnitGenerations));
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

/// <summary>DTO of <see cref="SetRaidModeCommand"/> (since format v10).</summary>
/// <param name="Settlement">Settlement number.</param>
/// <param name="Mode"><c>plunder</c> or <c>destroy</c>.</param>
public sealed record SetRaidModeCommandDto(int Settlement, string Mode) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new SetRaidModeCommand(Settlement, Mode);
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

/// <summary>DTO of <see cref="SpawnResidentCommand"/>.</summary>
/// <param name="Profession">Profession id; empty for the automatic pattern.</param>
public sealed record SpawnResidentCommandDto(string Profession) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new SpawnResidentCommand(Profession);
}

/// <summary>DTO of <see cref="SetWorkPriorityCommand"/>.</summary>
/// <param name="Index">Resident entity slot index.</param>
/// <param name="Generation">Resident entity generation.</param>
/// <param name="Job">Job type name.</param>
/// <param name="Priority">Priority 0 to 4.</param>
public sealed record SetWorkPriorityCommandDto(int Index, int Generation, string Job, int Priority) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new SetWorkPriorityCommand(new EntityId(Index, Generation), Job, Priority);
}

/// <summary>DTO of <see cref="SetProfessionCommand"/>.</summary>
/// <param name="Index">Resident entity slot index.</param>
/// <param name="Generation">Resident entity generation.</param>
/// <param name="Profession">Profession id.</param>
public sealed record SetProfessionCommandDto(int Index, int Generation, string Profession) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new SetProfessionCommand(new EntityId(Index, Generation), Profession);
}

/// <summary>DTO of <see cref="SetStorageFilterCommand"/>.</summary>
/// <param name="Index">Storage entity slot index.</param>
/// <param name="Generation">Storage entity generation.</param>
/// <param name="Categories">Allowed categories as a bit mask (bit i: <see cref="Content.ItemCategories.All"/>[i]).</param>
public sealed record SetStorageFilterCommandDto(int Index, int Generation, int Categories) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new SetStorageFilterCommand(new EntityId(Index, Generation), Categories);
}

/// <summary>DTO of <see cref="DepositHeroItemsCommand"/>.</summary>
/// <param name="Index">Storage entity slot index.</param>
/// <param name="Generation">Storage entity generation.</param>
public sealed record DepositHeroItemsCommandDto(int Index, int Generation) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new DepositHeroItemsCommand(new EntityId(Index, Generation));
}

/// <summary>DTO of <see cref="SetWorkshopOrderCommand"/>.</summary>
/// <param name="Index">Workshop entity slot index.</param>
/// <param name="Generation">Workshop entity generation.</param>
/// <param name="Count">Cycles to run; -1 for an unlimited order.</param>
public sealed record SetWorkshopOrderCommandDto(int Index, int Generation, int Count) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new SetWorkshopOrderCommand(new EntityId(Index, Generation), Count);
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

/// <summary>DTO of <see cref="SetGarrisonCommand"/> (since format v11).</summary>
/// <param name="Index">Building slot index.</param>
/// <param name="Generation">Building generation.</param>
/// <param name="Target">How many soldiers it should hold.</param>
/// <param name="AutoRecruit">True to recruit free residents by themselves.</param>
public sealed record SetGarrisonCommandDto(int Index, int Generation, int Target, bool AutoRecruit) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new SetGarrisonCommand(new EntityId(Index, Generation), Target, AutoRecruit);
}

/// <summary>DTO of <see cref="CallToArmsCommand"/> (since format v11).</summary>
/// <param name="On">True to call everyone to arms.</param>
public sealed record CallToArmsCommandDto(bool On) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new CallToArmsCommand(On);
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
/// <param name="Hold">The hold: -1 no limit, 0 gather none.</param>
public sealed record SetStockLimitCommandDto(string Limit, int Hold) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new SetStockLimitCommand(Limit, Hold);
}

/// <summary>DTO of <see cref="SetWantCommand"/> (since format v22, wave 1b).</summary>
/// <param name="Profession">Profession id of the trade.</param>
/// <param name="Count">The want.</param>
public sealed record SetWantCommandDto(string Profession, int Count) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new SetWantCommand(Profession, Count);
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
public sealed record SquadOrderCommandDto(int Squad, string Order, int Tile, int Target, int BuildingIndex, int BuildingGeneration, bool Queue) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand()
    {
        int kind = Core.Combat.CombatNames.SquadOrders.ToList().IndexOf(Order);
        if (kind <= 0)
        {
            throw new ArgumentException($"Unknown squad order '{Order}'.", nameof(Order));
        }

        return new SquadOrderCommand(Squad, (Core.Combat.SquadOrderKind)kind, Tile, Target, new EntityId(BuildingIndex, BuildingGeneration), Queue);
    }
}

/// <summary>DTO of <see cref="ClearSquadCommand"/> (since format v14, 25.10.2026).</summary>
/// <param name="Number">Squad number, 1 to 9.</param>
public sealed record ClearSquadCommandDto(int Number) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new ClearSquadCommand(Number);
}

/// <summary>DTO of <see cref="TradeBuyCommand"/> (since format v18, 29.10.2026).</summary>
/// <param name="Item">Item id.</param>
/// <param name="Count">How many.</param>
public sealed record TradeBuyCommandDto(string Item, int Count) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new TradeBuyCommand(Item, Count);
}

/// <summary>DTO of <see cref="TradeSellCommand"/> (since format v18, 29.10.2026).</summary>
/// <param name="Item">Item id.</param>
/// <param name="Count">How many.</param>
public sealed record TradeSellCommandDto(string Item, int Count) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new TradeSellCommand(Item, Count);
}

/// <summary>DTO of <see cref="HireSpecialistCommand"/> (since format v18, 29.10.2026).</summary>
/// <param name="Profession">Profession id.</param>
public sealed record HireSpecialistCommandDto(string Profession) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new HireSpecialistCommand(Profession);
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

/// <summary>DTO of <see cref="PoachCommand"/> (since format v20, 29.10.2026).</summary>
/// <param name="Profession">Profession id.</param>
public sealed record PoachCommandDto(string Profession) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new PoachCommand(Profession);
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

/// <summary>DTO of <see cref="ForgeGearCommand"/> (since format v24, wave 5a).</summary>
/// <param name="Gear">Gear id.</param>
public sealed record ForgeGearCommandDto(string Gear) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new ForgeGearCommand(Gear ?? string.Empty);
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
/// <param name="Blueprint">True: the blueprint.</param>
public sealed record DevGearCommandDto(string Gear, bool Blueprint) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new DevGearCommand(Gear ?? string.Empty, Blueprint);
}

/// <summary>DTO of <see cref="IssueEdictCommand"/> (format v24, wave 5b: a new command kind, no new format).</summary>
/// <param name="Edict">Decree id.</param>
public sealed record IssueEdictCommandDto(string Edict) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new IssueEdictCommand(Edict ?? string.Empty);
}

/// <summary>DTO of <see cref="ChooseGoalCommand"/> (format v24, wave 5b).</summary>
/// <param name="Goal">Goal id.</param>
public sealed record ChooseGoalCommandDto(string Goal) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new ChooseGoalCommand(Goal ?? string.Empty);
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

/// <summary>DTO of <see cref="Core.Siege.Engines.BuyEngineBlueprintCommand"/> (format v25, wave 4a, a new command kind without a bump).</summary>
/// <param name="Unit">The engine's unit id.</param>
/// <param name="Seller">The selling faction.</param>
public sealed record BuyEngineBlueprintCommandDto(string Unit, int Seller) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new Core.Siege.Engines.BuyEngineBlueprintCommand(Unit, Seller);
}

/// <summary>DTO of <see cref="Core.Buildings.ChooseCharterCommand"/> (format v25, wave 4b, a new command kind without a bump).</summary>
/// <param name="Charter">Charter id.</param>
public sealed record ChooseCharterCommandDto(string Charter) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new Core.Buildings.ChooseCharterCommand(Charter ?? string.Empty);
}

/// <summary>DTO of <see cref="Core.Economy.BuyRumourCommand"/> (format v25, wave 4b, a new command kind without a bump).</summary>
/// <param name="Index">Tavern slot index.</param>
/// <param name="Generation">Tavern generation.</param>
public sealed record BuyRumourCommandDto(int Index, int Generation) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new Core.Economy.BuyRumourCommand(new EntityId(Index, Generation));
}

/// <summary>DTO of <see cref="Core.Economy.HireVeteranCommand"/> (format v25, wave 4b, a new command kind without a bump).</summary>
/// <param name="Index">Tavern slot index.</param>
/// <param name="Generation">Tavern generation.</param>
public sealed record HireVeteranCommandDto(int Index, int Generation) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new Core.Economy.HireVeteranCommand(new EntityId(Index, Generation));
}

/// <summary>DTO of <see cref="BuildEngineCommand"/> (format v24, wave 5b-1, without a bump).</summary>
/// <param name="Index">Building slot index.</param>
/// <param name="Generation">Building generation.</param>
/// <param name="Unit">The engine's unit id.</param>
public sealed record BuildEngineCommandDto(int Index, int Generation, string Unit) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new BuildEngineCommand(new EntityId(Index, Generation), Unit ?? string.Empty);
}

/// <summary>DTO of <see cref="CampaignSetCommand"/> (format v24, wave 5b-2, without a bump: older saves never hold it).</summary>
/// <param name="Settlement">Settlement number.</param>
/// <param name="Mode"><c>plunder</c>, <c>destroy</c> or <c>subjugate</c> (wave 6).</param>
/// <param name="UnitIndices">Slot index of each fighter (empty: the default ones).</param>
/// <param name="UnitGenerations">Generation of each fighter.</param>
/// <param name="Militia">Iteration 2 (Б11): villagers that go too; written only when above 0 (a command without it reads as none).</param>
public sealed record CampaignSetCommandDto(int Settlement, string Mode, IReadOnlyList<int> UnitIndices, IReadOnlyList<int> UnitGenerations,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int Militia = 0) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new CampaignSetCommand(Settlement, Mode ?? string.Empty, Units(UnitIndices, UnitGenerations), Militia);
}

/// <summary>DTO of <see cref="CampaignOrderCommand"/> (format v24, wave 5b-2, without a bump).</summary>
/// <param name="Order"><c>assault</c>, <c>camp</c> or <c>withdraw</c>.</param>
/// <param name="Tile">Tile index for <c>camp</c>; -1 otherwise.</param>
public sealed record CampaignOrderCommandDto(string Order, int Tile) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new CampaignOrderCommand(Order ?? string.Empty, Tile);
}

/// <summary>DTO of <see cref="CommandRazeCommand"/> (format v24, wave 5b-2, without a bump).</summary>
/// <param name="UnitIndices">Slot index of each fighter.</param>
/// <param name="UnitGenerations">Generation of each fighter.</param>
/// <param name="Index">Hut slot index.</param>
/// <param name="Generation">Hut generation.</param>
public sealed record CommandRazeCommandDto(IReadOnlyList<int> UnitIndices, IReadOnlyList<int> UnitGenerations, int Index, int Generation) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new CommandRazeCommand(Units(UnitIndices, UnitGenerations), new EntityId(Index, Generation));
}

/// <summary>DTO of <see cref="ReleaseCampCommand"/> (format v24, wave 6, without a bump: older saves never hold it).</summary>
/// <param name="Settlement">Settlement number.</param>
public sealed record ReleaseCampCommandDto(int Settlement) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new ReleaseCampCommand(Settlement);
}

/// <summary>DTO of <see cref="CaptiveReleaseCommand"/> (format v24, wave 6, without a bump: older saves never hold it).</summary>
/// <param name="Captive">Captive number.</param>
public sealed record CaptiveReleaseCommandDto(int Captive) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new CaptiveReleaseCommand(Captive);
}

/// <summary>DTO of <see cref="CaptiveRansomCommand"/> (format v24, wave 6, without a bump: older saves never hold it).</summary>
/// <param name="Captive">Captive number.</param>
public sealed record CaptiveRansomCommandDto(int Captive) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new CaptiveRansomCommand(Captive);
}

/// <summary>DTO of <see cref="OrderDeliverCommand"/> (format v24, wave 6, without a bump: older saves never hold it).</summary>
/// <param name="Faction">Race id of the faction whose order it is.</param>
public sealed record OrderDeliverCommandDto(string Faction) : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new OrderDeliverCommand(Faction);
}
