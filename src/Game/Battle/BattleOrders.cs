using Core.Battle;
using Core.Buildings;
using Core.Combat;
using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Sim;

namespace Game.Battle;

/// <summary>
/// What the squads strip and the squad panel of the battle mode read and send (iteration 2, Б22 part 2, 04_ui_design §B13, 03_combat_design
/// §3.3, §17.6), Godot-free so the tests check it: the player's squads of the shown theatre, the squads a selection is in, the
/// <see cref="SquadOrderCommand"/> of a button or a key with the target it takes by itself (the nearest enemy squad for «Атака» and «Обход»,
/// the nearest wall or tower of the player inside the theatre for «Занять стену»), the strength of the sides by the one formula
/// (<see cref="CampaignEstimate.SquadPower"/>) and the price of «Отступить». It only reads the world: every change is a command of Core.
/// </summary>
public static class BattleOrders
{
    /// <summary>Refusal: no enemy squad that does not flee is on the map.</summary>
    public const string NoEnemy = "no_enemy";

    /// <summary>Refusal: no standing wall or tower of the player inside the theatre.</summary>
    public const string NoWall = "no_wall";

    /// <summary>Refusal: the squad flees and takes no order (03 §3.4).</summary>
    public const string Routing = "routing";

    /// <summary>The orders of the squad panel, in its order: attack, hold, fall back, go round, take the wall.</summary>
    public static IReadOnlyList<SquadOrderKind> PanelOrders { get; } =
        [SquadOrderKind.Attack, SquadOrderKind.Hold, SquadOrderKind.Retreat, SquadOrderKind.Flank, SquadOrderKind.TakeWall];

    /// <summary>
    /// The player's squads of <paramref name="theatre"/>: those of its campaign in an assault, the city's own in a defence (all of the player's
    /// without a theatre); the numbered ones by number first, then the others by id.
    /// </summary>
    public static IReadOnlyList<SquadRecord> SquadsIn(GameWorld world, BattleTheatre? theatre)
    {
        ArgumentNullException.ThrowIfNull(world);
        var squads = new List<SquadRecord>();
        foreach (SquadRecord squad in world.Combat.Squads)
        {
            if (squad.Faction != FactionIds.Player)
            {
                continue;
            }

            bool here = theatre is null
                || (theatre.Kind == BattleKind.Assault ? squad.Party == theatre.Setup.Party : squad.Party == SquadRecord.NoParty);
            if (here)
            {
                squads.Add(squad);
            }
        }

        squads.Sort((a, b) => a.Number > 0 && b.Number > 0 ? a.Number.CompareTo(b.Number)
            : a.Number > 0 ? -1 : b.Number > 0 ? 1 : a.Id.CompareTo(b.Id));
        return squads;
    }

    /// <summary>The player's squads <paramref name="fighters"/> are in, by id, each once.</summary>
    public static IReadOnlyList<SquadRecord> SquadsOf(GameWorld world, IEnumerable<EntityId> fighters)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(fighters);
        var squads = new SortedDictionary<int, SquadRecord>();
        foreach (EntityId fighter in fighters)
        {
            if (Squads.TryGet(world, fighter, out SquadRecord squad) && squad.Faction == FactionIds.Player)
            {
                squads[squad.Id] = squad;
            }
        }

