using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Fog;
using Core.Heroes;
using Core.Logging;
using Core.Pathfinding;
using Core.Residents;
using Core.Sim;
using Core.Travel;

namespace Core.Raids;

/// <summary>The campaign's phases (see <see cref="CampaignRules"/>).</summary>
public static partial class CampaignRules
{
    /// <summary>The campaign's part of the <c>raid</c> system (called by <see cref="PlayerRaidRules.Update"/>; see the class remarks).</summary>
    internal static void Update(Simulation sim, GameWorld world, int index)
    {
        CampaignPlanRules.Update(sim, world, index); // step 4, wave 4.15 (A3-04): the stage changes by itself with the state
        PartyRecord party = world.Factions.PartiesList[index];
        if (party.Phase != CampaignPhase.Muster)
        {
            EatOnTheWay(sim, world, index);
            WagonRules.UpdateHunger(sim, world, index); // step 4, wave 4.10 (A3-19): a hungry army with a train deserts
            TellThreatAtHome(sim, world, party);
        }

        switch (party.Phase)
        {
            case CampaignPhase.Muster:
                Muster(sim, world, index);
                return;
            case CampaignPhase.Withdraw:
                UpdateWithdraw(sim, world, index);
                return;
        }

        if (IsOffMap(sim, world.Factions.PartiesList[index]))
        {
            return;
        }

        if (party.Phase == CampaignPhase.March && party.ArriveTick != FactionTable.Never && sim.Tick >= party.ArriveTick && IsAwayNow(world, party))
        {
            ComeBackNearTheTarget(sim, world, index);
            return;
        }

        if (WhyTurnHome(sim, world, index) is { } outcome)
        {
            Withdraw(sim, world, index, outcome);
            return;
        }

        party = world.Factions.PartiesList[index];
        if (party.Phase is CampaignPhase.Camp or CampaignPhase.Assault)
        {
            // Step 4, wave 4.11 (A3-05): the day's order settles at the turn of a siege day; the limit of the siege may send the army home.
            SiegeDayRules.Update(sim, world, index);
            party = world.Factions.PartiesList[index];

            // Step 4, wave 4.12 (A3-09): the siege platform's works, its tower and its repairs.
            if (party.IsCampaign && party.Phase is CampaignPhase.Camp or CampaignPhase.Assault)
            {
                SiegePlatformRules.Update(sim, world, index);
                party = world.Factions.PartiesList[index];
            }
        }

        switch (party.Phase)
        {
            case CampaignPhase.March:
                Regroup(sim, world, party);
                if (Within(sim, world, world.HeroEntity, party.CampTile, sim.Content.Campaign.CampRadiusTiles))
                {
                    Pitch(sim, world, index, CampaignEventKind.Camped);
                }
                else if (HeroIdle(world))
                {
                    HeroRules.LeadTo(sim, world, party.CampTile);
                }

                return;
            case CampaignPhase.Camp:
                Regroup(sim, world, party);
                return;
            case CampaignPhase.Assault:
                Storm(sim, world, index);
                return;
        }
    }

    // The muster at the banner: the hero walks there, the fighters follow; it sets out once they stand by the hero there, or after the
    // muster's time with those near. A hero gone down calls the muster off.
    private static void Muster(Simulation sim, GameWorld world, int index)
    {
        PartyRecord party = world.Factions.PartiesList[index];
        if (!HeroStands(sim, world))
        {
            Disband(sim, world, index, CampaignOutcome.HeroDown);
            return;
        }

        if (!StrategicSettlements.TryGet(world, party.Target, out SettlementRecord camp) || camp.State == SettlementState.Destroyed)
        {
            Disband(sim, world, index, CampaignOutcome.Gone);
            return;
        }

        Regroup(sim, world, party);
        int radius = sim.Content.Travel.CompanionRadiusTiles;
        List<EntityId> fighters = LivingFighters(sim, world, party);
        bool atBanner = Within(sim, world, world.HeroEntity, party.EntryTile, 1);
        bool gathered = atBanner && fighters.TrueForAll(f => Near(sim, world, f, world.HeroEntity, radius));
        if (!atBanner && HeroIdle(world))
        {
            HeroRules.LeadTo(sim, world, party.EntryTile);
        }

        // Iteration 2 И4: a threat at home does not forbid the muster, it holds the setting out until it is over.
        if ((gathered || sim.Tick - party.PhaseTick >= sim.Content.Campaign.MusterTicks) && HeldAtHome(sim) is null)
        {
            SetOut(sim, world, index);
        }
    }

