using Core.Buildings;
using Core.Entities;
using Core.Factions;
using Core.Raids;
using Core.Sim;

namespace Core.Travel;

/// <summary>Whose army a token of the world map is (<see cref="MapArmy.Kind"/>). Append only.</summary>
public enum MapArmyKind : byte
{
    /// <summary>The player's hero with its companions on a travel (<see cref="TravelRecord"/>).</summary>
    Hero = 0,

    /// <summary>The player's campaign on its trip out or home, off the map (<see cref="CampaignRules.IsOffMap"/>).</summary>
    Campaign = 1,

    /// <summary>A column of a raid against the player's settlement, marching on the strategic layer.</summary>
    Enemy = 2,
}

/// <summary>
/// An army on the way over the strategic layer, as the world map shows it (step 4, wave 4.9, A3-17, UX-28). A pure read of the state.
/// </summary>
/// <param name="Kind">Whose army it is.</param>
/// <param name="Tile">The tile it has reached now.</param>
/// <param name="FromTile">The tile it set out from.</param>
/// <param name="ToTile">The tile it goes to.</param>
/// <param name="Route">The tiles of its route (<see cref="TravelRoute"/>), from <paramref name="FromTile"/> to <paramref name="ToTile"/>.</param>
/// <param name="Fighters">The number on its banner: the hero and its companions, the fighters of the campaign, the raiders of the column.</param>
/// <param name="TicksLeft">Ticks to its arrival.</param>
/// <param name="ProgressPermille">The share of the way gone, 0 to 1000.</param>
/// <param name="Homeward">True for a campaign on its way home.</param>
/// <param name="Faction">The faction of an enemy column; the player's for the others.</param>
/// <param name="Members">The entities that are off the map with it (empty for an enemy column).</param>
public sealed record MapArmy(
    MapArmyKind Kind,
    int Tile,
    int FromTile,
    int ToTile,
    IReadOnlyList<int> Route,
    int Fighters,
    long TicksLeft,
    int ProgressPermille,
    bool Homeward,
    byte Faction,
    IReadOnlyList<EntityId> Members)
{
    /// <summary>The route tiles from the tile reached to the end: where the army still has to go.</summary>
    public IReadOnlyList<int> Remaining(int size)
    {
        if (Route.Count == 0)
        {
            return [];
        }

        long whole = TravelRoute.Length(Route, size);
        long gone = whole * ProgressPermille / 1000;
        long walked = 0;
        var left = new List<int> { Tile };
        for (int i = 1; i < Route.Count; i++)
        {
            walked += TravelRoute.Length([Route[i - 1], Route[i]], size);
            if (walked > gone && Route[i] != Tile)
            {
                left.Add(Route[i]);
            }
        }

        if (left.Count == 1 && ToTile != Tile)
        {
            left.Add(ToTile);
        }

        return left;
    }
}

/// <summary>
/// The armies on the way over the strategic layer (step 4, wave 4.9, A3-17, UX-28): the travel of the hero, the player's campaign off the
/// map and the columns of the raids marching on the settlement. They have no entities on the map, so the world map draws each as a banner on
/// its route at the share of the time gone. Pure reads: nothing is stored, nothing changes the state, the same state gives the same list.
/// </summary>
public static class MapArmies
{
    private const int Permille = 1000;

    /// <summary>The armies on their way now, the hero's first, then the campaign, then the columns in the order of the party table.</summary>
    public static IReadOnlyList<MapArmy> Of(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        var armies = new List<MapArmy>();
        if (sim.World is not { } world)
        {
            return armies;
        }

        if (world.Factions.Travel is { } travel)
        {
            armies.Add(OfTravel(sim, world, travel));
        }

        if (CampaignRules.TryGet(world, out PartyRecord campaign) && OfCampaign(sim, world, campaign) is { } march)
        {
            armies.Add(march);
        }

        foreach (PartyRecord party in world.Factions.Parties)
        {
            if (party.Target == Building.PlayerSettlement && party.Kind != PartyKind.Player && party.State == PartyState.Marching
                && party.DepartTick != FactionTable.Never && party.ArriveTick != FactionTable.Never && party.EntryTile >= 0
                && OfColumn(sim, world, party) is { } column)
            {
                armies.Add(column);
            }
        }

        return armies;
    }

