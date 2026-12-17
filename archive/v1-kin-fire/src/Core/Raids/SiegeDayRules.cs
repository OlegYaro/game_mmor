using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Determinism;
using Core.Entities;
using Core.Factions;
using Core.Logging;
using Core.Sim;
using Core.Siege;
using Core.Siege.Assault;
using Core.Siege.Engines;

namespace Core.Raids;

/// <summary>The siege of the player's campaign as the field camp's card tells it (concept rework step 4, wave 4.11, A3-05, <see cref="SiegeDayRules.Of"/>).</summary>
/// <param name="Day">The siege day now (0: the day the field camp was pitched).</param>
/// <param name="MaxDays">Siege days the army may stay without a storm (<see cref="CampaignSiegeDef.MaxSiegeDays"/>).</param>
/// <param name="Order">The order of this day; <see cref="SiegeOrder.None"/> while none was given.</param>
/// <param name="Garrison">Fighters of the garrison on the map now.</param>
/// <param name="Morale">The garrison's morale now, in thousandths (<see cref="SiegeDayRules.MoraleOf"/>).</param>
/// <param name="BlockadePermille">The share of the garrison a day of blockade takes, in thousandths.</param>
/// <param name="Mine">Days the mine has been dug.</param>
/// <param name="MineDays">Days of digging that bring the wall down.</param>
/// <param name="TicksToNextDay">Ticks until the next siege day begins.</param>
public sealed record SiegeView(int Day, int MaxDays, SiegeOrder Order, int Garrison, int Morale, int BlockadePermille, int Mine, int MineDays, long TicksToNextDay);

/// <summary>
/// The days of the siege (concept rework step 4, wave 4.11, A3-05; <c>campaign.json siege</c>, <see cref="CampaignSiegeDef"/>): the army before a camp
/// need not storm at once. A siege day runs from <see cref="CampaignSiegeDef.SiegeDayHour"/> to the next; once a day, while the army stands in its
/// field camp, the player gives the camp its order (<see cref="Sim.CampaignOrderCommand"/> with <c>bombard</c>, <c>blockade</c>, <c>mine</c> or
/// <c>parley</c>; <see cref="WhyNot"/>).
/// </summary>
/// <remarks>
/// <para><b>Bombard.</b> All day the campaign's guns go up to the wall nearest the field camp with their crews (<see cref="Batteries"/>) and shoot it;
/// the damage stays (the walls' <see cref="Durability"/>). Refused without a gun whose stone harms walls. At the day's end they come back and the
/// garrison's morale is <see cref="CampaignSiegeDef.BombardMoralePerDay"/> lower.</para>
/// <para><b>Blockade.</b> At the day's end <see cref="CampaignSiegeDef.BlockadePermillePerDay"/> of the garrison on the map (rounded up; the latest
/// fighters by entity) and of its points kept off the map leave it (hunger, deserters), and its morale is
/// <see cref="CampaignSiegeDef.BlockadeMoralePerDay"/> lower. A camp on the map regrows no garrison anyway (<c>FactionRules</c>); the army eats its
/// train as on every day.</para>
/// <para><b>Mine.</b> The first day of a mine pays <see cref="CampaignSiegeDef.MineStock"/> units of the train's siege stock (refused without them).
/// At each day's end of digging the garrison finds the mine with <see cref="CampaignSiegeDef.MineSpottedPermille"/> (a roll by hash: the seed, the
/// party, the day), and it is lost; else after <see cref="CampaignSiegeDef.MineDays"/> days the <see cref="CampaignSiegeDef.MineTiles"/> wall tiles
/// nearest the field camp fall (a breach) and the morale is <see cref="CampaignSiegeDef.MineMorale"/> lower.</para>
/// <para><b>Parley.</b> Settled at once: with the garrison's morale below <see cref="CampaignSiegeDef.ParleyMoraleBelow"/> and the army's power at
/// least <see cref="CampaignSiegeDef.ParleyPowerRatio"/> thousandths of the garrison's, the garrison lays down its arms and the camp is taken by the
/// campaign's aim — plundered, burnt or subjugated (<see cref="PlunderRules.Surrender"/>) — without a storm; else the envoys come back.</para>
/// <para><b>Morale</b> (<see cref="MoraleOf"/>): 1000 less what the orders took, less the share of the garrison lost since the first order.</para>
/// <para><b>The limit.</b> An army that has stood <see cref="CampaignSiegeDef.MaxSiegeDays"/> siege days in its field camp goes home
/// (<see cref="CampaignOutcome.TimedOut"/>). The day of a storm that gets nowhere still counts from the storm's start, so the siege days eat none of it.</para>
/// <para>The record (<see cref="SiegeDays"/>) exists from the first order on; a campaign without one runs, hashes and saves as before the wave.
/// Integers only; one roll by hash a day of digging.</para>
/// </remarks>
public static class SiegeDayRules
{
    /// <summary>Refusal: the data has no days of the siege.</summary>
    public const string Disabled = "siege_disabled";