    // The campaign sets out with the fighters near the hero (the others stay home): the composition, the food, then the trip off the
    // map to the point WalkTiles from the target — or on foot from here when the target is nearer than that.
    private static void SetOut(Simulation sim, GameWorld world, int index)
    {
        PartyRecord party = world.Factions.PartiesList[index];
        EntityId hero = world.HeroEntity;
        int radius = sim.Content.Travel.CompanionRadiusTiles;
        var going = new List<EntityId>();
        foreach (EntityId fighter in LivingFighters(sim, world, party))
        {
            if (Near(sim, world, fighter, hero, radius))
            {
                going.Add(fighter);
            }
            else
            {
                Release(sim, world, fighter);
            }
        }

        if (going.Count == 0)
        {
            Disband(sim, world, index, CampaignOutcome.Beaten);
            return;
        }

        var composition = new SortedDictionary<int, int>();
        foreach (EntityId fighter in going)
        {
            int unit = world.Combatants.Get(fighter).Unit.Value;
            composition[unit] = composition.GetValueOrDefault(unit) + 1;
        }

        // Step 4, wave 4.10 (A3-19): with a train the food is its size's days, and the siege stock is loaded too.
        (IReadOnlyList<Trade.CaravanGoods> supplies, int food) = TakeFood(sim, going.Count(world.Residents.Has), party.Train?.FoodDays ?? SupplyDays(sim));
        WagonTrain? train = party.Train;
        if (train is not null)
        {
            (List<Trade.CaravanGoods> stock, train) = WagonRules.Load(sim, train, going.Count);
            supplies = WagonRules.Merge(supplies, stock);
        }

        Position heroAt = sim.Positions.Get(hero);
        int heroTile = (heroAt.TileY * world.Size) + heroAt.TileX;
        party = party with
        {
            Composition = [.. composition.Select(c => new PartyUnitCount(new DefId(c.Key), c.Value))],
            InitialCount = going.Count,
            DepartTick = sim.Tick,
            Phase = CampaignPhase.March,
            PhaseTick = sim.Tick,
            Supplies = supplies,
            FoodTaken = food,
            HungryTick = food == 0 && going.Exists(world.Residents.Has) ? sim.Tick : FactionTable.Never,
            Train = train is not null && food == 0 && going.Exists(world.Residents.Has) ? train with { Hungry = true } : train,
        };

        StrategicSettlements.TryGet(world, party.Target, out SettlementRecord camp);
        CampaignBalanceDef rules = sim.Content.Campaign;
        int component = world.Pathfinder.Connectivity.GetComponent(heroTile);
        long ticks = 0;
        int arrival = heroTile;
        bool trip = rules.WalkTiles > 0 && AgentMovement.Distance(heroAt.TileX, heroAt.TileY, camp.X, camp.Y) > rules.WalkTiles + sim.Content.Travel.MinDistanceTiles;
        if (trip)
        {
            int walkFrom = FreeTileToward(sim, world, camp.X, camp.Y, heroAt.TileX, heroAt.TileY, rules.WalkTiles, component);
            trip = walkFrom >= 0 && TravelRules.TryTrip(sim, world, heroTile, walkFrom, [hero, .. going], out arrival, out ticks);
        }

        if (trip)
        {
            foreach (EntityId member in (List<EntityId>)[hero, .. going])
            {
                CombatRules.ClearOrder(sim, member);
                TravelRules.TakeOff(sim, world, member);
            }

            // Step 4, wave 4.10 (A3-19): the train's march stops for the night camps.
            (int nights, long stops) = WagonRules.NightCamps(sim, train, ticks);
            ticks += stops;
            party = nights > 0 ? party with { Train = party.Train! with { Nights = nights } } : party;
            world.Factions.PartiesList[index] = party with { ArriveTick = sim.Tick + ticks, EntryTile = arrival };
            if (nights > 0)
            {
                world.AddCampaignEvent(sim.Tick, CampaignEventKind.NightCamps, party.Target, string.Empty, arrival, nights);
            }
        }
        else
        {
            world.Factions.PartiesList[index] = party with { ArriveTick = sim.Tick, EntryTile = heroTile };
            HeroRules.LeadTo(sim, world, party.CampTile);
        }

        world.AddCampaignEvent(sim.Tick, CampaignEventKind.SetOut, party.Target, going.Count.ToString(System.Globalization.CultureInfo.InvariantCulture),
            arrival, ticks);
        sim.Log.Write(sim.Tick, LogLevel.Info, RaidDecision.LogCategory, "The campaign ({id}) sets out with {fighters} fighters and {food} food: {how}",
            LogField.Of("id", party.Id), LogField.Of("fighters", going.Count), LogField.Of("food", food),
            LogField.Of("how", trip ? $"off the map for {ticks} ticks" : "on foot"));
    }

    // The trip out ends: the members come back onto the map at the point near the target, the fighters follow the hero, and the hero
    // walks to the field camp.
    private static void ComeBackNearTheTarget(Simulation sim, GameWorld world, int index)
    {
        PartyRecord party = world.Factions.PartiesList[index];
        List<EntityId> members = HeroFirst(world, party);
        TravelRules.PutDownAround(sim, world, members, party.EntryTile, party.EntryTile, party.EntryTile, HeroStopReason.Arrived);
        foreach (EntityId member in members)
        {
            if (member != world.HeroEntity && CombatRules.IsAlive(sim, member))
            {
                CombatRules.SetOrder(sim, member, new CombatOrder(CombatOrderKind.Follow, -1, EntityId.None, CombatStance.Defend, sim.Tick));
            }
        }

        world.Factions.PartiesList[index] = party with { ArriveTick = sim.Tick };
        HeroRules.LeadTo(sim, world, party.CampTile);
        world.AddCampaignEvent(sim.Tick, CampaignEventKind.Arrived, party.Target, string.Empty, party.EntryTile, 0);
    }

