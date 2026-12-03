using Core.Content;
using Core.Factions;
using Core.Heroes;
using Core.Raids;
using Core.Sim;

namespace Core.Battle;

/// <summary>
/// What a battle's result changes beyond the battlefield (iteration 2, Б21, 03_combat_design §17.4, ADR 0038): the chief's fame, the
/// relations, the camp's might, the raids' adaptation, the faction table's last raid and the scouts' look at its camp. The only place
/// that writes them for a battle with a theatre. The numbers follow the rules the raid and the campaign used before the theatres:
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item><b>Defence.</b> A raid broken at its retreat line (<c>raids.json retreatAtPermille</c>) brings the chief
/// <c>chief.json fame.raidRepelled</c>; its adaptation steps as <see cref="RaidDecision.Adapt"/> says; the camp gathers might for the
/// stacks carried off and the residents killed once survivors walk home (<c>raids.json campGrowth</c>; a beaten raid brings nothing);
/// the raid becomes <see cref="FactionTable.LastRaid"/> (repelled or retreated, with the fighters that fled); its camp is found on its track
/// (<see cref="Scouting"/>, concept rework step 1), and only with easy scouting the circle of <c>raids.json trackRevealTiles</c> around it is
/// explored at once.</item>
/// <item><b>Assault.</b> A camp taken (<see cref="BattleRules.OnTaken"/>) brings the chief the deed's fame
/// (<c>fame.campPlundered</c>, <c>fame.campDestroyed</c>) and the relation reason with its faction (<c>factions.json plunderReason</c>,
/// <c>destroyReason</c>). The camp's own state (plundered, destroyed, subjugated) and with it the territory it holds stays with
/// <see cref="PlunderRules"/> and <see cref="SubjugationRules"/>, which also pay out the loot.</item>
/// </list>
/// </remarks>
public static class BattleOutcomeRules
{
    private const int Permille = 1000;

    /// <summary>True when the raid seen in <paramref name="party"/> was broken: its fallen reached the retreat line.</summary>
    public static bool Repelled(ContentCatalog content, BattlePartyView party)
    {
        ArgumentNullException.ThrowIfNull(content);
        return party.InitialCount > 0 && (long)party.Fallen * Permille >= (long)party.InitialCount * (Permille - content.Raids.RetreatAtPermille);
    }

    /// <summary>
    /// Applies <paramref name="result"/> of <paramref name="theatre"/> (see the class remarks): fame, relations, might, adaptation,
    /// the last raid and the explored circle around its camp. Called once, at the close (<see cref="BattleRules"/>).
    /// </summary>
    public static void Apply(Simulation sim, BattleTheatre theatre, BattleResult result)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(theatre);
        ArgumentNullException.ThrowIfNull(result);
        if (sim.World is not { } world)
        {
            return;
        }

        if (result.Fame > 0)
        {
            ChiefRules.AddFame(sim, result.Fame, theatre.Kind == BattleKind.Defense ? ChiefDeeds.Raid : TakenLine(theatre)?.Name ?? ChiefDeeds.CampPlundered);
        }

        foreach (RelationDelta delta in result.Relations)
        {
            if (sim.Content.TryGetId(delta.Reason, out DefId reason))
            {
                RelationRules.Add(sim, FactionIds.Player, delta.Faction, reason, theatre.Setup.Settlement);
            }
        }

        if (result.Might > 0)
        {
            CampGrowth.Add(sim, world, theatre.Party.Source, result.Might, CampGrowthReason.Raid);
        }

        if (theatre.Kind != BattleKind.Defense)
        {
            return;
        }

        if (result.Adapt != 0)
        {
            List<FactionState> states = world.Factions.StatesList;
            for (int s = 0; s < states.Count; s++)
            {
                if (states[s].Faction == theatre.Setup.AttackerFaction)
                {
                    states[s] = states[s] with { AdaptPermille = states[s].AdaptPermille + result.Adapt };
                }
            }
        }

        // Iteration 2 И4: the raid becomes the last raid (with the fighters that fled, A2-37). Concept rework step 1 (Р5): its camp is found
        // on its track (Scouting); only a party with easy scouting (A2-38) explores it now, as before.
        BattlePartyView party = theatre.Party;
        RaidOutcome outcome = Repelled(sim.Content, party) ? RaidOutcome.Repelled : RaidOutcome.Retreated;
        world.Factions.LastRaid = new LastRaidRecord(party.Source, (byte)theatre.Setup.AttackerFaction, theatre.Setup.EntryTile, result.EndTick, outcome, party.Fallen,
            Math.Max(0, party.Survivors));
        if (Scouting.EasyScouting(sim) && StrategicSettlements.TryGet(world, party.Source, out SettlementRecord source))
        {
            world.Fog.Explore(source.X, source.Y, sim.Content.Raids.TrackRevealTiles);
        }

