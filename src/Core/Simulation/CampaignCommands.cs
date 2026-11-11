using Core.Combat;
using Core.Determinism;
using Core.Entities;
using Core.Raids;

namespace Core.Sim;

/// <summary>
/// Wave 5b-2 (06_siege_research §3, 07_critic_siege С21 «поход одним действием»): the campaign on faction settlement
/// <paramref name="Settlement"/> to <paramref name="Mode"/> with <paramref name="Units"/> — the selection, or with none the soldiers of
/// the barracks and the engines (<see cref="CampaignRules.Start"/>).
/// </summary>
/// <param name="Settlement">Settlement number (an explored camp).</param>
/// <param name="Mode"><c>plunder</c>, <c>destroy</c> or <c>subjugate</c> (wave 6).</param>
/// <param name="Units">The fighters that go (empty: the default ones), at most <see cref="Content.CombatBalanceDef.MaxCommandUnits"/>.</param>
/// <param name="Militia">
/// Iteration 2 (Б11): how many villagers go too as the militia («+4 ополченца», <see cref="CampaignRules.MilitiaFor"/>: fewer when fewer may); 0: none.
/// </param>
public sealed record CampaignSetCommand(int Settlement, string Mode, UnitSelection Units, int Militia = 0) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "campaign_set";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        CampaignRules.Start(sim, Settlement, Mode, Units, Militia);
    }

    /// <summary>Writes the settlement, the mode, the fighters, then the militia when there is one (a command without it hashes as before).</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteInt32(Settlement);
        writer.WriteString(Mode);
        Units.WriteState(writer);
        if (Militia != 0)
        {
            writer.WriteInt32(Militia);
        }
    }
}

/// <summary>
/// Wave 5b-2: an order to the campaign (<see cref="CampaignRules.Order"/>): <c>assault</c> («Штурм!»), <c>camp</c> (back to the
/// field camp, or with <paramref name="Tile"/> the camp moves there), <c>withdraw</c> (the horn).
/// </summary>
/// <param name="Order">One of <see cref="CampaignRules.Orders"/>.</param>
/// <param name="Tile">A tile index for <c>camp</c> (where the camp moves); -1 otherwise.</param>
public sealed record CampaignOrderCommand(string Order, int Tile = -1) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "campaign_order";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        CampaignRules.Order(sim, Order, Tile);
    }

    /// <summary>Writes the order, then the tile.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteString(Order);
        writer.WriteInt32(Tile);
    }
}

/// <summary>
/// Wave 5b-2 (07_critic_siege С13, С26: «разорить хижину», no fire): the <paramref name="Units"/> raze the hut
/// <paramref name="Building"/> of a hostile camp (<see cref="CommandOrders.Raze"/>, <see cref="RazeRules"/>).
/// </summary>
/// <param name="Units">The fighters, at most <see cref="Content.CombatBalanceDef.MaxCommandUnits"/>.</param>
/// <param name="Building">A hut of a hostile camp (<see cref="Content.CampaignBalanceDef.RazeBuildings"/>).</param>
public sealed record CommandRazeCommand(UnitSelection Units, EntityId Building) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "command_raze";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        CommandOrders.Raze(sim, Units, Building);
    }

    /// <summary>Writes the fighters, then the building.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        Units.WriteState(writer);
        Building.WriteState(writer);
    }
}