    // The field camp is pitched (or the soldiers are back in it): the camp phase.
    private static void Pitch(Simulation sim, GameWorld world, int index, CampaignEventKind kind)
    {
        PartyRecord party = world.Factions.PartiesList[index];
        world.Factions.PartiesList[index] = party with
        {
            Phase = CampaignPhase.Camp,
            PhaseTick = sim.Tick,
            State = PartyState.Marching,
            ArriveTick = kind == CampaignEventKind.Camped ? sim.Tick : party.ArriveTick, // the camp's time before the target counts from here (С27)
        };
        world.AddCampaignEvent(sim.Tick, kind, party.Target, string.Empty, party.CampTile, 0);
        sim.Log.Write(sim.Tick, LogLevel.Info, RaidDecision.LogCategory, "The campaign ({id}) camps at {tile}", LogField.Of("id", party.Id),
            LogField.Of("tile", party.CampTile));
        WagonRules.SetUpCarts(sim, world, index); // step 4, wave 4.10 (A3-19): the wagons stand in the field camp
        OpenTheatre(sim, world, party.Id);
    }

    // Iteration 2 (Б21): the assault's battle theatre opens once the field camp is pitched; its later phases follow the campaign's record
    // by themselves.
    private static void OpenTheatre(Simulation sim, GameWorld world, int party)
    {
        if (Battle.BattleRules.TheatreOfParty(world, party) is null)
        {
            Battle.BattleRules.OpenAssault(sim, party);
        }
    }

    // «Штурм!»: the raid's assault begins (or goes on after a horn called off).
    private static void BeginAssault(Simulation sim, GameWorld world, int index)
    {
        PartyRecord party = world.Factions.PartiesList[index];
        bool calledOff = party.Phase == CampaignPhase.Withdraw;
        Position hero = sim.Positions.Get(world.HeroEntity);
        party = party with
        {
            Phase = CampaignPhase.Assault,
            PhaseTick = sim.Tick,
            State = PartyState.Engaged,
            EntryTile = (hero.TileY * world.Size) + hero.TileX,
            WarnTick = FactionTable.Never,
            // Iteration 2 (Б8): a storm ordered while the army is below its retreat line is the player's word — it does not fall back again.
            AutoRetreatOff = party.AutoRetreatOff || party.Outcome == CampaignOutcome.Losses || IsArmyBroken(sim, world, party),
            Outcome = CampaignOutcome.None,
        };
        world.Factions.PartiesList[index] = party;
        // Everyone walking with the hero or standing in the camp goes into the storm; the siege orders the player gave (a ladder, the
        // gate, a hut, an attack) are kept.
        foreach (EntityId member in RaidTactics.MembersOf(world, party.Id))
        {
            if (member != world.HeroEntity && world.CombatOrders.TryGet(member, out CombatOrder order) && order.Kind is CombatOrderKind.Follow or CombatOrderKind.Move)
            {
                CombatRules.ClearOrder(sim, member);
            }
        }

        if (calledOff)
        {
            world.AddCampaignEvent(sim.Tick, CampaignEventKind.HornCalledOff, party.Target, string.Empty, -1, 0);
        }

        world.AddCampaignEvent(sim.Tick, CampaignEventKind.Assault, party.Target, string.Empty, party.EntryTile, 0);
        sim.Log.Write(sim.Tick, LogLevel.Info, RaidDecision.LogCategory, "The campaign ({id}) storms settlement {settlement}", LogField.Of("id", party.Id),
            LogField.Of("settlement", party.Target));
    }

    // The storm: the raid's objectives, its plunder and burning (whose end turns the campaign home, PlayerRaidRules.End); a storm that
    // gets nowhere for a day turns home too.
    private static void Storm(Simulation sim, GameWorld world, int index)
    {
        PartyRecord party = world.Factions.PartiesList[index];
        int s = IndexOfSettlement(world, party.Target);
        SettlementRecord camp = world.Factions.SettlementsList[s];
        if (camp.State != SettlementState.Active || SettlementMaterializer.TemplateOf(sim.Content, camp) is null)
        {
            return; // the camp comes onto the map in the next factions tick
        }

        if (PlunderRules.Burns(sim, camp) && PlunderRules.HallOf(sim, world, camp.Id) == EntityId.None)
        {
            Withdraw(sim, world, index, CampaignOutcome.NoHall);
            return;
        }

        long hour = HourTicks(sim);
        if (camp.PlunderEndTick == FactionTable.Never && sim.Tick - party.PhaseTick >= sim.Content.Factions.PlayerRaidMaxEngagedHours * hour)
        {
            Withdraw(sim, world, index, CampaignOutcome.TimedOut);
            return;
        }

        if (camp.AssaultMode == AssaultMode.None)
        {
            return; // plundered and no new aim: the storm waits for the player's word (set «burn» or sound the horn)
        }

        if (!party.AutoRetreatOff && IsArmyBroken(sim, world, party))
        {
            ArmyRetreat(sim, world, index);
            return;
        }

        List<EntityId> members = RaidTactics.MembersOf(world, party.Id);
        PlayerRaidRules.Assault(sim, world, party, camp, members);
        PlunderRules.Update(sim, world, party, s, members);
    }

