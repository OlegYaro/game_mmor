using System.Reflection;
using System.Text.Json.Serialization.Metadata;
using Core.Save;
using Core.Sim;

namespace Core.Tests.Save;

/// <summary>
/// Reflection guard (ADR 0007, FR-SAVE-04): every member of <see cref="SimulationState"/> and of the state types it
/// contains is either mapped to a save DTO member or excluded with a reason, and every DTO member is accounted for.
/// A new field in the state fails here until it is saved (DTO + SaveMapper) or deliberately excluded.
/// </summary>
public sealed class SaveGuardTests
{
    // State member -> DTO members ("Type" for a flattened composite, "Type.jsonName" for a property). Keep in sync with SaveMapper.
    private static readonly Dictionary<string, string[]> _mapped = new(StringComparer.Ordinal)
    {
        ["SimulationState.Seed"] = ["SaveHeader.seed"],
        ["SimulationState.Tick"] = ["SaveBodyDto.tick"],
        ["SimulationState.RngStates"] = ["SaveBodyDto.rng"],
        ["SimulationState.Entities"] = ["SaveBodyDto.entities"],
        ["SimulationState.Positions"] = ["ComponentsDto.position"],
        ["SimulationState.NextCommandSequence"] = ["CommandQueueDto.nextSequence"],
        ["SimulationState.PendingCommands"] = ["CommandQueueDto.pending"],
        ["SimulationState.Difficulty"] = ["GameDto.difficulty"],
        ["SimulationState.World"] = ["SaveBodyDto.game", "SaveBodyDto.fog", "SaveBodyDto.tiles", "SaveBodyDto.settlement", "SaveBodyDto.jobs", "SaveBodyDto.pois", "SaveBodyDto.factions", "SaveBodyDto.combat"],
        ["WorldState.MapSize"] = ["GameDto.mapSize"],
        ["WorldState.GeneratorVersion"] = ["SaveHeader.worldGenVersion"],
        ["WorldState.MapHash"] = ["GameDto.mapHash"],
        ["WorldState.ExploredBits"] = ["FogDto.exploredRuns"],
        ["WorldState.Revealers"] = ["ComponentsDto.revealer"],
        ["ComponentEntry<Revealer>.Entity"] = ["RevealerEntryDto"],
        ["ComponentEntry<Revealer>.Value"] = ["RevealerEntryDto"],
        ["Revealer.Kind"] = ["RevealerEntryDto.kind"],
        ["WorldState.Heroes"] = ["ComponentsDto.hero"],
        ["WorldState.Inventories"] = ["ComponentsDto.inventory"],
        ["WorldState.Movers"] = ["ComponentsDto.mover"],
        ["WorldState.Tiles"] = ["SaveBodyDto.tiles"],
        ["WorldState.Buildings"] = ["ComponentsDto.building"],
        ["WorldState.Residents"] = ["ComponentsDto.resident"],
        ["WorldState.ReachedEra"] = ["SettlementDto.reachedEra"],
        ["ComponentEntry<Resident>.Entity"] = ["ResidentEntryDto"],
        ["ComponentEntry<Resident>.Value"] = ["ResidentEntryDto"],
        ["Resident.Name"] = ["ResidentEntryDto.name"],
        ["Resident.Profession"] = ["ResidentEntryDto.profession"],
        ["Resident.Skills"] = ["ResidentEntryDto.skills"],
        ["SkillSet.Bits"] = ["ResidentEntryDto.skills"],
        ["Resident.Home"] = ["ResidentEntryDto.homeIndex", "ResidentEntryDto.homeGeneration"],
        ["Resident.State"] = ["ResidentEntryDto.state"],
        ["Resident.Priorities"] = ["ResidentEntryDto.priorities"],
        ["WorkPriorities.Bits"] = ["ResidentEntryDto.priorities", "WorkPriorityDto.job", "WorkPriorityDto.priority"],
        ["Resident.FormerProfession"] = ["ResidentEntryDto.formerProfession"],
        ["Resident.TrainCycles"] = ["ResidentEntryDto.trainCycles"],
        ["Resident.HomeBarracks"] = ["ResidentEntryDto.homeBarracksIndex", "ResidentEntryDto.homeBarracksGeneration"],
        ["WorldState.Jobs"] = ["ComponentsDto.job"],
        ["ComponentEntry<ResidentJob>.Entity"] = ["JobEntryDto"],
        ["ComponentEntry<ResidentJob>.Value"] = ["JobEntryDto"],
        ["ResidentJob.Kind"] = ["JobEntryDto.kind"],
        ["ResidentJob.Phase"] = ["JobEntryDto.phase"],
        ["ResidentJob.Building"] = ["JobEntryDto.buildingIndex", "JobEntryDto.buildingGeneration"],
        ["ResidentJob.TargetTile"] = ["JobEntryDto.targetTile"],
        ["ResidentJob.Storage"] = ["JobEntryDto.storageIndex", "JobEntryDto.storageGeneration"],
        ["ResidentJob.GoalTile"] = ["JobEntryDto.goalTile"],
        ["ResidentJob.IdleLooks"] = ["JobEntryDto.idleLooks"],
        ["ResidentJob.FelledTrees"] = ["JobEntryDto.felledTrees"],
        ["ResidentJob.ReplantTile"] = ["JobEntryDto.replantTile"],
        ["ResidentJob.WorkLeft"] = ["JobEntryDto.workLeft"],
        ["ResidentJob.CarryItem"] = ["JobEntryDto.carryItem"],
        ["ResidentJob.CarryCount"] = ["JobEntryDto.carryCount"],
        ["ResidentJob.NextThinkTick"] = ["JobEntryDto.nextThinkTick"],
        ["WorldState.StorageFilters"] = ["ComponentsDto.storageFilter"],
        ["ComponentEntry<StorageFilter>.Entity"] = ["StorageFilterEntryDto"],
        ["ComponentEntry<StorageFilter>.Value"] = ["StorageFilterEntryDto"],
        ["StorageFilter.Categories"] = ["StorageFilterEntryDto.categories"],
        ["WorldState.Workshops"] = ["ComponentsDto.workshop"],
        ["ComponentEntry<Workshop>.Entity"] = ["WorkshopEntryDto"],
        ["ComponentEntry<Workshop>.Value"] = ["WorkshopEntryDto"],
        ["Workshop.Recipe"] = ["WorkshopEntryDto.recipe"],
        ["Workshop.Ordered"] = ["WorkshopEntryDto.ordered"],
        ["Workshop.Remaining"] = ["WorkshopEntryDto.remaining"],
        ["Workshop.Buffer"] = ["WorkshopEntryDto.buffer"],

        // The keep is written by Core.Economy.WorkshopKeepState (its own DTO, keyed by the workshop's entity) into the tail field.
        ["Workshop.Keep"] = ["ComponentsDto.workshopKeep"],
        ["WorldState.Crews"] = ["ComponentsDto.workCrew"],
        ["ComponentEntry<WorkCrew>.Entity"] = ["WorkCrewEntryDto"],
        ["ComponentEntry<WorkCrew>.Value"] = ["WorkCrewEntryDto"],
        ["WorkCrew.Workers"] = ["WorkCrewEntryDto.workerIndices", "WorkCrewEntryDto.workerGenerations"],
        ["WorldState.OpenedPois"] = ["PoisDto.opened"],
        ["WorldState.Combatants"] = ["ComponentsDto.combatant"],
        ["ComponentEntry<Combatant>.Entity"] = ["CombatantEntryDto"],
        ["ComponentEntry<Combatant>.Value"] = ["CombatantEntryDto"],
        ["Combatant.Unit"] = ["CombatantEntryDto.unit"],
        ["Combatant.Faction"] = ["CombatantEntryDto.faction"],
        ["Combatant.Hp"] = ["CombatantEntryDto.hp"],
        ["Combatant.Cooldown"] = ["CombatantEntryDto.cooldown"],
        ["Combatant.Target"] = ["CombatantEntryDto.targetIndex", "CombatantEntryDto.targetGeneration"],
        ["Combatant.NextThinkTick"] = ["CombatantEntryDto.nextThinkTick"],
        ["Combatant.LastDamageTick"] = ["CombatantEntryDto.lastDamageTick"],
        ["Combatant.Flags"] = ["CombatantEntryDto.flags"],
        ["WorldState.CombatOrders"] = ["ComponentsDto.combatOrder"],
        ["ComponentEntry<CombatOrder>.Entity"] = ["CombatOrderEntryDto"],
        ["ComponentEntry<CombatOrder>.Value"] = ["CombatOrderEntryDto"],
        ["CombatOrder.Kind"] = ["CombatOrderEntryDto.kind"],
        ["CombatOrder.Tile"] = ["CombatOrderEntryDto.tile"],
        ["CombatOrder.Target"] = ["CombatOrderEntryDto.targetIndex", "CombatOrderEntryDto.targetGeneration"],
        ["CombatOrder.Stance"] = ["CombatOrderEntryDto.stance"],
        ["CombatOrder.IssuedTick"] = ["CombatOrderEntryDto.issuedTick"],
        ["CombatOrder.ByPlayer"] = ["CombatOrderEntryDto.byPlayer"],
        ["WorldState.PartyMembers"] = ["ComponentsDto.partyMember"],
        ["ComponentEntry<PartyMember>.Entity"] = ["PartyMemberEntryDto"],
        ["ComponentEntry<PartyMember>.Value"] = ["PartyMemberEntryDto"],
        ["PartyMember.Party"] = ["PartyMemberEntryDto.party"],
        ["PartyMember.Role"] = ["PartyMemberEntryDto.role"],
        ["WorldState.Durabilities"] = ["ComponentsDto.durability"],
        ["ComponentEntry<Durability>.Entity"] = ["DurabilityEntryDto"],
        ["ComponentEntry<Durability>.Value"] = ["DurabilityEntryDto"],
        ["Durability.Hp"] = ["DurabilityEntryDto.hp"],
        ["Durability.LastDamageTick"] = ["DurabilityEntryDto.lastDamageTick"],
        ["WorldState.Ladders"] = ["ComponentsDto.ladder"],
        ["ComponentEntry<Ladder>.Entity"] = ["LadderEntryDto"],
        ["ComponentEntry<Ladder>.Value"] = ["LadderEntryDto"],
        ["Ladder.WallTile"] = ["LadderEntryDto.wallTile"],
        ["Ladder.FootTile"] = ["LadderEntryDto.footTile"],
        ["Ladder.Hp"] = ["LadderEntryDto.hp"],
        ["Ladder.Party"] = ["LadderEntryDto.party"],
        ["Ladder.State"] = ["LadderEntryDto.state"],
        ["Ladder.StateTicks"] = ["LadderEntryDto.stateTicks"],
        ["WorldState.GarrisonOrders"] = ["ComponentsDto.garrisonOrder"],
        ["ComponentEntry<GarrisonOrder>.Entity"] = ["GarrisonOrderEntryDto"],
        ["ComponentEntry<GarrisonOrder>.Value"] = ["GarrisonOrderEntryDto"],
        ["GarrisonOrder.Target"] = ["GarrisonOrderEntryDto.target"],
        ["GarrisonOrder.AutoRecruit"] = ["GarrisonOrderEntryDto.autoRecruit"],
        ["WorldState.Factions"] = ["SaveBodyDto.factions"],
        ["FactionTableState.GraceUntilTick"] = ["FactionsDto.graceUntilTick"],
        ["FactionTableState.States"] = ["FactionsDto.states"],
        ["FactionTableState.Relations"] = ["FactionsDto.relations"],
        ["FactionTableState.Settlements"] = ["FactionsDto.settlements"],
        ["FactionTableState.Parties"] = ["FactionsDto.parties"],
        ["FactionTableState.NextPartyId"] = ["FactionsDto.nextPartyId"],
        ["FactionTableState.Caravans"] = ["FactionsDto.caravans"],
        ["FactionTableState.NextCaravanId"] = ["FactionsDto.nextCaravanId"],
        ["FactionTableState.NextCaravanTick"] = ["FactionsDto.nextCaravanTick"],
        ["FactionTableState.TradeBonusDay"] = ["FactionsDto.tradeBonusDay"],
        ["FactionTableState.TradeBonusCount"] = ["FactionsDto.tradeBonusCount"],
        ["CaravanRecord.Id"] = ["CaravanDto.id"],
        ["CaravanRecord.Faction"] = ["CaravanDto.faction"],
        ["CaravanRecord.Source"] = ["CaravanDto.source"],
        ["CaravanRecord.Level"] = ["CaravanDto.level"],
        ["CaravanRecord.State"] = ["CaravanDto.state"],
        ["CaravanRecord.DepartTick"] = ["CaravanDto.departTick"],
        ["CaravanRecord.ArriveTick"] = ["CaravanDto.arriveTick"],
        ["CaravanRecord.LeaveTick"] = ["CaravanDto.leaveTick"],
        ["CaravanRecord.Tile"] = ["CaravanDto.tile"],
        ["CaravanRecord.Purse"] = ["CaravanDto.purse"],
        ["CaravanRecord.Goods"] = ["CaravanDto.goods"],
        ["CaravanRecord.Specialists"] = ["CaravanDto.specialists"],
        ["CaravanGoods.Item"] = ["CaravanGoodsDto.item"],
        ["CaravanGoods.Count"] = ["CaravanGoodsDto.count"],
        ["FactionTableState.Markets"] = ["FactionsDto.markets"],
        ["MarketRecord.Settlement"] = ["MarketDto.settlement"],
        ["MarketRecord.Day"] = ["MarketDto.day"],
        ["MarketRecord.Purse"] = ["MarketDto.purse"],
        ["MarketRecord.Goods"] = ["MarketDto.goods"],
        ["MarketRecord.Specialists"] = ["MarketDto.specialists"],
        ["FactionTableState.Specialists"] = ["FactionsDto.specialists"],
        ["SpecialistRecord.Settlement"] = ["SpecialistsDto.settlement"],
        ["SpecialistRecord.Counts"] = ["SpecialistsDto.counts"],
        ["SpecialistRecord.PoachTicks"] = ["SpecialistsDto.poachTicks"],
        ["SpecialistRecord.RefillTick"] = ["SpecialistsDto.refillTick"],
        ["SpecialistCount.Profession"] = ["SpecialistCountDto.profession"],
        ["SpecialistCount.Count"] = ["SpecialistCountDto.count"],
        ["FactionTableState.Travel"] = ["FactionsDto.travels"],
        ["TravelRecord.StartTick"] = ["TravelDto.startTick"],
        ["TravelRecord.ArriveTick"] = ["TravelDto.arriveTick"],
        ["TravelRecord.StartTile"] = ["TravelDto.startTile"],
        ["TravelRecord.TargetTile"] = ["TravelDto.targetTile"],
        ["TravelRecord.Members"] = ["TravelDto.memberIndices", "TravelDto.memberGenerations"],
        ["TravelRecord.Route"] = ["TravelDto.route"],
        ["FactionState.Faction"] = ["FactionStateDto.faction"],
        ["FactionState.Anger"] = ["FactionStateDto.anger"],
        ["FactionState.CycleThreshold"] = ["FactionStateDto.cycleThreshold"],
        ["FactionState.CooldownUntilTick"] = ["FactionStateDto.cooldownUntilTick"],
        ["FactionState.LastRaidEndTick"] = ["FactionStateDto.lastRaidEndTick"],
        ["FactionState.AdaptPermille"] = ["FactionStateDto.adaptPermille"],
        ["FactionState.TributePerDay"] = ["FactionStateDto.tributePerDay"],
        ["FactionState.TributeSinceTick"] = ["FactionStateDto.tributeSinceTick"],
        ["RelationPair.A"] = ["RelationPairDto.a"],
        ["RelationPair.B"] = ["RelationPairDto.b"],
        ["RelationPair.Modifiers"] = ["RelationPairDto.modifiers"],
        ["RelationModifier.Reason"] = ["RelationModifierDto.reason"],
        ["RelationModifier.Param"] = ["RelationModifierDto.param"],
        ["RelationModifier.Delta"] = ["RelationModifierDto.delta"],
        ["RelationModifier.CreatedTick"] = ["RelationModifierDto.createdTick"],
        ["SettlementRecord.Id"] = ["SettlementRecordDto.id"],
        ["SettlementRecord.Faction"] = ["SettlementRecordDto.faction"],
        ["SettlementRecord.X"] = ["SettlementRecordDto.x"],
        ["SettlementRecord.Y"] = ["SettlementRecordDto.y"],
        ["SettlementRecord.Level"] = ["SettlementRecordDto.level"],
        ["SettlementRecord.Garrison"] = ["SettlementRecordDto.garrison"],
        ["SettlementRecord.Treasury"] = ["SettlementRecordDto.treasury"],
        ["SettlementRecord.State"] = ["SettlementRecordDto.state"],
        ["SettlementRecord.StateUntilTick"] = ["SettlementRecordDto.stateUntilTick"],
        ["SettlementRecord.AssaultMode"] = ["SettlementRecordDto.assaultMode"],
        ["SettlementRecord.PlunderEndTick"] = ["SettlementRecordDto.plunderEndTick"],
        ["SettlementRecord.Might"] = ["SettlementRecordDto.might"],
        ["SettlementRecord.RazedUntilTick"] = ["SettlementRecordDto.razedUntilTick"],
        ["SettlementRecord.SubjugatedSinceTick"] = ["SettlementRecordDto.subjugation", "SubjugationDto.sinceTick"],
        ["SettlementRecord.TributePaid"] = ["SubjugationDto.tributePaid"],
        ["PartyRecord.Id"] = ["PartyDto.id"],
        ["PartyRecord.Faction"] = ["PartyDto.faction"],
        ["PartyRecord.Kind"] = ["PartyDto.kind"],
        ["PartyRecord.Source"] = ["PartyDto.source"],
        ["PartyRecord.Target"] = ["PartyDto.target"],
        ["PartyRecord.Points"] = ["PartyDto.points"],
        ["PartyRecord.Composition"] = ["PartyDto.composition"],
        ["PartyRecord.State"] = ["PartyDto.state"],
        ["PartyRecord.DecisionTick"] = ["PartyDto.decisionTick"],
        ["PartyRecord.DepartTick"] = ["PartyDto.departTick"],
        ["PartyRecord.ArriveTick"] = ["PartyDto.arriveTick"],
        ["PartyRecord.WarnTick"] = ["PartyDto.warnTick"],
        ["PartyRecord.EntryTile"] = ["PartyDto.entryTile"],
        ["PartyRecord.InitialCount"] = ["PartyDto.initialCount"],
        ["PartyRecord.ReturnTick"] = ["PartyDto.returnTick"],
        ["PartyRecord.Habit"] = ["PartyDto.habit"],
        ["PartyRecord.AssaultTile"] = ["PartyDto.assaultTile"],
        ["PartyRecord.SoldiersLost"] = ["PartyDto.soldiersLost"],
        ["PartyRecord.ResidentsLost"] = ["PartyDto.residentsLost"],
        ["PartyRecord.GoldTaken"] = ["PartyDto.goldTaken"],
        ["PartyRecord.StacksTaken"] = ["PartyDto.stacksTaken"],
        ["PartyRecord.Fallen"] = ["PartyDto.fallen"],
        ["PartyRecord.Phase"] = ["PartyDto.phase"],
        ["PartyRecord.PhaseTick"] = ["PartyDto.phaseTick"],
        ["PartyRecord.CampTile"] = ["PartyDto.campTile"],
        ["PartyRecord.Supplies"] = ["PartyDto.supplies"],
        ["PartyRecord.Wagon"] = ["PartyDto.wagonIndex", "PartyDto.wagonGeneration"],
        ["PartyRecord.Outcome"] = ["PartyDto.campaign", "CampaignDto.outcome"],
        ["PartyRecord.FoodTaken"] = ["CampaignDto.foodTaken"],
        ["PartyRecord.HutsRazed"] = ["CampaignDto.hutsRazed"],
        ["PartyRecord.Slain"] = ["CampaignDto.slain"],
        ["PartyRecord.AutoRetreatOff"] = ["CampaignDto.autoRetreatOff"],
        ["PartyRecord.HungryTick"] = ["CampaignDto.hungryTick"],
        ["PartyRecord.Booked"] = ["PartyDto.booked"],
        ["PartyRecord.Assault"] = ["PartyDto.assault"],
        ["AssaultRecord.Fronts"] = ["AssaultDto.fronts"],
        ["AssaultRecord.SinceTick"] = ["AssaultDto.sinceTick"],
        ["AssaultRecord.ReviewTick"] = ["AssaultDto.reviewTick"],
        ["AssaultRecord.ReviewCount"] = ["AssaultDto.reviewCount"],
        ["AssaultRecord.Ladders"] = ["AssaultDto.ladders"],
        ["AssaultRecord.Switches"] = ["AssaultDto.switches"],
        ["AssaultFrontPick.Tile"] = ["AssaultFrontDto.tile"],
        ["AssaultFrontPick.Tactic"] = ["AssaultFrontDto.tactic"],
        ["FactionTableState.Captives"] = ["FactionsDto.captives"],
        ["FactionTableState.NextCaptiveId"] = ["FactionsDto.nextCaptiveId"],
        ["CaptiveRecord.Id"] = ["CaptiveDto.id"],
        ["CaptiveRecord.Holder"] = ["CaptiveDto.holder"],
        ["CaptiveRecord.Origin"] = ["CaptiveDto.origin"],
        ["CaptiveRecord.Settlement"] = ["CaptiveDto.settlement"],
        ["CaptiveRecord.Unit"] = ["CaptiveDto.unit"],
        ["CaptiveRecord.TakenTick"] = ["CaptiveDto.takenTick"],
        ["FactionTableState.Orders"] = ["FactionsDto.orders"],
        ["NeighbourOrder.Faction"] = ["NeighbourOrderDto.faction"],
        ["NeighbourOrder.Number"] = ["NeighbourOrderDto.number"],
        ["NeighbourOrder.Kind"] = ["NeighbourOrderDto.kind"],
        ["NeighbourOrder.Settlement"] = ["NeighbourOrderDto.settlement"],
        ["NeighbourOrder.Item"] = ["NeighbourOrderDto.item"],
        ["NeighbourOrder.Amount"] = ["NeighbourOrderDto.amount"],
        ["NeighbourOrder.Point"] = ["NeighbourOrderDto.point"],
        ["NeighbourOrder.IssuedTick"] = ["NeighbourOrderDto.issuedTick"],
        ["NeighbourOrder.DueTick"] = ["NeighbourOrderDto.dueTick"],
        ["FactionTableState.AllyHelps"] = ["FactionsDto.allyHelps"],
        ["AllyHelp.Faction"] = ["AllyHelpDto.faction"],
        ["AllyHelp.State"] = ["AllyHelpDto.state"],
        ["AllyHelp.SentTick"] = ["AllyHelpDto.sentTick"],
        ["AllyHelp.Settlement"] = ["AllyHelpDto.settlement"],
        ["AllyHelp.Raid"] = ["AllyHelpDto.raid"],
        ["AllyHelp.ArriveTick"] = ["AllyHelpDto.arriveTick"],
        ["AllyHelp.EntryTile"] = ["AllyHelpDto.entryTile"],
        ["AllyHelp.Sent"] = ["AllyHelpDto.sent"],
        ["AllyHelp.Fallen"] = ["AllyHelpDto.fallen"],
        ["AllyHelp.Guards"] = ["AllyHelpDto.guardIndices", "AllyHelpDto.guardGenerations"],
        ["FactionTableState.LastRaid"] = ["FactionsDto.lastRaid"],
        ["LastRaidRecord.Source"] = ["LastRaidDto.source"],
        ["LastRaidRecord.Faction"] = ["LastRaidDto.faction"],
        ["LastRaidRecord.EntryTile"] = ["LastRaidDto.entryTile"],
        ["LastRaidRecord.EndTick"] = ["LastRaidDto.endTick"],
        ["LastRaidRecord.Outcome"] = ["LastRaidDto.outcome"],
        ["LastRaidRecord.Fallen"] = ["LastRaidDto.fallen"],
        ["LastRaidRecord.Fled"] = ["LastRaidDto.fled"],
        ["PartyUnitCount.Unit"] = ["UnitCountDto.unit"],
        ["PartyUnitCount.Count"] = ["UnitCountDto.count"],
        ["WorldState.Combat"] = ["SaveBodyDto.combat"],
        ["CombatSnapshot.Alarm"] = ["CombatDto.alarm"],
        ["CombatSnapshot.Projectiles"] = ["CombatDto.projectiles"],
        ["CombatSnapshot.NextProjectileId"] = ["CombatDto.nextProjectileId"],
        ["CombatSnapshot.Squads"] = ["CombatDto.squads"],
        ["CombatSnapshot.Burning"] = ["CombatDto.burning"],
        ["BurningRecord.Building"] = ["BurningDto.index", "BurningDto.generation"],
        ["BurningRecord.StartTick"] = ["BurningDto.startTick"],
        ["BurningRecord.UntilTick"] = ["BurningDto.untilTick"],
        ["CombatSnapshot.Militia"] = ["CombatDto.militia"],
        ["CombatSnapshot.Cauldrons"] = ["CombatDto.cauldrons"],
        ["CombatSnapshot.Engines"] = ["CombatDto.engineOrders"],
        ["CauldronRecord.Gate"] = ["CauldronDto.index", "CauldronDto.generation"],
        ["CauldronRecord.ReadyTick"] = ["CauldronDto.readyTick"],
        ["CauldronRecord.LastPourTick"] = ["CauldronDto.lastPourTick"],
        ["EngineOrder.Building"] = ["EngineOrderDto.index", "EngineOrderDto.generation"],
        ["EngineOrder.Unit"] = ["EngineOrderDto.unit"],
        ["EngineOrder.ReadyTick"] = ["EngineOrderDto.readyTick"],
        ["MilitiaState.StartTick"] = ["MilitiaDto.startTick"],
        ["MilitiaState.UntilTick"] = ["MilitiaDto.untilTick"],
        ["MilitiaState.Called"] = ["MilitiaDto.called"],
        ["MilitiaState.Members"] = ["MilitiaDto.memberIndices", "MilitiaDto.memberGenerations"],
        ["CombatSnapshot.NextSquadId"] = ["CombatDto.nextSquadId"],
        ["SquadRecord.Id"] = ["SquadDto.id"],
        ["SquadRecord.Faction"] = ["SquadDto.faction"],
        ["SquadRecord.Party"] = ["SquadDto.party"],
        ["SquadRecord.Number"] = ["SquadDto.number"],
        ["SquadRecord.Role"] = ["SquadDto.role"],
        ["SquadRecord.Formation"] = ["SquadDto.formation"],
        ["SquadRecord.Facing"] = ["SquadDto.facing"],
        ["SquadRecord.Members"] = ["SquadDto.unitIndices", "SquadDto.unitGenerations"],
        ["SquadRecord.Order"] = ["SquadDto.order"],
        ["SquadRecord.Morale"] = ["SquadDto.morale"],
        ["SquadRecord.State"] = ["SquadDto.state"],
        ["SquadRecord.StartCount"] = ["SquadDto.startCount"],
        ["SquadRecord.StateTick"] = ["SquadDto.stateTick"],
        ["SquadRecord.TurnFacing"] = ["SquadDto.turnFacing"],
        ["SquadRecord.TurnTick"] = ["SquadDto.turnTick"],
        ["SquadRecord.ChargedTick"] = ["SquadDto.chargedTick"],
        ["SquadRecord.StruckTick"] = ["SquadDto.struckTick"],
        ["SquadRecord.ChargeTick"] = ["SquadDto.chargeTick"],
        ["SquadRecord.Queue"] = ["SquadDto.queue"],
        ["SquadOrder.Kind"] = ["SquadOrderDto.kind"],
        ["SquadOrder.Tile"] = ["SquadOrderDto.tile"],
        ["SquadOrder.TargetSquad"] = ["SquadOrderDto.targetSquad"],
        ["SquadOrder.TargetBuilding"] = ["SquadOrderDto.buildingIndex", "SquadOrderDto.buildingGeneration"],
        ["SquadOrder.Waypoint"] = ["SquadOrderDto.waypoint"],
        ["SquadOrder.IssuedTick"] = ["SquadOrderDto.issuedTick"],
        ["AlarmState.On"] = ["AlarmDto.on"],
        ["AlarmState.Reason"] = ["AlarmDto.reason"],
        ["AlarmState.SinceTick"] = ["AlarmDto.sinceTick"],
        ["AlarmState.QuietSinceTick"] = ["AlarmDto.quietSinceTick"],
        ["AlarmState.CallToArms"] = ["AlarmDto.callToArms"],
        ["Projectile.Id"] = ["ProjectileDto.id"],
        ["Projectile.Shooter"] = ["ProjectileDto.shooterIndex", "ProjectileDto.shooterGeneration"],
        ["Projectile.Target"] = ["ProjectileDto.targetIndex", "ProjectileDto.targetGeneration"],
        ["Projectile.FromTile"] = ["ProjectileDto.fromTile"],
        ["Projectile.ImpactTick"] = ["ProjectileDto.impactTick"],
        ["Projectile.Attack"] = ["ProjectileDto.attack"],
        ["Projectile.DamageMin"] = ["ProjectileDto.damageMin"],
        ["Projectile.DamageMax"] = ["ProjectileDto.damageMax"],
        ["Projectile.TargetTile"] = ["ProjectileDto.targetTile"],
        ["Projectile.Splash"] = ["ProjectileDto.splash"],
        ["WorldState.Reservations"] = ["SaveBodyDto.jobs"],
        ["ReservationsState.Reservations"] = ["JobsDto.reservations"],
        ["ReservationsState.Bans"] = ["JobsDto.bans"],
        ["Reservation.Target"] = ["ReservationDto.layer", "ReservationDto.index", "ReservationDto.generation"],
        ["Reservation.Holder"] = ["ReservationDto.holderIndex", "ReservationDto.holderGeneration"],
        ["Reservation.Item"] = ["ReservationDto.item"],
        ["Reservation.Amount"] = ["ReservationDto.amount"],
        ["JobBan.Holder"] = ["JobBanDto.holderIndex", "JobBanDto.holderGeneration"],
        ["JobBan.Target"] = ["JobBanDto.layer", "JobBanDto.index", "JobBanDto.generation"],
        ["JobBan.UntilTick"] = ["JobBanDto.untilTick"],
        ["ReservationTarget.Layer"] = ["ReservationDto.layer", "JobBanDto.layer"],
        ["ReservationTarget.Index"] = ["ReservationDto.index", "JobBanDto.index"],
        ["ReservationTarget.Generation"] = ["ReservationDto.generation", "JobBanDto.generation"],
        ["WorldState.DaysWithoutFood"] = ["SettlementDto.daysWithoutFood"],
        ["WorldState.LastLeaveDay"] = ["SettlementDto.lastLeaveDay"],
        ["WorldState.Labor"] = ["SettlementDto"],
        ["LaborState.Treasury"] = ["SettlementDto.treasury"],
        ["LaborState.Holds"] = ["SettlementDto.stockLimits", "StockLimitDto.limit", "StockLimitDto.hold"],
        ["LaborState.Wants"] = ["SettlementDto.wants", "WantDto.profession", "WantDto.count"],
        ["LaborState.Yard"] = ["SettlementDto.yard"],
        ["WorldState.Chief"] = ["SaveBodyDto.chief"],
        ["ChiefSnapshot.Fame"] = ["ChiefDto.fame"],
        ["ChiefSnapshot.Talents"] = ["ChiefDto.talents"],
        ["ChiefSnapshot.Armory"] = ["ChiefDto.armory"],
        ["ChiefSnapshot.Blueprints"] = ["ChiefDto.blueprints"],
        ["ChiefSnapshot.ForgeOrders"] = ["ChiefDto.forge"],
        ["ChiefSnapshot.WaitingCaptives"] = ["ChiefDto.captives"],
        ["ChiefSnapshot.Wounds"] = ["ChiefDto.wounds"],
        ["ChiefSnapshot.BigDealDay"] = ["ChiefDto.bigDealDay"],
        ["ChiefSnapshot.BigDeals"] = ["ChiefDto.bigDeals"],
        ["ChiefSnapshot.TrophiesGiven"] = ["ChiefDto.trophies"],
        ["ChiefSnapshot.Edicts"] = ["ChiefDto.edicts"],
        ["ChiefSnapshot.Goal"] = ["ChiefDto.goal"],
        ["ChiefSnapshot.Mode"] = ["ChiefDto.mode"],
        ["ChiefSnapshot.Milestone"] = ["ChiefDto.milestone"],
        ["ChiefSnapshot.Outcome"] = ["ChiefDto.outcome"],
        ["ChiefSnapshot.OutcomeTick"] = ["ChiefDto.outcomeTick"],
        ["ChiefSnapshot.RuinSinceTick"] = ["ChiefDto.ruinTick"],
        ["ChiefSnapshot.Setbacks"] = ["ChiefDto.setbacks"],
        ["ChiefSnapshot.EasyScouting"] = ["ChiefDto.easyScouting"],
        ["ForgeOrder.Gear"] = ["ForgeOrderDto.gear"],
        ["ForgeOrder.ReadyTick"] = ["ForgeOrderDto.readyTick"],
        ["WaitingCaptive.Point"] = ["WaitingCaptiveDto.point"],
        ["WaitingCaptive.Profession"] = ["WaitingCaptiveDto.profession"],
        ["WaitingCaptive.UntilTick"] = ["WaitingCaptiveDto.untilTick"],
        ["PlaceWound.Point"] = ["PlaceWoundDto.point"],
        ["PlaceWound.LostPoints"] = ["PlaceWoundDto.lostPoints"],
        ["PlaceWound.UntilTick"] = ["PlaceWoundDto.untilTick"],
        ["EdictRecord.Edict"] = ["EdictDto.edict"],
        ["EdictRecord.StartTick"] = ["EdictDto.startTick"],
        ["EdictRecord.UntilTick"] = ["EdictDto.untilTick"],
        ["YardEntry.Storage"] = ["YardEntryDto.index", "YardEntryDto.generation"],
        ["YardEntry.Item"] = ["YardEntryDto.item"],
        ["YardEntry.Count"] = ["YardEntryDto.count"],
        ["ComponentEntry<Building>.Entity"] = ["BuildingEntryDto"],
        ["ComponentEntry<Building>.Value"] = ["BuildingEntryDto"],
        ["Building.Def"] = ["BuildingEntryDto.building"],
        ["Building.Level"] = ["BuildingEntryDto.level"],
        ["Building.State"] = ["BuildingEntryDto.state"],
        ["Building.TicksLeft"] = ["BuildingEntryDto.ticksLeft"],
        ["Building.X"] = ["BuildingEntryDto.x"],
        ["Building.Y"] = ["BuildingEntryDto.y"],
        ["Building.Rotation"] = ["BuildingEntryDto.rotation"],
        ["Building.TargetX"] = ["BuildingEntryDto.targetX"],
        ["Building.TargetY"] = ["BuildingEntryDto.targetY"],
        ["Building.TargetRotation"] = ["BuildingEntryDto.targetRotation"],
        ["Building.Settlement"] = ["BuildingEntryDto.settlement"],
        ["ComponentEntry<Hero>.Entity"] = ["HeroEntryDto"],
        ["ComponentEntry<Hero>.Value"] = ["HeroEntryDto"],
        ["Hero.Attack"] = ["HeroEntryDto.attack"],
        ["Hero.Defense"] = ["HeroEntryDto.defense"],
        ["Hero.SpellPower"] = ["HeroEntryDto.spellPower"],
        ["Hero.Knowledge"] = ["HeroEntryDto.knowledge"],
        ["Hero.Health"] = ["HeroEntryDto.health"],
        ["Hero.Stamina"] = ["HeroEntryDto.stamina"],
        ["Hero.Activity"] = ["HeroEntryDto.activity"],
        ["Hero.TargetX"] = ["HeroEntryDto.targetX"],
        ["Hero.TargetY"] = ["HeroEntryDto.targetY"],
        ["Hero.ActionTicks"] = ["HeroEntryDto.actionTicks"],
        ["Hero.LastStop"] = ["HeroEntryDto.lastStop"],
        ["Hero.LastOrder"] = ["HeroEntryDto.lastOrder"],
        ["ComponentEntry<Inventory>.Entity"] = ["InventoryEntryDto"],
        ["ComponentEntry<Inventory>.Value"] = ["InventoryEntryDto"],
        ["Inventory.Backpack"] = ["InventoryEntryDto.backpackSize", "InventoryEntryDto.backpack"],
        ["Inventory.Equipment"] = ["InventoryEntryDto.equipmentSize", "InventoryEntryDto.equipment"],
        ["ItemSlot.Item"] = ["ItemSlotDto.item"],
        ["ItemSlot.Count"] = ["ItemSlotDto.count"],
        ["DefId.Value"] =
        [
            "ItemSlotDto.item", "BuildingEntryDto.building", "ResidentEntryDto.profession", "SettlementDto.reachedEra", "JobEntryDto.carryItem",
            "ReservationDto.item", "WorkshopEntryDto.recipe", "CombatantEntryDto.unit", "RelationModifierDto.reason", "UnitCountDto.unit", "YardEntryDto.item",
        ],
        ["ComponentEntry<Mover>.Entity"] = ["MoverEntryDto"],
        ["ComponentEntry<Mover>.Value"] = ["MoverEntryDto"],
        ["Mover.Goal"] = ["MoverEntryDto.goal"],
        ["Mover.GoalRange"] = ["MoverEntryDto.goalRange"],
        ["Mover.Path"] = ["MoverEntryDto.path"],
        ["Mover.StepIndex"] = ["MoverEntryDto.stepIndex"],
        ["Mover.StepProgress"] = ["MoverEntryDto.stepProgress"],
        ["Mover.Sprint"] = ["MoverEntryDto.sprint"],
        ["TileChangesState.Resources"] = ["TilesDto.resources"],
        ["TileChangesState.Occupancy"] = ["TilesDto.occupancy"],
        ["TileChangesState.Flora"] = ["TilesDto.flora"],
        ["TileChangesState.Walks"] = ["TilesDto.walks"],
        ["FloraChunkState.ChunkX"] = ["FloraChunkDto.x"],
        ["FloraChunkState.ChunkY"] = ["FloraChunkDto.y"],
        ["FloraChunkState.Mask"] = ["FloraChunkDto.mask"],
        ["FloraChunkState.States"] = ["FloraChunkDto.states"],
        ["FloraChunkState.Ticks"] = ["FloraChunkDto.ticks"],
        ["FloraChunkState.Stocks"] = ["FloraChunkDto.stocks"],
        ["WalkChunkState.ChunkX"] = ["WalkChunkDto.x"],
        ["WalkChunkState.ChunkY"] = ["WalkChunkDto.y"],
        ["WalkChunkState.Mask"] = ["WalkChunkDto.mask"],
        ["WalkChunkState.Counters"] = ["WalkChunkDto.counters"],
        ["WalkChunkState.Ticks"] = ["WalkChunkDto.ticks"],
        ["WalkChunkState.Classes"] = ["WalkChunkDto.classes"],
        ["ResourceChunkState.ChunkX"] = ["ResourceChunkDto.x"],
        ["ResourceChunkState.ChunkY"] = ["ResourceChunkDto.y"],
        ["ResourceChunkState.Mask"] = ["ResourceChunkDto.mask"],
        ["ResourceChunkState.Amounts"] = ["ResourceChunkDto.amounts"],
        ["OccupancyChunkState.ChunkX"] = ["OccupancyChunkDto.x"],
        ["OccupancyChunkState.ChunkY"] = ["OccupancyChunkDto.y"],
        ["OccupancyChunkState.Mask"] = ["OccupancyChunkDto.mask"],
        ["OccupancyChunkState.Owners"] = ["OccupancyChunkDto.ownerIndices", "OccupancyChunkDto.ownerGenerations"],
        ["Xoshiro256State.S0"] = ["RngStreamDto.s0"],
        ["Xoshiro256State.S1"] = ["RngStreamDto.s1"],
        ["Xoshiro256State.S2"] = ["RngStreamDto.s2"],
        ["Xoshiro256State.S3"] = ["RngStreamDto.s3"],
        ["EntityRegistryState.Generations"] = ["EntitiesDto.generations"],
        ["EntityRegistryState.Alive"] = ["EntitiesDto.alive"],
        ["ComponentEntry<Position>.Entity"] = ["PositionEntryDto"],
        ["ComponentEntry<Position>.Value"] = ["PositionEntryDto"],
        ["EntityId.Index"] =
        [
            "PositionEntryDto.index", "RevealerEntryDto.index", "HeroEntryDto.index", "InventoryEntryDto.index", "MoverEntryDto.index",
            "BuildingEntryDto.index", "OccupancyChunkDto.ownerIndices", "DestroyEntityCommandDto.index", "DevKillCommandDto.index", "CancelBuildingCommandDto.index",
            "UpgradeBuildingCommandDto.index", "UpgradeWallLineCommandDto.index", "MoveBuildingCommandDto.index", "DemolishBuildingCommandDto.index", "ResidentEntryDto.index",
            "ResidentEntryDto.homeIndex", "JobEntryDto.index", "JobEntryDto.buildingIndex", "JobEntryDto.storageIndex",
            "StorageFilterEntryDto.index", "ReservationDto.holderIndex", "JobBanDto.holderIndex", "SetWorkPriorityCommandDto.index",
            "SetProfessionCommandDto.index", "SetStorageFilterCommandDto.index", "DepositHeroItemsCommandDto.index",
            "WorkshopEntryDto.index", "SetWorkshopOrderCommandDto.index", "WorkCrewEntryDto.index",
            "WorkCrewEntryDto.workerIndices", "AssignWorkerCommandDto.index", "CombatantEntryDto.index", "CombatantEntryDto.targetIndex",
            "CombatOrderEntryDto.index", "CombatOrderEntryDto.targetIndex", "PartyMemberEntryDto.index", "DurabilityEntryDto.index", "LadderEntryDto.index",
            "ProjectileDto.shooterIndex", "ProjectileDto.targetIndex", "CommandAttackCommandDto.targetIndex", "CommandMoveCommandDto.unitIndices",
            "CommandAttackCommandDto.unitIndices", "CommandHoldCommandDto.unitIndices", "CommandReleaseCommandDto.unitIndices", "CommandFollowCommandDto.unitIndices",
            "GarrisonOrderEntryDto.index", "SetGarrisonCommandDto.index", "SetWorkshopRecipeCommandDto.index", "RecruitSoldierCommandDto.index",
            "RecruitSoldierCommandDto.residentIndex", "CommandStationCommandDto.index", "CommandStationCommandDto.unitIndices", "SetSquadCommandDto.unitIndices",
            "SquadDto.unitIndices", "ResidentEntryDto.homeBarracksIndex", "TravelDto.memberIndices", "TravelCommandDto.companionIndices",
            "MilitiaDto.memberIndices", "CauldronDto.index", "EngineOrderDto.index", "CommandLadderCommandDto.unitIndices",
            "CommandBreachCommandDto.index", "CommandBreachCommandDto.unitIndices", "FitCauldronCommandDto.index", "BuildEngineCommandDto.index",
            "CampaignSetCommandDto.unitIndices", "CommandRazeCommandDto.index", "CommandRazeCommandDto.unitIndices", "SetWorkshopKeepCommandDto.index",
            "SquadOrderDto.buildingIndex", "SquadOrderCommandDto.buildingIndex", "FitBallistaCommandDto.index",
            "ScoutCommandDto.index", "TrainRiderCommandDto.index", "TrainRiderCommandDto.swordsmanIndex",
        ],
        ["EntityId.Generation"] =
        [
            "PositionEntryDto.generation", "RevealerEntryDto.generation", "HeroEntryDto.generation", "InventoryEntryDto.generation",
            "MoverEntryDto.generation", "BuildingEntryDto.generation", "OccupancyChunkDto.ownerGenerations", "DestroyEntityCommandDto.generation", "DevKillCommandDto.generation",
            "CancelBuildingCommandDto.generation", "UpgradeBuildingCommandDto.generation", "UpgradeWallLineCommandDto.generation", "MoveBuildingCommandDto.generation",
            "DemolishBuildingCommandDto.generation", "ResidentEntryDto.generation", "ResidentEntryDto.homeGeneration", "JobEntryDto.generation",
            "JobEntryDto.buildingGeneration", "JobEntryDto.storageGeneration", "StorageFilterEntryDto.generation",
            "ReservationDto.holderGeneration", "JobBanDto.holderGeneration", "SetWorkPriorityCommandDto.generation",
            "SetProfessionCommandDto.generation", "SetStorageFilterCommandDto.generation", "DepositHeroItemsCommandDto.generation",
            "WorkshopEntryDto.generation", "SetWorkshopOrderCommandDto.generation",
            "WorkCrewEntryDto.generation", "WorkCrewEntryDto.workerGenerations", "AssignWorkerCommandDto.generation", "CombatantEntryDto.generation",
            "CombatantEntryDto.targetGeneration", "CombatOrderEntryDto.generation", "CombatOrderEntryDto.targetGeneration", "PartyMemberEntryDto.generation",
            "DurabilityEntryDto.generation", "LadderEntryDto.generation", "ProjectileDto.shooterGeneration", "ProjectileDto.targetGeneration",
            "CommandAttackCommandDto.targetGeneration", "CommandMoveCommandDto.unitGenerations", "CommandAttackCommandDto.unitGenerations",
            "CommandHoldCommandDto.unitGenerations", "CommandReleaseCommandDto.unitGenerations", "CommandFollowCommandDto.unitGenerations",
            "GarrisonOrderEntryDto.generation", "SetGarrisonCommandDto.generation", "SetWorkshopRecipeCommandDto.generation",
            "RecruitSoldierCommandDto.generation", "RecruitSoldierCommandDto.residentGeneration", "CommandStationCommandDto.generation",
            "CommandStationCommandDto.unitGenerations", "SetSquadCommandDto.unitGenerations", "SquadDto.unitGenerations",
            "ResidentEntryDto.homeBarracksGeneration", "TravelDto.memberGenerations", "TravelCommandDto.companionGenerations",
            "MilitiaDto.memberGenerations", "CauldronDto.generation", "EngineOrderDto.generation", "CommandLadderCommandDto.unitGenerations",
            "CommandBreachCommandDto.generation", "CommandBreachCommandDto.unitGenerations", "FitCauldronCommandDto.generation", "BuildEngineCommandDto.generation",
            "CampaignSetCommandDto.unitGenerations", "CommandRazeCommandDto.generation", "CommandRazeCommandDto.unitGenerations",
            "SetWorkshopKeepCommandDto.generation", "SquadOrderDto.buildingGeneration", "SquadOrderCommandDto.buildingGeneration",
            "FitBallistaCommandDto.generation",
            "ScoutCommandDto.generation", "TrainRiderCommandDto.generation", "TrainRiderCommandDto.swordsmanGeneration",
        ],
        ["Position.X"] = ["PositionEntryDto.x", "SpawnMarkerCommandDto.x"],
        ["Position.Y"] = ["PositionEntryDto.y", "SpawnMarkerCommandDto.y"],
        ["PendingCommand.ExecuteTick"] = ["PendingCommandDto.executeTick"],
        ["PendingCommand.Sequence"] = ["PendingCommandDto.sequence"],
        ["PendingCommand.Command"] = ["PendingCommandDto.command"],
        ["SpawnMarkerCommand.Kind"] = ["CommandDto.kind"],
        ["SpawnMarkerCommand.Position"] = ["SpawnMarkerCommandDto"],
        ["DestroyEntityCommand.Kind"] = ["CommandDto.kind"],
        ["DestroyEntityCommand.Entity"] = ["DestroyEntityCommandDto"],
        ["RevealAllCommand.Kind"] = ["CommandDto.kind"],
        ["MoveHeroCommand.Kind"] = ["CommandDto.kind"],
        ["MoveHeroCommand.X"] = ["MoveHeroCommandDto.x"],
        ["MoveHeroCommand.Y"] = ["MoveHeroCommandDto.y"],
        ["MoveHeroCommand.Sprint"] = ["MoveHeroCommandDto.sprint"],
        ["GatherCommand.Kind"] = ["CommandDto.kind"],
        ["GatherCommand.X"] = ["GatherCommandDto.x"],
        ["GatherCommand.Y"] = ["GatherCommandDto.y"],
        ["StopHeroCommand.Kind"] = ["CommandDto.kind"],
        ["GiveItemCommand.Kind"] = ["CommandDto.kind"],
        ["GiveItemCommand.Item"] = ["GiveItemCommandDto.item"],
        ["GiveItemCommand.Count"] = ["GiveItemCommandDto.count"],
        ["PlaceBuildingCommand.Kind"] = ["CommandDto.kind"],
        ["PlaceBuildingCommand.BuildingId"] = ["PlaceBuildingCommandDto.building"],
        ["PlaceBuildingCommand.X"] = ["PlaceBuildingCommandDto.x"],
        ["PlaceBuildingCommand.Y"] = ["PlaceBuildingCommandDto.y"],
        ["PlaceBuildingCommand.Rotation"] = ["PlaceBuildingCommandDto.rotation"],
        ["CancelBuildingCommand.Kind"] = ["CommandDto.kind"],
        ["CancelBuildingCommand.Building"] = ["CancelBuildingCommandDto"],
        ["UpgradeBuildingCommand.Kind"] = ["CommandDto.kind"],
        ["UpgradeBuildingCommand.Building"] = ["UpgradeBuildingCommandDto"],
        ["UpgradeWallLineCommand.Kind"] = ["CommandDto.kind"],
        ["UpgradeWallLineCommand.Building"] = ["UpgradeWallLineCommandDto"],
        ["MoveBuildingCommand.Kind"] = ["CommandDto.kind"],
        ["MoveBuildingCommand.Building"] = ["MoveBuildingCommandDto.index", "MoveBuildingCommandDto.generation"],
        ["MoveBuildingCommand.X"] = ["MoveBuildingCommandDto.x"],
        ["MoveBuildingCommand.Y"] = ["MoveBuildingCommandDto.y"],
        ["MoveBuildingCommand.Rotation"] = ["MoveBuildingCommandDto.rotation"],
        ["DemolishBuildingCommand.Kind"] = ["CommandDto.kind"],
        ["DemolishBuildingCommand.Building"] = ["DemolishBuildingCommandDto"],
        ["SpawnResidentCommand.Kind"] = ["CommandDto.kind"],
        ["SpawnResidentCommand.Profession"] = ["SpawnResidentCommandDto.profession"],
        ["SetWorkPriorityCommand.Kind"] = ["CommandDto.kind"],
        ["SetWorkPriorityCommand.Resident"] = ["SetWorkPriorityCommandDto.index", "SetWorkPriorityCommandDto.generation"],
        ["SetWorkPriorityCommand.JobType"] = ["SetWorkPriorityCommandDto.job"],
        ["SetWorkPriorityCommand.Priority"] = ["SetWorkPriorityCommandDto.priority"],
        ["SetProfessionCommand.Kind"] = ["CommandDto.kind"],
        ["SetProfessionCommand.Resident"] = ["SetProfessionCommandDto.index", "SetProfessionCommandDto.generation"],
        ["SetProfessionCommand.Profession"] = ["SetProfessionCommandDto.profession"],
        ["SetStorageFilterCommand.Kind"] = ["CommandDto.kind"],
        ["SetStorageFilterCommand.Storage"] = ["SetStorageFilterCommandDto.index", "SetStorageFilterCommandDto.generation"],
        ["SetStorageFilterCommand.Categories"] = ["SetStorageFilterCommandDto.categories"],
        ["DepositHeroItemsCommand.Kind"] = ["CommandDto.kind"],
        ["DepositHeroItemsCommand.Storage"] = ["DepositHeroItemsCommandDto"],
        ["SetWorkshopOrderCommand.Kind"] = ["CommandDto.kind"],
        ["SetWorkshopOrderCommand.Building"] = ["SetWorkshopOrderCommandDto.index", "SetWorkshopOrderCommandDto.generation"],
        ["SetWorkshopOrderCommand.Count"] = ["SetWorkshopOrderCommandDto.count"],
        ["SetWorkshopKeepCommand.Kind"] = ["CommandDto.kind"],
        ["SetWorkshopKeepCommand.Building"] = ["SetWorkshopKeepCommandDto.index", "SetWorkshopKeepCommandDto.generation"],
        ["SetWorkshopKeepCommand.Count"] = ["SetWorkshopKeepCommandDto.count"],
        ["PrepareBattleCommand.Kind"] = ["CommandDto.kind"],
        ["BattleDelegateCommand.Kind"] = ["CommandDto.kind"],
        ["BattleDelegateCommand.Theatre"] = ["BattleDelegateCommandDto.theatre"],
        ["BattleDelegateCommand.Squad"] = ["BattleDelegateCommandDto.squad"],
        ["BattleDelegateCommand.On"] = ["BattleDelegateCommandDto.on"],
        ["AssignWorkerCommand.Kind"] = ["CommandDto.kind"],
        ["AssignWorkerCommand.Building"] = ["AssignWorkerCommandDto.index", "AssignWorkerCommandDto.generation"],
        ["AssignWorkerCommand.Delta"] = ["AssignWorkerCommandDto.delta"],
        ["OpenPointOfInterestCommand.Kind"] = ["CommandDto.kind"],
        ["OpenPointOfInterestCommand.X"] = ["OpenPointOfInterestCommandDto.x"],
        ["OpenPointOfInterestCommand.Y"] = ["OpenPointOfInterestCommandDto.y"],
        ["CommandMoveCommand.Kind"] = ["CommandDto.kind"],
        ["CommandMoveCommand.Units"] = ["CommandMoveCommandDto.unitIndices", "CommandMoveCommandDto.unitGenerations"],
        ["CommandMoveCommand.X"] = ["CommandMoveCommandDto.x"],
        ["CommandMoveCommand.Y"] = ["CommandMoveCommandDto.y"],
        ["CommandAttackCommand.Kind"] = ["CommandDto.kind"],
        ["CommandAttackCommand.Units"] = ["CommandAttackCommandDto.unitIndices", "CommandAttackCommandDto.unitGenerations"],
        ["CommandAttackCommand.Target"] = ["CommandAttackCommandDto.targetIndex", "CommandAttackCommandDto.targetGeneration"],
        ["CommandHoldCommand.Kind"] = ["CommandDto.kind"],
        ["CommandHoldCommand.Units"] = ["CommandHoldCommandDto.unitIndices", "CommandHoldCommandDto.unitGenerations"],
        ["CommandReleaseCommand.Kind"] = ["CommandDto.kind"],
        ["CommandReleaseCommand.Units"] = ["CommandReleaseCommandDto.unitIndices", "CommandReleaseCommandDto.unitGenerations"],
        ["CommandFollowCommand.Kind"] = ["CommandDto.kind"],
        ["CommandFollowCommand.Units"] = ["CommandFollowCommandDto.unitIndices", "CommandFollowCommandDto.unitGenerations"],
        ["UnitSelection.Units"] =
        [
            "CommandMoveCommandDto.unitIndices", "CommandMoveCommandDto.unitGenerations", "CommandAttackCommandDto.unitIndices",
            "CommandAttackCommandDto.unitGenerations", "CommandHoldCommandDto.unitIndices", "CommandHoldCommandDto.unitGenerations",
            "CommandReleaseCommandDto.unitIndices", "CommandReleaseCommandDto.unitGenerations", "CommandFollowCommandDto.unitIndices",
            "CommandFollowCommandDto.unitGenerations",
        ],
        ["SetAlarmCommand.Kind"] = ["CommandDto.kind"],
        ["SetAlarmCommand.On"] = ["SetAlarmCommandDto.on"],
        ["HeroShelterCommand.Kind"] = ["CommandDto.kind"],
        ["HeroShelterCommand.On"] = ["HeroShelterCommandDto.on"],
        ["SetRaidModeCommand.Kind"] = ["CommandDto.kind"],
        ["SetRaidModeCommand.Settlement"] = ["SetRaidModeCommandDto.settlement"],
        ["SetRaidModeCommand.Mode"] = ["SetRaidModeCommandDto.mode"],
        ["DevSpawnUnitCommand.Kind"] = ["CommandDto.kind"],
        ["DevSpawnUnitCommand.Unit"] = ["DevSpawnUnitCommandDto.unit"],
        ["DevSpawnUnitCommand.Faction"] = ["DevSpawnUnitCommandDto.faction"],
        ["DevSpawnUnitCommand.X"] = ["DevSpawnUnitCommandDto.x"],
        ["DevSpawnUnitCommand.Y"] = ["DevSpawnUnitCommandDto.y"],
        ["DevRelationCommand.Kind"] = ["CommandDto.kind"],
        ["DevRelationCommand.Faction"] = ["DevRelationCommandDto.faction"],
        ["DevRelationCommand.Delta"] = ["DevRelationCommandDto.delta"],
        ["DevForceRaidCommand.Kind"] = ["CommandDto.kind"],
        ["DevForceRaidCommand.Faction"] = ["DevForceRaidCommandDto.faction"],
        ["DevForceRaidCommand.Points"] = ["DevForceRaidCommandDto.points"],
        ["DevKillCommand.Kind"] = ["CommandDto.kind"],
        ["DevKillCommand.Entity"] = ["DevKillCommandDto"],
        ["SetGarrisonCommand.Kind"] = ["CommandDto.kind"],
        ["SetGarrisonCommand.Building"] = ["SetGarrisonCommandDto.index", "SetGarrisonCommandDto.generation"],
        ["SetGarrisonCommand.Target"] = ["SetGarrisonCommandDto.target"],
        ["SetGarrisonCommand.AutoRecruit"] = ["SetGarrisonCommandDto.autoRecruit"],
        ["CallToArmsCommand.Kind"] = ["CommandDto.kind"],
        ["CallToArmsCommand.On"] = ["CallToArmsCommandDto.on"],
        ["CallMilitiaCommand.Kind"] = ["CommandDto.kind"],
        ["CallMilitiaCommand.On"] = ["CallMilitiaCommandDto.on"],

        ["DevTestRaidCommand.Kind"] = ["CommandDto.kind"],
        ["DevTestRaidCommand.Count"] = ["DevTestRaidCommandDto.count"],
        ["DevTestRaidCommand.Side"] = ["DevTestRaidCommandDto.side"],
        ["DevTestRaidCommand.Ram"] = ["DevTestRaidCommandDto.ram"],
        ["DevTestRaidCommand.Habit"] = ["DevTestRaidCommandDto.habit"],
        ["DevTestRaidCommand.Catapults"] = ["DevTestRaidCommandDto.catapults"],
        ["SetWorkshopRecipeCommand.Kind"] = ["CommandDto.kind"],
        ["SetWorkshopRecipeCommand.Building"] = ["SetWorkshopRecipeCommandDto.index", "SetWorkshopRecipeCommandDto.generation"],
        ["SetWorkshopRecipeCommand.Recipe"] = ["SetWorkshopRecipeCommandDto.recipe"],
        ["SetStockLimitCommand.Kind"] = ["CommandDto.kind"],
        ["SetStockLimitCommand.Limit"] = ["SetStockLimitCommandDto.limit"],
        ["SetStockLimitCommand.Hold"] = ["SetStockLimitCommandDto.hold"],
        ["SetWantCommand.Kind"] = ["CommandDto.kind"],
        ["SetWantCommand.Profession"] = ["SetWantCommandDto.profession"],
        ["SetWantCommand.Count"] = ["SetWantCommandDto.count"],
        ["ChooseTalentCommand.Kind"] = ["CommandDto.kind"],
        ["ChooseTalentCommand.Talent"] = ["ChooseTalentCommandDto.talent"],
        ["EquipGearCommand.Kind"] = ["CommandDto.kind"],
        ["EquipGearCommand.Gear"] = ["EquipGearCommandDto.gear"],
        ["EquipGearCommand.Slot"] = ["EquipGearCommandDto.slot"],
        ["UnequipGearCommand.Kind"] = ["CommandDto.kind"],
        ["UnequipGearCommand.Slot"] = ["UnequipGearCommandDto.slot"],
        ["DevFameCommand.Kind"] = ["CommandDto.kind"],
        ["DevFameCommand.Amount"] = ["DevFameCommandDto.amount"],
        ["DevGearCommand.Kind"] = ["CommandDto.kind"],
        ["DevGearCommand.Gear"] = ["DevGearCommandDto.gear"],
        ["DevGearCommand.Blueprint"] = ["DevGearCommandDto.blueprint"],
        ["ForgeGearCommand.Kind"] = ["CommandDto.kind"],
        ["ForgeGearCommand.Gear"] = ["ForgeGearCommandDto.gear"],
        ["IssueEdictCommand.Kind"] = ["CommandDto.kind"],
        ["IssueEdictCommand.Edict"] = ["IssueEdictCommandDto.edict"],
        ["ChooseGoalCommand.Kind"] = ["CommandDto.kind"],
        ["ChooseGoalCommand.Goal"] = ["ChooseGoalCommandDto.goal"],
        ["ChooseModeCommand.Kind"] = ["CommandDto.kind"],
        ["ChooseModeCommand.Mode"] = ["ChooseModeCommandDto.mode"],
        ["DevPartyCommand.Kind"] = ["CommandDto.kind"],
        ["DevPartyCommand.Action"] = ["DevPartyCommandDto.action"],
        ["AssignResidentCommand.Kind"] = ["CommandDto.kind"],
        ["AssignResidentCommand.Building"] = ["AssignResidentCommandDto.index", "AssignResidentCommandDto.generation"],
        ["AssignResidentCommand.Resident"] = ["AssignResidentCommandDto.residentIndex", "AssignResidentCommandDto.residentGeneration"],
        ["RecruitSoldierCommand.Kind"] = ["CommandDto.kind"],
        ["RecruitSoldierCommand.Building"] = ["RecruitSoldierCommandDto.index", "RecruitSoldierCommandDto.generation"],
        ["RecruitSoldierCommand.Resident"] = ["RecruitSoldierCommandDto.residentIndex", "RecruitSoldierCommandDto.residentGeneration"],
        ["RecruitSoldierCommand.Profession"] = ["RecruitSoldierCommandDto.profession"],
        ["CommandLadderCommand.Kind"] = ["CommandDto.kind"],
        ["CommandLadderCommand.Units"] = ["CommandLadderCommandDto.unitIndices", "CommandLadderCommandDto.unitGenerations"],
        ["CommandLadderCommand.WallTile"] = ["CommandLadderCommandDto.wallTile"],
        ["CommandBreachCommand.Kind"] = ["CommandDto.kind"],
        ["CommandBreachCommand.Units"] = ["CommandBreachCommandDto.unitIndices", "CommandBreachCommandDto.unitGenerations"],
        ["CommandBreachCommand.Gate"] = ["CommandBreachCommandDto.index", "CommandBreachCommandDto.generation"],
        ["FitCauldronCommand.Kind"] = ["CommandDto.kind"],
        ["FitCauldronCommand.Gate"] = ["FitCauldronCommandDto.index", "FitCauldronCommandDto.generation"],
        ["FitBallistaCommand.Kind"] = ["CommandDto.kind"],
        ["BuyEngineBlueprintCommand.Kind"] = ["CommandDto.kind"],
        ["BuyEngineBlueprintCommand.Unit"] = ["BuyEngineBlueprintCommandDto.unit"],
        ["BuyEngineBlueprintCommand.Seller"] = ["BuyEngineBlueprintCommandDto.seller"],
        ["FitBallistaCommand.Tower"] = ["FitBallistaCommandDto.index", "FitBallistaCommandDto.generation"],
        ["BuildEngineCommand.Kind"] = ["CommandDto.kind"],
        ["BuildEngineCommand.Building"] = ["BuildEngineCommandDto.index", "BuildEngineCommandDto.generation"],
        ["BuildEngineCommand.Unit"] = ["BuildEngineCommandDto.unit"],
        ["CampaignSetCommand.Kind"] = ["CommandDto.kind"],
        ["CampaignSetCommand.Settlement"] = ["CampaignSetCommandDto.settlement"],
        ["CampaignSetCommand.Mode"] = ["CampaignSetCommandDto.mode"],
        ["CampaignSetCommand.Units"] = ["CampaignSetCommandDto.unitIndices", "CampaignSetCommandDto.unitGenerations"],
        ["CampaignSetCommand.Militia"] = ["CampaignSetCommandDto.militia"],
        ["CampaignOrderCommand.Kind"] = ["CommandDto.kind"],
        ["CampaignOrderCommand.Order"] = ["CampaignOrderCommandDto.order"],
        ["CampaignOrderCommand.Tile"] = ["CampaignOrderCommandDto.tile"],
        ["CommandRazeCommand.Kind"] = ["CommandDto.kind"],
        ["CommandRazeCommand.Units"] = ["CommandRazeCommandDto.unitIndices", "CommandRazeCommandDto.unitGenerations"],
        ["CommandRazeCommand.Building"] = ["CommandRazeCommandDto.index", "CommandRazeCommandDto.generation"],
        ["ReleaseCampCommand.Kind"] = ["CommandDto.kind"],
        ["ReleaseCampCommand.Settlement"] = ["ReleaseCampCommandDto.settlement"],
        ["CaptiveReleaseCommand.Kind"] = ["CommandDto.kind"],
        ["CaptiveReleaseCommand.Captive"] = ["CaptiveReleaseCommandDto.captive"],
        ["CaptiveRansomCommand.Kind"] = ["CommandDto.kind"],
        ["CaptiveRansomCommand.Captive"] = ["CaptiveRansomCommandDto.captive"],
        ["OrderDeliverCommand.Kind"] = ["CommandDto.kind"],
        ["OrderDeliverCommand.Faction"] = ["OrderDeliverCommandDto.faction"],
        ["CommandStationCommand.Kind"] = ["CommandDto.kind"],
        ["CommandStationCommand.Units"] = ["CommandStationCommandDto.unitIndices", "CommandStationCommandDto.unitGenerations"],
        ["CommandStationCommand.Building"] = ["CommandStationCommandDto.index", "CommandStationCommandDto.generation"],
        ["SetSquadCommand.Kind"] = ["CommandDto.kind"],
        ["SetSquadCommand.Number"] = ["SetSquadCommandDto.number"],
        ["SetSquadCommand.Units"] = ["SetSquadCommandDto.unitIndices", "SetSquadCommandDto.unitGenerations"],
        ["ClearSquadCommand.Kind"] = ["CommandDto.kind"],
        ["ClearSquadCommand.Number"] = ["ClearSquadCommandDto.number"],
        ["GatherSquadCommand.Kind"] = ["CommandDto.kind"],
        ["GatherSquadCommand.Squad"] = ["GatherSquadCommandDto.squad"],
        ["SquadOrderCommand.Kind"] = ["CommandDto.kind"],
        ["SquadOrderCommand.Squad"] = ["SquadOrderCommandDto.squad"],
        ["SquadOrderCommand.Order"] = ["SquadOrderCommandDto.order"],
        ["SquadOrderCommand.Tile"] = ["SquadOrderCommandDto.tile"],
        ["SquadOrderCommand.Target"] = ["SquadOrderCommandDto.target"],
        ["SquadOrderCommand.Building"] = ["SquadOrderCommandDto.buildingIndex", "SquadOrderCommandDto.buildingGeneration"],
        ["SquadOrderCommand.Queue"] = ["SquadOrderCommandDto.queue"],
        ["TradeBuyCommand.Kind"] = ["CommandDto.kind"],
        ["TradeBuyCommand.Item"] = ["TradeBuyCommandDto.item"],
        ["TradeBuyCommand.Count"] = ["TradeBuyCommandDto.count"],
        ["TradeSellCommand.Kind"] = ["CommandDto.kind"],
        ["TradeSellCommand.Item"] = ["TradeSellCommandDto.item"],
        ["TradeSellCommand.Count"] = ["TradeSellCommandDto.count"],
        ["HireSpecialistCommand.Kind"] = ["CommandDto.kind"],
        ["HireSpecialistCommand.Profession"] = ["HireSpecialistCommandDto.profession"],
        ["DevCaravanCommand.Kind"] = ["CommandDto.kind"],
        ["PoachCommand.Kind"] = ["CommandDto.kind"],
        ["PoachCommand.Profession"] = ["PoachCommandDto.profession"],
        ["TravelCommand.Kind"] = ["CommandDto.kind"],
        ["TravelCommand.X"] = ["TravelCommandDto.x"],
        ["TravelCommand.Y"] = ["TravelCommandDto.y"],
        ["TravelCommand.Companions"] = ["TravelCommandDto.companionIndices", "TravelCommandDto.companionGenerations"],
        ["TravelCancelCommand.Kind"] = ["CommandDto.kind"],
        ["ChooseCharterCommand.Kind"] = ["CommandDto.kind"],
        ["ChooseCharterCommand.Charter"] = ["ChooseCharterCommandDto.charter"],
        ["BuyRumourCommand.Kind"] = ["CommandDto.kind"],
        ["BuyRumourCommand.Tavern"] = ["BuyRumourCommandDto.index", "BuyRumourCommandDto.generation"],
        ["HireVeteranCommand.Kind"] = ["CommandDto.kind"],
        ["HireVeteranCommand.Tavern"] = ["HireVeteranCommandDto.index", "HireVeteranCommandDto.generation"],
        ["ScoutCommand.Kind"] = ["CommandDto.kind"],
        ["ScoutCommand.Lodge"] = ["ScoutCommandDto.index", "ScoutCommandDto.generation"],
        ["ScoutCommand.Settlement"] = ["ScoutCommandDto.settlement"],
        ["TrackRaidCommand.Kind"] = ["CommandDto.kind"],
        ["ChooseScoutingCommand.Kind"] = ["CommandDto.kind"],
        ["ChooseScoutingCommand.Easy"] = ["ChooseScoutingCommandDto.easy"],
        ["TrainRiderCommand.Kind"] = ["CommandDto.kind"],
        ["TrainRiderCommand.Stable"] = ["TrainRiderCommandDto.index", "TrainRiderCommandDto.generation"],
        ["TrainRiderCommand.Swordsman"] = ["TrainRiderCommandDto.swordsmanIndex", "TrainRiderCommandDto.swordsmanGeneration"],
    };

