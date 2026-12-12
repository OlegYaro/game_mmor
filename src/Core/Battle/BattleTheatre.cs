using Core.Determinism;

namespace Core.Battle;

/// <summary>
/// The phase of a battle theatre (iteration 2, Б21, 03_combat_design §17.2). A defence goes threat → deployment → fight → result; an
/// assault goes approaches → storm → withdrawal (and back) → result. Saved by name; append only.
/// </summary>
public enum BattlePhase : byte
{
    /// <summary>Defence: the messenger's letter came; the city works, the guards stand at the alarm's posts.</summary>
    Threat = 0,

    /// <summary>Defence: <c>battle.json deployLeadTicks</c> before the raid arrives (or by <c>battle_prepare</c>): the villagers take shelter.</summary>
    Deploy = 1,

    /// <summary>Defence: the first raider is on the map.</summary>
    Fight = 2,

    /// <summary>Both: the battle is over and its <see cref="BattleResult"/> applied; the theatre leaves in the next tick.</summary>
    Result = 3,

    /// <summary>Assault: the campaign stands in its field camp before the target.</summary>
    Approach = 4,

    /// <summary>Assault: the storm («Штурм!»).</summary>
    Assault = 5,

    /// <summary>Assault: the campaign withdraws (the horn, the player's «Отступить» or the losses).</summary>
    Withdraw = 6,
}

/// <summary>
/// How big a city's defence is (step 4, wave 4.3, CUT-20, Р15): a small raid (<c>battle.json smallRaidMaxFighters</c> fighters at most, no
/// siege engine) keeps the city open — the game does not switch to the battle mode unless the player asks «К бою»; Core keeps its theatre all
/// the same (the losses, the loot, the result). Saved by name; append only.
/// </summary>
public enum BattleScale : byte
{
    /// <summary>A full battle: the mode opens with the deployment (every assault, every raid above the line or with an engine).</summary>
    Full = 0,

    /// <summary>A small raid on the city: the theatre lives in Core, the city stays open.</summary>
    Small = 1,
}

/// <summary>
/// What the theatre knows of the party it follows (a raid on the city or the player's campaign), refreshed from the faction table in
/// every tick of the <c>battle</c> system while the record lives: the result is built from it once the record is gone (a beaten raid
/// leaves the table). Values, saved with the theatre.
/// </summary>
/// <param name="Source">The settlement the party came from (the raid's camp; the player's campaign: <see cref="BattleSetup.None"/>).</param>
/// <param name="InitialCount">Fighters that entered the map.</param>
/// <param name="Fallen">Its fighters killed on the map.</param>
/// <param name="SoldiersLost">Soldiers of the player it killed.</param>
/// <param name="ResidentsLost">Residents of the player it killed.</param>
/// <param name="StacksTaken">Loads its raiders carried off the map (one per thief that carried goods off).</param>
/// <param name="Survivors">Fighters that left the map alive (the raid's survivors walking home).</param>
/// <param name="Outcome">The campaign's outcome (<see cref="Factions.CampaignOutcome"/>, as its value), 0 while it goes on or for a raid.</param>
public readonly record struct BattlePartyView(int Source, int InitialCount, int Fallen, int SoldiersLost, int ResidentsLost, int StacksTaken, int Survivors,
    byte Outcome) : IStateHashable
{
    /// <summary>The view of a party not seen yet.</summary>
    public static BattlePartyView None { get; } = new(BattleSetup.None, 0, 0, 0, 0, 0, 0, 0);

    /// <summary>Writes every field in declaration order.</summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteInt32(Source);
        writer.WriteInt32(InitialCount);
        writer.WriteInt32(Fallen);
        writer.WriteInt32(SoldiersLost);
        writer.WriteInt32(ResidentsLost);
        writer.WriteInt32(StacksTaken);
        writer.WriteInt32(Survivors);
        writer.WriteByte(Outcome);
    }
}

/// <summary>
/// A battle theatre (iteration 2, Б21, owner's decision 05.11.2026 OD-E01, 03_combat_design §17.2 and §17.9, ADR 0038): the record of
/// one battle on the same map and tick as the city — its <see cref="Setup"/> (bounds, sides, fortifications, starting numbers), its
/// <see cref="Phase"/> and the <see cref="Ledger"/> of what happened. The raid and the campaign that already exist open it
/// (<see cref="BattleRules.OpenDefense"/>, <see cref="BattleRules.OpenAssault"/>) and the <c>battle</c> system moves it through its
/// phases and closes it. It holds references and numbers, never a copy of the world. <see cref="BattleRules"/> changes it.
/// </summary>
public sealed class BattleTheatre : IStateHashable
{
    internal BattleTheatre(BattleSetup setup, BattlePhase phase, long phaseTick, IReadOnlyList<int> fortificationHp)
    {
        ArgumentNullException.ThrowIfNull(setup);
        ArgumentNullException.ThrowIfNull(fortificationHp);
        Setup = setup;
        Phase = phase;
        PhaseTick = phaseTick;
        FortificationHp = fortificationHp;
    }

    /// <summary>The theatre's id (<see cref="BattleSetup.Id"/>).</summary>
    public int Id => Setup.Id;

    /// <summary>Defence or assault.</summary>
    public BattleKind Kind => Setup.Kind;