    /// <summary>
    /// Iteration 2 (Б8, К2): the power of campaign <paramref name="party"/> at its set-out (its composition) and now (its living fighters), by
    /// the one formula of their units (<see cref="CampaignEstimate.UnitPower"/>, the forge's tier now); the hero is not counted. (0, 0) without
    /// a formula in the data.
    /// </summary>
    public static (long AtSetOut, long Now) ArmyPower(Simulation sim, PartyRecord party)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(party);
        if (sim.World is not { } world)
        {
            return (0, 0);
        }

        ContentCatalog content = sim.Content;
        int tier = WeaponTiers.ForgeLevel(sim, Building.PlayerSettlement);
        long start = 0;
        foreach (PartyUnitCount entry in party.Composition)
        {
            start += (long)CampaignEstimate.UnitPower(content, content.Get<UnitDef>(entry.Unit), tier) * entry.Count;
        }

        long now = 0;
        foreach (EntityId fighter in LivingFighters(sim, world, party))
        {
            now += CampaignEstimate.UnitPower(content, content.Get<UnitDef>(world.Combatants.Get(fighter).Unit), tier);
        }

        return (start, now);
    }

    // The army's power fell below armyRetreatPermille of its set-out power (К2, symmetric to a raid's retreatAtPermille).
    private static bool IsArmyBroken(Simulation sim, GameWorld world, PartyRecord party)
    {
        int line = sim.Content.Campaign.ArmyRetreatPermille;
        if (line <= 0)
        {
            return false;
        }

        (long start, long now) = ArmyPower(sim, party);
        return start > 0 && now * 1000 < start * line;
    }

    // The army falls back to the field camp by itself (03 §17.2 «отход»): the hero and every fighter not holding its ground; the storm can
    // be ordered again («Новый штурм»), and a storm ordered below the line does not fall back again (AutoRetreatOff).
    private static void ArmyRetreat(Simulation sim, GameWorld world, int index)
    {
        PartyRecord party = world.Factions.PartiesList[index];
        world.Factions.PartiesList[index] = party with { Phase = CampaignPhase.Camp, PhaseTick = sim.Tick, State = PartyState.Marching };
        int s = IndexOfSettlement(world, party.Target);
        world.Factions.SettlementsList[s] = world.Factions.SettlementsList[s] with { PlunderEndTick = FactionTable.Never };
        bool hero = HeroStands(sim, world);
        if (hero)
        {
            HeroRules.LeadTo(sim, world, party.CampTile);
        }

        var going = new List<EntityId>();
        foreach (EntityId fighter in LivingFighters(sim, world, party))
        {
            bool holds = world.CombatOrders.TryGet(fighter, out CombatOrder order) && (order.Kind == CombatOrderKind.Hold || order.Stance == CombatStance.Hold);
            if (!holds && CommandOrders.IsCommandable(sim, fighter))
            {
                going.Add(fighter);
            }
        }

        if (hero)
        {
            going.ForEach(f => CombatRules.SetOrder(sim, f, new CombatOrder(CombatOrderKind.Follow, -1, EntityId.None, CombatStance.Defend, sim.Tick)));
        }
        else if (going.Count > 0)
        {
            CommandOrders.FormUp(sim, new UnitSelection(going), party.CampTile % world.Size, party.CampTile / world.Size);
        }

        world.AddCampaignEvent(sim.Tick, CampaignEventKind.FellBack, party.Target, ArmyRetreatReason, party.CampTile, going.Count);
        sim.Log.Write(sim.Tick, LogLevel.Info, RaidDecision.LogCategory, "The campaign ({id}) is broken and falls back to its camp with {going} fighters",
            LogField.Of("id", party.Id), LogField.Of("going", going.Count));
    }

    // «В лагерь»: back to the field camp, or the camp moves to `tile` first.
    private static void FallBack(Simulation sim, GameWorld world, int index, int tile)
    {
        PartyRecord party = world.Factions.PartiesList[index];
        bool moved = tile >= 0;
        if (moved)
        {
            party = party with { CampTile = CheckCampTile(sim, world, party, tile) };
        }

        world.Factions.PartiesList[index] = party with { Phase = CampaignPhase.Camp, PhaseTick = sim.Tick, State = PartyState.Marching };
        SettlementRecord camp = world.Factions.SettlementsList[IndexOfSettlement(world, party.Target)];
        world.Factions.SettlementsList[IndexOfSettlement(world, party.Target)] = camp with { PlunderEndTick = FactionTable.Never };
        CallEveryoneBack(sim, world, party);
        if (moved)
        {
            WagonRules.MoveCarts(sim, world, party); // step 4, wave 4.10 (A3-19): the wagons follow the camp
        }
        world.AddCampaignEvent(sim.Tick, moved ? CampaignEventKind.CampMoved : CampaignEventKind.FellBack, party.Target, string.Empty, party.CampTile, 0);
    }

    /// <summary>
    /// The horn: the campaign at index <paramref name="index"/> turns home for <paramref name="outcome"/> (see the class remarks). At the
    /// banner the muster is called off; on the trip out it turns back; already withdrawing, nothing changes.
    /// </summary>
    internal static void Withdraw(Simulation sim, GameWorld world, int index, CampaignOutcome outcome)
    {
        PartyRecord party = world.Factions.PartiesList[index];
        if (party.Phase == CampaignPhase.Muster)
        {
            Disband(sim, world, index, outcome);
            return;
        }

        if (party.Phase == CampaignPhase.Withdraw)
        {
            return;
        }

        int s = IndexOfSettlement(world, party.Target);
        if (s >= 0)
        {
            SettlementRecord camp = world.Factions.SettlementsList[s];
            world.Factions.SettlementsList[s] = camp with { PlunderEndTick = FactionTable.Never };
        }

        bool tripOut = IsOffMap(sim, party);
        party = party with { Phase = CampaignPhase.Withdraw, PhaseTick = sim.Tick, State = PartyState.Marching, Outcome = outcome };
        if (tripOut)
        {
            // Turned back on its way out: home in the time it has been out.
            party = party with { ReturnTick = sim.Tick + Math.Max(1, sim.Tick - party.DepartTick), EntryTile = HomeTile(sim, world, party.EntryTile) };
            world.Factions.PartiesList[index] = party;
            world.AddCampaignEvent(sim.Tick, CampaignEventKind.Withdraw, party.Target, NameOf(outcome), party.CampTile, 0);
            world.AddCampaignEvent(sim.Tick, CampaignEventKind.HomeBound, party.Target, string.Empty, party.EntryTile, party.ReturnTick - sim.Tick);
            return;
        }

        world.Factions.PartiesList[index] = party;
        CallEveryoneBack(sim, world, party);
        world.AddCampaignEvent(sim.Tick, CampaignEventKind.Withdraw, party.Target, NameOf(outcome), party.CampTile, 0);
        sim.Log.Write(sim.Tick, LogLevel.Info, RaidDecision.LogCategory, "The campaign ({id}) withdraws: {outcome}", LogField.Of("id", party.Id),
            LogField.Of("outcome", NameOf(outcome)));
    }

    // Withdrawing: the soldiers gather at the field camp (at most WithdrawTicks), then leave the map for home; at the end of the way
    // home the campaign is over.
    private static void UpdateWithdraw(Simulation sim, GameWorld world, int index)
    {
        PartyRecord party = world.Factions.PartiesList[index];
        if (party.ReturnTick != FactionTable.Never)
        {
            if (sim.Tick >= party.ReturnTick)
            {
                Finish(sim, world, index);
            }

            return;
        }

        bool hero = HeroStands(sim, world);
        List<EntityId> fighters = LivingFighters(sim, world, party);
        int radius = sim.Content.Campaign.CampRadiusTiles;
        if (hero && HeroIdle(world) && !Within(sim, world, world.HeroEntity, party.CampTile, radius))
        {
            HeroRules.LeadTo(sim, world, party.CampTile);
        }

        Regroup(sim, world, party);
        bool gathered = (!hero || Within(sim, world, world.HeroEntity, party.CampTile, radius))
            && fighters.TrueForAll(f => Within(sim, world, f, party.CampTile, radius + sim.Content.Travel.CompanionRadiusTiles));
        long sounding = sim.Tick - party.PhaseTick;
        if ((gathered && sounding >= sim.Content.Campaign.HornTicks) || sounding >= sim.Content.Campaign.WithdrawTicks)
        {
            GoHome(sim, world, index);
        }
    }

    // The campaign leaves the map for home: the hero (when it stands) and the living fighters; a hero gone down rises at home anyway and
    // leaves the party. Nobody left: home at once.
    private static void GoHome(Simulation sim, GameWorld world, int index)
    {
        WagonRules.PackCarts(sim, world, index); // step 4, wave 4.10 (A3-19): the wagons leave the field camp with the army
        SiegePlatformRules.Dismantle(sim, world, index); // step 4, wave 4.12 (A3-09): the platform's engines stay behind as firewood
        PartyRecord party = world.Factions.PartiesList[index];
        EntityId hero = world.HeroEntity;
        bool heroGoes = HeroStands(sim, world);
        if (!heroGoes && hero != EntityId.None && world.PartyMembers.TryGet(hero, out PartyMember member) && member.Party == party.Id)
        {
            world.PartyMembers.Remove(hero);
        }

        List<EntityId> going = LivingFighters(sim, world, party);
        if (heroGoes)
        {
            going.Insert(0, hero);
        }

        // The dead that are still listed leave the party now (their removal is pending).
        foreach (EntityId listed in RaidTactics.MembersOf(world, party.Id))
        {
            if (!going.Contains(listed))
            {
                world.PartyMembers.Remove(listed);
            }
        }

        if (going.Count == 0)
        {
            world.Factions.PartiesList[index] = party with { ReturnTick = sim.Tick, EntryTile = HomeTile(sim, world, party.CampTile) };
            Finish(sim, world, index);
            return;
        }

        Position first = sim.Positions.Get(going[0]);
        int from = (first.TileY * world.Size) + first.TileX;
        int home = HomeTile(sim, world, from);
        if (!TravelRules.TryTrip(sim, world, from, home, going, out int arrival, out long ticks))
        {
            arrival = home;
            ticks = sim.Content.Travel.MinTicks;
        }

        foreach (EntityId traveller in going)
        {
            CombatRules.ClearOrder(sim, traveller);
            TravelRules.TakeOff(sim, world, traveller);
        }

        // Step 4, wave 4.10 (A3-19): the train's march home stops for the night camps too.
        (int nights, long stops) = WagonRules.NightCamps(sim, party.Train, ticks);
        ticks = Math.Max(1, ticks + stops);
        world.Factions.PartiesList[index] = party with { ReturnTick = sim.Tick + ticks, EntryTile = arrival };
        if (nights > 0)
        {
            world.AddCampaignEvent(sim.Tick, CampaignEventKind.NightCamps, party.Target, string.Empty, arrival, nights);
        }

        world.AddCampaignEvent(sim.Tick, CampaignEventKind.HomeBound, party.Target, string.Empty, arrival, ticks);
    }

    // Home: the members stand at the meeting tile and go back to their work, the food left returns to the storages, the party ends and
    // the report is told.
    private static void Finish(Simulation sim, GameWorld world, int index)
    {
        WagonRules.PackCarts(sim, world, index); // step 4, wave 4.10: nobody went home the long way (nobody left), the wagons go too
        SiegePlatformRules.Dismantle(sim, world, index); // step 4, wave 4.12 (A3-09)
        CampaignPlanRules.Update(sim, world, index); // step 4, wave 4.15 (A3-04): the last stages settle before the party ends
        PartyRecord party = world.Factions.PartiesList[index];
        List<EntityId> members = HeroFirst(world, party);
        List<EntityId> away = [.. members.Where(m => IsTravelling(sim, world, m))];
        if (away.Count > 0)
        {
            TravelRules.PutDownAround(sim, world, away, party.EntryTile, party.EntryTile, party.EntryTile, HeroStopReason.Arrived);
        }

        // Step 4, wave 4.10 (A3-19): the days of food the train brings back for those who came home, before the food goes to the storages.
        long perDay = (long)Math.Max(1, members.Count(m => world.Residents.Has(m) && sim.Entities.IsAlive(m))) * sim.Content.Campaign.FoodPerFighterPerDay;
        int daysLeft = party.Train is null || perDay <= 0 ? -1 : (int)Math.Min(int.MaxValue, FoodLeft(sim.Content, party) * 10 / perDay);
        int returned = ReturnFood(sim, party);
        foreach (EntityId member in members)
        {
            world.PartyMembers.Remove(member);
            if (member != world.HeroEntity && CombatRules.IsAlive(sim, member))
            {
                CombatRules.ClearOrder(sim, member);
            }
        }

        world.Factions.PartiesList.RemoveAt(index);
        int s = IndexOfSettlement(world, party.Target);
        byte faction = 0;
        if (s >= 0)
        {
            SettlementRecord camp = world.Factions.SettlementsList[s];
            faction = camp.Faction;
            world.Factions.SettlementsList[s] = camp with { AssaultMode = AssaultMode.None, PlunderEndTick = FactionTable.Never };
        }

        string outcome = NameOf(party.Outcome);
        var report = new CampaignReport(party.Target, faction, outcome, party.InitialCount, party.SoldiersLost, party.Slain, party.GoldTaken, party.StacksTaken, party.FoodTaken, Math.Max(0, party.FoodTaken - returned), party.DepartTick == FactionTable.Never ? 0 : sim.Tick - party.DepartTick,
            daysLeft, party.Train?.Hungry ?? false, party.Train?.Deserted ?? 0, party.Train?.Lost ?? 0,
            party.Siege is { } siege ? siege.Days + (siege.Order != SiegeOrder.None ? 1 : 0) : 0, party.Siege?.Surrendered ?? false,
            SiegePlatformRules.BuiltOf(party), party.Plan is { } plan ? System.Numerics.BitOperations.PopCount((uint)plan.Met) : -1,
            party.Plan is null ? 0 : CampaignPlanRules.StagesOf(sim, party.Target).Count, party.Plan?.Glory ?? 0); // step 4, wave 4.15 (A3-04)
        world.AddCampaignEvent(sim.Tick, CampaignEventKind.Report, party.Target, outcome, party.EntryTile, report.Ticks, report);
        world.AddFactionEvent(sim.Tick, FactionEventKind.PlayerRaidEnded, faction, party.Target, outcome, 0, members.Count, CompassDirection.North, 0);
        sim.Log.Write(sim.Tick, LogLevel.Info, RaidDecision.LogCategory,
            "The campaign ({id}) is home ({outcome}): {out} out, {lost} lost, {slain} slain, {gold} gold, {goods} goods, {eaten} food eaten",
            LogField.Of("id", party.Id), LogField.Of("outcome", outcome), LogField.Of("out", party.InitialCount), LogField.Of("lost", party.SoldiersLost),
            LogField.Of("slain", party.Slain), LogField.Of("gold", party.GoldTaken), LogField.Of("goods", party.StacksTaken),
            LogField.Of("eaten", report.FoodEaten));
    }

    // The muster is called off (nothing was taken yet): the fighters go back to their work, the party ends.
    private static void Disband(Simulation sim, GameWorld world, int index, CampaignOutcome outcome)
    {
        PartyRecord party = world.Factions.PartiesList[index];
        List<EntityId> members = RaidTactics.MembersOf(world, party.Id);
        foreach (EntityId member in members)
        {
            world.PartyMembers.Remove(member);
            if (member != world.HeroEntity && CombatRules.IsAlive(sim, member))
            {
                CombatRules.ClearOrder(sim, member);
            }
        }

        world.Factions.PartiesList.RemoveAt(index);
        int s = IndexOfSettlement(world, party.Target);
        byte faction = 0;
        if (s >= 0)
        {
            SettlementRecord camp = world.Factions.SettlementsList[s];
            faction = camp.Faction;
            world.Factions.SettlementsList[s] = camp with { AssaultMode = AssaultMode.None, PlunderEndTick = FactionTable.Never };
        }

        world.AddCampaignEvent(sim.Tick, CampaignEventKind.Withdraw, party.Target, NameOf(outcome), party.EntryTile, 0);
        world.AddFactionEvent(sim.Tick, FactionEventKind.PlayerRaidEnded, faction, party.Target, NameOf(outcome), 0, members.Count, CompassDirection.North, 0);
        sim.Log.Write(sim.Tick, LogLevel.Info, RaidDecision.LogCategory, "The campaign ({id}) is called off at the banner: {outcome}",
            LogField.Of("id", party.Id), LogField.Of("outcome", NameOf(outcome)));
    }

    // Why the campaign on the map must turn home now, or null: the hero down, nobody left, the camp gone, the losses (unless the player
    // called that horn off), the hunger.
    private static CampaignOutcome? WhyTurnHome(Simulation sim, GameWorld world, int index)
    {
        PartyRecord party = world.Factions.PartiesList[index];
        if (!StrategicSettlements.TryGet(world, party.Target, out SettlementRecord camp) || camp.State == SettlementState.Destroyed)
        {
            return CampaignOutcome.Gone;
        }

        if (!HeroStands(sim, world) && !ChiefHallRules.LostDuelAt(world, party.Target))
        {
            return CampaignOutcome.HeroDown; // step 4, wave 4.14 (A3-33): a chief downed in the duel leaves the storm going on
        }

        int living = LivingFighters(sim, world, party).Count;
        if (living == 0)
        {
            return CampaignOutcome.Beaten;
        }

        CampaignBalanceDef rules = sim.Content.Campaign;
        if (!party.AutoRetreatOff && party.InitialCount > 0 && (long)(party.InitialCount - living) * 1000 >= (long)rules.AutoRetreatPermille * party.InitialCount)
        {
            return CampaignOutcome.Losses;
        }

        if (party.HungryTick != FactionTable.Never && sim.Tick - party.HungryTick >= rules.HungerWithdrawHours * HourTicks(sim))
        {
            return CampaignOutcome.Hungry;
        }

        return null;
    }

    // A raid on the settlement announced in this tick while the campaign is out is told to it (С19).
    private static void TellThreatAtHome(Simulation sim, GameWorld world, PartyRecord party)
    {
        foreach (PartyRecord raid in world.Factions.Parties)
        {
            if (raid.Kind != PartyKind.Player && raid.Target == Building.PlayerSettlement && raid.WarnTick == sim.Tick)
            {
                world.AddCampaignEvent(sim.Tick, CampaignEventKind.HomeThreat, party.Target, FactionIds.NameOf(sim.Content, raid.Faction), -1, raid.ArriveTick);
            }
        }
    }

    // Everyone back to the field camp: the fighters follow the hero there (or walk there without one), the climbers come down.
    private static void CallEveryoneBack(Simulation sim, GameWorld world, PartyRecord party)
    {
        bool hero = HeroStands(sim, world);
        if (hero)
        {
            HeroRules.LeadTo(sim, world, party.CampTile);
        }

        List<EntityId> fighters = LivingFighters(sim, world, party).Where(f => CommandOrders.IsCommandable(sim, f)).ToList();
        if (hero)
        {
            foreach (EntityId fighter in fighters)
            {
                CombatRules.SetOrder(sim, fighter, new CombatOrder(CombatOrderKind.Follow, -1, EntityId.None, CombatStance.Defend, sim.Tick));
            }
        }
        else if (fighters.Count > 0)
        {
            CommandOrders.FormUp(sim, new UnitSelection(fighters), party.CampTile % world.Size, party.CampTile / world.Size);
        }
    }

    // Members on the map without an order follow the hero (or form up at the field camp without one).
    private static void Regroup(Simulation sim, GameWorld world, PartyRecord party)
    {
        bool hero = HeroStands(sim, world);
        var idle = new List<EntityId>();
        foreach (EntityId fighter in LivingFighters(sim, world, party))
        {
            if (!world.CombatOrders.Has(fighter) && CommandOrders.IsCommandable(sim, fighter))
            {
                if (hero)
                {
                    CombatRules.SetOrder(sim, fighter, new CombatOrder(CombatOrderKind.Follow, -1, EntityId.None, CombatStance.Defend, sim.Tick));
                }
                else
                {
                    idle.Add(fighter);
                }
            }
        }

        if (idle.Count > 0 && party.CampTile >= 0)
        {
            CommandOrders.FormUp(sim, new UnitSelection(idle), party.CampTile % world.Size, party.CampTile / world.Size);
        }
    }

    /// <summary>
    /// The tile the field camp would stand on when moved to <paramref name="tile"/>: the nearest free tile the hero can reach, explored,
    /// outside the target's plunder radius and within its materialization; -1 when there is none.
    /// </summary>
    internal static int CheckCampTile(Simulation sim, GameWorld world, PartyRecord party, int tile)
    {
        int size = world.Size;
        if (tile < 0 || tile >= size * size || !StrategicSettlements.TryGet(world, party.Target, out SettlementRecord camp)
            || SettlementMaterializer.TemplateOf(sim.Content, camp) is not { } template || world.Fog.GetState(tile % size, tile / size) == FogState.Unknown
            || !sim.Positions.TryGet(world.HeroEntity, out Position hero))
        {
            return -1;
        }

        int component = world.Pathfinder.Connectivity.GetComponent((hero.TileY * size) + hero.TileX);
        List<int> free = component == ConnectivityMap.NoComponent ? [] : TravelRoute.FreeTilesAround(world, tile, component, 1, sim.Content.Travel.PlaceRadiusTiles);
        if (free.Count == 0)
        {
            return -1;
        }

        long dx = (free[0] % size) - camp.X;
        long dy = (free[0] / size) - camp.Y;
        long squared = (dx * dx) + (dy * dy);
        long inner = template.PlunderRadiusTiles;
        long outer = sim.Content.Factions.MaterializeTiles;
        return squared > inner * inner && squared <= outer * outer ? free[0] : -1;
    }

    // The fighters of the campaign alive on the map (not the hero), in entity order.
    internal static List<EntityId> LivingFighters(Simulation sim, GameWorld world, PartyRecord party)
    {
        var living = new List<EntityId>();
        foreach (EntityId member in RaidTactics.MembersOf(world, party.Id))
        {
            if (member != world.HeroEntity && CombatRules.IsAlive(sim, member) && sim.Positions.Has(member))
            {
                living.Add(member);
            }
        }

        return living;
    }

    // The members with the hero first (when it is one of them).
    private static List<EntityId> HeroFirst(GameWorld world, PartyRecord party)
    {
        List<EntityId> members = RaidTactics.MembersOf(world, party.Id);
        int at = members.IndexOf(world.HeroEntity);
        if (at > 0)
        {
            members.RemoveAt(at);
            members.Insert(0, world.HeroEntity);
        }

        return members;
    }

    // True while the campaign's members are off the map (the hero, or the first member, is travelling).
    private static bool IsAwayNow(GameWorld world, PartyRecord party)
    {
        foreach (EntityId member in RaidTactics.MembersOf(world, party.Id))
        {
            if (world.Heroes.TryGet(member, out Hero hero) ? hero.Activity == HeroActivity.Travelling
                : world.Residents.TryGet(member, out Resident resident) ? resident.State == ResidentState.Travelling
                : world.Combatants.TryGet(member, out Combatant c) && (c.Flags & CombatantConditions.Sheltered) != 0)
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsTravelling(Simulation sim, GameWorld world, EntityId member) =>
        sim.Entities.IsAlive(member) && (world.Heroes.TryGet(member, out Hero hero) ? hero.Activity == HeroActivity.Travelling
            : world.Residents.TryGet(member, out Resident resident) ? resident.State == ResidentState.Travelling
            : world.Combatants.TryGet(member, out Combatant c) && (c.Flags & CombatantConditions.Sheltered) != 0);

    // The settlement's first meeting tile (where the residents gather), else `fallback`.
    private static int HomeTile(Simulation sim, GameWorld world, int fallback)
    {
        IReadOnlyList<int> meeting = Arrivals.MeetingTiles(sim);
        return meeting.Count > 0 ? meeting[0] : fallback;
    }

    // A fighter left out goes back to its work.
    private static void Release(Simulation sim, GameWorld world, EntityId fighter)
    {
        world.PartyMembers.Remove(fighter);
        CombatRules.ClearOrder(sim, fighter);
    }

    private static bool HeroIdle(GameWorld world) =>
        world.HeroEntity != EntityId.None && world.Heroes.TryGet(world.HeroEntity, out Hero hero) && hero.Activity == HeroActivity.Idle
        && world.Movers.TryGet(world.HeroEntity, out Mover mover) && !mover.IsMoving;

    private static bool Within(Simulation sim, GameWorld world, EntityId entity, int tile, int radius)
    {
        if (tile < 0 || !sim.Positions.TryGet(entity, out Position p))
        {
            return false;
        }

        return AgentMovement.Distance(p.TileX, p.TileY, tile % world.Size, tile / world.Size) <= radius;
    }

    private static bool Near(Simulation sim, GameWorld world, EntityId a, EntityId b, int radius) =>
        sim.Positions.TryGet(a, out Position pa) && sim.Positions.TryGet(b, out Position pb) && AgentMovement.Distance(pa.TileX, pa.TileY, pb.TileX, pb.TileY) <= radius;
}
