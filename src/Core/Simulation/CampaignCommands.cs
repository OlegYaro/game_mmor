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
/// <param name="Mode">
/// <c>plunder</c> («Разорить»; a plundered camp still recovering is burnt) or <c>take</c> («Взять») — step 4, wave 4.13 (A3-21); with
/// <paramref name="HeroRaid"/> also <c>none</c>, which calls the hero's raid off.
/// </param>
/// <param name="Units">The fighters that go (empty: the default ones), at most <see cref="Content.CombatBalanceDef.MaxCommandUnits"/>.</param>
/// <param name="Militia">
/// Iteration 2 (Б11): how many villagers go too as the militia («+4 ополченца», <see cref="CampaignRules.MilitiaFor"/>: fewer when fewer may); 0: none.
/// </param>
/// <param name="Wagon">
/// Step 4, wave 4.10 (A3-19): the size of the wagon train (<see cref="WagonRules"/>); <see cref="WagonSize.None"/>: none, the campaign of before
/// (<c>supplyDays</c> of food, no siege stock).
/// </param>
/// <param name="HeroRaid">
/// Step 4, wave 4.13 (the former <c>set_raid_mode</c>, merged here; the game's commands 54 → 53): the hero's own raid instead of a campaign — the
/// hero and the fighters that follow him set out for the camp at once (<see cref="PlayerRaidRules.SetMode"/>; <paramref name="Units"/>,
/// <paramref name="Militia"/> and <paramref name="Wagon"/> are not used). The same command on the same camp changes its aim; <c>none</c> calls it off.
/// </param>
public sealed record CampaignSetCommand(int Settlement, string Mode, UnitSelection Units, int Militia = 0, WagonSize Wagon = WagonSize.None, bool HeroRaid = false) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "campaign_set";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <summary>The hero's raid on <paramref name="settlement"/> with <paramref name="mode"/> (<see cref="HeroRaid"/>).</summary>
    public static CampaignSetCommand Raid(int settlement, string mode) => new(settlement, mode, default, HeroRaid: true);

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (HeroRaid)
        {
            PlayerRaidRules.SetMode(sim, Settlement, Mode);
            return;
        }

        CampaignRules.Start(sim, Settlement, Mode, Units, Militia, Wagon);
    }

    /// <summary>
    /// Writes the settlement, the mode, the fighters, then the militia when there is one, a train or the hero's raid, then the train's size when
    /// there is one or the hero's raid, then the hero's raid's mark (a command without them hashes as before).
    /// </summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteInt32(Settlement);
        writer.WriteString(Mode);
        Units.WriteState(writer);
        if (Militia != 0 || Wagon != WagonSize.None || HeroRaid)
        {
            writer.WriteInt32(Militia);
        }

        if (Wagon != WagonSize.None || HeroRaid)
        {
            writer.WriteByte((byte)Wagon);
        }

        if (HeroRaid)
        {
            writer.WriteBool(true);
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