        // Iteration 2 (Б10): what the raid saw of the town goes home with it (with easy scouting the player learns the camp's garrison too).
        Intel.OnBattleClosed(sim, theatre);
    }

    /// <summary>The fame, the relations, the might and the change of adaptation the result of <paramref name="theatre"/> brings (see the class remarks).</summary>
    internal static (int Fame, IReadOnlyList<RelationDelta> Relations, int Might, int Adapt) Compute(Simulation sim, BattleTheatre theatre, BattleOutcome outcome)
    {
        ContentCatalog content = sim.Content;
        BattlePartyView party = theatre.Party;
        if (theatre.Kind == BattleKind.Defense)
        {
            int fame = outcome == BattleOutcome.Held && Repelled(content, party) ? content.Chief.Fame.RaidRepelled : 0;
            CampGrowthDef growth = content.Raids.CampGrowth;
            long might = party.Survivors > 0 ? ((long)party.StacksTaken * growth.PerStolenStack) + ((long)party.ResidentsLost * growth.PerKilledResident) : 0;
            return (fame, [], (int)Math.Min(int.MaxValue, might), AdaptChange(sim, theatre));
        }

        if (TakenLine(theatre) is not { } taken)
        {
            return (0, [], 0, 0);
        }

        FameDef fames = content.Chief.Fame;
        int deedFame = taken.Name switch
        {
            ChiefDeeds.CampPlundered => fames.CampPlundered,
            ChiefDeeds.CampDestroyed => fames.CampDestroyed,
            _ => 0,
        };
        RelationDelta[] relations = taken.Item.Value > 0 && content.Get(taken.Item) is RelationModifierDef reason
            ? [new RelationDelta(theatre.Setup.DefenderFaction, reason.Delta, reason.Id)]
            : [];
        (int militia, int fighters) = AttackersOf(content, theatre);
        return (MilitiaPrice.Fame(content, deedFame, militia, fighters), relations, 0, 0);
    }

    // Iteration 2 (Б11): the attackers that joined the fight, and the villagers among them (the campaign's militia earns half the fame).
    private static (int Militia, int Fighters) AttackersOf(ContentCatalog content, BattleTheatre theatre)
    {
        content.TryGetId(content.Combat.VillagerUnit, out DefId villager);
        var seen = new HashSet<Entities.EntityId>();
        int militia = 0;
        foreach (BattleLedgerLine line in theatre.Ledger.Lines)
        {
            if (line.Kind == BattleLedgerKind.Joined && line.Side == BattleSide.Attacker && seen.Add(line.Subject))
            {
                militia += line.Item == villager && villager.Value > 0 ? 1 : 0;
            }
        }

        return (militia, seen.Count);
    }

    // The raid's adaptation after this defence, less its adaptation now (RaidDecision.Adapt on what the theatre saw of the raid).
    private static int AdaptChange(Simulation sim, BattleTheatre theatre)
    {
        GameWorld world = sim.World!;
        int faction = theatre.Setup.AttackerFaction;
        int current = FactionState.NoAdaptation;
        foreach (FactionState state in world.Factions.States)
        {
            current = state.Faction == faction ? state.AdaptPermille : current;
        }

        BattlePartyView seen = theatre.Party;
        var party = new PartyRecord(theatre.Setup.Party, (byte)faction, PartyKind.Raid, seen.Source, Buildings.Building.PlayerSettlement, 0, [],
            PartyState.Returning, 0, 0, 0, 0, theatre.Setup.EntryTile, seen.InitialCount, -1, SoldiersLost: seen.SoldiersLost,
            Fallen: seen.Fallen > 0 ? [new PartyUnitCount(default, seen.Fallen)] : null);
        (int adapted, _) = RaidDecision.Adapt(sim.Content, current, party);
        return adapted - current;
    }

    private static BattleLedgerLine? TakenLine(BattleTheatre theatre)
    {
        foreach (BattleLedgerLine line in theatre.Ledger.Lines)
        {
            if (line.Kind == BattleLedgerKind.Taken)
            {
                return line;
            }
        }

        return null;
    }
}
