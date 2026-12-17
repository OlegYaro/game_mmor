using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Fog;
using Core.Heroes;
using Core.Jobs;
using Core.Logging;
using Core.Pathfinding;
using Core.Residents;
using Core.Sim;
using Core.Travel;

namespace Core.Raids;

/// <summary>The muster at the banner as the «Войско» window tells it (iteration 2, Б9, <see cref="CampaignRules.MusterOf"/>).</summary>
/// <param name="Gathered">Fighters by the hero at the banner.</param>
/// <param name="Total">Fighters of the muster alive on the map.</param>
/// <param name="Late">Those still on their way, in entity order («ждём «Северный»»).</param>
/// <param name="TicksLeft">Ticks before it sets out with those near by itself.</param>
/// <param name="DepartsIn">Ticks a threat at home still holds it (<see cref="CampaignRules.DepartsInTicks"/>: 0 none, -1 unknown).</param>
public sealed record CampaignMuster(int Gathered, int Total, IReadOnlyList<EntityId> Late, long TicksLeft, long DepartsIn);

/// <summary>
/// The militia a campaign may take, as the «Войско» window tells it (iteration 2, Б11, 03_combat_design §4.2, §5 п. 3: «+4 ополченца: −4
/// работника на время похода, ≈ −180 зол. производства»; <see cref="CampaignRules.MilitiaFor"/>).
/// </summary>
/// <param name="Villagers">The villagers that would go, in the militia's call order.</param>
/// <param name="Room">Most villagers that may go with these fighters now.</param>
/// <param name="WorkGold">The work <paramref name="Villagers"/> leave undone for the campaign's supply days, in gold.</param>
/// <param name="Refusal">Why none may go (<see cref="AlarmRules.MilitiaAlreadyCalled"/>, <see cref="AlarmRules.MilitiaTooFew"/>), or null.</param>
public sealed record CampaignMilitia(IReadOnlyList<EntityId> Villagers, int Room, long WorkGold, string? Refusal);

/// <summary>
/// The player's campaign «поход одним действием» (wave 5b-2, ADR 0029; <c>docs/audit/06_siege_research.md</c> §3,
/// <c>07_critic_siege.md</c> С5, С13, С19, С21, С26–С28; <c>data/balance/campaign.json</c>): the soldiers gather at the banner, march
/// off the map to a point near the target and walk the last tiles in formation, pitch a field camp, storm, fall back, withdraw and
/// come home with a report. It is the player's raid of slice C6 (<see cref="PlayerRaidRules"/>, the same party record of kind
/// <see cref="PartyKind.Player"/>) with a <see cref="PartyRecord.Phase"/>; the storm itself, the plunder and the burning are that
/// raid's (<see cref="PlayerRaidRules"/>, <see cref="PlunderRules"/>).
/// </summary>
/// <remarks>
/// <para><b>Setting out</b> (<see cref="CampaignSetCommand"/>, <see cref="WhyNot"/>): on an explored camp that can be raided, with the
/// fighters named (the selection) or, with none named, every soldier of the barracks and every engine of the player
/// (<see cref="DefaultFighters"/>: the archers of the towers and the soldiers of the outposts stay home); at most
/// <see cref="FactionBalanceDef.PlayerRaidFighters"/>. Step 3a (A1-19, <see cref="MusterPlace"/>): with a square (a paved block,
/// <see cref="BuiltRoads.Square"/>) the banner stands on it; else with a finished <see cref="CampaignBalanceDef.MusterBuilding"/> (the
/// well) next to that. Otherwise the banner stands <see cref="CampaignBalanceDef.BannerTiles"/> from the
/// settlement's center towards the target, the field camp <see cref="CampaignBalanceDef.CampDistanceTiles"/> from the target's
/// center towards the banner (both on the nearest free tile the hero can reach).</para>
/// <para><b>Muster</b> (<see cref="CampaignPhase.Muster"/>): the hero walks to the banner, the fighters follow it. Once every fighter
/// stands within <see cref="TravelBalanceDef.CompanionRadiusTiles"/> of the hero at the banner — or after
/// <see cref="CampaignBalanceDef.MusterTicks"/> — it sets out with those near (the others stay home; iteration 2 И4: not while a threat
/// at home lasts, <see cref="HeldAtHome"/>, then at once): the composition is written,
/// <see cref="CampaignBalanceDef.FoodPerFighterPerDay"/> × <see cref="CampaignBalanceDef.SupplyDays"/> food units per fighter move from
/// the storages into <see cref="PartyRecord.Supplies"/> (С28: no wagon), and from now on the campaign's residents eat from it, not
/// at home (<see cref="AwayEaters"/>).</para>
/// <para><b>March</b> (<see cref="CampaignPhase.March"/>): farther than <see cref="CampaignBalanceDef.WalkTiles"/> from the target the
/// campaign leaves the map (as a travel, <see cref="TravelRules.TryTrip"/>) and comes back onto it at a point that far from the target
/// at <see cref="PartyRecord.ArriveTick"/>; then the hero walks to the field camp and the fighters follow in formation. Once the hero
/// stands within <see cref="CampaignBalanceDef.CampRadiusTiles"/> of the camp's tile, the camp is pitched.</para>
/// <para><b>Camp</b> (<see cref="CampaignPhase.Camp"/>): the fighters stand around the hero; a member within the camp's radius heals at
/// <see cref="CampaignBalanceDef.CampHealPermille"/> of the barracks' rest, only while there is food, and nowhere else on the campaign
/// (<see cref="HealsOnCampaign"/>, С27). After <see cref="CampaignBalanceDef.CampSortieHours"/> near the target its garrison sorties
/// against the camp (<see cref="SortieRules"/>). The strength is told in words (<see cref="CampaignEstimate"/>).</para>
/// <para><b>Storm</b> (<see cref="CampaignPhase.Assault"/>, the order <c>assault</c>): the raid's assault (objectives on the gate, then the
/// hall), its plunder, burning or (wave 6, step 4 wave 4.13) the hold that takes the camp (<see cref="TakeRules"/>; a taken camp is no
/// target, <see cref="PlayerRaidRules.SubjugatedTarget"/>). <c>camp</c> falls back to the field camp (or moves it), <c>withdraw</c> sounds the horn.</para>
/// <para><b>Withdrawal</b> (<see cref="CampaignPhase.Withdraw"/>, <see cref="PartyRecord.Outcome"/>): the horn sounds when the player
/// orders it, when the camp is plundered, burnt or subjugated (that horn cannot be called off), when <see cref="CampaignBalanceDef.AutoRetreatPermille"/> of the fighters fell (the
/// player may call it off once with <c>assault</c>), when the hero goes down, when the food has been out for
/// <see cref="CampaignBalanceDef.HungerWithdrawHours"/>, when the storm gets nowhere for
/// <see cref="FactionBalanceDef.PlayerRaidMaxEngagedHours"/>, when nobody is left or the camp is gone. The fighters gather at the field
/// camp (the horn sounds at least <see cref="CampaignBalanceDef.HornTicks"/>, at most <see cref="CampaignBalanceDef.WithdrawTicks"/>),
/// then leave the map for home; a campaign turned back on its way out
/// goes home in the time it was out. At <see cref="PartyRecord.ReturnTick"/> they stand at the settlement's meeting tile, the food
/// left goes back to the storages, the party ends and the report is told (<see cref="CampaignEventKind.Report"/>).</para>
/// <para><b>Home</b> (С19): a camp on the map sends no raid (the raids leave strategic camps only); a raid decided while the campaign
/// is out is announced at least <see cref="CampaignBalanceDef.AwayWarnHours"/> ahead (<see cref="AwayWarnTicks"/>) and told to the
/// campaign (<see cref="CampaignEventKind.HomeThreat"/>); the horn brings it home. The soldiers out count as residents, so an empty
/// town is not «set back» while they are away.</para>
/// <para>Runs in the <c>raid</c> system (<see cref="PlayerRaidRules.Update"/>); integers only, nothing rolls.</para>
/// </remarks>
public static partial class CampaignRules
{
    /// <summary>Refusal: the campaign is switched off by the data.</summary>
    public const string Disabled = "disabled";

