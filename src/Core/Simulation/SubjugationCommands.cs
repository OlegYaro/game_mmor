using Core.Determinism;
using Core.Factions;
using Core.Raids;

namespace Core.Sim;

/// <summary>
/// Wave 6: the player releases the subjugated settlement <paramref name="Settlement"/> (<see cref="SubjugationRules.Release"/>): it is free
/// again and pays no more tribute; the relation stays as it is.
/// </summary>
/// <param name="Settlement">Settlement number (a subjugated one).</param>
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
        SubjugationRules.Release(sim, Settlement);
    }

    /// <summary>Writes the settlement.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteInt32(Settlement);
    }
}

/// <summary>
/// Wave 6 (К18): the player sets captive <paramref name="Captive"/> free (<see cref="CaptiveRules.Release"/>): it goes home and the relation
/// with its faction grows by the data's reason.
/// </summary>
/// <param name="Captive">Captive number (one the player holds).</param>
public sealed record CaptiveReleaseCommand(int Captive) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "captive_release";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        CaptiveRules.Release(sim, Captive);
    }

    /// <summary>Writes the captive's number.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteInt32(Captive);
    }
}

/// <summary>
/// Wave 6 (К18): the captive's faction ransoms captive <paramref name="Captive"/> (<see cref="CaptiveRules.Ransom"/>): the gold goes from
/// the faction's treasury into the player's, the relation grows a little.
/// </summary>
/// <param name="Captive">Captive number (one the player holds).</param>
public sealed record CaptiveRansomCommand(int Captive) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "captive_ransom";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        CaptiveRules.Ransom(sim, Captive);
    }

    /// <summary>Writes the captive's number.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteInt32(Captive);
    }
}
