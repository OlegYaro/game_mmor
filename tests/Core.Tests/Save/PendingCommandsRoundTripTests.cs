using Core.Entities;
using Core.Sim;
using Core.Save;
using Core.Tests.Travel;

namespace Core.Tests.Save;

/// <summary>
/// Every command of the M4/M5 families waits in the queue of a save and comes back the same (FR-SAVE-02, test audit 30.10.2026):
/// the command DTO mapping and the command's own <c>WriteState</c> (the commands hash) were reached only for a few of them.
/// </summary>
[Collection(Buildings.BuildingTestWorld.Collection)]
public sealed class PendingCommandsRoundTripTests
{
    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    public void EveryTradeSquadWorkDefenceAndTravelCommandSurvivesASaveWhileWaiting()
    {
        (Simulation sim, EntityId farmer, EntityId guard) = TravelTestWorld.NewTown();
        EntityId hero = sim.World!.HeroEntity;
        var units = new UnitSelection([guard]);
        ISimCommand[] commands =
        [
            new TradeBuyCommand("wood", 3), new TradeSellCommand("wood", 2), new HireSpecialistCommand("farmer"), new PoachCommand("guard"), new DevCaravanCommand(),
            new TravelCommand(5, 6, new UnitSelection([farmer, guard])), new TravelCancelCommand(),
            new CommandStationCommand(units, hero), new SetSquadCommand(2, units), new ClearSquadCommand(2),
            new SetGarrisonCommand(hero, 2, true), new RecruitSoldierCommand(hero, farmer, "guard"), new DevTestRaidCommand(3, "east", true), new DevTestRaidCommand(5, "n", true, string.Empty, 2), new CallToArmsCommand(true),
            new SetWorkPriorityCommand(farmer, "chop", 2), new SetProfessionCommand(farmer, "guard"), new SetStorageFilterCommand(hero, 3),
            new SetWorkshopOrderCommand(hero, 4), new SetWorkshopRecipeCommand(hero, "plank"), new SetStockLimitCommand("wood", 0), new SetWantCommand("farmer", 3), new AssignResidentCommand(hero, farmer),
            new DepositHeroItemsCommand(hero), new AssignWorkerCommand(hero, -1),
        ];
        foreach (ISimCommand command in commands)
        {
            sim.Enqueue(command);
        }

        SaveLoadResult loaded = SaveGame.Read(SaveGame.ToBytes(sim), sim.Content);

        Assert.True(loaded.Succeeded, loaded.Error?.Message);
        Simulation copy = loaded.Simulation!;
        Assert.Equal(sim.PendingCommands.Select(p => p.Command.Kind), copy.PendingCommands.Select(p => p.Command.Kind));
        Assert.Equal(commands.Length, copy.PendingCommands.Count);
        Assert.Null(sim.ComputeHashes().FindFirstMismatch(copy.ComputeHashes()));
        Assert.Equal(SaveGame.ToBytes(sim), SaveGame.ToBytes(copy));
    }
}
