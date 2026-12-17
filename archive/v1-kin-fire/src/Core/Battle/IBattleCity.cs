using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Heroes;

namespace Core.Battle;

/// <summary>
/// The only way battle code touches the city's economy and residents (iteration 2, Б21, contract of step 3a-0, 03_combat_design
/// §17.4 and §17.9, ADR 0038). The battle modules (<c>Core.Battle</c>, <c>Core.Combat</c>, <c>Core.Siege</c> and the raid tactics)
/// call this port instead of the storages, the jobs and the residents' records (checked by <c>BattleBoundaryTests</c>). Every call
/// changes the world at once (a stolen load leaves the storage at the moment of the theft) and writes a line in the theatre's
/// ledger, from which the <see cref="BattleResult"/> is built. The implementation lives in <c>Core/Economy</c> and
/// <c>Core/Residents</c> (step 3a-6); a battle arena of the tests implements it with an empty storage. Deterministic: no call
/// draws on a random stream that the city's own systems use, and results come in entity order.
/// </summary>
public interface IBattleCity
{
    /// <summary>
    /// <paramref name="raider"/> takes the most valuable load (ADR 0022, <c>raids.json goods</c>; step 2 wave 2.3г: at most
    /// <c>raids.json lootPerFighter</c> items of the good whose load is worth the most) out of <paramref name="storage"/>.
    /// </summary>
    /// <param name="raider">The raider that takes it (it carries the load).</param>
    /// <param name="storage">The storage it stands at.</param>
    /// <param name="taken">The load taken, or <c>default</c> when nothing was.</param>
    /// <returns>True when a load was taken.</returns>
    bool TryTakeLoot(EntityId raider, EntityId storage, out ItemSlot taken);

    /// <summary>
    /// A killed thief's load goes back into the city (step 3a-6: gold into the treasury, goods into the main storages as far as they
    /// have room; what finds no room is lost).
    /// </summary>
    /// <param name="storage">The storage nearest to where the thief fell, or <see cref="EntityId.None"/> (the ledger names it).</param>
    /// <param name="stack">The stack the thief carried.</param>
    /// <returns>How many came back (step 3a-6: the event of the returned loot tells it).</returns>
    int ReturnLoot(EntityId storage, ItemSlot stack);

    /// <summary>
    /// A camp's plunder brought home (step 3a-6, <c>PlunderRules</c>): the goods into the storages, what finds no room into the chief's
    /// backpack, the rest lost; booked as found.
    /// </summary>
    /// <returns>How many arrived.</returns>
    int Deliver(DefId item, int count);

    /// <summary>A camp's treasury brought home (step 3a-6, <c>PlunderRules</c>): into the city's treasury, booked as found.</summary>
    /// <returns>The gold that arrived.</returns>
    int DeliverGold(int gold);

    /// <summary>
    /// <paramref name="raider"/> carries off up to <paramref name="wanted"/> gold of the treasury (<c>raids.json treasuryLoot</c>).
    /// </summary>
    /// <returns>The gold taken (0 when the treasury is empty).</returns>
    int TakeGold(EntityId raider, int wanted);

    /// <summary>Takes up to <paramref name="wanted"/> of <paramref name="item"/> out of the main storages as a campaign's supplies (food for the march).</summary>
    /// <returns>How many were taken.</returns>
    int TakeSupplies(DefId item, int wanted);

    /// <summary>A campaign's supplies carried home go back into the storages (step 3a-6); what finds no room is lost.</summary>
    /// <returns>How many were stored.</returns>
    int ReturnSupplies(DefId item, int count);

    /// <summary>
    /// Sends the villagers to the shelters (<paramref name="sheltered"/> true, from the deployment on) or back to their work. Step 3a-6:
    /// the alarm calls it in every tick it lasts (a villager walking to its shelter is inside once it stands still); only a change
    /// writes a line in the ledger.
    /// </summary>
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

    /// <summary>The name of resident <paramref name="entity"/> for the result and the chronicle (step 3a-6), or empty for a nameless fighter.</summary>
    string NameOf(EntityId entity);

    /// <summary>
    /// A read, no ledger line (step 3a-4): true when <paramref name="entity"/> is one of the city's residents, whom the job board moves while
    /// no order of the fight holds it (the fight steps no resident at its work aside, it keeps its job board off them while they fight).
    /// </summary>
    bool IsResident(EntityId entity);

    /// <summary>
    /// A read, no ledger line (step 3a-4): true when resident <paramref name="entity"/> is called to arms (drafted into the militia, everyone
    /// to arms, a soldier on its alarm post): a villager in that state takes a tile in the fight and counts as a defender at a front.
    /// </summary>
    bool IsCalledToArms(EntityId entity);

    /// <summary>
    /// A read, no ledger line (step 3b, wave 3б.11, A2-19): true when resident <paramref name="entity"/> is off the map (with the hero's travel, or
    /// carried off by a raid): no defender, no militiaman, nobody the alarm walks to a shelter.
    /// </summary>
    bool IsAway(EntityId entity);

    /// <summary>
    /// A read, no ledger line (step 3b-1, Б7): the barracks resident <paramref name="entity"/> serves in, or <see cref="EntityId.None"/> (no
    /// resident, no barracks): the squads form by barracks («казарма = отряд») and a broken squad of the player flees to its barracks.
    /// </summary>
    EntityId HomeBarracksOf(EntityId entity);

    /// <summary>
    /// A read, no ledger line (step 2 wave 2.4a, CUT-15 «одна мораль»): true when resident <paramref name="entity"/> is a paid soldier of
    /// the city (not a villager of the militia) and the army is in debt (unpaid wages or no food): a squad it leads begins a fight with
    /// <see cref="MoraleDef.DebtStartPenalty"/> less than its start morale.
    /// </summary>
    bool IsSoldierInDebt(EntityId entity);

    /// <summary>
    /// A read, no ledger line (step 3b wave 3б.7, A2-26): true when <paramref name="building"/> is a storage of the city in use (built, not
    /// torn down): the thieves and the foray of the ladder of threats go for one.
    /// </summary>
    bool IsStorage(EntityId building);

    /// <summary>
    /// A read, no ledger line (step 3b wave 3б.7, A2-26): true when <paramref name="building"/> is an active field of the player's city: with
    /// nothing in a storage to take, the thieves of the ladder of threats go for the nearest one.
    /// </summary>
    bool IsField(EntityId building);
}
