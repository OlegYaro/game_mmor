using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Heroes;

namespace Core.Battle;

/// <summary>
/// The only way battle code touches the city's economy and residents (iteration 2, Б21, contract of step 3a-0, 03_combat_design
/// §17.4 and §17.9, ADR 0038). The battle modules (<c>Core.Battle</c>, <c>Core.Combat</c>, <c>Core.Siege</c> and the raid tactics)
/// call this port instead of the storages, the jobs and the residents' records (checked by <c>BattleBoundaryTests</c>). Every call
/// changes the world at once (a stolen stack leaves the storage at the moment of the theft) and writes a line in the theatre's
/// ledger, from which the <see cref="BattleResult"/> is built. The implementation lives in <c>Core/Economy</c> and
/// <c>Core/Residents</c> (step 3a-6); a battle arena of the tests implements it with an empty storage. Deterministic: no call
/// draws on a random stream that the city's own systems use, and results come in entity order.
/// </summary>
public interface IBattleCity
{
    /// <summary>
    /// <paramref name="raider"/> takes the most valuable stack (ADR 0022, <c>raids.json goods</c>) out of <paramref name="storage"/>.
    /// </summary>
    /// <param name="raider">The raider that takes it (it carries the stack).</param>
    /// <param name="storage">The storage it stands at.</param>
    /// <param name="taken">The stack taken, or <c>default</c> when nothing was.</param>
    /// <returns>True when a stack was taken.</returns>
    bool TryTakeLoot(EntityId raider, EntityId storage, out ItemSlot taken);

    /// <summary>A killed thief's stack goes back into <paramref name="storage"/> (as much as fits; the rest is lost).</summary>
    /// <param name="storage">The storage nearest to where the thief fell.</param>
    /// <param name="stack">The stack the thief carried.</param>
    void ReturnLoot(EntityId storage, ItemSlot stack);

    /// <summary>
    /// <paramref name="raider"/> carries off up to <paramref name="wanted"/> gold of the treasury (<c>raids.json treasuryLoot</c>).
    /// </summary>
    /// <returns>The gold taken (0 when the treasury is empty).</returns>
    int TakeGold(EntityId raider, int wanted);

    /// <summary>Takes up to <paramref name="wanted"/> of <paramref name="item"/> out of the main storages as ammunition (arrows, the cauldron's wood, a ladder's wood).</summary>
    /// <returns>How many were taken (0 when there are none).</returns>
    int TakeAmmo(DefId item, int wanted);

    /// <summary>Takes up to <paramref name="wanted"/> of <paramref name="item"/> out of the main storages as a campaign's supplies (food for the march).</summary>
    /// <returns>How many were taken.</returns>
    int TakeSupplies(DefId item, int wanted);

    /// <summary>Sends the villagers to the shelters (<paramref name="sheltered"/> true, from the deployment on) or back to their work.</summary>
    void Shelter(bool sheltered);

    /// <summary>Calls up to <paramref name="count"/> villagers to the militia (ADR 0023: by the order of professions); their workplaces are kept.</summary>
    /// <returns>The villagers called, in the order they were picked.</returns>
    IReadOnlyList<EntityId> DraftMilitia(int count);

    /// <summary>Sends militia members back, each to its own workplace (the wounded home to heal).</summary>
    void ReleaseMilitia(IReadOnlyList<EntityId> members);

    /// <summary>Takes <paramref name="amount"/> health from <paramref name="building"/> (a gate, a wall, a tower, a hut of a camp).</summary>
    /// <param name="building">The building struck.</param>
    /// <param name="amount">Health taken (at least 1).</param>
    /// <param name="cause">What struck it.</param>
    void DamageBuilding(EntityId building, int amount, HitKind cause);
}
