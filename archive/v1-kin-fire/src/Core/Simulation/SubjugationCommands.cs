using Core.Determinism;
using Core.Factions;
using Core.Raids;

namespace Core.Sim;

/// <summary>
/// Wave 6: the player releases the taken settlement <paramref name="Settlement"/> (<see cref="TakeRules.Release"/>; step 4, wave 4.13: a camp
/// taken, «subjugated» before): it is free again and pays no more; the relation stays as it is.
/// </summary>
/// <param name="Settlement">Settlement number (a taken one).</param>
public sealed record ReleaseCampCommand(int Settlement) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "release_camp";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        TakeRules.Release(sim, Settlement);
    }

    /// <summary>Writes the settlement.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteInt32(Settlement);
    }
}

/// <summary>
/// Wave 6 (К18), step 3b wave 3б.6 (A2-20, A2-21): the player's order about captive <paramref name="Captive"/> — one command for all of them
/// (the game's commands stay at 59): set it free (<see cref="CaptiveRules.Release"/>), hand it back for a ransom (<see cref="CaptiveRules.Ransom"/>),
/// ask it by intimidation, a bribe or food (<see cref="Interrogation.Ask"/>), or set it free with a scout behind it (<see cref="CaptiveFollow.Release"/>);
/// step 4, wave 4.18 (A3-30): or make it a master who teaches a technology (<see cref="CaptiveRules.Apprentice"/>).
/// </summary>
/// <param name="Captive">Captive number (one the player holds).</param>
/// <param name="Order">What to do with it.</param>
public sealed record CaptiveOrderCommand(int Captive, CaptiveOrder Order) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "captive_order";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        switch (Order)
        {
            case CaptiveOrder.Release:
                CaptiveRules.Release(sim, Captive);
                break;
            case CaptiveOrder.Ransom:
                CaptiveRules.Ransom(sim, Captive);
                break;
            case CaptiveOrder.Intimidate or CaptiveOrder.Bribe or CaptiveOrder.Feed:
                Interrogation.Ask(sim, Captive, CaptiveOrderNames.WayOf(Order));
                break;
            case CaptiveOrder.ReleaseFollow:
                CaptiveFollow.Release(sim, Captive);
                break;
            case CaptiveOrder.Apprentice:
                CaptiveRules.Apprentice(sim, Captive); // step 4, wave 4.18 (A3-30): a captive master teaches a technology
                break;
            default:
                CaptiveRules.Refuse(sim, Captive, CaptiveRules.UnknownOrder);
                break;
        }
    }

    /// <summary>Writes the captive's number and the order as one byte.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteInt32(Captive);
        writer.WriteByte((byte)Order);
    }
}