    /// <summary>Refusal: this siege day already has its order.</summary>
    public const string OrderedToday = "ordered_today";

    /// <summary>Refusal of <c>bombard</c>: no gun of the campaign harms walls.</summary>
    public const string NoGuns = "no_guns";

    /// <summary>Refusal of <c>mine</c>: the camp has no wall to dig under.</summary>
    public const string NoWall = "no_wall";

    /// <summary>
    /// Refusal of <c>mine</c>: the train has not the siege stock for the timbering; of <c>bombard</c> (step 4, wave 4.12, AX80): no gun has a stone to shoot;
    /// of a work of the siege platform: the train has not its stock.
    /// </summary>
    public const string NoStock = "no_stock";

    /// <summary>Why the envoys were sent away: the garrison's morale holds.</summary>
    public const string MoraleHolds = "morale";

    /// <summary>Why the envoys were sent away: the army is not strong enough.</summary>
    public const string TooWeak = "power";

    // The salt of the roll that finds a mine (any odd constant, fixed for the saves' sake).
    private const ulong MineSalt = 0x5349_4547_454D_494FUL;

    private const int Permille = 1000;

    // Orders a tick of the batteries of a bombardment (an engine budget: path searches, not balance).
    private const int BatteryOrdersPerTick = 4;

    /// <summary>The save names of the orders, by value; also the orders of <see cref="Sim.CampaignOrderCommand"/> but <c>none</c>.</summary>
    public static IReadOnlyList<string> Names { get; } = ["none", "bombard", "blockade", "mine", "parley"];

    /// <summary>The save name of <paramref name="order"/>.</summary>
    public static string NameOf(SiegeOrder order) => (int)order < Names.Count ? Names[(int)order] : Names[0];

    /// <summary>The order named <paramref name="name"/>; false for an unknown name.</summary>
    public static bool TryParse(string? name, out SiegeOrder order)
    {
        for (int i = 0; i < Names.Count; i++)
        {
            if (string.Equals(Names[i], name, StringComparison.Ordinal))
            {
                order = (SiegeOrder)i;
                return true;
            }
        }

        order = SiegeOrder.None;
        return false;
    }

    /// <summary>True when <paramref name="name"/> is an order of the day (not <c>none</c>).</summary>
    public static bool IsDayOrder(string? name) => TryParse(name, out SiegeOrder order) && order != SiegeOrder.None;

    /// <summary>The siege day of <paramref name="tick"/> counted from tick 0 (a day begins at <see cref="CampaignSiegeDef.SiegeDayHour"/>); may be -1 before the first.</summary>
    public static long DayIndex(Simulation sim, long tick)
    {
        ArgumentNullException.ThrowIfNull(sim);
        int hour = sim.Content.Campaign.Siege?.SiegeDayHour ?? 0;
        long offset = sim.Calendar.FirstTickOf(0, hour);
        long days = sim.Calendar.TicksPerDay;
        long since = tick - offset;
        return since >= 0 ? since / days : -(((-since) + days - 1) / days);
    }