    /// <summary>The phase.</summary>
    public BattlePhase Phase { get; internal set; }

    /// <summary>Tick the phase began.</summary>
    public long PhaseTick { get; internal set; }

    /// <summary>The description of the battle at its start.</summary>
    public BattleSetup Setup { get; }

    /// <summary>What happened, line by line.</summary>
    public BattleLedger Ledger { get; } = new();

    /// <summary>The health of each of <see cref="BattleSetup.Fortifications"/> when the theatre opened, in the same order.</summary>
    public IReadOnlyList<int> FortificationHp { get; }

    /// <summary>
    /// Tick the fighting began (a defence: its <see cref="BattlePhase.Fight"/>; an assault: its first <see cref="BattlePhase.Assault"/>);
    /// -1 before. The theatre closes by <see cref="BattleOutcome.TimeOut"/> twice <c>raids.json maxSiegeTicks</c> after it.
    /// </summary>
    public long FightTick { get; internal set; } = -1;

    /// <summary>What the theatre last saw of its party.</summary>
    public BattlePartyView Party { get; internal set; } = BattlePartyView.None;

    /// <summary>How it ended, once in <see cref="BattlePhase.Result"/>.</summary>
    public BattleOutcome? Outcome { get; internal set; }

    /// <summary>The result, built at the close (not saved: <see cref="BattleRules.ResultOf"/> rebuilds it after a load).</summary>
    public BattleResult? Result { get; internal set; }

    /// <summary>True until the result.</summary>
    public bool IsOpen => Phase != BattlePhase.Result;

    /// <summary>
    /// Iteration 2 (Б23): true while the player's side of the battle is given to its commander («Доверить командиру»,
    /// <see cref="BattleDelegation"/>).
    /// </summary>
    public bool Delegated { get; internal set; }

    /// <summary>Marks the delegation in the hash; written only while <see cref="Delegated"/>, so a theatre never given away hashes as before.</summary>
    public const int DelegatedHashMarker = -383;

    /// <summary>
    /// Step 4, wave 4.3 (CUT-20): how big the battle is, set once when the theatre opens (<see cref="BattleRules.OpenDefense"/>); an assault and
    /// every theatre before the wave are <see cref="BattleScale.Full"/>.
    /// </summary>
    public BattleScale Scale { get; internal set; }

    /// <summary>Marks a small raid in the hash; written with the scale only when it is not <see cref="BattleScale.Full"/>.</summary>
    public const int ScaleHashMarker = -384;

    /// <summary>
    /// Writes the setup's numbers and lists, the phase with its tick, the fortifications' health, the fight's tick, the party's view, the
    /// outcome (255 for none) and the ledger; then, only while <see cref="Delegated"/>, <see cref="DelegatedHashMarker"/>; then, only for a scale
    /// other than <see cref="BattleScale.Full"/>, <see cref="ScaleHashMarker"/> and the scale.
    /// </summary>
    public void WriteState(StateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        WriteSetup(writer, Setup);
        writer.WriteByte((byte)Phase);
        writer.WriteInt64(PhaseTick);
        writer.WriteInt32(FortificationHp.Count);
        foreach (int hp in FortificationHp)
        {
            writer.WriteInt32(hp);
        }

        writer.WriteInt64(FightTick);
        Party.WriteState(writer);
        writer.WriteByte(Outcome is { } outcome ? (byte)outcome : byte.MaxValue);
        Ledger.WriteState(writer);
        if (Delegated)
        {
            writer.WriteInt32(DelegatedHashMarker);
        }

        if (Scale != BattleScale.Full)
        {
            writer.WriteInt32(ScaleHashMarker);
            writer.WriteByte((byte)Scale);
        }
    }

    private static void WriteSetup(StateWriter writer, BattleSetup s)
    {
        writer.WriteInt32(s.Id);
        writer.WriteByte((byte)s.Kind);
        writer.WriteInt64(s.StartTick);
        writer.WriteInt32(s.CenterTile);
        writer.WriteInt32(s.HalfWidth);
        writer.WriteInt32(s.HalfHeight);
        writer.WriteInt32(s.EntryTile);
        writer.WriteInt32(s.AttackerFaction);
        writer.WriteInt32(s.DefenderFaction);
        writer.WriteInt32(s.Settlement);
        writer.WriteInt32(s.Party);
        WriteInts(writer, s.AttackerSquads);
        WriteInts(writer, s.DefenderSquads);
        writer.WriteInt32(s.Fortifications.Count);
        foreach (Entities.EntityId f in s.Fortifications)
        {
            f.WriteState(writer);
        }

        writer.WriteInt32(s.Engines.Count);
        foreach (Entities.EntityId e in s.Engines)
        {
            e.WriteState(writer);
        }

        writer.WriteInt32(s.MilitiaCap);
        writer.WriteInt32(s.AttackerPower);
        writer.WriteInt32(s.DefenderPower);
        writer.WriteInt32(s.AttackerIntelAge);
        writer.WriteInt32(s.DefenderIntelAge);
    }

    private static void WriteInts(StateWriter writer, IReadOnlyList<int> values)
    {
        writer.WriteInt32(values.Count);
        foreach (int value in values)
        {
            writer.WriteInt32(value);
        }
    }
}
