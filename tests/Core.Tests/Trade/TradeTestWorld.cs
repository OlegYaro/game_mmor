using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Sim;
using Core.Tests.Jobs;
using Core.Tests.War;
using Core.Trade;

namespace Core.Tests.Trade;

/// <summary>
/// Helpers for the trade tests (M5 slice C2): the small quiet settlement of the job tests (64², campfire and storage, nobody
/// arrives on their own) with a human village put into the faction table by hand in the far corner (the small map has no
/// generated site), gold in the storage, and a caravan made to stand at the storage at once.
/// </summary>
internal static class TradeTestWorld
{
    /// <summary>The humans' faction.</summary>
    public static byte Human => RaidTestWorld.Human;

    /// <summary>The trade data.</summary>
    public static TradeBalanceDef TradeData => Jobs.JobTestWorld.Quiet.Trade;

    /// <summary>
    /// A quiet settlement with <paramref name="gold"/> gold in its storage and a human settlement of <paramref name="level"/>
    /// (0-based) in the far corner; returns the game, the storage and the settlement's number.
    /// </summary>
    public static (Simulation Sim, EntityId Storage, int Village) NewTradeTown(int gold = 500, int level = 0)
    {
        (Simulation sim, EntityId storage) = JobTestWorld.NewSettlement();
        int village = RaidTestWorld.AddCamp(sim, Human, 300, level);
        if (gold > 0)
        {
            JobTestWorld.Fill(sim, storage, "gold", gold);
        }

        return (sim, storage, village);
    }

    /// <summary>A caravan stands at the storage after one tick (<see cref="DevCaravanCommand"/>); returns it.</summary>
    public static CaravanRecord ArriveNow(Simulation sim)
    {
        sim.Enqueue(new DevCaravanCommand());
        sim.Step();
        return Assert.IsType<CaravanRecord>(CaravanRules.Standing(sim.World!));
    }

    /// <summary>Replaces the standing caravan's specialists with <paramref name="professions"/>; returns the caravan.</summary>
    public static CaravanRecord WithSpecialists(Simulation sim, params string[] professions)
    {
        List<CaravanRecord> caravans = sim.World!.Factions.CaravansList;
        caravans[0] = caravans[0] with { Specialists = professions.Select(p => JobTestWorld.Item(sim, p)).ToArray() };
        return caravans[0];
    }

    /// <summary>The standing caravan (fails when none stands).</summary>
    public static CaravanRecord Caravan(Simulation sim) => Assert.IsType<CaravanRecord>(CaravanRules.Standing(sim.World!));

    /// <summary>Gold the player can spend.</summary>
    public static int Gold(Simulation sim) => TradeRules.GoldOf(sim);

    /// <summary>Runs <paramref name="command"/> in the next tick and returns the trade events it made.</summary>
    public static List<TradeEvent> Run(Simulation sim, ISimCommand command)
    {
        long before = sim.World!.LastTradeEventSequence;
        sim.Enqueue(command);
        sim.Step();
        return [.. sim.World.TradeEvents.Where(e => e.Sequence > before)];
    }

    /// <summary>The player's relation with the humans.</summary>
    public static int Relation(Simulation sim) => RelationRules.Get(sim, FactionIds.Player, Human);

    /// <summary>The id of definition <paramref name="id"/>.</summary>
    public static DefId Id(Simulation sim, string id) => JobTestWorld.Item(sim, id);
}