    /// <summary>Refusal: the target is still unknown in the fog (a campaign goes for an explored camp, 07_critic_siege С21).</summary>
    public const string Unexplored = "unexplored";

    /// <summary>Refusal: the hero is down, in a shelter or away.</summary>
    public const string HeroBusy = "hero_busy";

    /// <summary>
    /// The alarm is on, or a raid on the settlement is announced or on the map (<see cref="TravelRules.ThreatAtHome"/>). Iteration 2 И4: no
    /// refusal any more — the muster may be called, but it does not set out while the threat lasts (<see cref="HeldAtHome"/>).
    /// </summary>
    public const string Threat = "threat";

    /// <summary>Refusal: the player has no soldier at all (iteration 2 И4: «нет солдат — наймите в казарме»), not only none free to go.</summary>
    public const string NoArmy = "no_army";

    /// <summary>Refusal: no tile near the target can be reached from home.</summary>
    public const string Unreachable = "unreachable";

    /// <summary>Refusal of an order: no campaign is out.</summary>
    public const string NoCampaign = "no_campaign";

    /// <summary>Refusal of an order: the campaign cannot do it in its phase now (muster, the trip, the way home).</summary>
    public const string NotNow = "not_now";

    /// <summary>Refusal: the order is not <c>assault</c>, <c>camp</c> or <c>withdraw</c>.</summary>
    public const string UnknownOrder = "unknown_order";

    /// <summary>Refusal of <c>camp</c> at a tile: the tile is unknown, blocked, unreachable, inside the target or far from it.</summary>
    public const string BadTile = "bad_tile";

    /// <summary>Refusal of <c>assault</c>: the hero is down (the campaign goes home without it).</summary>
    public const string HeroDown = "hero_down";

    /// <summary>Refusal of <c>assault</c>: the campaign has no aim (plundered; set «burn» first).</summary>
    public const string NoAim = "no_aim";

    /// <summary>Refusal of <c>assault</c> while withdrawing: this horn cannot be called off (hunger, the hero down, the camp gone).</summary>
    public const string Final = "final";

    /// <summary>The order «Штурм!».</summary>
    public const string AssaultOrder = "assault";

    /// <summary>The order «в лагерь»: fall back to the field camp, or move it to a tile.</summary>
    public const string CampOrder = "camp";

    /// <summary>The order «Отход»: the horn of the withdrawal.</summary>
    public const string WithdrawOrder = "withdraw";

    /// <summary>Iteration 2 (Б9): the order «Выступить без них» — the muster sets out now with the fighters by the hero at the banner.</summary>
    public const string MarchOrder = "march";

    /// <summary>The reason of <see cref="CampaignEventKind.FellBack"/> when the army fell back by itself, broken (iteration 2, Б8).</summary>
    public const string ArmyRetreatReason = "army_retreat";

    /// <summary>The orders of <see cref="CampaignOrderCommand"/>; step 4, wave 4.11 (A3-05): with the orders of a siege day (<see cref="SiegeDayRules"/>).</summary>
    public static IReadOnlyList<string> Orders { get; } = [AssaultOrder, CampOrder, WithdrawOrder, MarchOrder, "bombard", "blockade", "mine", "parley",
        ChiefHallRules.DuelOrder];

    /// <summary>The player's campaign (a party of kind <see cref="PartyKind.Player"/> with a phase), or false.</summary>
    public static bool TryGet(GameWorld world, out PartyRecord party)
    {
        ArgumentNullException.ThrowIfNull(world);
        int index = IndexOf(world);
        party = index >= 0 ? world.Factions.PartiesList[index] : null!;
        return index >= 0;
    }

    /// <summary>True while a campaign has set out and not come home (its food is taken, its soldiers are away).</summary>
    public static bool IsOut(GameWorld world) => TryGet(world, out PartyRecord party) && party.Phase is not CampaignPhase.Muster;