    // State members deliberately not saved.
    private static readonly Dictionary<string, string> _excluded = new(StringComparer.Ordinal)
    {
        ["Xoshiro256State.IsZero"] = "Derived from S0..S3.",
        ["EntityId.IsValid"] = "Derived from Index and Generation.",
        ["Position.TileX"] = "Derived from X.",
        ["Position.TileY"] = "Derived from Y.",
        ["DefId.IsValid"] = "Derived from Value.",
        ["Inventory.UsedStacks"] = "Derived from Backpack.",
        ["ItemSlot.IsEmpty"] = "Derived from Count.",
        ["Mover.IsMoving"] = "Derived from Path.",
        ["Mover.CurrentTile"] = "Derived from Path and StepIndex.",
        ["Mover.NextTile"] = "Derived from Path and StepIndex.",
        ["ResidentJob.IsCarrying"] = "Derived from CarryCount.",
        ["Workshop.IsUnlimited"] = "Derived from Ordered.",
        ["Workshop.HasOrder"] = "Derived from Ordered and Keep.",
        ["AssaultRecord.Main"] = "Derived from Fronts (the first).",
        ["Workshop.IsKeeping"] = "Derived from Keep.",
        ["ReservationTarget.Building"] = "Derived from Index and Generation.",
        ["UnitSelection.Count"] = "Derived from Units.",
        ["UnitSelection.Item"] = "Indexer over Units.",
        ["TravelRecord.Hero"] = "Derived from Members (the first).",
        ["PartyRecord.SupplyList"] = "Derived from Supplies (never null).",
        ["PartyRecord.IsCampaign"] = "Derived from Kind and Phase (wave 5b-2).",
        ["SettlementRecord.IsSubjugated"] = "Derived from SubjugatedSinceTick (wave 6).",
        ["NeighbourOrder.IsOpen"] = "Derived from Kind (wave 6).",
        ["AllyHelp.IsOut"] = "Derived from State (wave 6).",
        ["SquadRecord.Leader"] = "Derived from Members: the first (iteration 2, Б7).",
        ["SquadRecord.IsTurning"] = "Derived from TurnFacing and Facing (iteration 2, Б7).",
        ["SquadRecord.IsRouting"] = "Derived from State (iteration 2, Б8).",
        ["PartyRecord.FallenList"] = "Derived from Fallen (never null).",
        ["LastRaidRecord.BrokenWithFugitives"] = "Derived from Outcome and Fled (concept rework step 1, A2-37).",
    };