    /// <summary>The siege day of <paramref name="party"/> now: siege days begun since its field camp was pitched (0 that day).</summary>
    public static int DayOf(Simulation sim, PartyRecord party)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(party);
        long from = party.ArriveTick == FactionTable.Never ? sim.Tick : party.ArriveTick;
        return (int)Math.Max(0, DayIndex(sim, sim.Tick) - DayIndex(sim, from));
    }

    /// <summary>The garrison's morale of the campaign's target now, in thousandths: the record's less the share of the garrison lost since it began; 1000 without one.</summary>
    public static int MoraleOf(Simulation sim, PartyRecord party)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(party);
        if (party.Siege is not { } siege)
        {
            return Permille;
        }

        int alive = GarrisonOf(sim, party).Count;
        int lost = siege.Garrison > 0 ? (int)((long)Math.Max(0, siege.Garrison - alive) * Permille / siege.Garrison) : 0;
        return Math.Clamp(siege.Morale - lost, 0, Permille);
    }

    /// <summary>The siege of the player's campaign for the field camp's card, or null without a campaign in its field camp or without the data.</summary>
    public static SiegeView? Of(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || sim.Content.Campaign.Siege is not { } rules || !CampaignRules.TryGet(world, out PartyRecord party)
            || party.Phase is not (CampaignPhase.Camp or CampaignPhase.Assault))
        {
            return null;
        }

        int day = DayOf(sim, party);
        SiegeOrder order = party.Siege is { } s && s.OrderDay == day ? s.Order : SiegeOrder.None;
        long next = sim.Calendar.FirstTickOf(0, rules.SiegeDayHour) + ((DayIndex(sim, sim.Tick) + 1) * sim.Calendar.TicksPerDay);
        return new SiegeView(day, rules.MaxSiegeDays, order, GarrisonOf(sim, party).Count, MoraleOf(sim, party), rules.BlockadePermillePerDay,
            party.Siege?.Mine ?? 0, Heroes.WarTrophyRules.MineDays(sim, rules.MineDays), Math.Max(0, next - sim.Tick));
    }

    /// <summary>
    /// Why the order of the day <paramref name="order"/> (a name of <see cref="Names"/>) would be refused now, or null: no campaign, not in the
    /// field camp, no aim, the day has its order, no gun to bombard, no wall or no stock to mine. Read only.
    /// </summary>
    public static string? WhyNot(Simulation sim, string order)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || !CampaignRules.TryGet(world, out PartyRecord party))
        {
            return CampaignRules.NoCampaign;
        }

        if (!TryParse(order, out SiegeOrder kind) || kind == SiegeOrder.None)
        {
            return CampaignRules.UnknownOrder;
        }

        if (sim.Content.Campaign.Siege is not { } rules)
        {
            return Disabled;
        }

        if (party.Phase != CampaignPhase.Camp || CampaignRules.IsOffMap(sim, party))
        {
            return CampaignRules.NotNow;
        }

        if (!StrategicSettlements.TryGet(world, party.Target, out SettlementRecord camp) || camp.State != SettlementState.Active || camp.AssaultMode == AssaultMode.None)
        {
            return CampaignRules.NoAim;
        }

        if (party.Siege is { Order: not SiegeOrder.None } today && today.OrderDay == DayOf(sim, party))
        {
            return OrderedToday;
        }

        return kind switch
        {
            // Step 4, wave 4.12 (AX80): a gun with nothing to shoot (no stone in the train, or in the storages without one) bombards nothing: refused.
            SiegeOrder.Bombard => GunsOf(sim, world, party) is not { Count: > 0 } guns ? NoGuns
                : !guns.Exists(g => EngineRules.HasAmmo(sim, world, g, sim.Content.Get<UnitDef>(world.Combatants.Get(g).Unit))) ? NoStock : null,
            SiegeOrder.Mine => WallsOf(sim, world, camp).Count == 0 ? NoWall
                : (party.Siege?.Mine ?? 0) == 0 && !WagonRules.PayStock(sim, party.Id, rules.MineStock, spend: false) ? NoStock : null,
            _ => null,
        };
    }

    /// <summary>Executes the order of the day <paramref name="order"/> (see the class remarks); the caller checked <see cref="WhyNot"/>.</summary>
    internal static void Give(Simulation sim, GameWorld world, int index, string order)
    {
        if (!TryParse(order, out SiegeOrder kind) || kind == SiegeOrder.None)
        {
            return;
        }

        CampaignSiegeDef rules = sim.Content.Campaign.Siege!;
        PartyRecord party = world.Factions.PartiesList[index];
        int day = DayOf(sim, party);
        SiegeDays siege = party.Siege ?? new SiegeDays(day, SiegeOrder.None, 0, Permille, GarrisonOf(sim, party).Count);
        if (kind == SiegeOrder.Mine && siege.Mine == 0)
        {
            WagonRules.PayStock(sim, party.Id, rules.MineStock, spend: true, sim.Content.Siege.Platform?.Timber); // step 4, wave 4.12: the timbering, timber first
            party = world.Factions.PartiesList[index];
        }

        siege = siege with { OrderDay = day, Order = kind };
        world.Factions.PartiesList[index] = party with { Siege = siege };
        world.AddCampaignEvent(sim.Tick, CampaignEventKind.SiegeOrder, party.Target, NameOf(kind), party.CampTile, day);
        sim.Log.Write(sim.Tick, LogLevel.Info, RaidDecision.LogCategory, "The campaign ({id}) orders {order} on siege day {day}", LogField.Of("id", party.Id),
            LogField.Of("order", NameOf(kind)), LogField.Of("day", day));
        if (kind == SiegeOrder.Parley)
        {
            Parley(sim, world, index);
        }
    }

    /// <summary>
    /// The siege's part of a campaign's tick (called by <see cref="CampaignRules"/> while it stands before its target): a day that ended settles
    /// its order; in the field camp the batteries of a bombardment are led and the limit of the siege days sends the army home.
    /// </summary>
    internal static void Update(Simulation sim, GameWorld world, int index)
    {
        if (sim.Content.Campaign.Siege is not { } rules)
        {
            return;
        }

        PartyRecord party = world.Factions.PartiesList[index];
        int day = DayOf(sim, party);
        if (party.Siege is { Order: not SiegeOrder.None } siege && day > siege.OrderDay)
        {
            Settle(sim, world, index, rules);
            party = world.Factions.PartiesList[index];
        }

        if (party.Phase != CampaignPhase.Camp || !world.Factions.PartiesList[index].IsCampaign)
        {
            return;
        }

        if (day >= rules.MaxSiegeDays)
        {
            CampaignRules.Withdraw(sim, world, index, CampaignOutcome.TimedOut);
            return;
        }

        if (party.Siege is { Order: SiegeOrder.Bombard } bombard && bombard.OrderDay == day
            && StrategicSettlements.TryGet(world, party.Target, out SettlementRecord camp) && camp.State == SettlementState.Active)
        {
            List<Battery> batteries = Batteries.Crews(sim, world, CampaignRules.LivingFighters(sim, world, party));
            int aim = AimOf(sim, world, camp, party.CampTile);
            if (batteries.Count > 0 && aim >= 0)
            {
                Batteries.Lead(sim, world, batteries, aim, party.CampTile, BatteryOrdersPerTick);
            }
        }
    }

    // The day of `index`'s order ended: its effect, then the record waits for the next order.
    private static void Settle(Simulation sim, GameWorld world, int index, CampaignSiegeDef rules)
    {
        PartyRecord party = world.Factions.PartiesList[index];
        SiegeDays siege = party.Siege!;
        SiegeOrder had = siege.Order;
        int starved = 0;
        switch (had)
        {
            case SiegeOrder.Blockade:
                starved = Starve(sim, world, party, rules.BlockadePermillePerDay);
                siege = siege with { Morale = Math.Max(0, siege.Morale - rules.BlockadeMoralePerDay), Starved = siege.Starved + starved };
                break;
            case SiegeOrder.Bombard:
                siege = siege with { Morale = Math.Max(0, siege.Morale - rules.BombardMoralePerDay) };
                if (party.Phase == CampaignPhase.Camp)
                {
                    Batteries.Recall(sim, world, Batteries.Crews(sim, world, CampaignRules.LivingFighters(sim, world, party)));
                }

                break;
            case SiegeOrder.Mine:
                siege = Dig(sim, world, party, siege, rules);
                break;
        }

        siege = siege with { Order = SiegeOrder.None, Days = siege.Days + 1 };
        world.Factions.PartiesList[index] = world.Factions.PartiesList[index] with { Siege = siege };
        party = world.Factions.PartiesList[index];
        int morale = MoraleOf(sim, party);
        world.AddCampaignEvent(sim.Tick, CampaignEventKind.SiegeDay, party.Target, NameOf(had), starved, morale);
    }

    // A day of blockade: the latest `permille` of the garrison on the map (rounded up) leave it, and as much of its points kept off the map.
    private static int Starve(Simulation sim, GameWorld world, PartyRecord party, int permille)
    {
        if (permille <= 0 || !StrategicSettlements.TryGet(world, party.Target, out SettlementRecord camp))
        {
            return 0;
        }

        List<EntityId> garrison = GarrisonOf(sim, party);
        garrison.RemoveAll(f => ChiefHallRules.IsChief(sim, world, f)); // step 4, wave 4.14: the chief neither starves nor deserts his hall
        int take = (int)Math.Min(garrison.Count, (((long)garrison.Count * permille) + Permille - 1) / Permille);
        for (int k = 0; k < take; k++)
        {
            EntityId fighter = garrison[garrison.Count - 1 - k];
            Projectiles.DropAimedAt(world, fighter);
            sim.Entities.Destroy(fighter);
        }

        int s = world.Factions.SettlementsList.FindIndex(r => r.Id == camp.Id);
        int kept = (int)((long)camp.Garrison * permille / Permille);
        if (s >= 0 && kept > 0)
        {
            world.Factions.SettlementsList[s] = camp with { Garrison = camp.Garrison - kept };
        }

        sim.Log.Write(sim.Tick, LogLevel.Info, RaidDecision.LogCategory, "The blockade of settlement {id} takes {fighters} fighters and {points} kept points",
            LogField.Of("id", camp.Id), LogField.Of("fighters", take), LogField.Of("points", kept));
        return take;
    }

    // A day of digging: the garrison may find the mine (lost); else after MineDays the walls nearest the field camp fall.
    private static SiegeDays Dig(Simulation sim, GameWorld world, PartyRecord party, SiegeDays siege, CampaignSiegeDef rules)
    {
        int dug = siege.Mine + 1;
        if (MineRoll(sim, party.Id, siege.OrderDay) < rules.MineSpottedPermille)
        {
            world.AddCampaignEvent(sim.Tick, CampaignEventKind.MineSpotted, party.Target, string.Empty, party.CampTile, dug);
            sim.Log.Write(sim.Tick, LogLevel.Info, RaidDecision.LogCategory, "The garrison of settlement {id} found the mine on its day {day}",
                LogField.Of("id", party.Target), LogField.Of("day", dug));
            return siege with { Mine = 0, Spotted = siege.Spotted + 1 };
        }

        // Step 4, wave 4.18 (A3-30): a master's shoring digs it faster.
        if (dug < Heroes.WarTrophyRules.MineDays(sim, rules.MineDays) || !StrategicSettlements.TryGet(world, party.Target, out SettlementRecord camp))
        {
            return siege with { Mine = dug };
        }

        List<EntityId> walls = WallsOf(sim, world, camp);
        int size = world.Size;
        int cx = party.CampTile % size;
        int cy = party.CampTile / size;
        walls.Sort((a, b) =>
        {
            int da = EngineRules.Nearest(sim, world.Buildings.Get(a), cx, cy, size).Distance;
            int db = EngineRules.Nearest(sim, world.Buildings.Get(b), cx, cy, size).Distance;
            return da != db ? da.CompareTo(db) : a.Index.CompareTo(b.Index);
        });
        int fallen = 0;
        int first = -1;
        foreach (EntityId wall in walls.Take(rules.MineTiles))
        {
            if (Fortifications.Damage(sim, wall, Fortifications.MaxHp(sim, wall), EntityId.None) > 0)
            {
                Building b = world.Buildings.Get(wall);
                first = first < 0 ? (b.Y * size) + b.X : first;
                fallen++;
            }
        }

        world.AddCampaignEvent(sim.Tick, CampaignEventKind.MineCollapsed, party.Target, string.Empty, first, fallen);
        sim.Log.Write(sim.Tick, LogLevel.Warning, RaidDecision.LogCategory, "The mine under settlement {id} brings {walls} walls down", LogField.Of("id", party.Target),
            LogField.Of("walls", fallen));
        return siege with { Mine = 0, Morale = Math.Max(0, siege.Morale - rules.MineMorale) };
    }

    // The envoys: the garrison surrenders with its morale low and the army strong enough, else it sends them away.
    private static void Parley(Simulation sim, GameWorld world, int index)
    {
        CampaignSiegeDef rules = sim.Content.Campaign.Siege!;
        PartyRecord party = world.Factions.PartiesList[index];
        int morale = MoraleOf(sim, party);
        long ours = 0;
        foreach (EntityId member in CampaignRules.LivingFighters(sim, world, party))
        {
            ours += CampaignEstimate.FighterPower(sim, member, onWalls: false);
        }

        long theirs = 0;
        foreach (EntityId fighter in GarrisonOf(sim, party))
        {
            theirs += CampaignEstimate.FighterPower(sim, fighter, onWalls: true);
        }

        string? refused = morale >= rules.ParleyMoraleBelow ? MoraleHolds : ours * Permille < theirs * rules.ParleyPowerRatio ? TooWeak : null;
        if (refused is not null)
        {
            world.AddCampaignEvent(sim.Tick, CampaignEventKind.ParleyRefused, party.Target, refused, party.CampTile, morale);
            sim.Log.Write(sim.Tick, LogLevel.Info, RaidDecision.LogCategory, "The garrison of settlement {id} sends the envoys away ({why}, morale {morale})",
                LogField.Of("id", party.Target), LogField.Of("why", refused), LogField.Of("morale", morale));
            return;
        }

        int s = world.Factions.SettlementsList.FindIndex(r => r.Id == party.Target);
        SettlementRecord camp = world.Factions.SettlementsList[s];
        world.Factions.PartiesList[index] = party with { Siege = party.Siege! with { Surrendered = true } };
        world.AddCampaignEvent(sim.Tick, CampaignEventKind.Surrendered, party.Target, FactionNames.AssaultModes[(int)camp.AssaultMode], party.CampTile, morale);
        sim.Log.Write(sim.Tick, LogLevel.Warning, RaidDecision.LogCategory, "The garrison of settlement {id} surrenders (morale {morale}, power {ours} against {theirs})",
            LogField.Of("id", party.Target), LogField.Of("morale", morale), LogField.Of("ours", ours), LogField.Of("theirs", theirs));
        PlunderRules.Surrender(sim, world, s);
    }

    /// <summary>The roll of a day of digging of the campaign <paramref name="party"/> on siege day <paramref name="day"/>, 0..999 (the seed, the party, the day).</summary>
    internal static int MineRoll(Simulation sim, int party, int day) =>
        (int)(SplitMix64.Mix(sim.Seed ^ SplitMix64.Mix(MineSalt ^ ((ulong)(uint)party * SplitMix64.Gamma) ^ (ulong)(uint)day)) % Permille);

    // The campaign's guns whose stone harms walls (alive, on the map).
    private static List<EntityId> GunsOf(Simulation sim, GameWorld world, PartyRecord party)
    {
        var guns = new List<EntityId>();
        foreach (EntityId member in CampaignRules.LivingFighters(sim, world, party))
        {
            UnitDef unit = sim.Content.Get<UnitDef>(world.Combatants.Get(member).Unit);
            if (Batteries.IsGun(sim.Content, unit) && EngineRules.BuildingCounterPermille(sim.Content.Combat, unit, "wall") > 0)
            {
                guns.Add(member);
            }
        }

        return guns;
    }

    // The whole walls of the camp (a defense of kind wall with health), in entity order.
    private static List<EntityId> WallsOf(Simulation sim, GameWorld world, SettlementRecord camp)
    {
        var walls = new List<EntityId>();
        foreach (EntityId building in SettlementMaterializer.BuildingsOf(world, camp.Id))
        {
            if (SiegeHooks.WorkingLevel(sim.Content, world.Buildings.Get(building))?.Defense is { Kind: "wall" }
                && world.Durabilities.TryGet(building, out Durability d) && d.Hp > 0)
            {
                walls.Add(building);
            }
        }

        return walls;
    }

    // The tile of the camp's wall, tower or gate nearest the field camp (the batteries' aim); -1 without one.
    private static int AimOf(Simulation sim, GameWorld world, SettlementRecord camp, int campTile)
    {
        int size = world.Size;
        int best = -1;
        int bestDistance = int.MaxValue;
        foreach (EntityId building in SettlementMaterializer.BuildingsOf(world, camp.Id))
        {
            Building b = world.Buildings.Get(building);
            if (SiegeHooks.WorkingLevel(sim.Content, b)?.Defense is not { Kind: "wall" or "tower" or "gate" } || !world.Durabilities.TryGet(building, out Durability d) || d.Hp <= 0)
            {
                continue;
            }

            (int tile, int distance) = EngineRules.Nearest(sim, b, campTile % size, campTile / size, size);
            if (distance < bestDistance)
            {
                (best, bestDistance) = (tile, distance);
            }
        }

        return best;
    }

    // The garrison of the campaign's target on the map, in entity order.
    private static List<EntityId> GarrisonOf(Simulation sim, PartyRecord party) =>
        sim.World is { } world && StrategicSettlements.TryGet(world, party.Target, out SettlementRecord camp) ? SettlementMaterializer.GarrisonOf(sim, world, camp) : [];
}