    /// <summary>True while the campaign <paramref name="party"/> is off the map (its trip out or home).</summary>
    public static bool IsOffMap(Simulation sim, PartyRecord party)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(party);
        return (party.Phase == CampaignPhase.March && party.ArriveTick != FactionTable.Never && sim.Tick < party.ArriveTick)
            || (party.Phase == CampaignPhase.Withdraw && party.ReturnTick != FactionTable.Never);
    }

    /// <summary>
    /// The fighters a campaign without named fighters takes (see the class remarks): the player's soldiers that can be ordered, are
    /// in no party and no militia, are no archer of a tower or soldier of an outpost, then the player's engines; in entity order, at
    /// most <see cref="FactionBalanceDef.PlayerRaidFighters"/>.
    /// </summary>
    public static List<EntityId> DefaultFighters(Simulation sim) => DefaultFighters(sim, 0);

    /// <summary>
    /// The fighters a campaign on settlement <paramref name="settlement"/> without named fighters takes (<see cref="DefaultFighters(Simulation)"/>);
    /// step 3b, wave 3б.9 (A2-17): on a stand no engine and at most <see cref="StandDef.StandCampaignCap"/> (<see cref="FighterCap(Simulation, int)"/>).
    /// </summary>
    public static List<EntityId> DefaultFighters(Simulation sim, int settlement)
    {
        ArgumentNullException.ThrowIfNull(sim);
        var soldiers = new List<EntityId>();
        var engines = new List<EntityId>();
        if (sim.World is not { } world)
        {
            return soldiers;
        }

        bool stand = IsStand(world, settlement);
        ReadOnlySpan<EntityId> owners = world.Combatants.Entities;
        for (int i = 0; i < owners.Length; i++)
        {
            EntityId unit = owners[i];
            if (!CanGo(sim, world, unit))
            {
                continue;
            }

            if (Siege.SiegeWorks.IsEngine(sim, unit))
            {
                if (!stand)
                {
                    engines.Add(unit);
                }
            }
            else if (!IsPosted(sim, world, unit))
            {
                soldiers.Add(unit);
            }
        }

        return [.. soldiers.Concat(engines).Take(FighterCap(sim, settlement))];
    }

    /// <summary>
    /// Step 3b, wave 3б.9 (A2-17, P-314): most fighters a campaign on settlement <paramref name="settlement"/> takes — <see cref="FighterCap(Simulation)"/>,
    /// on a raid's stand at most <see cref="StandDef.StandCampaignCap"/>.
    /// </summary>
    public static int FighterCap(Simulation sim, int settlement)
    {
        ArgumentNullException.ThrowIfNull(sim);
        int cap = FighterCap(sim);
        return sim.World is { } world && IsStand(world, settlement) && sim.Content.Raids.Stands is { } stands ? Math.Min(cap, stands.StandCampaignCap) : cap;
    }

    /// <summary>True when settlement <paramref name="settlement"/> is a raid's stand (step 3b, wave 3б.9: a campaign on it takes no engine).</summary>
    public static bool IsStand(GameWorld world, int settlement)
    {
        ArgumentNullException.ThrowIfNull(world);
        return settlement > 0 && StrategicSettlements.TryGet(world, settlement, out SettlementRecord s) && s.IsStand;
    }

    /// <summary>
    /// Iteration 2 (Б18, К13): most fighters a campaign takes now — <see cref="FactionBalanceDef.PlayerRaidFightersByEra"/> by the settlement's
    /// era (24 / 48 / 120 / 240 since step 4, wave 4.4, Р12; militia and crews counted), never above <see cref="FactionBalanceDef.PlayerRaidFighters"/>.
    /// </summary>
    public static int FighterCap(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        FactionBalanceDef rules = sim.Content.Factions;
        if (rules.PlayerRaidFightersByEra is not { Count: > 0 } byEra)
        {
            return rules.PlayerRaidFighters;
        }

        int era = Construction.CurrentEra(sim).Order - 1;
        return Math.Min(rules.PlayerRaidFighters, byEra[Math.Clamp(era, 0, byEra.Count - 1)]);
    }

    /// <summary>The player's soldiers that stay home when the campaign takes <paramref name="fighters"/> (the window says «в городе остаются»).</summary>
    public static int StayHome(Simulation sim, IReadOnlyCollection<EntityId> fighters)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(fighters);
        return Economy.FoodSupply.Soldiers(sim) - fighters.Count(f => sim.World!.Residents.Has(f));
    }

    /// <summary>
    /// Why a campaign on settlement <paramref name="settlement"/> to <paramref name="mode"/> with <paramref name="units"/> (empty: the
    /// default fighters) would be refused now, or null. Read only: the game greys its button out and tells why; the command checks it again.
    /// </summary>
    public static string? WhyNot(Simulation sim, int settlement, string mode, UnitSelection units)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return Plan(sim, settlement, mode, units, out _, out _, out _);
    }

    /// <summary>
    /// Step 4, wave 4.7 (UX-40): why a campaign on settlement <paramref name="settlement"/> with <paramref name="units"/> (empty: the default
    /// fighters) does or does not start, as the stages <see cref="Plan"/> checks in its order: the target (<c>campaign.target</c>), the camp's
    /// centre explored (<c>campaign.scouted</c>), the hero free (<c>campaign.hero</c>), no other campaign (<c>campaign.busy</c>), fighters
    /// to take (<c>campaign.army</c>) and a way there (<c>campaign.route</c>). Every stage up to the first that refuses is listed, ✓ for
    /// those that held and ✕ for that one; when none refuses, the threat at home that holds the muster at the banner is a ◆
    /// (<c>campaign.home</c>). The mode does not matter for these stages (the plunder one is asked). Read only.
    /// </summary>
    public static IReadOnlyList<DiagnosisItem> Diagnose(Simulation sim, int settlement, UnitSelection units)
    {
        ArgumentNullException.ThrowIfNull(sim);
        string? why = Plan(sim, settlement, FactionNames.AssaultModes[(int)AssaultMode.Plunder], units, out List<EntityId> fighters, out _, out _);
        (string Key, string? Fix, Func<string, bool> Refuses)[] stages =
        [
            ("campaign.target", "target", r => r is Disabled or PlayerRaidRules.NoSettlement or PlayerRaidRules.NotAttackable or PlayerRaidRules.StandLeft
                or PlayerRaidRules.UnknownMode or PlayerRaidRules.SubjugatedTarget),
            ("campaign.scouted", "scout", r => r == Unexplored),
            ("campaign.hero", "hero", r => r is PlayerRaidRules.NoHero or HeroBusy),
            ("campaign.busy", "party", r => r == PlayerRaidRules.Busy),
            ("campaign.army", "army", r => r is NoArmy or PlayerRaidRules.NoFighters or CommandOrders.TooManyUnits),
            ("campaign.route", null, r => r == Unreachable),
        ];
        var list = new List<DiagnosisItem>();
        foreach ((string key, string? fix, Func<string, bool> refuses) in stages)
        {
            if (why is not null && refuses(why))
            {
                list.Add(new DiagnosisItem(key, DiagnosisState.Fail, fix, key == "campaign.army" ? fighters.Count : 0));
                return list;
            }

            list.Add(new DiagnosisItem(key, DiagnosisState.Ok));
        }

        if (why is not null)
        {
            // A refusal no stage names (a new one): keep the card honest with a failing catch-all.
            list.Add(new DiagnosisItem("campaign.other", DiagnosisState.Fail, null));
        }
        else if (HeldAtHome(sim) is not null)
        {
            list.Add(new DiagnosisItem("campaign.home", DiagnosisState.Warn));
        }

        return list;
    }

    /// <summary>
    /// Executes <see cref="CampaignSetCommand"/>: the campaign is called (the muster), or the command is refused with an event; iteration 2
    /// (Б11): up to <paramref name="militia"/> villagers go too (<see cref="MilitiaFor"/>, fewer when fewer may); step 4, wave 4.10 (A3-19): with a
    /// wagon train of <paramref name="wagon"/> (<see cref="WagonRules"/>; refused with <see cref="WagonRules.UnknownSize"/> when the data has no such size).
    /// </summary>
    internal static void Start(Simulation sim, int settlement, string mode, UnitSelection units, int militia = 0, WagonSize wagon = WagonSize.None)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (WagonRules.WhyNot(sim, wagon) is { } size)
        {
            Refuse(sim, settlement, size);
            return;
        }

        if (Plan(sim, settlement, mode, units, out List<EntityId> fighters, out int banner, out int campTile) is { } why)
        {
            Refuse(sim, settlement, why);
            return;
        }

        IReadOnlyList<EntityId> villagers = militia > 0 ? MilitiaFor(sim, fighters, militia, settlement).Villagers : [];
        CallUp(sim, settlement, mode, [.. fighters, .. villagers], banner, campTile, WagonRules.Called(sim, wagon));
    }

    /// <summary>
    /// <see cref="Threat"/> while the threat at home holds the muster back (it sets out once it is over), or null: a campaign not yet out
    /// waits at the banner (iteration 2 И4; the game tells it in the panel).
    /// </summary>
    public static string? HeldAtHome(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { } world && TravelRules.ThreatAtHome(sim, world) is not null ? Threat : null;
    }

    /// <summary>
    /// Iteration 2 (Б9, 03_combat_design §4.6 п. 4 «Выступим через 40 с»): ticks until a muster held at home may set out — 0 without a threat;
    /// with the alarm alone, what is left of its quiet time (<see cref="CombatBalanceDef.AlarmQuietTicks"/>) once it fell quiet; -1 while a raid
    /// is announced or on the map, or the alarm has not fallen quiet yet (nobody can tell).
    /// </summary>
    public static long DepartsInTicks(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || HeldAtHome(sim) is null)
        {
            return 0;
        }

        if (!string.Equals(TravelRules.ThreatAtHome(sim, world), TravelRules.AlarmReason, StringComparison.Ordinal)
            || world.Factions.Parties.Any(p => p.Target == Building.PlayerSettlement && p.Kind != PartyKind.Player
                && (p.State is PartyState.Engaged or PartyState.Retreating || (p.State is PartyState.Gathering or PartyState.Marching && sim.Tick >= p.WarnTick))))
        {
            return -1;
        }

        AlarmState alarm = world.Combat.Alarm;
        return alarm.QuietSinceTick < 0 ? -1 : Math.Max(0, sim.Content.Combat.AlarmQuietTicks - (sim.Tick - alarm.QuietSinceTick));
    }

    /// <summary>
    /// Iteration 2 (Б9, 03_combat_design §4.2 «Собрано 5 из 6, ждём …»): the muster at the banner — the fighters by the hero there, all of
    /// them, those still on their way (in entity order), the ticks left before it sets out with those near, and <see cref="DepartsInTicks"/>.
    /// Null without a campaign at its muster.
    /// </summary>
    public static CampaignMuster? MusterOf(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || !TryGet(world, out PartyRecord party) || party.Phase != CampaignPhase.Muster)
        {
            return null;
        }

        int radius = sim.Content.Travel.CompanionRadiusTiles;
        var late = new List<EntityId>();
        int total = 0;
        foreach (EntityId member in RaidTactics.MembersOf(world, party.Id))
        {
            if (member == world.HeroEntity || !CombatRules.IsAlive(sim, member) || !sim.Positions.Has(member))
            {
                continue;
            }

            total++;
            if (!Within(sim, world, world.HeroEntity, party.EntryTile, 1) || !Near(sim, world, member, world.HeroEntity, radius))
            {
                late.Add(member);
            }
        }

        long left = Math.Max(0, sim.Content.Campaign.MusterTicks - (sim.Tick - party.PhaseTick));
        return new CampaignMuster(total - late.Count, total, late, left, DepartsInTicks(sim));
    }

    /// <summary>
    /// Iteration 2 (Б11, 03_combat_design §5 п. 3): up to <paramref name="wanted"/> villagers that would go with a campaign of
    /// <paramref name="fighters"/> as its militia — the militia's call order (<see cref="MilitiaDef.ProfessionOrder"/>), not those in a shelter or
    /// already at the posts; at most the militia's share of the residents (<see cref="MilitiaDef.SharePermille"/>), at most
    /// <see cref="CampaignMilitiaDef.SharePermille"/> of all who go (<see cref="MilitiaPrice.CampaignRoom"/>) and within
    /// <see cref="FighterCap(Simulation, int)"/> of the campaign's target <paramref name="settlement"/> (0: none named) — with their work for the supply
    /// days in gold. None while the militia stands at home. Read only.
    /// </summary>
    public static CampaignMilitia MilitiaFor(Simulation sim, IReadOnlyCollection<EntityId> fighters, int wanted, int settlement = 0)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(fighters);
        if (sim.World is not { } world || sim.Content.Combat.Militia is not { } rules || sim.Content.Campaign.Militia is null)
        {
            return new CampaignMilitia([], 0, 0, AlarmRules.MilitiaTooFew);
        }

        MilitiaQuote quote = AlarmRules.QuoteMilitia(sim);
        if (quote.Refusal == AlarmRules.MilitiaAlreadyCalled)
        {
            return new CampaignMilitia([], 0, 0, quote.Refusal);
        }

        List<EntityId> candidates = AlarmRules.MilitiaCandidates(sim, world, rules)
            .FindAll(v => world.Residents.Get(v).State is not (ResidentState.Sheltering or ResidentState.Sheltered or ResidentState.Defending));
        int soldiers = fighters.Count(f => !Siege.SiegeWorks.IsEngine(sim, f));
        int room = Math.Min(Math.Min(quote.Cap, candidates.Count), Math.Min(MilitiaPrice.CampaignRoom(sim.Content, soldiers), FighterCap(sim, settlement) - fighters.Count));
        room = Math.Max(0, room);
        List<EntityId> going = candidates.GetRange(0, Math.Min(room, Math.Max(0, wanted)));
        long work = MilitiaPrice.WorkGold(sim, going, (long)SupplyDays(sim) * sim.Calendar.TicksPerDay);
        return new CampaignMilitia(going, room, work, room == 0 ? AlarmRules.MilitiaTooFew : null);
    }

    /// <summary>
    /// Step 4 wave 4.1 (AX54 (а), AX56 (б)): how many of those a campaign would take can set a hall on fire — the melee fighters among
    /// <paramref name="units"/> (shooters, engines and units that only strike buildings cannot) and the <paramref name="militia"/> villagers
    /// (<see cref="MilitiaFor"/>). The chief is not counted (AX64): it leads every march as a banner, not a fighter (Р8, ADR 0041), and
    /// takes no assault order, so a march of archers and the chief comes back with the hall standing. 0 is what the card of a march to
    /// burn calls «сжечь нечем». Read only; 0 without a world.
    /// </summary>
    public static int BurnersOf(Simulation sim, IReadOnlyCollection<EntityId> units, int militia)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(units);
        if (sim.World is not { } world)
        {
            return 0;
        }

        int burners = Math.Max(0, militia);
        foreach (EntityId unit in units)
        {
            if (unit != world.HeroEntity && CombatRules.IsAlive(sim, unit) && world.Combatants.TryGet(unit, out Combatant c)
                && sim.Content.Get<UnitDef>(c.Unit) is { IsRanged: false, StructuresOnly: false, Engine: null })
            {
                burners++;
            }
        }

        return burners;
    }

    /// <summary>The fighters a campaign with <paramref name="units"/> would take (the default ones when none are named); empty without a world.</summary>
    public static List<EntityId> FightersFor(Simulation sim, UnitSelection units) => FightersFor(sim, units, 0);

    /// <summary>
    /// The fighters a campaign on settlement <paramref name="settlement"/> with <paramref name="units"/> would take (<see cref="FightersFor(Simulation, UnitSelection)"/>);
    /// step 3b, wave 3б.9: on a stand an engine named stays home and at most <see cref="StandDef.StandCampaignCap"/> go.
    /// </summary>
    public static List<EntityId> FightersFor(Simulation sim, UnitSelection units, int settlement)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return [];
        }

        if (units.Count == 0)
        {
            return DefaultFighters(sim, settlement);
        }

        bool stand = IsStand(world, settlement);
        int cap = FighterCap(sim, settlement);
        var picked = new List<EntityId>();
        foreach (EntityId unit in units)
        {
            if (!picked.Contains(unit) && CanGo(sim, world, unit) && picked.Count < cap && !(stand && Siege.SiegeWorks.IsEngine(sim, unit)))
            {
                picked.Add(unit);
            }
        }

        return picked;
    }

    /// <summary>
    /// Step 3a (A1-19): where the army musters, or null when it musters at the banner out of the center: the middle tile of the
    /// settlement's square (<see cref="BuiltRoads.Square"/>, <c>OnSquare</c>), else the middle tile of the finished
    /// <see cref="CampaignBalanceDef.MusterBuilding"/> nearest the center (the well). Read only; the game names the place with it.
    /// </summary>
    public static (int X, int Y, bool OnSquare)? MusterPlace(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        string? muster = sim.Content.Campaign.MusterBuilding;
        if (BuiltRoads.Square(sim, muster) is { } square)
        {
            return (square.X, square.Y, true);
        }

        return muster is not null && Construction.NearestFinished(sim, muster) is { } well ? (well.X, well.Y, false) : null;
    }

    // The checks of a campaign's start, with the fighters, the banner and the field camp's tile it would have.
    private static string? Plan(Simulation sim, int settlement, string mode, UnitSelection units, out List<EntityId> fighters, out int banner, out int campTile)
    {
        fighters = [];
        banner = -1;
        campTile = -1;
        if (!sim.Content.Campaign.Enabled)
        {
            return Disabled;
        }

        if (sim.World is not { } world || !StrategicSettlements.TryGet(world, settlement, out SettlementRecord camp))
        {
            return PlayerRaidRules.NoSettlement;
        }

        if (camp.State == SettlementState.Destroyed || SettlementMaterializer.TemplateOf(sim.Content, camp) is null)
        {
            return camp.IsStand ? PlayerRaidRules.StandLeft : PlayerRaidRules.NotAttackable; // step 3b, wave 3б.9: the clan left it, or it burnt
        }

        AssaultMode aim = AimOf(mode);
        if (aim == AssaultMode.None)
        {
            return PlayerRaidRules.UnknownMode;
        }

        if (camp.IsSubjugated)
        {
            return PlayerRaidRules.SubjugatedTarget; // wave 6, step 4 wave 4.13: it is the player's; release it first
        }

        if (aim == AssaultMode.Take && TakeRules.WhyNotTake(camp) is { } never)
        {
            return never; // step 3b, wave 3б.8: a stand is never taken
        }

        // Step 4, wave 4.13 (A3-21): «Разорить» a camp still recovering burns it (PlunderRules.Burns) instead of the refusal of before.
        if (world.Fog.GetState(camp.X, camp.Y) == FogState.Unknown)
        {
            return Unexplored;
        }

        EntityId hero = world.HeroEntity;
        if (hero == EntityId.None || !sim.Positions.TryGet(hero, out Position heroAt))
        {
            return PlayerRaidRules.NoHero;
        }

        if (!CombatRules.IsAlive(sim, hero) || world.Factions.Travel is not null
            || world.Heroes.Get(hero).Activity is HeroActivity.Downed or HeroActivity.Sheltering or HeroActivity.Sheltered or HeroActivity.Travelling)
        {
            return HeroBusy;
        }

        if (PlayerRaidRules.HasParty(world))
        {
            return PlayerRaidRules.Busy;
        }

        if (units.Count > sim.Content.Combat.MaxCommandUnits)
        {
            return CommandOrders.TooManyUnits;
        }

        fighters = FightersFor(sim, units, settlement); // step 3b, wave 3б.9: on a stand no engine, at most standCampaignCap
        if (fighters.Count == 0)
        {
            return units.Count == 0 && Economy.FoodSupply.Soldiers(sim) == 0 ? NoArmy : PlayerRaidRules.NoFighters;
        }

        int heroTile = (heroAt.TileY * world.Size) + heroAt.TileX;
        int component = world.Pathfinder.Connectivity.GetComponent(heroTile);
        if (component == ConnectivityMap.NoComponent)
        {
            return Unreachable;
        }

        CampaignBalanceDef rules = sim.Content.Campaign;
        (int homeX, int homeY) = Construction.GetTerritory(sim) is { } land ? (land.CenterX, land.CenterY) : (heroAt.TileX, heroAt.TileY);

        // Step 3a (A1-19): the army musters on the square (the free tile nearest its middle); without a square by the well (the free
        // tile next to it towards the target); without either at the banner, as before.
        banner = MusterPlace(sim) is { } place
            ? FreeTileToward(sim, world, place.X, place.Y, camp.X, camp.Y, place.OnSquare ? 0 : 1, component)
            : FreeTileToward(sim, world, homeX, homeY, camp.X, camp.Y, rules.BannerTiles, component);
        banner = banner >= 0 ? banner : heroTile;
        // Step 4, wave 4.12 (A3-09): beyond the reach of a wide ring's towers (the stronghold's), not only so far from its center.
        int distance = rules.CampDistanceFor(SettlementMaterializer.TemplateOf(sim.Content, camp),
            id => sim.Content.TryGetId(id, out DefId def) && sim.Content.Get(def) is BuildingDef b && b.Levels.Any(l => l.Defense is not null));
        campTile = FreeTileToward(sim, world, camp.X, camp.Y, banner % world.Size, banner / world.Size, distance, component);
        return campTile < 0 ? Unreachable : null;
    }

    // The campaign is called: the party, its members following the hero to the banner.
    private static void CallUp(Simulation sim, int settlement, string mode, List<EntityId> fighters, int banner, int campTile, WagonTrain? train)
    {
        GameWorld world = sim.World!;
        FactionTable table = world.Factions;
        int s = IndexOfSettlement(world, settlement);
        SettlementRecord camp = table.SettlementsList[s];
        var party = new PartyRecord(table.NextPartyId, FactionIds.Player, PartyKind.Player, Building.PlayerSettlement, settlement, 0, [],
            PartyState.Marching, sim.Tick, FactionTable.Never, FactionTable.Never, FactionTable.Never, banner, 0, FactionTable.Never,
            Phase: CampaignPhase.Muster, PhaseTick: sim.Tick, CampTile: campTile, Train: train,
            Plan: CampaignPlanRules.Begin(sim, settlement)); // step 4, wave 4.15 (A3-04): the campaign by stages
        table.NextPartyId++;
        table.PartiesList.Add(party);
        world.PartyMembers.Set(world.HeroEntity, new PartyMember(party.Id, PartyRole.Fighter));
        foreach (EntityId fighter in fighters)
        {
            world.PartyMembers.Set(fighter, new PartyMember(party.Id, PartyRole.Fighter));
            CombatRules.SetOrder(sim, fighter, new CombatOrder(CombatOrderKind.Follow, -1, EntityId.None, CombatStance.Defend, sim.Tick));
        }

        table.SettlementsList[s] = camp with { AssaultMode = AimOf(mode), PlunderEndTick = FactionTable.Never };
        HeroRules.LeadTo(sim, world, banner);
        world.AddCampaignEvent(sim.Tick, CampaignEventKind.Mustered, settlement, mode, banner, fighters.Count);
        world.AddFactionEvent(sim.Tick, FactionEventKind.PlayerRaidStarted, camp.Faction, settlement, mode, 0, fighters.Count, CompassDirection.North, 0);
        sim.Log.Write(sim.Tick, LogLevel.Info, RaidDecision.LogCategory, "The campaign ({id}) on settlement {settlement} to {mode} musters {fighters} fighters at {banner}",
            LogField.Of("id", party.Id), LogField.Of("settlement", settlement), LogField.Of("mode", mode), LogField.Of("fighters", fighters.Count),
            LogField.Of("banner", banner));
    }

    /// <summary>
    /// Why <see cref="CampaignOrderCommand"/> with <paramref name="order"/> (and <paramref name="tile"/> for a camp moved) would be refused
    /// now, or null (read only; the game greys out its buttons).
    /// </summary>
    public static string? WhyNotOrder(Simulation sim, string order, int tile)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || !TryGet(world, out PartyRecord party))
        {
            return NoCampaign;
        }

        if (!Orders.Contains(order))
        {
            return UnknownOrder;
        }

        if (SiegeDayRules.IsDayOrder(order))
        {
            return SiegeDayRules.WhyNot(sim, order); // step 4, wave 4.11 (A3-05): the order of a siege day
        }

        if (string.Equals(order, MarchOrder, StringComparison.Ordinal))
        {
            // Iteration 2 (Б9): «Выступить без них» only at the banner, with the hero there, and not while a threat at home holds it back.
            return party.Phase != CampaignPhase.Muster || !Within(sim, world, world.HeroEntity, party.EntryTile, 1) ? NotNow : HeldAtHome(sim);
        }

        if (party.Phase == CampaignPhase.Muster || IsOffMap(sim, party))
        {
            // At the banner or on the trip only the horn: it calls the muster off, or turns the trip out back home.
            return string.Equals(order, WithdrawOrder, StringComparison.Ordinal) && party.Phase != CampaignPhase.Withdraw ? null : NotNow;
        }

        switch (order)
        {
            case AssaultOrder:
                if (!HeroStands(sim, world))
                {
                    return HeroDown;
                }

                if (party.Phase == CampaignPhase.Assault)
                {
                    return NotNow;
                }

                if (party.Phase == CampaignPhase.Withdraw && party.Outcome is not (CampaignOutcome.Withdrew or CampaignOutcome.Losses or CampaignOutcome.Plundered
                    or CampaignOutcome.TimedOut))
                {
                    return Final;
                }

                return StrategicSettlements.TryGet(world, party.Target, out SettlementRecord camp) && camp.AssaultMode != AssaultMode.None ? null : NoAim;
            case CampOrder:
                if (party.Phase == CampaignPhase.Withdraw)
                {
                    return NotNow;
                }

                return tile < 0 ? (party.Phase == CampaignPhase.Camp ? NotNow : null) : CheckCampTile(sim, world, party, tile) < 0 ? BadTile : null;
            case WithdrawOrder:
                return party.Phase == CampaignPhase.Withdraw ? NotNow : null;
            case ChiefHallRules.DuelOrder:
                return ChiefHallRules.WhyNotDuel(sim, world, party); // step 4, wave 4.14 (A3-33): the duel in the chief's hall
            default:
                return UnknownOrder;
        }
    }

    /// <summary>Executes <see cref="CampaignOrderCommand"/> (see the class remarks), or refuses it with an event.</summary>
    internal static void Order(Simulation sim, string order, int tile)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (WhyNotOrder(sim, order, tile) is { } why)
        {
            int target = sim.World is { } w && TryGet(w, out PartyRecord p) ? p.Target : 0;
            Refuse(sim, target, why);
            return;
        }

        GameWorld world = sim.World!;
        int index = IndexOf(world);
        if (SiegeDayRules.IsDayOrder(order))
        {
            SiegeDayRules.Give(sim, world, index, order);
            return;
        }

        switch (order)
        {
            case AssaultOrder:
                BeginAssault(sim, world, index);
                break;
            case CampOrder:
                FallBack(sim, world, index, tile);
                break;
            case MarchOrder:
                SetOut(sim, world, index);
                break;
            case ChiefHallRules.DuelOrder:
                ChiefHallRules.Duel(sim, world, index);
                break;
            default:
                Withdraw(sim, world, index, CampaignOutcome.Withdrew);
                break;
        }
    }

    /// <summary>
    /// Wave 5b-2 (С27): how much <paramref name="entity"/> heals this hour when it is a member of a campaign that has set out — in the
    /// field camp's radius while there is food, the barracks' rest times <see cref="CampaignBalanceDef.CampHealPermille"/> (at least 1);
    /// elsewhere, off the map or hungry, nothing. False (and 0) for anybody else.
    /// </summary>
    internal static bool HealsOnCampaign(Simulation sim, EntityId entity, int max, out int heal)
    {
        heal = 0;
        if (sim.World is not { } world || !world.PartyMembers.TryGet(entity, out PartyMember member) || !TryGet(world, out PartyRecord party)
            || member.Party != party.Id || party.Phase == CampaignPhase.Muster)
        {
            return false;
        }

        if (IsOffMap(sim, party) || party.HungryTick != FactionTable.Never || party.CampTile < 0 || !sim.Positions.TryGet(entity, out Position p))
        {
            return true;
        }

        int size = world.Size;
        if (AgentMovement.Distance(p.TileX, p.TileY, party.CampTile % size, party.CampTile / size) > sim.Content.Campaign.CampRadiusTiles)
        {
            return true;
        }

        CombatBalanceDef balance = sim.Content.Combat;
        long rest = (long)max * balance.HealPermillePerHour / 1000 * balance.RestHealPermille / 1000;
        heal = (int)Math.Max(1, rest * sim.Content.Campaign.CampHealPermille / 1000);
        return true;
    }

    /// <summary>
    /// Wave 5b-2: the residents of the campaign that has set out eat from its supplies, not at home: how many of them there are
    /// (<paramref name="soldiers"/> of them soldiers). 0 without a campaign out.
    /// </summary>
    public static int AwayEaters(Simulation sim, out int soldiers)
    {
        ArgumentNullException.ThrowIfNull(sim);
        soldiers = 0;
        if (sim.World is not { } world || !TryGet(world, out PartyRecord party) || party.Phase == CampaignPhase.Muster)
        {
            return 0;
        }

        int eaters = 0;
        foreach (EntityId member in RaidTactics.MembersOf(world, party.Id))
        {
            if (world.Residents.TryGet(member, out Resident resident) && resident.State != ResidentState.Leaving)
            {
                eaters++;
                soldiers += WorkPriorities.IsSoldier(sim.Content.Get<ProfessionDef>(resident.Profession)) ? 1 : 0;
            }
        }

        return eaters;
    }

    /// <summary>Wave 5b-2 (С19): the least warning of a raid decided now — the campaign's <see cref="CampaignBalanceDef.AwayWarnHours"/> while one is out, else 0.</summary>
    public static long AwayWarnTicks(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { } world && IsOut(world) ? sim.Content.Campaign.AwayWarnHours * HourTicks(sim) : 0;
    }

    /// <summary>
    /// A fighter died (called by <see cref="CombatRules"/> before its removal; not the hero): a member of the campaign out counts
    /// among its fallen (a resident also in its soldiers lost), a fighter of the target's faction (no peaceful figure) among the slain.
    /// </summary>
    internal static void OnKilled(Simulation sim, GameWorld world, EntityId entity, byte faction) => OnKilled(sim, world, entity, faction, wounded: false);

    /// <summary>
    /// <see cref="OnKilled(Simulation, GameWorld, EntityId, byte)"/>; step 4, wave 4.17 (A3-29): a member carried off <paramref name="wounded"/> counts
    /// among the campaign's fallen (it left the fight), not among its soldiers or residents lost.
    /// </summary>
    internal static void OnKilled(Simulation sim, GameWorld world, EntityId entity, byte faction, bool wounded)
    {
        int index = IndexOf(world);
        if (index < 0 || world.Factions.PartiesList[index] is not { Phase: not CampaignPhase.Muster } party)
        {
            return;
        }

        if (faction == FactionIds.Player && WagonRules.OnCartKilled(sim, world, entity))
        {
            return; // step 4, wave 4.10 (A3-19): a wagon of the field camp, no fighter
        }

        if (world.PartyMembers.TryGet(entity, out PartyMember member) && member.Party == party.Id && world.Combatants.TryGet(entity, out Combatant c))
        {
            bool resident = world.Residents.Has(entity) && !wounded;
            world.Factions.PartiesList[index] = party with
            {
                Fallen = AddUnit(party.FallenList, c.Unit),
                SoldiersLost = party.SoldiersLost + (resident ? 1 : 0),
                ResidentsLost = party.ResidentsLost + (resident ? 1 : 0),
            };
            return;
        }

        // The peaceful figures of a camp (units that flee) are no foes slain.
        if (faction != FactionIds.Player && StrategicSettlements.TryGet(world, party.Target, out SettlementRecord camp) && camp.Faction == faction
            && world.Combatants.TryGet(entity, out Combatant foe) && sim.Content.Get<UnitDef>(foe.Unit) is { Flees: false })
        {
            world.Factions.PartiesList[index] = party with { Slain = party.Slain + 1 };
        }
    }

    /// <summary>
    /// Step 4, wave 4.17 (A3-29): the id of the player's campaign out (set out, not mustering) whose member <paramref name="entity"/> is; -1 when it
    /// is none.
    /// </summary>
    internal static int OutPartyOf(GameWorld world, EntityId entity)
    {
        int index = IndexOf(world);
        return index >= 0 && world.Factions.PartiesList[index] is { Phase: not CampaignPhase.Muster } party && world.PartyMembers.TryGet(entity, out PartyMember member)
            && member.Party == party.Id ? party.Id : -1;
    }

    /// <summary>Step 4, wave 4.17 (A3-29): true while campaign <paramref name="party"/> of the player is out (set out and not yet home).</summary>
    internal static bool IsOutParty(GameWorld world, int party)
    {
        int index = IndexOf(world);
        return index >= 0 && world.Factions.PartiesList[index] is { Phase: not CampaignPhase.Muster } record && record.Id == party;
    }

    /// <summary>Step 4, wave 4.17 (A3-29): the wagons of the player's campaign <paramref name="party"/> out; 0 without a train or such a campaign.</summary>
    internal static int WagonsOf(GameWorld world, int party)
    {
        int index = IndexOf(world);
        return index >= 0 && world.Factions.PartiesList[index] is { Phase: not CampaignPhase.Muster } record && record.Id == party ? record.Train?.Wagons ?? 0 : 0;
    }

    /// <summary>The campaign's plunder brought <paramref name="gold"/> gold and <paramref name="goods"/> units of goods home (for its report).</summary>
    internal static void OnPlundered(GameWorld world, int gold, int goods)
    {
        int index = IndexOf(world);
        if (index >= 0)
        {
            PartyRecord party = world.Factions.PartiesList[index];
            world.Factions.PartiesList[index] = party with { GoldTaken = party.GoldTaken + gold, StacksTaken = party.StacksTaken + goods };
        }
    }

    /// <summary>
    /// Checks the campaign of a loaded game against the restored entities: while it is off the map every member is alive and away
    /// (the hero travelling, a resident travelling, an engine out of the fight), and its trip ends after the save's tick. The first
    /// problem, or null.
    /// </summary>
    internal static string? CheckOnLoad(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        GameWorld world = sim.World!;
        if (!TryGet(world, out PartyRecord party))
        {
            return null;
        }

        if (party.Phase != CampaignPhase.Muster && party.CampTile < 0)
        {
            return "a campaign that has set out has no field camp";
        }

        if (WagonRules.CheckOnLoad(sim, party) is { } wagons)
        {
            return wagons; // step 4, wave 4.10 (A3-19)
        }

        if (SiegePlatformRules.CheckOnLoad(sim, party) is { } platform)
        {
            return platform; // step 4, wave 4.12 (A3-09)
        }

        if (!IsOffMap(sim, party))
        {
            return null;
        }

        if (party.Phase == CampaignPhase.Withdraw && party.ReturnTick <= sim.Tick)
        {
            return $"it comes home at {party.ReturnTick}, not after tick {sim.Tick}";
        }

        foreach (EntityId member in RaidTactics.MembersOf(world, party.Id))
        {
            bool away = sim.Entities.IsAlive(member) && sim.Positions.Has(member) && world.Movers.Has(member)
                && (world.Heroes.TryGet(member, out Hero hero) ? hero.Activity == HeroActivity.Travelling
                    : world.Residents.TryGet(member, out Resident resident) ? resident.State == ResidentState.Travelling
                    : Siege.SiegeWorks.IsEngine(sim, member) && (world.Combatants.Get(member).Flags & CombatantConditions.Sheltered) != 0);
            if (!away)
            {
                return $"member {member} of the campaign is not away";
            }
        }

        return null;
    }

    /// <summary>
    /// Wave 5b-2 (С27): the target settlement and the member its garrison sorties against now — the campaign has camped before its
    /// target for <see cref="CampaignBalanceDef.CampSortieHours"/>, stands in its field camp, and the garrison's melee fighters are at least
    /// as many as the campaign's fighters able to fight (at half their health or more); the member nearest the target's center (then the
    /// lower index). False otherwise.
    /// </summary>
    internal static bool TryGetCampSortie(Simulation sim, GameWorld world, out int settlement, out EntityId target)
    {
        settlement = 0;
        target = EntityId.None;
        if (!TryGet(world, out PartyRecord party) || party.Phase != CampaignPhase.Camp || party.ArriveTick == FactionTable.Never
            || sim.Tick - party.ArriveTick < sim.Content.Campaign.CampSortieHours * HourTicks(sim)
            || !StrategicSettlements.TryGet(world, party.Target, out SettlementRecord camp) || camp.State != SettlementState.Active)
        {
            return false;
        }

        // The garrison goes out only when its melee fighters are at least as many as the campaign's fighters able to fight (not badly
        // hurt): against a stronger camp it keeps behind its wall — a sortie must not be a gift to the besiegers (AT6).
        int able = 0;
        foreach (EntityId member in RaidTactics.MembersOf(world, party.Id))
        {
            if (member != world.HeroEntity && CombatRules.IsAlive(sim, member) && sim.Positions.Has(member) && !Siege.SiegeWorks.IsEngine(sim, member)
                && (long)world.Combatants.Get(member).Hp * 2 >= Combatants.MaxHp(sim, member))
            {
                able++;
            }
        }

        int melee = SettlementMaterializer.GarrisonOf(sim, world, camp).Count(f => sim.Content.Get<UnitDef>(world.Combatants.Get(f).Unit) is { IsRanged: false, StructuresOnly: false });
        if (melee < able)
        {
            return false;
        }

        long best = long.MaxValue;
        foreach (EntityId member in RaidTactics.MembersOf(world, party.Id))
        {
            if (!CombatRules.IsAlive(sim, member) || !sim.Positions.TryGet(member, out Position p) || Siege.SiegeWorks.IsEngine(sim, member))
            {
                continue;
            }

            long dx = p.TileX - camp.X;
            long dy = p.TileY - camp.Y;
            long d = (dx * dx) + (dy * dy);
            if (d < best || (d == best && member.Index < target.Index))
            {
                (best, target) = (d, member);
            }
        }

        settlement = camp.Id;
        return target != EntityId.None;
    }

    /// <summary>The outcome a raid's end reason means for a campaign (<see cref="PlayerRaidRules.End"/>).</summary>
    internal static CampaignOutcome OutcomeOf(string why) => why switch
    {
        PlunderRules.Plundered => CampaignOutcome.Plundered,
        PlunderRules.Destroyed => CampaignOutcome.Destroyed,
        PlunderRules.Subjugated => CampaignOutcome.Subjugated,
        PlayerRaidRules.TimedOut => CampaignOutcome.TimedOut,
        PlayerRaidRules.Beaten => CampaignOutcome.Beaten,
        PlayerRaidRules.Gone => CampaignOutcome.Gone,
        PlayerRaidRules.NoHall => CampaignOutcome.NoHall,
        _ => CampaignOutcome.Withdrew,
    };

    /// <summary>The save and event name of <paramref name="outcome"/>.</summary>
    public static string NameOf(CampaignOutcome outcome) => FactionNames.CampaignOutcomes[(int)outcome];

    // A fighter of the player that a campaign may take: one the player can order, in no party and no militia, a soldier or an engine.
    private static bool CanGo(Simulation sim, GameWorld world, EntityId unit) =>
        unit != world.HeroEntity && CommandOrders.IsCommandable(sim, unit) && !world.PartyMembers.Has(unit) && !AlarmRules.IsMilitia(world, unit)
        && (Siege.SiegeWorks.IsEngine(sim, unit)
            || (world.Residents.TryGet(unit, out Resident resident) && WorkPriorities.IsSoldier(sim.Content.Get<ProfessionDef>(resident.Profession))));

    // An archer of a tower's crew or a soldier of an outpost: the town keeps them (С19 «в городе остаются»).
    private static bool IsPosted(Simulation sim, GameWorld world, EntityId unit)
    {
        EntityId post = WorkCrews.WorkplaceOf(world, unit);
        return post != EntityId.None && world.Buildings.TryGet(post, out Building b)
            && (JobRules.IsTowerPost(sim, b) || Outposts.IsOutpost(Construction.DefOf(sim.Content, b)));
    }

    private static AssaultMode AimOf(string mode) =>
        string.Equals(mode, FactionNames.AssaultModes[(int)AssaultMode.Plunder], StringComparison.Ordinal) ? AssaultMode.Plunder
        : string.Equals(mode, FactionNames.AssaultModes[(int)AssaultMode.Take], StringComparison.Ordinal) ? AssaultMode.Take
        : AssaultMode.None;

    // The free tile nearest the point `distance` tiles from (fromX, fromY) towards (toX, toY), in `component`; -1 when none is near.
    private static int FreeTileToward(Simulation sim, GameWorld world, int fromX, int fromY, int toX, int toY, int distance, int component)
    {
        (int x, int y) = PointToward(world.Size, fromX, fromY, toX, toY, distance);
        List<int> free = TravelRoute.FreeTilesAround(world, (y * world.Size) + x, component, 1, sim.Content.Travel.PlaceRadiusTiles);
        return free.Count > 0 ? free[0] : -1;
    }

    /// <summary>The tile <paramref name="distance"/> tiles (Euclidean, rounded down) from (fromX, fromY) towards (toX, toY), on the map; the start itself when they meet.</summary>
    internal static (int X, int Y) PointToward(int size, int fromX, int fromY, int toX, int toY, int distance)
    {
        long dx = toX - fromX;
        long dy = toY - fromY;
        long length = ISqrt((dx * dx) + (dy * dy));
        if (length == 0)
        {
            return (fromX, fromY);
        }

        long step = Math.Min(distance, length);
        int x = (int)Math.Clamp(fromX + (dx * step / length), 0, size - 1);
        int y = (int)Math.Clamp(fromY + (dy * step / length), 0, size - 1);
        return (x, y);
    }

    /// <summary>The integer square root of <paramref name="value"/> (rounded down; 0 for 0 and below).</summary>
    internal static long ISqrt(long value)
    {
        if (value <= 0)
        {
            return 0;
        }

        long root = 0;
        long bit = 1L << 62;
        while (bit > value)
        {
            bit >>= 2;
        }

        while (bit != 0)
        {
            if (value >= root + bit)
            {
                value -= root + bit;
                root = (root >> 1) + bit;
            }
            else
            {
                root >>= 1;
            }

            bit >>= 2;
        }

        return root;
    }

    private static PartyUnitCount[] AddUnit(IReadOnlyList<PartyUnitCount> list, DefId unit)
    {
        var counts = new List<PartyUnitCount>(list);
        int at = counts.FindIndex(c => c.Unit == unit);
        if (at >= 0)
        {
            counts[at] = counts[at] with { Count = counts[at].Count + 1 };
        }
        else
        {
            counts.Add(new PartyUnitCount(unit, 1));
            counts.Sort((a, b) => a.Unit.Value.CompareTo(b.Unit.Value));
        }

        return [.. counts];
    }

    private static long HourTicks(Simulation sim) => Math.Max(1, sim.Calendar.TicksPerDay / Calendar.HoursPerDay);

    internal static bool HeroStands(Simulation sim, GameWorld world)
    {
        EntityId hero = world.HeroEntity;
        return hero != EntityId.None && CombatRules.IsAlive(sim, hero) && sim.Positions.Has(hero) && world.PartyMembers.Has(hero)
            && world.Heroes.Get(hero).Activity is not (HeroActivity.Downed or HeroActivity.Travelling);
    }

    private static int IndexOf(GameWorld world)
    {
        List<PartyRecord> parties = world.Factions.PartiesList;
        for (int i = 0; i < parties.Count; i++)
        {
            if (parties[i].IsCampaign)
            {
                return i;
            }
        }

        return -1;
    }

    private static int IndexOfSettlement(GameWorld world, int id)
    {
        List<SettlementRecord> settlements = world.Factions.SettlementsList;
        for (int i = 0; i < settlements.Count; i++)
        {
            if (settlements[i].Id == id)
            {
                return i;
            }
        }

        return -1;
    }

    private static void Refuse(Simulation sim, int settlement, string why)
    {
        sim.Log.Write(sim.Tick, LogLevel.Warning, RaidDecision.LogCategory, "A campaign command for settlement {settlement} is refused: {why}",
            LogField.Of("settlement", settlement), LogField.Of("why", why));
        sim.World?.AddCampaignEvent(sim.Tick, CampaignEventKind.Refused, settlement, why, -1, 0);
    }
}
