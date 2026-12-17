using Core.Entities;

namespace Core.Residents;

/// <summary>What happened to a resident (<see cref="ResidentEvent"/>). Append only.</summary>
public enum ResidentEventKind : byte
{
    /// <summary>A newcomer appeared at the edge of the settlement's world (a site of good people or the map edge) and walks in.</summary>
    Arrived = 0,

    /// <summary>A resident was created next to the center by a command (developer console, specialists).</summary>
    Spawned = 1,

    /// <summary>The resident's house was demolished and no other house had a free place: it is homeless now.</summary>
    Evicted = 2,

    /// <summary>A homeless resident (or one whose house was demolished) moved into a house with a free place.</summary>
    Housed = 3,

    /// <summary>
    /// The settlement went hungry too long (A5): the resident gave up its home and job and walks away (state
    /// <see cref="ResidentState.Leaving"/>).
    /// </summary>
    LeftHungry = 4,

    /// <summary>A leaving resident reached the edge of the settlement's world and is gone.</summary>
    Left = 5,

    /// <summary>The resident was killed in a fight (M4, slice C2): death is final, its home, job and assignment are free.</summary>
    Killed = 6,

    /// <summary>
    /// The resident changed its trade (wave 1b): <see cref="ResidentEvent.FormerProfession"/> is the old one,
    /// <see cref="ResidentEvent.Change"/> says why ("Farmer Eilin is a stonemason now, as you wanted").
    /// </summary>
    ProfessionChanged = 7,

    /// <summary>
    /// Step 4, wave 4.5 (A3-22): a recruit of the levy came out of its barracks as a serviceman (<see cref="Army.LevyRules"/>): a soldier who is
    /// no resident of the town.
    /// </summary>
    Levied = 8,

    /// <summary>
    /// Step 4, wave 4.5 (Р1): a soldier was disbanded (<see cref="Combat.UnitOrder.Disband"/>): a serviceman went back into the levy's pool, a
    /// resident back to work (<see cref="ResidentEvent.Profession"/> is the trade it took again).
    /// </summary>
    Disbanded = 9,

    /// <summary>
    /// Step 4, wave 4.17 (A3-29, <see cref="Army.WoundedRules"/>): the fighter fell in a battle and was carried off wounded: its entity left the
    /// field like a fallen one (<see cref="ResidentEvent.Resident"/> is no longer alive), the wounded keep its place until it rises again.
    /// </summary>
    Wounded = 10,

    /// <summary>Step 4, wave 4.17: a wounded fighter rose again (a new entity, the same person) and goes back to its barracks or its work.</summary>
    Recovered = 11,

    /// <summary>Step 4, wave 4.17: a wounded fighter lying at home died of its wounds (<see cref="ResidentEvent.Resident"/> is none).</summary>
    DiedOfWounds = 12,
}

/// <summary>Why a resident changed its trade (<see cref="ResidentEventKind.ProfessionChanged"/>, wave 1b). Append only.</summary>
public enum ProfessionChange : byte
{
    /// <summary>No change (every other event kind).</summary>
    None = 0,

    /// <summary>A trade short of its automatic want (<see cref="Wants"/>) took a free laborer.</summary>
    Want = 1,

    /// <summary>"+" at a building took a free laborer (<see cref="Sim.AssignWorkerCommand"/>).</summary>
    Assigned = 2,

    /// <summary>The player picked this resident for a building (<see cref="Sim.AssignResidentCommand"/>).</summary>
    Picked = 3,

    /// <summary>"−" at a building sent it back to the laborers.</summary>
    Released = 4,

    /// <summary>A workshop that had nobody took this free laborer by itself (step 1 of the concept rework, A1-05).</summary>
    Staffed = 5,

    /// <summary>An apprentice learned a specialist's trade in its school building (step 2 wave 2.4б, <see cref="Masters"/>).</summary>
    Learned = 6,

    /// <summary>
    /// Step 3a, wave 3а.6 (UX-09): the steward sent this resident back to the laborers — an idle craftsman of a workshop whose product is at its
    /// hold, or one of a trade whose stock is full and that has more residents than it wants (<see cref="Economy.StewardRules"/>).
    /// </summary>
    Steward = 7,
}

/// <summary>
/// A resident event for the game's event panel ("a newcomer arrived", "lost the home"). Presentation only: not part of
/// the state, not saved, not hashed (like the log); <see cref="Sim.GameWorld.ResidentEvents"/> keeps the latest ones.
/// </summary>
/// <param name="Sequence">Running number (1, 2, ...) since the simulation object was created; the game remembers the last one it showed.</param>
/// <param name="Tick">Tick it happened in.</param>
/// <param name="Kind">What happened.</param>
/// <param name="Resident">The resident.</param>
/// <param name="Name">The resident's first name.</param>
/// <param name="Profession">The resident's profession id.</param>
/// <param name="Home">The resident's home after the event; <see cref="EntityId.None"/> when homeless.</param>
/// <param name="X">Tile column of the resident when it happened.</param>
/// <param name="Y">Tile row of the resident when it happened.</param>
/// <param name="FormerProfession">The profession before a <see cref="ResidentEventKind.ProfessionChanged"/>; empty otherwise.</param>
/// <param name="Change">Why the profession changed; <see cref="ProfessionChange.None"/> for the other kinds.</param>
public sealed record ResidentEvent(
    long Sequence,
    long Tick,
    ResidentEventKind Kind,
    EntityId Resident,
    string Name,
    string Profession,
    EntityId Home,
    int X,
    int Y,
    string FormerProfession = "",
    ProfessionChange Change = ProfessionChange.None);