        return [.. squads.Values];
    }

    /// <summary>The members of <paramref name="squad"/> still alive.</summary>
    public static int Alive(Simulation sim, SquadRecord squad)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(squad);
        return squad.Members.Count(m => CombatRules.IsAlive(sim, m));
    }

    /// <summary>The strength of <paramref name="squad"/> by the one formula (03 §11.1): its living members' power at its morale.</summary>
    public static long Strength(Simulation sim, SquadRecord squad)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(squad);
        return CampaignEstimate.SquadPower(squad.Members.Where(m => CombatRules.IsAlive(sim, m)).Select(m => CampaignEstimate.FighterPower(sim, m, onWalls: true)),
            squad.Morale);
    }

    /// <summary>
    /// The strength of both sides of <paramref name="theatre"/> now (the battle strip's two bars): ours — the player's squads of the theatre;
    /// theirs — the raid's fighters in a defence, the camp's garrison in sight in an assault (power at full morale for those without a squad).
    /// </summary>
    public static (long Ours, long Theirs) Sides(Simulation sim, BattleTheatre theatre)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(theatre);
        if (sim.World is not { } world)
        {
            return (0, 0);
        }

        long ours = SquadsIn(world, theatre).Sum(s => Strength(sim, s));
        IEnumerable<EntityId> enemies = theatre.Kind == BattleKind.Assault
            ? StrategicSettlements.TryGet(world, theatre.Setup.Settlement, out SettlementRecord camp) ? SettlementMaterializer.GarrisonOf(sim, world, camp) : []
            : RaidTactics.MembersOf(world, theatre.Setup.Party);
        long theirs = 0;
        foreach (EntityId enemy in enemies)
        {
            if (!CombatRules.IsAlive(sim, enemy))
            {
                continue;
            }

            int power = CampaignEstimate.FighterPower(sim, enemy, onWalls: true);
            theirs += Squads.TryGet(world, enemy, out SquadRecord squad) ? CampaignEstimate.SquadPower([power], squad.Morale) : power;
        }

        return (ours, theirs);
    }

    /// <summary>
    /// The strength of <paramref name="ours"/> against <paramref name="theirs"/> in words (the battle strip, 04 §B13 «сила словом»), by the
    /// thresholds of the campaign's estimate (<c>campaign.json estimate</c>); nobody against us is <see cref="StrengthBand.Advantage"/>.
    /// </summary>
    public static StrengthBand BandOf(Core.Content.ContentCatalog content, long ours, long theirs)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (theirs <= 0)
        {
            return StrengthBand.Advantage;
        }

        if (content.Campaign.Estimate is not { } rules)
        {
            return StrengthBand.Even;
        }

        long ratio = ours * 1000 / theirs;
        return ratio >= rules.AdvantagePermille ? StrengthBand.Advantage
            : ratio >= rules.EvenPermille ? StrengthBand.Even
            : ratio >= rules.RiskyPermille ? StrengthBand.Risky
            : StrengthBand.Hopeless;
    }

    /// <summary>
    /// The price of «Отступить» (03 §17.2 «арьергард: ожидаемые потери ≈ N»): the player's fighters of the theatre that fight in melee now
    /// (they cover the others and may not get away); 0 when nobody is in contact.
    /// </summary>
    public static int RearGuard(Simulation sim, BattleTheatre theatre)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(theatre);
        if (sim.World is not { } world)
        {
            return 0;
        }

        int engaged = 0;
        foreach (SquadRecord squad in SquadsIn(world, theatre))
        {
            foreach (EntityId member in squad.Members)
            {
                if (world.Combatants.TryGet(member, out Combatant c) && c.Target != EntityId.None && CombatRules.IsAlive(sim, member)
                    && sim.Positions.TryGet(member, out Position at) && sim.Positions.TryGet(c.Target, out Position foe)
                    && Math.Max(Math.Abs(at.TileX - foe.TileX), Math.Abs(at.TileY - foe.TileY)) <= 1)
                {
                    engaged++;
                }
            }
        }

        return engaged;
    }

    /// <summary>
    /// The command of order <paramref name="kind"/> to <paramref name="squad"/> (a button or a key of the panel), or the refusal key
    /// (<see cref="NoEnemy"/>, <see cref="NoWall"/>, <see cref="Routing"/>): «Держать» where the leader stands, «Отступить» to the squad's rally
    /// point, «Атака» and «Обход» on the nearest enemy squad that does not flee, «Занять стену» on the nearest wall or tower of the player
    /// inside <paramref name="theatre"/>.
    /// </summary>
    public static (SquadOrderCommand? Command, string? Refusal) Order(Simulation sim, SquadRecord squad, SquadOrderKind kind, BattleTheatre? theatre, bool queue = false)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(squad);
        if (sim.World is not { } world)
        {
            return (null, NoEnemy);
        }

        if (squad.IsRouting)
        {
            return (null, Routing);
        }

        switch (kind)
        {
            case SquadOrderKind.Attack or SquadOrderKind.Flank:
                int enemy = NearestEnemySquad(sim, world, squad);
                return enemy == 0 ? (null, NoEnemy) : (new SquadOrderCommand(squad.Id, kind, -1, enemy, EntityId.None, queue), null);
            case SquadOrderKind.TakeWall:
                EntityId wall = NearestWall(sim, world, squad, theatre);
                return wall == EntityId.None ? (null, NoWall) : (new SquadOrderCommand(squad.Id, kind, -1, 0, wall, queue), null);
            default:
                return (new SquadOrderCommand(squad.Id, kind, -1, 0, EntityId.None, queue), null);
        }
    }

    /// <summary>The id of the enemy squad nearest to <paramref name="squad"/>'s leader that does not flee (ties to the lower id); 0 for none.</summary>
    public static int NearestEnemySquad(Simulation sim, GameWorld world, SquadRecord squad)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(squad);
        if (!sim.Positions.TryGet(squad.Leader, out Position own))
        {
            return 0;
        }

        int best = 0;
        long bestDistance = long.MaxValue;
        foreach (SquadRecord other in world.Combat.Squads)
        {
            if (other.IsRouting || !FactionRules.IsHostile(sim, squad.Faction, other.Faction) || !sim.Positions.TryGet(other.Leader, out Position at))
            {
                continue;
            }

            long dx = at.TileX - own.TileX;
            long dy = at.TileY - own.TileY;
            long distance = (dx * dx) + (dy * dy);
            if (distance < bestDistance)
            {
                (best, bestDistance) = (other.Id, distance);
            }
        }

        return best;
    }

    /// <summary>
    /// The standing wall or tower of the player nearest to <paramref name="squad"/>'s leader whose corner lies inside <paramref name="theatre"/>'s
    /// bounds (anywhere without a theatre); <see cref="EntityId.None"/> for none (an assault has none: the walls there are the enemy's).
    /// </summary>
    public static EntityId NearestWall(Simulation sim, GameWorld world, SquadRecord squad, BattleTheatre? theatre)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(squad);
        if (!sim.Positions.TryGet(squad.Leader, out Position own))
        {
            return EntityId.None;
        }

        int size = world.Size;
        EntityId best = EntityId.None;
        long bestDistance = long.MaxValue;
        ReadOnlySpan<EntityId> buildings = world.Buildings.Entities;
        for (int i = 0; i < buildings.Length; i++)
        {
            EntityId entity = buildings[i];
            Building b = world.Buildings.Get(entity);
            if (b.Settlement != Building.PlayerSettlement || b.State != BuildingState.Active
                || Construction.LevelOf(sim.Content, b).Defense?.Kind is not ("wall" or "tower"))
            {
                continue;
            }

            if (theatre is not null && (Math.Abs(b.X - (theatre.Setup.CenterTile % size)) > theatre.Setup.HalfWidth
                || Math.Abs(b.Y - (theatre.Setup.CenterTile / size)) > theatre.Setup.HalfHeight))
            {
                continue;
            }

            long dx = b.X - own.TileX;
            long dy = b.Y - own.TileY;
            long distance = (dx * dx) + (dy * dy);
            if (distance < bestDistance)
            {
                (best, bestDistance) = (entity, distance);
            }
        }

        return best;
    }

    /// <summary>The translation key of a morale state: <c>ui.squad.morale.steady</c>, <c>…wavering</c>, <c>…routing</c>, <c>…rallying</c>.</summary>
    public static string MoraleKey(MoraleState state) => "ui.squad.morale." + state switch
    {
        MoraleState.Wavering => "wavering",
        MoraleState.Routing => "routing",
        MoraleState.Rallying => "rallying",
        _ => "steady",
    };

    /// <summary>The translation key of a squad's order: <c>ui.squad.order.none</c>, <c>…attack</c>, <c>…hold</c>, <c>…retreat</c>, <c>…flank</c>, <c>…take_wall</c>.</summary>
    public static string OrderKey(SquadOrderKind kind) => "ui.squad.order." + kind switch
    {
        SquadOrderKind.Attack => "attack",
        SquadOrderKind.Hold => "hold",
        SquadOrderKind.Retreat => "retreat",
        SquadOrderKind.Flank => "flank",
        SquadOrderKind.TakeWall => "take_wall",
        _ => "none",
    };

    /// <summary>The translation key of a squad's role: <c>ui.squad.role.melee</c>, <c>…ranged</c>, <c>…militia</c>, <c>…mounted</c>, <c>…engine</c>.</summary>
    public static string RoleKey(SquadType role) => "ui.squad.role." + role switch
    {
        SquadType.Ranged => "ranged",
        SquadType.Militia => "militia",
        SquadType.Mounted => "mounted",
        SquadType.Engine => "engine",
        _ => "melee",
    };

    /// <summary>Step 4 wave 4.6 (A3-25): the wing banners of the strip, in their order: the left, the center, the right, the reserve.</summary>
    public static IReadOnlyList<WingKind> BannerWings { get; } = [WingKind.Left, WingKind.Center, WingKind.Right, WingKind.Reserve];

    /// <summary>The translation key of a wing: <c>ui.wing.left</c>, <c>…center</c>, <c>…right</c>, <c>…reserve</c>, <c>…engines</c>, <c>…none</c>.</summary>
    public static string WingKey(WingKind wing) => "ui.wing." + CombatNames.Wings[(int)wing];

    /// <summary>
    /// Step 4 wave 4.6: the wing <paramref name="squads"/> are when they are the whole of one wing of one army (every regiment of it, none
    /// more); else <see cref="WingKind.None"/>. An order to such a selection goes to the wing as one command (<see cref="SquadOrderCommand.Wing"/>).
    /// </summary>
    public static WingKind WholeWing(GameWorld world, IReadOnlyList<SquadRecord> squads)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(squads);
        if (squads.Count == 0 || squads[0].Wing == WingKind.None)
        {
            return WingKind.None;
        }

        WingKind wing = squads[0].Wing;
        int party = squads[0].Party;
        if (squads.Any(s => s.Wing != wing || s.Party != party))
        {
            return WingKind.None;
        }

        return Wings.Of(world, party, wing).Count == squads.Count ? wing : WingKind.None;
    }

    /// <summary>
    /// The order <paramref name="kind"/> for the whole <paramref name="wing"/> led by <paramref name="anchor"/> (its target picked for the
    /// anchor, as <see cref="Order"/>): one command with the wing; or the refusal.
    /// </summary>
    public static (SquadOrderCommand? Command, string? Refusal) WingOrder(Simulation sim, SquadRecord anchor, WingKind wing, SquadOrderKind kind,
        BattleTheatre? theatre, bool queue = false)
    {
        (SquadOrderCommand? command, string? refusal) = Order(sim, anchor, kind, theatre, queue);
        return command is null ? (null, refusal) : (command with { Wing = wing }, null);
    }
}
