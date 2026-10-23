using Core.Combat;
using Core.Determinism;
using Core.Entities;

namespace Core.Sim;

/// <summary>
/// Developer console: <paramref name="Entity"/> loses all its health by the common rules (NFR-07; slice C2,
/// <see cref="CombatRules.DevKill"/>): a resident dies for good, an enemy is removed, the hero goes down.
/// </summary>
/// <param name="Entity">The fighter.</param>
public sealed record DevKillCommand(EntityId Entity) : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = "dev_kill";

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        CombatRules.DevKill(sim, Entity);
    }

    /// <summary>Writes the entity.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        Entity.WriteState(writer);
    }
}
