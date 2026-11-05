using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Heroes;
using Core.Residents;
using Core.Sim;

namespace Core.Combat;

/// <summary>
/// Who is a combatant and with how much health (ADR 0014 a): the hero and every resident get a <see cref="Combatant"/> the
/// moment they appear, at full health; a save from before format v10 gets them on load. A resident's unit is the one of
/// its profession (<see cref="UnitDef.Profession"/>), else <see cref="CombatBalanceDef.VillagerUnit"/>; the hero's is
/// <see cref="CombatBalanceDef.HeroUnit"/> and its maximum health is <see cref="Hero.Health"/>.
/// </summary>
public static class Combatants
{
    /// <summary>The unit residents of <paramref name="profession"/> fight as.</summary>
    public static DefId UnitOfProfession(ContentCatalog content, DefId profession)
    {
        ArgumentNullException.ThrowIfNull(content);
        UnitDef unit = content.UnitOfProfession(content.Get(profession).Id) ?? Unit(content, content.Combat.VillagerUnit);
        return IdOf(content, unit.Id);
    }

    /// <summary>
    /// True for a villager (24.10.2026): a resident that fights as <see cref="CombatBalanceDef.VillagerUnit"/> (its
    /// profession has no unit of its own; the combat system gives a resident its profession's unit every tick) with a club.
    /// Villagers fight what comes within reach and do not chase; the alarm shelters them unless everyone is called to arms;
    /// nobody orders them about but then. No allocation.
    /// </summary>
    public static bool IsVillager(Simulation sim, EntityId entity)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { } world && world.Residents.Has(entity) && world.Combatants.TryGet(entity, out Combatant combatant)
            && sim.Content.TryGetId(sim.Content.Combat.VillagerUnit, out DefId villager) && combatant.Unit == villager;
    }

    /// <summary>The highest health of <paramref name="entity"/>: its unit's, for the hero <see cref="Hero.Health"/>; 0 without a combatant.</summary>
    public static int MaxHp(Simulation sim, EntityId entity)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || !world.Combatants.TryGet(entity, out Combatant combatant))
        {
            return 0;
        }

        return world.Heroes.TryGet(entity, out Hero hero) ? Heroes.ChiefRules.HeroMaxHealth(sim, hero) : sim.Content.Get<UnitDef>(combatant.Unit).Hp;
    }

    /// <summary>The fresh combatant of the hero: its unit, the player's faction, full health.</summary>
    internal static Combatant ForHero(ContentCatalog content, Hero hero) =>
        Combatant.Fresh(IdOf(content, content.Combat.HeroUnit), FactionIds.Player, hero.Health);

    /// <summary>The fresh combatant of a resident of <paramref name="profession"/>: the profession's unit, the player's faction, full health.</summary>
    internal static Combatant ForResident(ContentCatalog content, DefId profession)
    {
        DefId unit = UnitOfProfession(content, profession);
        return Combatant.Fresh(unit, FactionIds.Player, content.Get<UnitDef>(unit).Hp);
    }

    /// <summary>
    /// Loads the saved combatants (after the hero and the residents), validating them, then gives the hero and every
    /// resident without one (saves from before format v10) a fresh one at full health. A saved entry replaces one a legacy
    /// hero got on load.
    /// </summary>
    /// <exception cref="ArgumentException">A saved combatant is inconsistent.</exception>
    internal static void Restore(Simulation sim, WorldState state)
    {
        GameWorld world = sim.World!;
        ContentCatalog content = sim.Content;
        foreach (ComponentEntry<Combatant> entry in state.Combatants)
        {
            Combatant c = entry.Value;
            bool unitOk = c.Unit.Value >= 1 && c.Unit.Value <= content.Count && content.Get(c.Unit) is UnitDef;
            if (!sim.Entities.IsAlive(entry.Entity) || !sim.Positions.Has(entry.Entity) || !unitOk || !FactionIds.IsValid(content, c.Faction)
                || c.Hp < 0 || c.Cooldown < 0 || ((byte)c.Flags & ~CombatNames.KnownFlags) != 0 || c.LastDamageTick < Combatant.NeverDamaged
                || c.LastDamageTick > sim.Tick)
            {
                throw new ArgumentException($"Combatant of {entry.Entity} is invalid: {c}.", nameof(state));
            }

            // Wave 5a: the chief (restored before the combatants) adds to the hero's health.
            int max = world.Heroes.TryGet(entry.Entity, out Hero hero) ? Heroes.ChiefRules.HeroMaxHealth(sim, hero) : content.Get<UnitDef>(c.Unit).Hp;
            if (c.Hp > max || ((world.Heroes.Has(entry.Entity) || world.Residents.Has(entry.Entity)) && c.Faction != FactionIds.Player))
            {
                throw new ArgumentException($"Combatant of {entry.Entity} has more than {max} health or the hero or a resident fights for another faction.", nameof(state));
            }

            if (world.Combatants.Has(entry.Entity))
            {
                world.Combatants.Get(entry.Entity) = c;
            }
            else
            {
                world.Combatants.Add(entry.Entity, c);
            }
        }

        RestoreOrders(sim, world, state);
        RestoreSiege(sim, world, state);
        if (FactionTable.Check(state.Factions, content, world.Size) is { } factions)
        {
            throw new ArgumentException($"The factions' table is invalid: {factions}.", nameof(state));
        }

        if (CombatState.Check(state.Combat, sim.Tick, content.Combat.MaxProjectiles, content.Combat.MaxCommandUnits) is { } combat)
        {
            throw new ArgumentException($"The combat state is invalid: {combat}.", nameof(state));
        }

        foreach (ComponentEntry<PartyMember> entry in state.PartyMembers)
        {
            if (!state.Factions.Parties.Any(p => p.Id == entry.Value.Party))
            {
                throw new ArgumentException($"Party member {entry.Entity} names party {entry.Value.Party}, which is not in the table.", nameof(state));
            }
        }

        // Format v23 (frame K-2): a burning building and a campaign's wagon are living entities of the right kind.
        foreach (BurningRecord burning in state.Combat.BurningList)
        {
            if (!world.Buildings.Has(burning.Building))
            {
                throw new ArgumentException($"Burning building {burning.Building} is no building.", nameof(state));
            }
        }

        foreach (PartyRecord p in state.Factions.Parties)
        {
            if (p.Wagon != EntityId.None && !world.Combatants.Has(p.Wagon))
            {
                throw new ArgumentException($"The wagon {p.Wagon} of party {p.Id} is no fighter.", nameof(state));
            }
        }

        // Wave 2b: every member of the militia is a living resident of the player that fights.
        if (state.Combat.Militia is { } militia)
        {
            foreach (EntityId member in militia.Members)
            {
                if (!world.Residents.Has(member) || !world.Combatants.TryGet(member, out Combatant c) || c.Faction != FactionIds.Player)
                {
                    throw new ArgumentException($"Militia member {member} is no resident fighter of the player.", nameof(state));
                }
            }
        }

        // Wave 5b-1: a cauldron hangs over a gate, an engine is on order at a building, and its unit is an engine. A gate or a building
        // gone since the last construction tick (a camp left the map) is no error: the record goes in the next one, as it would have.
        foreach (CauldronRecord cauldron in state.Combat.CauldronList)
        {
            if (sim.Entities.IsAlive(cauldron.Gate)
                && (!world.Buildings.TryGet(cauldron.Gate, out Buildings.Building gate) || Buildings.Construction.DefOf(content, gate).Levels[0].Defense?.Kind != "gate"))
            {
                throw new ArgumentException($"Cauldron at {cauldron.Gate} hangs over no gate.", nameof(state));
            }
        }

        foreach (EngineOrder order in state.Combat.EngineList)
        {
            if ((sim.Entities.IsAlive(order.Building) && !world.Buildings.Has(order.Building)) || order.Unit.Value > content.Count
                || content.Get(order.Unit) is not UnitDef { Engine: not null })
            {
                throw new ArgumentException($"Engine order {order} names no building or no engine.", nameof(state));
            }
        }

        // A companion killed on the way by the rules before 30.10.2026 stayed in the party: such a save loads without it.
        Travel.TravelRecord? party = Travel.TravelRules.WithoutDeadCompanions(sim, state.Factions.Travel);
        if (Travel.TravelRules.CheckMembers(sim, party) is { } travel)
        {
            throw new ArgumentException($"The travelling party is invalid: {travel}.", nameof(state));
        }

        world.Factions.Load(ReferenceEquals(party, state.Factions.Travel) ? state.Factions : state.Factions with { Travel = party });
        if (Raids.CampaignRules.CheckOnLoad(sim) is { } campaign)
        {
            throw new ArgumentException($"The campaign is invalid: {campaign}.", nameof(state));
        }

        if (OrderRules.CheckOnLoad(sim) is { } orders)
        {
            throw new ArgumentException($"The orders are invalid: {orders}.", nameof(state));
        }

        if (Raids.AllyHelpRules.CheckOnLoad(sim) is { } allies)
        {
            throw new ArgumentException($"The allies' help is invalid: {allies}.", nameof(state));
        }

        world.Combat.Load(state.Combat);
        FillMissing(sim, world);
    }

    // The hero and the residents without a combatant get a fresh one (format v10 lazy fill, ADR 0014 е).
    private static void FillMissing(Simulation sim, GameWorld world)
    {
        ReadOnlySpan<EntityId> heroes = world.Heroes.Entities;
        for (int i = 0; i < heroes.Length; i++)
        {
            if (!world.Combatants.Has(heroes[i]))
            {
                world.Combatants.Add(heroes[i], ForHero(sim.Content, world.Heroes.Values[i]));
            }
        }

        ReadOnlySpan<EntityId> residents = world.Residents.Entities;
        for (int i = 0; i < residents.Length; i++)
        {
            if (!world.Combatants.Has(residents[i]))
            {
                world.Combatants.Add(residents[i], ForResident(sim.Content, world.Residents.Values[i].Profession));
            }
        }
    }

    private static void RestoreOrders(Simulation sim, GameWorld world, WorldState state)
    {
        int tiles = world.Size * world.Size;
        foreach (ComponentEntry<CombatOrder> entry in state.CombatOrders)
        {
            CombatOrder o = entry.Value;
            if (!world.Combatants.Has(entry.Entity) || !Enum.IsDefined(o.Kind) || !Enum.IsDefined(o.Stance) || o.Tile < -1 || o.Tile >= tiles
                || o.IssuedTick < 0 || o.IssuedTick > sim.Tick)
            {
                throw new ArgumentException($"Combat order of {entry.Entity} is invalid: {o}.", nameof(state));
            }

            world.CombatOrders.Add(entry.Entity, o);
        }

        foreach (ComponentEntry<PartyMember> entry in state.PartyMembers)
        {
            if (!world.Combatants.Has(entry.Entity) || !Enum.IsDefined(entry.Value.Role) || entry.Value.Party < FactionTable.FirstPartyId)
            {
                throw new ArgumentException($"Party member {entry.Entity} is invalid: {entry.Value}.", nameof(state));
            }

            world.PartyMembers.Add(entry.Entity, entry.Value);
        }
    }

    private static void RestoreSiege(Simulation sim, GameWorld world, WorldState state)
    {
        int tiles = world.Size * world.Size;
        foreach (ComponentEntry<Siege.Durability> entry in state.Durabilities)
        {
            Siege.Durability d = entry.Value;
            if (!world.Buildings.Has(entry.Entity) || d.Hp < 0 || d.LastDamageTick < -1 || d.LastDamageTick > sim.Tick)
            {
                throw new ArgumentException($"Durability of {entry.Entity} is invalid: {d}.", nameof(state));
            }

            world.Durabilities.Add(entry.Entity, d);
        }

        foreach (ComponentEntry<Siege.Ladder> entry in state.Ladders)
        {
            Siege.Ladder l = entry.Value;
            if (!sim.Entities.IsAlive(entry.Entity) || !sim.Positions.Has(entry.Entity) || l.WallTile < 0 || l.WallTile >= tiles || l.FootTile < 0
                || l.FootTile >= tiles || l.Hp < 0 || l.Party < 0 || !Enum.IsDefined(l.State) || l.StateTicks < 0)
            {
                throw new ArgumentException($"Ladder {entry.Entity} is invalid: {l}.", nameof(state));
            }

            world.Ladders.Add(entry.Entity, l);
        }
    }

    private static UnitDef Unit(ContentCatalog content, string id) =>
        content.TryGet(id, out UnitDef unit) ? unit : throw new InvalidOperationException($"Unit '{id}' is missing from the content.");

    private static DefId IdOf(ContentCatalog content, string id) =>
        content.TryGetId(id, out DefId defId) ? defId : throw new InvalidOperationException($"Unit '{id}' is missing from the content.");
}