    // DTO members that have no state member behind them.
    private static readonly Dictionary<string, string> _dtoOnly = new(StringComparer.Ordinal)
    {
        ["SaveHeader.formatVersion"] = "Container metadata: format version.",
        ["SaveHeader.gameVersion"] = "Container metadata: writer build, informational.",
        ["SaveHeader.codec"] = "Container metadata: body encoding.",
        ["SaveBodyDto.components"] = "Grouping of the component stores.",
        ["SaveBodyDto.commands"] = "Grouping of the command queue.",
        ["RngStreamDto.stream"] = "Stream name; the state keeps streams by index.",
        ["ItemSlotDto.slot"] = "Slot number; the state keeps slots by index (empty slots are not saved).",
        ["SaveBodyDto.battles"] = "Battle theatres live outside SimulationState: Core.Battle.BattleTheatreState writes and reads its own block (ADR 0038).",
        ["SaveBodyDto.engines"] = "The siege engines of wave 4a live outside SimulationState: Core.Siege.Engines.SiegeEngineState writes and reads its own v25 tail block (ADR 0035).",
        ["FactionsDto.intel"] = "The intel lives outside SimulationState: Core.Raids.IntelState writes and reads its own v25 tail block (ADR 0034).",
        ["FactionsDto.tributeHolds"] = "The unheld tribute lives outside SimulationState: Core.Raids.TributeHoldState writes and reads its own v25 tail block (ADR 0034).",
        ["FactionsDto.campGrowth"] = "The camp growth points live outside SimulationState: Core.Factions.CampGrowthState writes and reads its own v25 tail block (ADR 0036).",
        ["SaveBodyDto.charter"] = "The town hall's charter lives outside SimulationState: Core.Buildings.CharterState writes and reads its own v25 tail block (ADR 0037).",
        ["SaveBodyDto.tavern"] = "The tavern lives outside SimulationState: Core.Economy.TavernState writes and reads its own v25 tail block (ADR 0037).",
        ["SaveBodyDto.eraFeast"] = "The feast of an era lives outside SimulationState: Core.Heroes.EraFeastState writes and reads its own v25 tail field (ADR 0037).",
        ["SaveBodyDto.scouting"] = "The scouts out of the scout lodges live outside SimulationState: Core.Raids.ScoutingState writes and reads its own v25 tail block (wave 4b, Г3).",
        ["FactionsDto.horde"] = "The Great Horde lives outside SimulationState: Core.Factions.HordeState writes and reads its own v25 tail block (ADR 0037).",
    };

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    public void EveryStateMemberIsSavedOrExcluded()
    {
        HashSet<string> members = CollectStateMembers();

        string[] unaccounted = members.Where(m => !_mapped.ContainsKey(m) && !_excluded.ContainsKey(m)).Order(StringComparer.Ordinal).ToArray();
        string[] stale = _mapped.Keys.Concat(_excluded.Keys).Where(k => !members.Contains(k)).Order(StringComparer.Ordinal).ToArray();

        Assert.True(unaccounted.Length == 0,
            "State members not in the save: " + string.Join(", ", unaccounted) +
            ". Add them to the save DTOs and SaveMapper (bump SaveFormat.CurrentVersion with a migration) and map them here, or exclude them with a reason.");
        Assert.True(stale.Length == 0, "Guard entries for members that no longer exist: " + string.Join(", ", stale));
        Assert.All(_excluded.Values.Concat(_dtoOnly.Values), reason => Assert.False(string.IsNullOrWhiteSpace(reason)));
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    public void EveryMappingTargetExistsAndEveryDtoMemberIsAccountedFor()
    {
        Dictionary<string, JsonTypeInfo> dtoTypes = CollectDtoTypes();
        HashSet<string> dtoMembers = dtoTypes
            .SelectMany(t => t.Value.Properties.Select(p => $"{t.Key}.{p.Name}"))
            .Append($"{nameof(CommandDto)}.{CommandDto.KindProperty}")
            .ToHashSet(StringComparer.Ordinal);

        string[] targets = _mapped.Values.SelectMany(t => t).Distinct(StringComparer.Ordinal).ToArray();
        string[] missingTargets = targets.Where(t => !dtoMembers.Contains(t) && !dtoTypes.ContainsKey(t)).ToArray();
        Assert.True(missingTargets.Length == 0, "Mapped to DTO members that do not exist: " + string.Join(", ", missingTargets));

        HashSet<string> flattened = targets.Where(dtoTypes.ContainsKey).ToHashSet(StringComparer.Ordinal);
        string[] orphans = dtoMembers
            .Where(m => !targets.Contains(m, StringComparer.Ordinal) && !_dtoOnly.ContainsKey(m))
            .Where(m => !flattened.Contains(m[..m.IndexOf('.', StringComparison.Ordinal)]))
            .Order(StringComparer.Ordinal)
            .ToArray();
        Assert.True(orphans.Length == 0, "DTO members with no state member behind them: " + string.Join(", ", orphans));
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    public void EveryCommandHasADtoWithItsKind()
    {
        JsonTypeInfo baseInfo = SaveJsonContext.Default.GetTypeInfo(typeof(CommandDto))!;
        Dictionary<string, Type> dtoByKind = baseInfo.PolymorphismOptions!.DerivedTypes
            .ToDictionary(d => (string)d.TypeDiscriminator!, d => d.DerivedType, StringComparer.Ordinal);
        Type[] commandTypes = typeof(Simulation).Assembly.GetTypes()
            .Where(t => typeof(ISimCommand).IsAssignableFrom(t) && t is { IsAbstract: false, IsInterface: false })
            .ToArray();

        Assert.NotEmpty(commandTypes);
        Assert.Equal(commandTypes.Length, dtoByKind.Count);
        foreach (Type type in commandTypes)
        {
            string kind = (string)type.GetField("KindName", BindingFlags.Public | BindingFlags.Static)!.GetValue(null)!;
            Assert.True(dtoByKind.ContainsKey(kind), $"Command {type.Name} (kind '{kind}') has no CommandDto.");
        }
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    public void CommandsRoundTripThroughDtos()
    {
        ISimCommand[] commands =
        [
            new SpawnMarkerCommand(new Core.Entities.Position(-5, 9)),
            new DestroyEntityCommand(new Core.Entities.EntityId(3, 4)),
            new RevealAllCommand(),
            new MoveHeroCommand(12, -3, Sprint: true),
            new MoveHeroCommand(0, 7),
            new GatherCommand(5, 6),
            new StopHeroCommand(),
            new GiveItemCommand("wood", 25),
            new PlaceBuildingCommand("house", 4, -2, 3),
            new PlaceBuildingCommand("campfire", 10, 11),
            new CancelBuildingCommand(new Core.Entities.EntityId(5, 2)),
            new UpgradeBuildingCommand(new Core.Entities.EntityId(6, 1)),
            new UpgradeWallLineCommand(new Core.Entities.EntityId(6, 2)),
            new MoveBuildingCommand(new Core.Entities.EntityId(7, 3), 20, 21, 1),
            new DemolishBuildingCommand(new Core.Entities.EntityId(8, 1)),
            new SpawnResidentCommand("blacksmith"),
            new SpawnResidentCommand(),
            new SetWorkPriorityCommand(new Core.Entities.EntityId(9, 2), "chop", 3),
            new SetProfessionCommand(new Core.Entities.EntityId(10, 1), "farmer"),
            new SetStorageFilterCommand(new Core.Entities.EntityId(11, 4), 0b0101),
            new DepositHeroItemsCommand(new Core.Entities.EntityId(12, 1)),
            new SetWorkshopOrderCommand(new Core.Entities.EntityId(13, 2), 5),
            new SetWorkshopOrderCommand(new Core.Entities.EntityId(13, 2), Core.Economy.Workshop.Unlimited),
            new AssignWorkerCommand(new Core.Entities.EntityId(14, 3), 1),
            new AssignWorkerCommand(new Core.Entities.EntityId(14, 3), -1),
            new OpenPointOfInterestCommand(30, -4),
            new CommandMoveCommand(new UnitSelection([new Core.Entities.EntityId(3, 1), new Core.Entities.EntityId(9, 4)]), 12, 40),
            new CommandMoveCommand(new UnitSelection([]), 0, 0),
            new CommandAttackCommand(new UnitSelection([new Core.Entities.EntityId(5, 2)]), new Core.Entities.EntityId(7, 3)),
            new CommandHoldCommand(new UnitSelection([new Core.Entities.EntityId(1, 1)])),
            new CommandReleaseCommand(new UnitSelection([new Core.Entities.EntityId(2, 5), new Core.Entities.EntityId(4, 1)])),
            new CommandFollowCommand(new UnitSelection([new Core.Entities.EntityId(6, 2)])),
            new SetAlarmCommand(true),
            new SetAlarmCommand(false),
            new HeroShelterCommand(true),
            new SetRaidModeCommand(3, "plunder"),
            new DevSpawnUnitCommand("orc_warrior", "orc", 10, 11),
            new DevRelationCommand("orc", -20),
            new DevForceRaidCommand("orc", 0),
            new DevKillCommand(new Core.Entities.EntityId(8, 2)),
            new SetGarrisonCommand(new Core.Entities.EntityId(15, 2), 4, true),
            new SetGarrisonCommand(new Core.Entities.EntityId(15, 2), 0, false),
            new CallToArmsCommand(true),
            new CallToArmsCommand(false),
            new CallMilitiaCommand(true),
            new CallMilitiaCommand(false),
            new RecruitSoldierCommand(new Core.Entities.EntityId(15, 2), new Core.Entities.EntityId(7, 1), "archer"),
            new CommandStationCommand(new UnitSelection([new Core.Entities.EntityId(3, 1), new Core.Entities.EntityId(9, 4)]), new Core.Entities.EntityId(15, 2)),
            new SetSquadCommand(3, new UnitSelection([new Core.Entities.EntityId(3, 1)])),
            new SetSquadCommand(9, new UnitSelection([])),
            new ClearSquadCommand(2),
            new DevTestRaidCommand(6, "auto", false),
            new DevTestRaidCommand(4, "n", false, "weak_wall"),
            new DevTestRaidCommand(8, "w", true),
            new SetWorkshopRecipeCommand(new Core.Entities.EntityId(13, 2), "recipe_bow"),
            new SetStockLimitCommand("wood", 0),
            new SetStockLimitCommand("ore", -1),
            new SetWantCommand("miner", 2),
            new AssignResidentCommand(new Core.Entities.EntityId(13, 2), new Core.Entities.EntityId(7, 1)),
            new TradeBuyCommand("wood", 10),
            new TradeSellCommand("sword", 2),
            new HireSpecialistCommand("healer"),
            new DevCaravanCommand(),
            new PoachCommand("armorer"),
            new TravelCommand(40, 12, new UnitSelection([new Core.Entities.EntityId(3, 1), new Core.Entities.EntityId(9, 4)])),
            new TravelCommand(5, 6, new UnitSelection([])),
            new TravelCancelCommand(),
            new CommandLadderCommand(new UnitSelection([new Core.Entities.EntityId(3, 1), new Core.Entities.EntityId(9, 4)]), 1234),
            new CommandBreachCommand(new UnitSelection([new Core.Entities.EntityId(5, 2)]), new Core.Entities.EntityId(17, 3)),
            new FitCauldronCommand(new Core.Entities.EntityId(18, 1)),
            new BuildEngineCommand(new Core.Entities.EntityId(19, 2), "orc_ram"),
            new Core.Siege.Engines.FitBallistaCommand(new Core.Entities.EntityId(21, 2)),
            new Core.Siege.Engines.BuyEngineBlueprintCommand("siege_catapult", 2),
            new CampaignSetCommand(3, "plunder", new UnitSelection([new Core.Entities.EntityId(3, 1), new Core.Entities.EntityId(9, 4)])),
            new CampaignSetCommand(5, "destroy", new UnitSelection([])),
            new CampaignSetCommand(6, "plunder", new UnitSelection([]), Militia: 4),
            new CampaignOrderCommand("assault"),
            new CampaignOrderCommand("camp", 4321),
            new CommandRazeCommand(new UnitSelection([new Core.Entities.EntityId(5, 2)]), new Core.Entities.EntityId(20, 1)),
            new CampaignSetCommand(4, "subjugate", new UnitSelection([])),
            new ReleaseCampCommand(4),
            new CaptiveReleaseCommand(2),
            new CaptiveRansomCommand(3),
            new OrderDeliverCommand("human"),
            new SetWorkshopKeepCommand(new Core.Entities.EntityId(12, 3), 20),
            new PrepareBattleCommand(),
            new BattleDelegateCommand(2),
            new BattleDelegateCommand(1, 5, false),
            new GatherSquadCommand(4),
            new SquadOrderCommand(2, Core.Combat.SquadOrderKind.Attack, -1, 5, Core.Entities.EntityId.None, false),
            new SquadOrderCommand(2, Core.Combat.SquadOrderKind.Hold, 1234, 0, Core.Entities.EntityId.None, true),
            new SquadOrderCommand(3, Core.Combat.SquadOrderKind.TakeWall, -1, 0, new Core.Entities.EntityId(15, 2), false),
            new Core.Buildings.ChooseCharterCommand("sturdy_walls"),
            new Core.Economy.BuyRumourCommand(new Core.Entities.EntityId(22, 3)),
            new Core.Economy.HireVeteranCommand(new Core.Entities.EntityId(23, 1)),
            new Core.Raids.ScoutCommand(new Core.Entities.EntityId(22, 1), 3),
            new Core.Buildings.TrainRiderCommand(new Core.Entities.EntityId(23, 1), new Core.Entities.EntityId(7, 2)),
            new Core.Raids.TrackRaidCommand(),
            new ChooseScoutingCommand(true),
            new ChooseScoutingCommand(false),
        ];

        foreach (ISimCommand command in commands)
        {
            Assert.Equal(command, CommandDto.FromCommand(command).ToCommand());
        }

        Assert.Throws<NotSupportedException>(() => CommandDto.FromCommand(new UnknownCommand()));
    }

    [Fact]
    [Trait("Req", "FR-SAVE-04")]
    public void RngStreamNamesCoverEveryStream()
    {
        Assert.Equal(Core.Determinism.RngStreams.Count, SaveMapper.RngStreamNames.Count);
        Assert.Equal(SaveMapper.RngStreamNames.Count, SaveMapper.RngStreamNames.Distinct(StringComparer.Ordinal).Count());
    }

    private static HashSet<string> CollectStateMembers()
    {
        var members = new HashSet<string>(StringComparer.Ordinal);
        var visited = new HashSet<Type>();
        var queue = new Queue<Type>([typeof(SimulationState)]);
        Type[] commandTypes = typeof(Simulation).Assembly.GetTypes()
            .Where(t => typeof(ISimCommand).IsAssignableFrom(t) && t is { IsAbstract: false, IsInterface: false })
            .ToArray();

        while (queue.Count > 0)
        {
            Type type = queue.Dequeue();
            if (!visited.Add(type))
            {
                continue;
            }

            foreach (MemberInfo member in type.GetMembers(BindingFlags.Public | BindingFlags.Instance)
                .Where(m => m is PropertyInfo or FieldInfo))
            {
                members.Add($"{Name(type)}.{member.Name}");
                Type memberType = member is PropertyInfo p ? p.PropertyType : ((FieldInfo)member).FieldType;
                foreach (Type next in Expand(memberType, commandTypes))
                {
                    queue.Enqueue(next);
                }
            }

            // Non-public instance fields of state records would be state too; there must be none beyond backing fields.
            FieldInfo[] hidden = type.GetFields(BindingFlags.NonPublic | BindingFlags.Instance)
                .Where(f => !f.Name.Contains("k__BackingField", StringComparison.Ordinal))
                .ToArray();
            Assert.True(hidden.Length == 0, $"{Name(type)} has non-public fields: {string.Join(", ", hidden.Select(f => f.Name))}");
        }

        return members;
    }

    // Element and command types worth descending into: Core value/record types, not primitives or strings.
    private static Type[] Expand(Type type, Type[] commandTypes)
    {
        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IReadOnlyList<>))
        {
            type = type.GetGenericArguments()[0];
        }

        if (type == typeof(ISimCommand))
        {
            return commandTypes;
        }

        return type.Namespace?.StartsWith("Core", StringComparison.Ordinal) == true && !type.IsEnum ? [type] : [];
    }

    private static Dictionary<string, JsonTypeInfo> CollectDtoTypes()
    {
        var result = new Dictionary<string, JsonTypeInfo>(StringComparer.Ordinal);
        var queue = new Queue<Type>([typeof(SaveHeader), typeof(SaveBodyDto)]);
        while (queue.Count > 0)
        {
            Type type = queue.Dequeue();
            if (result.ContainsKey(type.Name))
            {
                continue;
            }

            JsonTypeInfo info = SaveJsonContext.Default.GetTypeInfo(type)
                ?? throw new InvalidOperationException($"No JSON metadata for {type.Name}.");
            result.Add(type.Name, info);
            foreach (JsonPropertyInfo property in info.Properties)
            {
                Type propertyType = property.PropertyType;
                if (propertyType.IsGenericType && propertyType.GetGenericTypeDefinition() == typeof(IReadOnlyList<>))
                {
                    propertyType = propertyType.GetGenericArguments()[0];
                }

                if (propertyType.Namespace == typeof(SaveHeader).Namespace)
                {
                    queue.Enqueue(propertyType);
                }
            }

            foreach (JsonDerivedType derived in info.PolymorphismOptions?.DerivedTypes ?? [])
            {
                queue.Enqueue(derived.DerivedType);
            }
        }

        return result;
    }

    private static string Name(Type type) => type.IsGenericType
        ? $"{type.Name[..type.Name.IndexOf('`', StringComparison.Ordinal)]}<{string.Join(",", type.GetGenericArguments().Select(Name))}>"
        : type.Name;

    private sealed record UnknownCommand : ISimCommand
    {
        public string Kind => "unknown";

        public void Execute(Simulation sim)
        {
        }

        public void WriteState(Core.Determinism.StateWriter writer)
        {
        }
    }
}