    /// <summary>The entities that are off the map with an army of the player now (the travel's and the campaign's members).</summary>
    public static HashSet<EntityId> OffMapMembers(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        var members = new HashSet<EntityId>();
        if (sim.World is not { } world)
        {
            return members;
        }

        if (world.Factions.Travel is { } travel)
        {
            members.UnionWith(travel.Members);
        }

        if (CampaignRules.TryGet(world, out PartyRecord campaign) && CampaignRules.IsOffMap(sim, campaign))
        {
            members.UnionWith(RaidTactics.MembersOf(world, campaign.Id));
        }

        return members;
    }

    private static MapArmy OfTravel(Simulation sim, GameWorld world, TravelRecord travel)
    {
        long whole = Math.Max(1, travel.ArriveTick - travel.StartTick);
        long gone = Math.Clamp(sim.Tick - travel.StartTick, 0, whole);
        int tile = TravelRoute.TileAt(travel.Route, world.Size, gone, whole);
        return new MapArmy(MapArmyKind.Hero, tile, travel.StartTile, travel.TargetTile, travel.Route, travel.Members.Count, whole - gone,
            (int)(gone * Permille / whole), Homeward: false, FactionIds.Player, travel.Members);
    }

    private static MapArmy? OfCampaign(Simulation sim, GameWorld world, PartyRecord party)
    {
        if (!CampaignRules.IsOffMap(sim, party))
        {
            return null;
        }

        bool homeward = party.Phase == CampaignPhase.Withdraw;
        long start = homeward ? party.PhaseTick : party.DepartTick;
        long end = homeward ? party.ReturnTick : party.ArriveTick;
        List<EntityId> members = RaidTactics.MembersOf(world, party.Id);
        int from = -1;
        foreach (EntityId member in members)
        {
            if (sim.Positions.TryGet(member, out Position p))
            {
                from = (p.TileY * world.Size) + p.TileX;
                break;
            }
        }

        if (from < 0 || party.EntryTile < 0 || start == FactionTable.Never || end == FactionTable.Never)
        {
            return null;
        }

        List<int> route = TrailRules.RouteOf(sim, world, from, party.EntryTile);
        long whole = Math.Max(1, end - start);
        long gone = Math.Clamp(sim.Tick - start, 0, whole);
        int tile = TravelRoute.TileAt(route, world.Size, gone, whole);
        int fighters = Math.Max(members.Count, party.Composition.Sum(c => c.Count));
        return new MapArmy(MapArmyKind.Campaign, tile, from, party.EntryTile, route, fighters, whole - gone, (int)(gone * Permille / whole),
            homeward, FactionIds.Player, members);
    }

    private static MapArmy? OfColumn(Simulation sim, GameWorld world, PartyRecord party)
    {
        if (!StrategicSettlements.TryGet(world, party.Source, out SettlementRecord camp) || camp.X < 0 || camp.Y < 0)
        {
            return null;
        }

        int from = (camp.Y * world.Size) + camp.X;
        List<int> route = WarPathRules.OutwardOf(sim, world, party.Source, party.EntryTile) ?? TrailRules.RouteOf(sim, world, from, party.EntryTile);
        long whole = Math.Max(1, party.ArriveTick - party.DepartTick);
        long gone = Math.Clamp(sim.Tick - party.DepartTick, 0, whole);
        int tile = TravelRoute.TileAt(route, world.Size, gone, whole);
        int fighters = party.Composition.Sum(c => c.Count);
        return new MapArmy(MapArmyKind.Enemy, tile, route.Count > 0 ? route[0] : from, party.EntryTile, route, fighters, whole - gone,
            (int)(gone * Permille / whole), Homeward: false, party.Faction, []);
    }
}
