using Core.Determinism;
using Core.Entities;
using Core.Sim;
using Core.Tests.Sim;
using Core.WorldGen;

namespace Core.Tests.Save;

/// <summary>Simulations with every kind of saved state: holes in the registry, generations above 1, advanced RNG, pending commands.</summary>
internal static class SaveTestData
{
    // The job types of format v10, in job kind order.
    private static readonly string[] _v10JobTypes = ["chop", "plant", "quarry", "forage", "farm", "craft", "mine"];

    // The members format v23 adds (wave 2, frame K-2) with the defaults its migration writes, per object.
    private static readonly (string Name, string Json)[] _v23State = [("adaptPermille", "1000"), ("tributePerDay", "0"), ("tributeSinceTick", "-1")];
    private static readonly (string Name, string Json)[] _v23Settlement = [("might", "0"), ("razedUntilTick", "-1")];
    private static readonly (string Name, string Json)[] _v23Party =
    [
        ("habit", "\"none\""), ("assaultTile", "-1"), ("soldiersLost", "0"), ("residentsLost", "0"), ("goldTaken", "0"), ("stacksTaken", "0"),
        ("fallen", "[]"), ("phase", "\"none\""), ("phaseTick", "-1"), ("campTile", "-1"), ("supplies", "[]"), ("wagonIndex", "-1"), ("wagonGeneration", "0"),
    ];

    /// <summary>
    /// Takes out of today's save body what format v25 adds (iteration 2, wave 3b-1, 10.11.2026): the squads of every faction become
    /// the player's hotkey groups of v24 again (number and fighters, by ascending number; the squads without a hotkey are dropped, the
    /// load forms them again) and <c>combat.nextSquadId</c> goes.
    /// </summary>
    public static void UndoV24(System.Text.Json.Nodes.JsonObject body)
    {
        ArgumentNullException.ThrowIfNull(body);
        if (body["combat"] is not System.Text.Json.Nodes.JsonObject combat || !combat.ContainsKey("nextSquadId"))
        {
            return;
        }

        var groups = new System.Text.Json.Nodes.JsonArray();
        foreach (System.Text.Json.Nodes.JsonObject squad in (combat["squads"] as System.Text.Json.Nodes.JsonArray ?? []).OfType<System.Text.Json.Nodes.JsonObject>()
            .Where(s => ((int?)s["number"] ?? 0) > 0).OrderBy(s => (int)s["number"]!))
        {
            groups.Add(new System.Text.Json.Nodes.JsonObject
            {
                ["number"] = squad["number"]!.DeepClone(),
                ["unitIndices"] = squad["unitIndices"]!.DeepClone(),
                ["unitGenerations"] = squad["unitGenerations"]!.DeepClone(),
            });
        }

        var rebuilt = new System.Text.Json.Nodes.JsonObject();
        foreach ((string name, System.Text.Json.Nodes.JsonNode? value) in combat.ToArray())
        {
            combat.Remove(name);
            if (name != "nextSquadId")
            {
                rebuilt[name] = name == "squads" ? groups : value;
            }
        }

        body["combat"] = rebuilt;
    }

    /// <summary>
    /// Takes out of today's save body what format v24 adds (wave 5a, frame K-3, 03.11.2026): the <c>chief</c>, which must have
    /// earned nothing (the v23 -> v24 migration writes that back), so the round trip is exact.
    /// </summary>
    public static void UndoV23(System.Text.Json.Nodes.JsonObject body)
    {
        ArgumentNullException.ThrowIfNull(body);
        UndoV24(body);
        if (body["chief"] is not System.Text.Json.Nodes.JsonObject chief)
        {
            return;
        }

        Assert.Equal(System.Text.Json.JsonSerializer.SerializeToNode(Core.Save.SaveMapper.DefaultChief, Core.Save.SaveJsonContext.Default.ChiefDto)!.ToJsonString(),
            chief.ToJsonString());
        body.Remove("chief");
    }

    /// <summary>
    /// Takes out of today's save body what format v23 adds (wave 2, frame K-2, 03.11.2026): every member must hold the default
    /// the v22 -> v23 migration writes back (a fresh faction's adaptation, no might, a party of no habit and no campaign, no
    /// captive, an arrow at a fighter, nothing burning), so the round trip is exact.
    /// </summary>
    public static void UndoV22(System.Text.Json.Nodes.JsonObject body)
    {
        ArgumentNullException.ThrowIfNull(body);
        UndoV23(body);
        if (body["factions"] is not System.Text.Json.Nodes.JsonObject factions || !factions.ContainsKey("captives"))
        {
            return;
        }

        Strip(factions["states"], _v23State);
        Strip(factions["settlements"], _v23Settlement);
        Strip(factions["parties"], _v23Party);
        Assert.Empty(factions["captives"]!.AsArray());
        Assert.Equal(1, (int)factions["nextCaptiveId"]!);
        factions.Remove("captives");
        factions.Remove("nextCaptiveId");
        if (body["combat"] is System.Text.Json.Nodes.JsonObject combat)
        {
            Strip(combat["projectiles"], [("targetTile", "-1"), ("splash", "0")]);
            Assert.Empty(combat["burning"]!.AsArray());
            combat.Remove("burning");
        }
    }

    private static void Strip(System.Text.Json.Nodes.JsonNode? list, (string Name, string Json)[] members)
    {
        foreach (System.Text.Json.Nodes.JsonObject entry in (list as System.Text.Json.Nodes.JsonArray ?? []).OfType<System.Text.Json.Nodes.JsonObject>())
        {
            foreach ((string name, string json) in members)
            {
                Assert.Equal(json, entry[name]!.ToJsonString());
                entry.Remove(name);
            }
        }
    }

    /// <summary>
    /// Takes out of today's save body what format v22 adds (wave 1b, frame K-1, 02.11.2026): the settlement's <c>treasury</c>
    /// (back into the hero's backpack as gold stacks, which the v21 -> v22 migration sums up again), <c>stockLimits</c> (a
    /// hold of 0 becomes the v21 toggles <c>disabledGather</c> of its items; any other hold is written back by the migration as
    /// the data's default), <c>wants</c> (the migration wants the residents each trade has) and <c>yard</c> (it must be empty).
    /// No <c>build</c> or <c>tidy</c> job, no <c>yard</c> reservation and no <c>set_stock_limit</c>, <c>set_want</c> or
    /// <c>assign_resident</c> can be in a v21 body.
    /// </summary>
    public static void UndoV21(System.Text.Json.Nodes.JsonObject body)
    {
        ArgumentNullException.ThrowIfNull(body);
        UndoV22(body);
        if (body["settlement"] is not System.Text.Json.Nodes.JsonObject settlement || !settlement.ContainsKey("treasury"))
        {
            return;
        }

        // The treasury goes back into the hero's backpack as gold stacks of 1000 (the migration sums every gold stack again).
        int treasury = (int)settlement["treasury"]!;
        if (treasury > 0)
        {
            System.Text.Json.Nodes.JsonObject heroEntry = body["components"]!["hero"]!.AsArray()[0]!.AsObject();
            System.Text.Json.Nodes.JsonObject backpack = body["components"]!["inventory"]!.AsArray()
                .Single(i => (int)i!["index"]! == (int)heroEntry["index"]! && (int)i["generation"]! == (int)heroEntry["generation"]!)!.AsObject();
            System.Text.Json.Nodes.JsonArray slots = backpack["backpack"]!.AsArray();
            HashSet<int> used = [.. slots.Select(x => (int)x!["slot"]!)];
            for (int slot = 0; treasury > 0; slot++)
            {
                if (used.Contains(slot))
                {
                    continue;
                }

                Assert.True(slot < (int)backpack["backpackSize"]!, "no free backpack slot for the treasury");
                int count = Math.Min(1000, treasury);
                slots.Add(new System.Text.Json.Nodes.JsonObject { ["slot"] = slot, ["item"] = "gold", ["count"] = count });
                treasury -= count;
            }

            var sorted = slots.Select(x => x!.DeepClone()).OrderBy(x => (int)x["slot"]!).ToArray();
            slots.Clear();
            foreach (System.Text.Json.Nodes.JsonNode node in sorted)
            {
                slots.Add(node);
            }
        }

        Assert.Empty(settlement["yard"]!.AsArray());
        var off = new List<string>();
        foreach (System.Text.Json.Nodes.JsonNode? limit in settlement["stockLimits"]!.AsArray())
        {
            if ((int)limit!["hold"]! == 0)
            {
                string id = (string)limit["limit"]!;
                off.AddRange(id == "food" ? ["berries", "vegetable"] : [id]);
            }
        }

        settlement.Remove("treasury");
        settlement.Remove("stockLimits");
        settlement.Remove("wants");
        settlement.Remove("yard");
        settlement["disabledGather"] = new System.Text.Json.Nodes.JsonArray([.. off.Order(StringComparer.Ordinal).Select(i => (System.Text.Json.Nodes.JsonNode)i)]);
        Assert.DoesNotContain((body["components"]?["job"]?.AsArray() ?? []), j => (string?)j!["kind"] is "build" or "tidy");
        Assert.DoesNotContain((body["jobs"]?["reservations"]?.AsArray() ?? []), r => (string?)r!["layer"] == "yard");
        Assert.DoesNotContain((body["commands"]?["pending"]?.AsArray() ?? []),
            c => (string?)c!["command"]?["kind"] is "set_stock_limit" or "set_want" or "assign_resident");
    }

    /// <summary>
    /// Takes out of today's save body what format v21 adds (travel across the world map, M5 slice C5, 29.10.2026): the factions'
    /// <c>travels</c>, which must be what the v20 -> v21 migration writes back (no travelling party). No <c>travel</c> or
    /// <c>travel_cancel</c> can be in a v20 queue. Runs <see cref="UndoV21"/> first.
    /// </summary>
    public static void UndoV20(System.Text.Json.Nodes.JsonObject body)
    {
        ArgumentNullException.ThrowIfNull(body);
        UndoV21(body);
        // A synthetic body may have lost its factions already (the v1 layout of SaveGameTests).
        if (body["factions"] is not System.Text.Json.Nodes.JsonObject factions)
        {
            return;
        }

        Assert.Equal("[]", factions["travels"]!.ToJsonString());
        Assert.True(factions.Remove("travels"));
    }

    /// <summary>
    /// Takes out of today's save body what format v20 adds (poaching specialists, M5 slice C4, 29.10.2026): the factions'
    /// <c>specialists</c>, which must be what the v19 -> v20 migration writes back (no record: every settlement at full stock).
    /// No <c>poach</c> can be in a v19 queue. Runs <see cref="UndoV20"/> first.
    /// </summary>
    public static void UndoV19(System.Text.Json.Nodes.JsonObject body)
    {
        ArgumentNullException.ThrowIfNull(body);
        UndoV20(body);
        // A synthetic body may have lost its factions already (the v1 layout of SaveGameTests).
        if (body["factions"] is not System.Text.Json.Nodes.JsonObject factions)
        {
            return;
        }

        Assert.Equal("[]", factions["specialists"]!.ToJsonString());
        Assert.True(factions.Remove("specialists"));
    }

    /// <summary>
    /// Takes out of today's save body what format v19 adds (human towns and trade in town, M5 slice C3, 29.10.2026): the
    /// factions' <c>markets</c>, which must be what the v18 -> v19 migration writes back (no market record: every town full).
    /// Runs <see cref="UndoV19"/> first.
    /// </summary>
    public static void UndoV18(System.Text.Json.Nodes.JsonObject body)
    {
        ArgumentNullException.ThrowIfNull(body);
        UndoV19(body);
        // A synthetic body may have lost its factions already (the v1 layout of SaveGameTests).
        if (body["factions"] is not System.Text.Json.Nodes.JsonObject factions)
        {
            return;
        }

        Assert.Equal("[]", factions["markets"]!.ToJsonString());
        Assert.True(factions.Remove("markets"));
    }

    /// <summary>
    /// Takes out of today's save body what format v18 adds (caravans and trade, M5 slice C2, 29.10.2026): the factions'
    /// <c>caravans</c>, <c>nextCaravanId</c>, <c>nextCaravanTick</c>, <c>tradeBonusDay</c> and <c>tradeBonusCount</c>, which
    /// must be what the v17 -> v18 migration writes back (no caravan yet, the first one still on the trade data's first day).
    /// No <c>trade_buy</c>, <c>trade_sell</c>, <c>hire_specialist</c> or <c>dev_caravan</c> can be in a v17 queue. Runs
    /// <see cref="UndoV18"/> first.
    /// </summary>
    public static void UndoV17(System.Text.Json.Nodes.JsonObject body)
    {
        ArgumentNullException.ThrowIfNull(body);
        UndoV18(body);
        // A synthetic body may have lost its factions already (the v1 layout of SaveGameTests).
        if (body["factions"] is not System.Text.Json.Nodes.JsonObject factions)
        {
            return;
        }

        // nextCaravanTick may already hold a retry tick: the first caravan day (day 1) is soon past, and v17 -> v18 writes -1.
        Assert.Equal("""{"caravans":[],"nextCaravanId":1,"tradeBonusDay":-1,"tradeBonusCount":0}""", new System.Text.Json.Nodes.JsonObject
        {
            ["caravans"] = factions["caravans"]!.DeepClone(),
            ["nextCaravanId"] = factions["nextCaravanId"]!.DeepClone(),
            ["tradeBonusDay"] = factions["tradeBonusDay"]!.DeepClone(),
            ["tradeBonusCount"] = factions["tradeBonusCount"]!.DeepClone(),
        }.ToJsonString());
        foreach (string member in new[] { "caravans", "nextCaravanId", "nextCaravanTick", "tradeBonusDay", "tradeBonusCount" })
        {
            Assert.True(factions.Remove(member));
        }
    }

    /// <summary>
    /// Gives today's save body back what format v17 takes out (the outpost's convoy, 28.10.2026): every resident gets
    /// <c>haulForIndex/Generation</c> 0/0 (nobody sent to haul), which the v16 -> v17 migration drops again. No
    /// <c>send_haulers</c> command is given back: a v16 queue without one is the same. Runs <see cref="UndoV17"/> first.
    /// </summary>
    public static void UndoV16(System.Text.Json.Nodes.JsonObject body)
    {
        ArgumentNullException.ThrowIfNull(body);
        UndoV17(body);
        foreach (System.Text.Json.Nodes.JsonObject resident in body["components"]!["resident"]!.AsArray().Select(r => r!.AsObject()))
        {
            Assert.False(resident.ContainsKey("haulForIndex"));
            resident["haulForIndex"] = 0;
            resident["haulForGeneration"] = 0;
        }
    }

    /// <summary>
    /// Takes out of today's save body (after <see cref="UndoV16"/>) what format v16 adds (the barracks keeps a place, the outpost's haul; 27.10.2026): the
    /// residents' <c>homeBarracksIndex/Generation</c>, which must be what the v15 -> v16 migration writes back (the barracks of
    /// a barracks' crew member; a posted soldier gets the first barracks with room, so a body with one is not turned back),
    /// and <c>haulForIndex/Generation</c>, which must be 0/0 (nobody hauled in v15). A <c>haul</c> job or a <c>send_haulers</c>
    /// command cannot be in a v15 body.
    /// </summary>
    public static void UndoV15(System.Text.Json.Nodes.JsonObject body)
    {
        ArgumentNullException.ThrowIfNull(body);
        UndoV16(body);
        System.Text.Json.Nodes.JsonObject components = body["components"]!.AsObject();
        var barracks = new HashSet<(int, int)>((components["building"]?.AsArray() ?? []).Select(b => b!.AsObject())
            .Where(b => (string?)b["building"] == "barracks").Select(b => ((int)b["index"]!, (int)b["generation"]!)));
        var crewOf = new Dictionary<(int, int), (int, int)>();
        foreach (System.Text.Json.Nodes.JsonObject crew in (components["workCrew"]?.AsArray() ?? []).Select(c => c!.AsObject()))
        {
            System.Text.Json.Nodes.JsonArray indices = crew["workerIndices"]!.AsArray();
            System.Text.Json.Nodes.JsonArray generations = crew["workerGenerations"]!.AsArray();
            for (int i = 0; i < indices.Count; i++)
            {
                crewOf[((int)indices[i]!, (int)generations[i]!)] = ((int)crew["index"]!, (int)crew["generation"]!);
            }
        }

        Assert.DoesNotContain(components["job"]!.AsArray(), j => (string?)j!["kind"] == "haul");
        foreach (System.Text.Json.Nodes.JsonObject resident in components["resident"]!.AsArray().Select(r => r!.AsObject()))
        {
            (int, int) home = ((int)resident["homeBarracksIndex"]!, (int)resident["homeBarracksGeneration"]!);
            bool inBarracks = crewOf.TryGetValue(((int)resident["index"]!, (int)resident["generation"]!), out (int, int) crew) && barracks.Contains(crew);
            Assert.Equal(inBarracks ? crew : (0, 0), home);
            Assert.Equal((0, 0), ((int)resident["haulForIndex"]!, (int)resident["haulForGeneration"]!));
            Assert.True(resident.Remove("homeBarracksIndex"));
            Assert.True(resident.Remove("homeBarracksGeneration"));
            Assert.True(resident.Remove("haulForIndex"));
            Assert.True(resident.Remove("haulForGeneration"));
        }
    }

    /// <summary>
    /// Takes out of today's save body what format v14 adds (the army, 25.10.2026): the combat's <c>squads</c>, which must be
    /// empty (the v13 -> v14 migration writes them empty), and the orders' <c>byPlayer</c>, which must be what the migration
    /// writes back (true exactly for an order of a fighter of the player outside an alarm). No <c>promote_archer</c> is given
    /// back: a v13 queue without one is the same. Format v15 added nothing to the body, so there is no step for it.
    /// </summary>
    public static void UndoV14(System.Text.Json.Nodes.JsonObject body)
    {
        ArgumentNullException.ThrowIfNull(body);
        UndoV15(body);
        // A synthetic body may have lost its combat already (the v1 layout of SaveGameTests).
        if (body["combat"] is System.Text.Json.Nodes.JsonObject combat)
        {
            Assert.Empty(combat["squads"]!.AsArray());
            Assert.True(combat.Remove("squads"));
            bool alarmOn = (bool?)combat["alarm"]?["on"] ?? false;
            System.Text.Json.Nodes.JsonObject components = body["components"]!.AsObject();
            var players = new HashSet<(int, int)>((components["combatant"]?.AsArray() ?? []).Select(c => c!.AsObject())
                .Where(c => (string?)c["faction"] == "player").Select(c => ((int)c["index"]!, (int)c["generation"]!)));
            foreach (System.Text.Json.Nodes.JsonObject order in (components["combatOrder"]?.AsArray() ?? []).Select(o => o!.AsObject()))
            {
                bool expected = !alarmOn && players.Contains(((int)order["index"]!, (int)order["generation"]!))
                    && (string?)order["kind"] is "move" or "attack" or "hold" or "follow";
                Assert.Equal(expected, (bool)order["byPlayer"]!);
                Assert.True(order.Remove("byPlayer"));
            }
        }
    }

    /// <summary>
    /// Takes out of today's save body what format v13 adds (economy wave A, 24.10.2026): the settlement's
    /// <c>disabledGather</c>, which must be empty (the v12 -> v13 migration writes it empty). Coal is not given back: a v13
    /// body has none, and a v12 body without coal is the same.
    /// </summary>
    public static void UndoV13(System.Text.Json.Nodes.JsonObject body)
    {
        ArgumentNullException.ThrowIfNull(body);
        UndoV14(body);
        // A synthetic body may have lost its settlement already (the v1 layout of SaveGameTests).
        if (body["settlement"] is System.Text.Json.Nodes.JsonObject settlement)
        {
            Assert.Empty(settlement["disabledGather"]!.AsArray());
            Assert.True(settlement.Remove("disabledGather"));
        }
    }

    /// <summary>
    /// Takes out of today's save body what format v12 adds (P-70, 24.10.2026): the jobs' <c>felledTrees</c> and
    /// <c>replantTile</c> (the v11 -> v12 migration writes 0 and -1, so a debt is forgotten) and the flora state
    /// <c>young</c> (back to <c>sapling</c>: the next daily pass makes it young again). The stumps keep their ticks (the
    /// migration stamps them with the save's tick, so they stand a day from the load).
    /// </summary>
    public static void UndoV12(System.Text.Json.Nodes.JsonObject body)
    {
        ArgumentNullException.ThrowIfNull(body);
        UndoV13(body);
        System.Text.Json.Nodes.JsonObject components = body["components"]!.AsObject();
        foreach (System.Text.Json.Nodes.JsonObject job in (components["job"]?.AsArray() ?? []).Select(j => j!.AsObject()))
        {
            Assert.True(job.Remove("felledTrees"));
            Assert.True(job.Remove("replantTile"));
        }

        // A synthetic body may have lost its tiles already (the v1 layout of SaveGameTests).
        foreach (System.Text.Json.Nodes.JsonNode? chunk in body["tiles"]?["flora"]?.AsArray() ?? [])
        {
            System.Text.Json.Nodes.JsonArray states = chunk!["states"]!.AsArray();
            for (int i = 0; i < states.Count; i++)
            {
                if ((string?)states[i] == "young")
                {
                    states[i] = "sapling";
                }
            }
        }
    }

    /// <summary>
    /// Takes out of today's save body what format v11 adds (24.10.2026): the empty <c>garrisonOrder</c> store, the alarm's
    /// <c>callToArms</c> (false), the residents' <c>formerProfession</c> (empty) and <c>trainCycles</c> (0), and gives the
    /// soldiers (guard, archer) back the priorities of v10 (every job type at 4) for their <c>train</c> 1, which the
    /// v10 -> v11 migration turns back. Nobody may train or hold a <c>train</c> priority otherwise.
    /// </summary>
    public static void UndoV11(System.Text.Json.Nodes.JsonObject body)
    {
        ArgumentNullException.ThrowIfNull(body);
        UndoV12(body);
        System.Text.Json.Nodes.JsonObject components = body["components"]!.AsObject();
        Assert.Empty(components["garrisonOrder"]!.AsArray());
        Assert.True(components.Remove("garrisonOrder"));
        System.Text.Json.Nodes.JsonObject alarm = body["combat"]!["alarm"]!.AsObject();
        Assert.False((bool)alarm["callToArms"]!);
        alarm.Remove("callToArms");
        Assert.DoesNotContain(components["job"]!.AsArray(), j => (string?)j!["kind"] == "train");
        foreach (System.Text.Json.Nodes.JsonObject resident in components["resident"]!.AsArray().Select(r => r!.AsObject()))
        {
            Assert.Equal((string.Empty, 0), ((string)resident["formerProfession"]!, (int)resident["trainCycles"]!));
            resident.Remove("formerProfession");
            resident.Remove("trainCycles");
            System.Text.Json.Nodes.JsonArray priorities = resident["priorities"]!.AsArray();
            if ((string?)resident["profession"] is "guard" or "archer")
            {
                Assert.Equal("""[{"job":"train","priority":1}]""", priorities.ToJsonString());
                resident["priorities"] = new System.Text.Json.Nodes.JsonArray(_v10JobTypes
                    .Select(job => (System.Text.Json.Nodes.JsonNode)new System.Text.Json.Nodes.JsonObject { ["job"] = job, ["priority"] = 4 }).ToArray());
            }
            else
            {
                Assert.DoesNotContain(priorities, p => (string?)p!["job"] == "train");
            }
        }
    }

    /// <summary>
    /// Takes out of today's save body what format v10 adds (ADR 0014 е), after <see cref="UndoV11"/>: the M4 stores,
    /// <c>factions</c>, <c>combat</c> and the <c>raid</c> RNG stream. The combatants may only be the fresh ones of the hero
    /// and the residents (loading the older body gives them again); everything else must be in the form the v9 -> v10
    /// migration writes.
    /// </summary>
    public static void UndoV10(System.Text.Json.Nodes.JsonObject body)
    {
        ArgumentNullException.ThrowIfNull(body);
        UndoV11(body);
        System.Text.Json.Nodes.JsonObject components = body["components"]!.AsObject();
        Assert.All(components["combatant"]!.AsArray(), c => Assert.Equal((-1L, 0), ((long)c!["lastDamageTick"]!, c["flags"]!.AsArray().Count)));
        foreach (string store in new[] { "combatOrder", "partyMember", "durability", "ladder" })
        {
            Assert.Empty(components[store]!.AsArray());
        }

        foreach (string store in new[] { "combatant", "combatOrder", "partyMember", "durability", "ladder" })
        {
            Assert.True(components.Remove(store));
        }

        // The migration writes an empty table; the load of a game sets it up as at a new game (M4 C1): fresh states, pairs
        // without modifiers, settlements from the map's sites, no parties. A simulation without a world keeps it empty.
        System.Text.Json.Nodes.JsonObject factions = body["factions"]!.AsObject();
        if ((long)factions["graceUntilTick"]! == -1)
        {
            Assert.Equal("""{"graceUntilTick":-1,"states":[],"relations":[],"settlements":[],"parties":[],"nextPartyId":1}""", factions.ToJsonString());
        }

        Assert.All(factions["states"]!.AsArray(), s => Assert.Equal((0, -1), ((int)s!["anger"]!, (int)s["cycleThreshold"]!)));
        Assert.All(factions["relations"]!.AsArray(), r => Assert.Empty(r!["modifiers"]!.AsArray()));
        Assert.Equal("""{"parties":[],"nextPartyId":1}""", new System.Text.Json.Nodes.JsonObject
        {
            ["parties"] = factions["parties"]!.DeepClone(),
            ["nextPartyId"] = factions["nextPartyId"]!.DeepClone(),
        }.ToJsonString());
        Assert.Equal("""{"alarm":{"on":false,"reason":"none","sinceTick":-1,"quietSinceTick":-1},"projectiles":[],"nextProjectileId":1}""", body["combat"]!.ToJsonString());
        body.Remove("factions");
        body.Remove("combat");
        System.Text.Json.Nodes.JsonArray rng = body["rng"]!.AsArray();
        System.Text.Json.Nodes.JsonNode raid = rng.Single(s => (string?)s!["stream"] == "raid")!;
        Assert.Same(raid, rng[^1]);
        rng.Remove(raid);
    }

    /// <summary>
    /// Takes out of today's save body what the v8 -> v9 migration adds (after <see cref="UndoV10"/>): the empty <c>pois</c>
    /// member and the <c>loot</c> RNG stream (its state must still be the fresh one, which the migration derives again from the seed).
    /// </summary>
    public static void UndoV9(System.Text.Json.Nodes.JsonObject body)
    {
        ArgumentNullException.ThrowIfNull(body);
        UndoV10(body);
        Assert.Empty(body["pois"]!["opened"]!.AsArray());
        body.Remove("pois");
        System.Text.Json.Nodes.JsonArray rng = body["rng"]!.AsArray();
        System.Text.Json.Nodes.JsonNode loot = rng.Single(s => (string?)s!["stream"] == "loot")!;
        Assert.Same(loot, rng[^1]);
        rng.Remove(loot);
    }

    /// <summary>Seed of <see cref="BuildV1Sample"/>; part of the frozen save_v1.sav expectations.</summary>
    public const ulong V1SampleSeed = 0x5A5E_0001;

    /// <summary>
    /// Script of the frozen <c>Golden/save_v1.sav</c>. Changing it does not change the committed file (it is never
    /// overwritten); it only documents how the file was made. Expected state at tick 9:
    /// slot 0 free (generation 2), #1v2 at (7,7), #2v1 at (1000,1000); pending for tick 10: spawn (11,-22) seq 6 and
    /// destroy #2v1 seq 7; next sequence 8; AI stream advanced once, combat stream twice.
    /// </summary>
    public static Simulation BuildV1Sample()
    {
        var sim = new Simulation(V1SampleSeed, SimTestData.Real);
        sim.Enqueue(new SpawnMarkerCommand(new Position(256, 512)));
        sim.Enqueue(new SpawnMarkerCommand(new Position(-300, 40)));
        sim.Enqueue(new SpawnMarkerCommand(new Position(1000, 1000)));
        sim.Step();
        sim.Enqueue(new DestroyEntityCommand(new EntityId(1, 1)));
        sim.Step();
        sim.Enqueue(new SpawnMarkerCommand(new Position(7, 7)));
        sim.Step();
        sim.Enqueue(new DestroyEntityCommand(new EntityId(0, 1)));
        sim.Step();
        sim.Rng[RngStreamId.Ai].NextUInt64();
        sim.Rng[RngStreamId.Combat].NextUInt64();
        sim.Rng[RngStreamId.Combat].NextUInt64();
        sim.Step(5);
        sim.Enqueue(new SpawnMarkerCommand(new Position(11, -22)));
        sim.Enqueue(new DestroyEntityCommand(new EntityId(2, 1)));
        return sim;
    }

    /// <summary>Seed of <see cref="BuildV2Sample"/>; part of the frozen save_v2.sav expectations.</summary>
    public const ulong V2SampleSeed = 0x5A5E_0002;

    /// <summary>Map size of <see cref="BuildV2Sample"/>.</summary>
    public const int V2SampleMapSize = 64;

    /// <summary>
    /// Script of the frozen <c>Golden/save_v2.sav</c> (first format with a world): a hard 64² game, a marker spawned
    /// at tile (5, 6) in tick 1, the start marker moved by 3 tiles east before tick 3 (so explored is wider than
    /// visible), 4 ticks run, then a pending <c>reveal_all</c> and a pending spawn at tile (1, 1).
    /// </summary>
    public static Simulation BuildV2Sample()
    {
        Simulation sim = Simulation.CreateNewGame(SimTestData.Real, new NewGameOptions(V2SampleSeed, V2SampleMapSize, Difficulty.Hard));
        sim.Enqueue(new SpawnMarkerCommand(Position.FromTile(5, 6)));
        sim.Step(2);
        EntityId start = sim.World!.Revealers.Entities[0];
        sim.Positions.Get(start) = new Position(sim.Positions.Get(start).X + (3 * Position.UnitsPerTile), sim.Positions.Get(start).Y);
        sim.Step(2);
        sim.Enqueue(new RevealAllCommand());
        sim.Enqueue(new SpawnMarkerCommand(Position.FromTile(1, 1)));
        return sim;
    }

    /// <summary>Seed of <see cref="BuildV3Sample"/>; part of the frozen save_v3.sav expectations.</summary>
    public const ulong V3SampleSeed = 0x5A5E_0003;

    /// <summary>
    /// Script of the frozen <c>Golden/save_v3.sav</c> (first format with the hero, buildings and tile changes): a peaceful
    /// 64² game; 40 wood and 7 berries given in tick 1 while the hero starts gathering the nearest explored tree; a
    /// campfire placed in tick 2 and built; a house placed right after it (still under construction in the save); the
    /// hero gathers until its first yield, is then sent sprinting 6 tiles away and the save is taken one tick into that
    /// walk (mid-step), with a pending gather order on the same tree.
    /// </summary>
    public static Simulation BuildV3Sample()
    {
        Simulation sim = Simulation.CreateNewGame(SimTestData.Real, new NewGameOptions(V3SampleSeed, 64, Difficulty.Peaceful));
        (int tx, int ty) = Heroes.HeroTestWorld.NearestNode(sim, ResourceKind.Tree);
        sim.Enqueue(new GiveItemCommand("wood", 40));
        sim.Enqueue(new GiveItemCommand("berries", 7));
        sim.Enqueue(new GatherCommand(tx, ty));
        sim.Step();
        (int cx, int cy) = Buildings.BuildingTestWorld.FindSpot(sim, "campfire", minDistance: 3);
        sim.Enqueue(new PlaceBuildingCommand("campfire", cx, cy));
        sim.Step();
        Heroes.HeroTestWorld.StepUntil(sim, () => sim.World!.Buildings.Values[0].State == Core.Buildings.BuildingState.Active);
        (int hx, int hy) = Buildings.BuildingTestWorld.FindSpot(sim, "house", minDistance: 3);
        sim.Enqueue(new PlaceBuildingCommand("house", hx, hy));
        sim.Step();
        Heroes.HeroTestWorld.StepUntil(sim, () => sim.World!.Tiles.IsResourceChanged(tx, ty));
        (int mx, int my) = Heroes.HeroTestWorld.StraightTarget(sim, 6);
        sim.Enqueue(new MoveHeroCommand(mx, my, Sprint: true));
        sim.Step();
        sim.Enqueue(new GatherCommand(tx, ty));
        return sim;
    }

    /// <summary>Seed of <see cref="BuildV4Sample"/>; part of the frozen save_v4.sav expectations.</summary>
    public const ulong V4SampleSeed = 0x5A5E_0004;

    /// <summary>
    /// Script of the frozen <c>Golden/save_v4.sav</c> (first format with residents, the reached era, jobs, reservations,
    /// field outputs, storage filters, the food state, flora and walk counters; made again on 16.10.2026 when the job
    /// board and then the stumps, saplings, trails and roads joined format v4 before its release): a normal 64² game; 150
    /// wood and 30 berries given in tick 1; a campfire, two houses, a storage (that refuses money) and a field built near
    /// the hero; a blacksmith (every work priority set to 0 at once, so it stays idle), a lumberjack (automatic until the
/// pattern of 17.10.2026 evening gave a farmer there) and a farmer spawned at the center; then mornings run
    /// until the first newcomer arrives. Three ticks into its walk, while the others work, the first tree in tile order that
    /// nobody works is felled (a stump) and a sapling is planted on the first free tile of the row three below the
    /// center (straight into the tile layer, as a lumberjack and a planter would), and the save is taken with a pending
    /// spawn of a farmer. The residents' walks left counters on their tiles.
    /// </summary>
    public static Simulation BuildV4Sample()
    {
        Simulation sim = Simulation.CreateNewGame(SimTestData.Real, new NewGameOptions(V4SampleSeed, 64, Difficulty.Normal));
        sim.Enqueue(new GiveItemCommand("wood", 150));
        sim.Enqueue(new GiveItemCommand("berries", 30));
        sim.Step();
        foreach (string building in new[] { "campfire", "house", "house", "storage", "field" })
        {
            (int x, int y) = Buildings.BuildingTestWorld.FindSpot(sim, building);
            sim.Enqueue(new PlaceBuildingCommand(building, x, y));
            sim.Step();
            Heroes.HeroTestWorld.StepUntil(sim, () => sim.World!.Buildings.Values[^1].State == Core.Buildings.BuildingState.Active);
        }

        sim.Enqueue(new SetStorageFilterCommand(sim.World!.Buildings.Entities[3], 0b0111));
        sim.Enqueue(new SpawnResidentCommand("blacksmith"));
        sim.Enqueue(new SpawnResidentCommand("lumberjack"));
        sim.Enqueue(new SpawnResidentCommand("farmer"));
        sim.Step();
        foreach (Core.Jobs.JobKind kind in Core.Jobs.JobKinds.WorkTypes)
        {
            sim.Enqueue(new SetWorkPriorityCommand(sim.World.Residents.Entities[0], Core.Jobs.JobKinds.NameOf(kind), 0));
        }

        Heroes.HeroTestWorld.StepUntil(sim, () => sim.World!.Residents.Count == 4, limit: 100_000);
        sim.Step(3);
        GameWorld world = sim.World!;
        int tree = Enumerable.Range(0, world.Size * world.Size).First(i => world.Tiles.GetEffectiveResource(i % world.Size, i / world.Size) == ResourceKind.Tree
            && !world.Reservations.IsReserved(Core.Jobs.ReservationTarget.OfTile(i)));
        Assert.True(world.Tiles.TakeResource(tree % world.Size, tree / world.Size, int.MaxValue) > 0);
        Core.Buildings.Building center = world.Buildings.Get(Core.Buildings.Construction.FindCenter(sim));
        int sx = Enumerable.Range(0, world.Size).First(x => world.Tiles.CanPlant(x, center.Y + 3));
        Assert.True(world.Tiles.Plant(sx, center.Y + 3));
        sim.Enqueue(new SpawnResidentCommand("farmer"));
        return sim;
    }

    /// <summary>Seed of <see cref="BuildV5Sample"/>; part of the frozen save_v5.sav expectations.</summary>
    public const ulong V5SampleSeed = 0x5A5E_0005;

    /// <summary>
    /// Script of the frozen <c>Golden/save_v5.sav</c> (first format where farmers carry their own harvest, MVP wave 3): a
    /// normal 64² game; 150 wood and 30 berries given in tick 1; a campfire, a house, a storage and a field built near the
    /// hero; two farmers and a lumberjack spawned at the center; run until a farmer works the field with two cycles of
    /// vegetables in its load, and the save is taken with a pending spawn of a stonemason.
    /// </summary>
    public static Simulation BuildV5Sample()
    {
        Simulation sim = Simulation.CreateNewGame(SimTestData.Real, new NewGameOptions(V5SampleSeed, 64, Difficulty.Normal));
        sim.Enqueue(new GiveItemCommand("wood", 150));
        sim.Enqueue(new GiveItemCommand("berries", 30));
        sim.Step();
        foreach (string building in new[] { "campfire", "house", "storage", "field" })
        {
            (int x, int y) = Buildings.BuildingTestWorld.FindSpot(sim, building);
            sim.Enqueue(new PlaceBuildingCommand(building, x, y));
            sim.Step();
            Heroes.HeroTestWorld.StepUntil(sim, () => sim.World!.Buildings.Values[^1].State == Core.Buildings.BuildingState.Active);
        }

        sim.Enqueue(new SpawnResidentCommand("farmer"));
        sim.Enqueue(new SpawnResidentCommand("lumberjack"));
        sim.Enqueue(new SpawnResidentCommand("farmer"));
        sim.Step();
        int twoCycles = 2 * Core.Buildings.Construction.LevelOf(sim.Content, sim.World!.Buildings.Values[^1]).Work!.Yield!.Value;
        Heroes.HeroTestWorld.StepUntil(sim, () => sim.World!.Jobs.Values.ToArray().Any(j =>
            j is { Kind: Core.Jobs.JobKind.Farm, Phase: Core.Jobs.JobPhase.Working } && j.CarryCount == twoCycles), limit: 100_000);
        sim.Enqueue(new SpawnResidentCommand("stonemason"));
        return sim;
    }

    /// <summary>Seed of <see cref="BuildV6Sample"/>; part of the frozen save_v6.sav expectations.</summary>
    public const ulong V6SampleSeed = 0x5A5E_0006;

    /// <summary>
    /// Script of the frozen <c>Golden/save_v6.sav</c> (first format with workshops, pastures and mines, M3b): a normal 64²
    /// game; 150 wood, 20 stone and 30 berries given in tick 1; a campfire, a house, a storage, a sawmill and a pasture
    /// built near the hero; a lumberjack, a farmer and a craftsman spawned at the center and the sawmill ordered to make 3
    /// boards; run until the craftsman runs its second cycle with the first board in its load, and the save is taken with
    /// a pending order of 5 boards. The pasture left the game with format v8 (22.10.2026, P-42): the script builds a field
    /// in its place now, so it no longer reproduces the committed file (which keeps its pasture; the v7 -> v8 migration
    /// drops it on load).
    /// </summary>
    public static Simulation BuildV6Sample()
    {
        Simulation sim = Simulation.CreateNewGame(SimTestData.Real, new NewGameOptions(V6SampleSeed, 64, Difficulty.Normal));
        sim.Enqueue(new GiveItemCommand("wood", 150));
        sim.Enqueue(new GiveItemCommand("stone", 20));
        sim.Enqueue(new GiveItemCommand("berries", 30));
        sim.Step();
        foreach (string building in new[] { "campfire", "house", "storage", "sawmill", "field" })
        {
            (int x, int y) = Buildings.BuildingTestWorld.FindSpot(sim, building);
            sim.Enqueue(new PlaceBuildingCommand(building, x, y));
            sim.Step();
            Heroes.HeroTestWorld.StepUntil(sim, () => sim.World!.Buildings.Values[^1].State == Core.Buildings.BuildingState.Active);
        }

        EntityId sawmill = sim.World!.Buildings.Entities[^2];
        sim.Enqueue(new SpawnResidentCommand("lumberjack"));
        sim.Enqueue(new SpawnResidentCommand("farmer"));
        sim.Enqueue(new SpawnResidentCommand("craftsman"));
        sim.Enqueue(new SetWorkshopOrderCommand(sawmill, 3));
        sim.Step();
        Heroes.HeroTestWorld.StepUntil(sim, () => sim.World!.Jobs.Values.ToArray().Any(j =>
            j is { Kind: Core.Jobs.JobKind.Craft, Phase: Core.Jobs.JobPhase.Working, CarryCount: 1 }), limit: 100_000);
        sim.Enqueue(new SetWorkshopOrderCommand(sawmill, 5));
        return sim;
    }

    /// <summary>Seed of <see cref="BuildV7Sample"/>; part of the frozen save_v7.sav expectations.</summary>
    public const ulong V7SampleSeed = 0x5A5E_0007;

    /// <summary>
    /// Script of the frozen <c>Golden/save_v7.sav</c> (first format with assigned workers and unlimited orders): a normal
    /// 64² game; 150 wood, 20 stone and 30 berries given in tick 1; a campfire, a house, a storage, a sawmill and a field
    /// built near the hero; two lumberjacks, a farmer and a stonemason spawned at the center; one worker assigned to the
    /// field (the farmer: its profession already farms) and one to the sawmill (the nearest of the others becomes a
    /// craftsman), and the sawmill ordered without a limit; run until the craftsman runs its second cycle with the first
    /// board in its load, and the save is taken with a pending assignment of a second sawmill worker.
    /// </summary>
    public static Simulation BuildV7Sample()
    {
        Simulation sim = Simulation.CreateNewGame(SimTestData.Real, new NewGameOptions(V7SampleSeed, 64, Difficulty.Normal));
        sim.Enqueue(new GiveItemCommand("wood", 150));
        sim.Enqueue(new GiveItemCommand("stone", 20));
        sim.Enqueue(new GiveItemCommand("berries", 30));
        sim.Step();
        foreach (string building in new[] { "campfire", "house", "storage", "sawmill", "field" })
        {
            (int x, int y) = Buildings.BuildingTestWorld.FindSpot(sim, building);
            sim.Enqueue(new PlaceBuildingCommand(building, x, y));
            sim.Step();
            Heroes.HeroTestWorld.StepUntil(sim, () => sim.World!.Buildings.Values[^1].State == Core.Buildings.BuildingState.Active);
        }

        EntityId sawmill = sim.World!.Buildings.Entities[^2];
        EntityId field = sim.World.Buildings.Entities[^1];
        sim.Enqueue(new SpawnResidentCommand("lumberjack"));
        sim.Enqueue(new SpawnResidentCommand("farmer"));
        sim.Enqueue(new SpawnResidentCommand("stonemason"));
        sim.Enqueue(new SpawnResidentCommand("lumberjack"));
        sim.Step();
        sim.Enqueue(new AssignWorkerCommand(field, 1));
        sim.Enqueue(new AssignWorkerCommand(sawmill, 1));
        sim.Enqueue(new SetWorkshopOrderCommand(sawmill, Core.Economy.Workshop.Unlimited));
        sim.Step();
        Heroes.HeroTestWorld.StepUntil(sim, () => sim.World!.Jobs.Values.ToArray().Any(j =>
            j is { Kind: Core.Jobs.JobKind.Craft, Phase: Core.Jobs.JobPhase.Working, CarryCount: 1 }), limit: 100_000);
        sim.Enqueue(new AssignWorkerCommand(sawmill, 1));
        return sim;
    }

    /// <summary>Seed of <see cref="BuildV8Sample"/>; part of the frozen save_v8.sav expectations.</summary>
    public const ulong V8SampleSeed = 0x5A5E_0008;

    /// <summary>
    /// Script of the frozen <c>Golden/save_v8.sav</c> (first format without the leather and cloth chains and the work
    /// bonus, P-42): a normal 64² game; 150 wood, 20 stone and 30 berries given in tick 1; a campfire, a house, a storage,
    /// a wheat field and a mill built near the hero; a farmer, a lumberjack, a stonemason and a lumberjack spawned at the
    /// center; one worker assigned to the wheat field (the farmer: its profession already farms) and one to the mill (one
    /// of the others becomes a craftsman), and the mill ordered without a limit; run until the miller runs its second
    /// cycle with the first flour in its load, and the save is taken with a pending assignment of a second worker to the
    /// wheat field.
    /// </summary>
    public static Simulation BuildV8Sample()
    {
        Simulation sim = Simulation.CreateNewGame(SimTestData.Real, new NewGameOptions(V8SampleSeed, 64, Difficulty.Normal));
        sim.Enqueue(new GiveItemCommand("wood", 150));
        sim.Enqueue(new GiveItemCommand("stone", 20));
        sim.Enqueue(new GiveItemCommand("berries", 30));
        sim.Step();
        foreach (string building in new[] { "campfire", "house", "storage", "wheat_field", "mill" })
        {
            (int x, int y) = Buildings.BuildingTestWorld.FindSpot(sim, building);
            sim.Enqueue(new PlaceBuildingCommand(building, x, y));
            sim.Step();
            Heroes.HeroTestWorld.StepUntil(sim, () => sim.World!.Buildings.Values[^1].State == Core.Buildings.BuildingState.Active);
        }

        EntityId field = sim.World!.Buildings.Entities[^2];
        EntityId mill = sim.World.Buildings.Entities[^1];
        sim.Enqueue(new SpawnResidentCommand("farmer"));
        sim.Enqueue(new SpawnResidentCommand("lumberjack"));
        sim.Enqueue(new SpawnResidentCommand("stonemason"));
        sim.Enqueue(new SpawnResidentCommand("lumberjack"));
        sim.Step();
        sim.Enqueue(new AssignWorkerCommand(field, 1));
        sim.Enqueue(new AssignWorkerCommand(mill, 1));
        sim.Enqueue(new SetWorkshopOrderCommand(mill, Core.Economy.Workshop.Unlimited));
        sim.Step();
        Heroes.HeroTestWorld.StepUntil(sim, () => sim.World!.Jobs.Values.ToArray().Any(j =>
            j is { Kind: Core.Jobs.JobKind.Craft, Phase: Core.Jobs.JobPhase.Working, CarryCount: 1 }), limit: 100_000);
        sim.Enqueue(new AssignWorkerCommand(field, 1));
        return sim;
    }

    /// <summary>Seed of <see cref="BuildV21Sample"/>; part of the frozen save_v21.sav expectations.</summary>
    public const ulong V21SampleSeed = 0x5A5E_0015;

    /// <summary>
    /// Script of <c>Golden/save_v21.sav</c> (travel across the world map, M5 slice C5, 29.10.2026): a normal 64² game; wood and
    /// stone given in tick 1; a campfire and a storage near the hero; the map revealed; an idle guard spawned at the center; the
    /// hero and the guard set out for an explored tile about 22 tiles away (on the side away from the map's middle); the save is
    /// taken 20 ticks later, on the way, with one command pending: <c>travel_cancel</c>.
    /// </summary>
    public static Simulation BuildV21Sample()
    {
        Simulation sim = Simulation.CreateNewGame(SimTestData.Real, new NewGameOptions(V21SampleSeed, 64, Difficulty.Normal));
        sim.Enqueue(new GiveItemCommand("wood", 150));
        sim.Enqueue(new GiveItemCommand("stone", 60));
        sim.Enqueue(new RevealAllCommand());
        sim.Step();
        PlaceAndBuild(sim, "campfire", 2);
        PlaceAndBuild(sim, "storage", 2);
        EntityId guard = Jobs.JobTestWorld.SpawnIdle(sim, "guard");
        (int x, int y) = Travel.TravelTestWorld.Target(sim);
        sim.Enqueue(new TravelCommand(x, y, new UnitSelection([guard])));
        sim.Step(21);
        Assert.NotNull(sim.World!.Factions.Travel);
        sim.Enqueue(new TravelCancelCommand());
        return sim;
    }

    /// <summary>
    /// Script of <c>Golden/save_v25.sav</c> (iteration 2, wave 3b-1, squads as entities): the chief's game of
    /// <see cref="BuildV24Sample"/> (same seed), 40 more ticks on so the squads of the factions have formed, saved in today's format.
    /// </summary>
    public static Simulation BuildV25Sample()
    {
        Simulation sim = BuildV24Sample();
        sim.Step(40);
        return sim;
    }

    /// <summary>Seed of <see cref="BuildV24Sample"/>; part of the frozen save_v24.sav expectations.</summary>
    public const ulong V24SampleSeed = 0x5A5E_0018;

    /// <summary>
    /// Script of <c>Golden/save_v24.sav</c> (wave 5a, frame K-3 «вождь», 03.11.2026): a normal 128² game (it has points of interest); wood and stone given in
    /// tick 1; a campfire, a storage and a house near the hero; two farmers spawned; the chief earns the fame of level 4 and ten
    /// more (three choices) and takes the banner and the keen eye; the spear, the chief's sword and the silver ring come (the sword is worn,
    /// the spear goes to the armory) and the ring a second time (gold instead); the mail shirt's blueprint is learnt and the smith
    /// works on it; a captive waits at the first point of interest and a guard there is 12 points short; 50 ticks on, the save
    /// is taken with one command pending: the third talent.
    /// </summary>
    public static Simulation BuildV24Sample()
    {
        Simulation sim = Simulation.CreateNewGame(SimTestData.Real, new NewGameOptions(V24SampleSeed, 128, Difficulty.Normal));
        sim.Enqueue(new GiveItemCommand("wood", 200));
        sim.Enqueue(new GiveItemCommand("stone", 60));
        sim.Step();
        PlaceAndBuild(sim, "campfire", 2);
        PlaceAndBuild(sim, "storage", 2);
        PlaceAndBuild(sim, "house", 2);
        Jobs.JobTestWorld.SpawnIdle(sim, "farmer");
        Jobs.JobTestWorld.SpawnIdle(sim, "farmer");
        GameWorld world = sim.World!;
        Core.Heroes.ChiefRules.AddFame(sim, sim.Content.Chief.LevelFame[3] + 10, Core.Heroes.ChiefDeeds.Raid);
        sim.Enqueue(new ChooseTalentCommand("warlord_banner"));
        sim.Step();
        sim.Enqueue(new ChooseTalentCommand("wanderer_eye"));
        sim.Step();
        foreach (string gear in new[] { "gear_boar_spear", "gear_chief_sword", "gear_silver_ring", "gear_silver_ring" })
        {
            Assert.True(Core.Heroes.GearRules.TryGive(sim, gear, "chest"));
        }

        Assert.True(Core.Heroes.GearRules.LearnBlueprint(sim, "gear_mail_shirt", "ruins"));
        Assert.True(sim.Content.TryGetId("gear_mail_shirt", out Core.Content.DefId mail));
        world.Chief.ForgeList.Add(new Core.Heroes.ForgeOrder(mail, sim.Tick + 900));
        Assert.True(sim.Content.TryGetId("healer", out Core.Content.DefId healer));
        Assert.True(world.Pois.Count > 0);
        world.Chief.CaptiveList.Add(new Core.Heroes.WaitingCaptive(0, healer, sim.Tick + 5000));
        world.Chief.WoundList.Add(new Core.Heroes.PlaceWound(0, 12, sim.Tick + 3000));
        sim.Step(50);
        sim.Enqueue(new ChooseTalentCommand(Core.Heroes.ChiefRules.Offer(sim)[0].Id));
        return sim;
    }

    /// <summary>Seed of <see cref="BuildV23Sample"/>; part of the frozen save_v23.sav expectations.</summary>
    public const ulong V23SampleSeed = 0x5A5E_0017;

    /// <summary>
    /// Script of <c>Golden/save_v23.sav</c> (wave 2, frame K-2 «война и мир», 03.11.2026): a normal 64² game without the first
    /// raid's floor; wood and stone given in tick 1; a campfire, a storage and a house near the hero; four farmers and three
    /// guards spawned; 40 boards and two swords put into the storage, 500 gold into the treasury; an orc camp in the far corner of the
    /// map whose faction has adapted to 1050 and which has 12 might; the grace ended and a raid decided by the formula (it rolls
    /// its habit); once it is on the map and its first fighter has fallen it is turned to retreat; the save is taken once a
    /// retreating raider carries loot (or 3000 ticks after the arrival), with one command pending: wood held at 100.
    /// </summary>
    public static Simulation BuildV23Sample()
    {
        Simulation sim = Simulation.CreateNewGame(SimTestData.NoFirstRaidFloor, new NewGameOptions(V23SampleSeed, 64, Difficulty.Normal));
        sim.Enqueue(new GiveItemCommand("wood", 200));
        sim.Enqueue(new GiveItemCommand("stone", 60));
        sim.Step();
        PlaceAndBuild(sim, "campfire", 2);
        EntityId storage = PlaceAndBuild(sim, "storage", 2);
        PlaceAndBuild(sim, "house", 2);
        GameWorld world = sim.World!;
        for (int i = 0; i < 4; i++)
        {
            Jobs.JobTestWorld.SpawnIdle(sim, "farmer");
        }

        for (int i = 0; i < 3; i++)
        {
            Jobs.JobTestWorld.SpawnIdle(sim, "guard");
        }

        Jobs.JobTestWorld.Fill(sim, storage, "lumber", 40);
        Jobs.JobTestWorld.Fill(sim, storage, "sword", 2);
        world.Treasury += 500;
        byte orc = War.RaidTestWorld.Orc;
        int camp = War.RaidTestWorld.AddCamp(sim, orc);
        int index = world.Factions.SettlementsList.FindIndex(s => s.Id == camp);
        world.Factions.SettlementsList[index] = world.Factions.SettlementsList[index] with { Might = 12 };
        int state = world.Factions.StatesList.FindIndex(s => s.Faction == orc);
        world.Factions.StatesList[state] = world.Factions.StatesList[state] with { AdaptPermille = 1050 };
        War.RaidTestWorld.EndGrace(sim);
        Core.Factions.PartyRecord party = War.RaidTestWorld.ForceRaid(sim);
        War.RaidTestWorld.StepUntil(sim, Core.Factions.PartyState.Engaged);
        Heroes.HeroTestWorld.StepUntil(sim, () => world.Factions.Parties[0].FallenList.Count > 0 || world.Factions.Parties[0].State != Core.Factions.PartyState.Engaged, 3000);
        Core.Raids.RaidRules.BeginRetreat(sim, party.Id);
        Heroes.HeroTestWorld.StepUntil(sim, () => War.RaidTestWorld.Members(sim, party).Any(m => world.Inventories.TryGet(m, out Core.Heroes.Inventory pack) && pack.UsedStacks > 0)
            || world.Factions.Parties.Count == 0 || world.Factions.Parties[0].State == Core.Factions.PartyState.Returning, 3000);
        sim.Enqueue(new SetStockLimitCommand("wood", 100));
        return sim;
    }

    /// <summary>Seed of <see cref="BuildV22Sample"/>; part of the frozen save_v22.sav expectations.</summary>
    public const ulong V22SampleSeed = 0x5A5E_0016;

    /// <summary>
    /// Script of <c>Golden/save_v22.sav</c> (wave 1b, frame K-1, 02.11.2026): a normal 64² game; wood and stone given in tick 1;
    /// a campfire, a storage and a field near the hero; 120 gold given (it goes to the treasury); the wood limit set to 60 and
    /// the want of farmers to 1; a laborer and a lumberjack spawned (the laborer becomes the wanted farmer); the storage filled
    /// with stone and 7 more stone left in its yard; a house placed and under construction (a laborer helps);
    /// the save is taken 40 ticks later with three commands pending: the ore limit 0, two stonemasons wanted, and the
    /// lumberjack picked for the field.
    /// </summary>
    public static Simulation BuildV22Sample()
    {
        Simulation sim = Simulation.CreateNewGame(SimTestData.Real, new NewGameOptions(V22SampleSeed, 64, Difficulty.Normal));
        sim.Enqueue(new GiveItemCommand("wood", 200));
        sim.Enqueue(new GiveItemCommand("stone", 60));
        sim.Enqueue(new GiveItemCommand("gold", 120));
        sim.Step();
        PlaceAndBuild(sim, "campfire", 2);
        EntityId storage = PlaceAndBuild(sim, "storage", 2);
        EntityId field = PlaceAndBuild(sim, "field", 2);
        sim.Enqueue(new SetStockLimitCommand("wood", 60));
        sim.Enqueue(new SetWantCommand("farmer", 1));
        sim.Enqueue(new SpawnResidentCommand("builder"));
        sim.Enqueue(new SpawnResidentCommand("lumberjack"));
        sim.Enqueue(new SpawnResidentCommand("builder"));
        sim.Step();
        Jobs.JobTestWorld.Fill(sim, storage, "stone", 50 * 20);
        sim.World!.AddToYard(storage, Jobs.JobTestWorld.Item(sim, "stone"), 7);
        (int x, int y) = Buildings.BuildingTestWorld.FindSpot(sim, "house", minDistance: 2);
        sim.Enqueue(new PlaceBuildingCommand("house", x, y));
        sim.Step(40);
        EntityId lumberjack = sim.World.Residents.Entities.ToArray().Single(r => sim.Content.Get(sim.World.Residents.Get(r).Profession).Id == "lumberjack");
        sim.Enqueue(new SetStockLimitCommand("ore", 0));
        sim.Enqueue(new SetWantCommand("stonemason", 2));
        sim.Enqueue(new AssignResidentCommand(field, lumberjack));
        return sim;
    }

    /// <summary>Seed of <see cref="BuildV20Sample"/>; part of the frozen save_v20.sav expectations.</summary>
    public const ulong V20SampleSeed = 0x5A5E_0014;

    /// <summary>
    /// Script of <c>Golden/save_v20.sav</c> (poaching specialists, M5 slice C4, 29.10.2026): a normal 64² game; wood and stone
    /// given in tick 1; a campfire, a storage and a house near the hero; 1000 gold put into the storage; a human town (level 1,
    /// full garrison) put into the factions' table on the side of the map away from the center and brought onto the map at once;
    /// the hero put next to its market; a healer poached there; the save is taken 30 ticks later with one command pending:
    /// poach a blacksmith.
    /// </summary>
    public static Simulation BuildV20Sample()
    {
        Simulation sim = Simulation.CreateNewGame(SimTestData.Real, new NewGameOptions(V20SampleSeed, 64, Difficulty.Normal));
        sim.Enqueue(new GiveItemCommand("wood", 150));
        sim.Enqueue(new GiveItemCommand("stone", 60));
        sim.Step();
        PlaceAndBuild(sim, "campfire", 2);
        EntityId storage = PlaceAndBuild(sim, "storage", 2);
        PlaceAndBuild(sim, "house", 2);
        Jobs.JobTestWorld.Fill(sim, storage, "gold", 1000);
        GameWorld world = sim.World!;
        Core.Buildings.Territory territory = Core.Buildings.Construction.GetTerritory(sim)!.Value;
        int x = territory.CenterX < world.Size / 2 ? world.Size - 14 : 13;
        int y = territory.CenterY < world.Size / 2 ? world.Size - 14 : 13;
        byte human = War.RaidTestWorld.Human;
        List<Core.Factions.SettlementRecord> settlements = world.Factions.SettlementsList;
        int id = settlements.Count == 0 ? Core.Factions.FactionTable.FirstSettlementId : settlements[^1].Id + 1;
        settlements.Add(new Core.Factions.SettlementRecord(id, human, x, y, 1, Core.Factions.FactionIds.RaceOf(sim.Content, human).SettlementLevels[1].Garrison, 0,
            Core.Factions.SettlementState.Strategic, Core.Factions.FactionTable.Never, Core.Factions.AssaultMode.None, Core.Factions.FactionTable.Never));
        Core.Factions.SettlementMaterializer.Materialize(sim, world, settlements.Count - 1);
        Trade.TownTestWorld.HeroAtMarket(sim, settlements[^1]);
        sim.Enqueue(new PoachCommand("healer"));
        sim.Step(30);
        sim.Enqueue(new PoachCommand("blacksmith"));
        return sim;
    }

    /// <summary>Seed of <see cref="BuildV19Sample"/>; part of the frozen save_v19.sav expectations.</summary>
    public const ulong V19SampleSeed = 0x5A5E_0013;

    /// <summary>
    /// Script of <c>Golden/save_v19.sav</c> (human towns on the map, trade in town, M5 slice C3, 29.10.2026): a normal 64² game;
    /// wood and stone given in tick 1; a campfire and a storage near the hero; 300 gold and 20 boards put into the storage; a
    /// human village (level 0, full garrison) put into the factions' table on the side of the map away from the center and
    /// brought onto the map at once (the small map is all territory, so the hero's rule would not); the hero put next to its
    /// market; 10 bread bought and 20 boards sold there; the save is taken 30 ticks later with one command pending: buy 5 wood.
    /// </summary>
    public static Simulation BuildV19Sample()
    {
        Simulation sim = Simulation.CreateNewGame(SimTestData.Real, new NewGameOptions(V19SampleSeed, 64, Difficulty.Normal));
        sim.Enqueue(new GiveItemCommand("wood", 150));
        sim.Enqueue(new GiveItemCommand("stone", 60));
        sim.Step();
        PlaceAndBuild(sim, "campfire", 2);
        EntityId storage = PlaceAndBuild(sim, "storage", 2);
        Jobs.JobTestWorld.Fill(sim, storage, "gold", 300);
        Jobs.JobTestWorld.Fill(sim, storage, "lumber", 20);
        GameWorld world = sim.World!;
        Core.Buildings.Territory territory = Core.Buildings.Construction.GetTerritory(sim)!.Value;
        int x = territory.CenterX < world.Size / 2 ? world.Size - 14 : 13;
        int y = territory.CenterY < world.Size / 2 ? world.Size - 14 : 13;
        byte human = War.RaidTestWorld.Human;
        List<Core.Factions.SettlementRecord> settlements = world.Factions.SettlementsList;
        int id = settlements.Count == 0 ? Core.Factions.FactionTable.FirstSettlementId : settlements[^1].Id + 1;
        settlements.Add(new Core.Factions.SettlementRecord(id, human, x, y, 0, Core.Factions.FactionIds.RaceOf(sim.Content, human).SettlementLevels[0].Garrison, 0,
            Core.Factions.SettlementState.Strategic, Core.Factions.FactionTable.Never, Core.Factions.AssaultMode.None, Core.Factions.FactionTable.Never));
        Core.Factions.SettlementMaterializer.Materialize(sim, world, settlements.Count - 1);
        Trade.TownTestWorld.HeroAtMarket(sim, settlements[^1]);
        sim.Enqueue(new TradeBuyCommand("bread", 10));
        sim.Enqueue(new TradeSellCommand("lumber", 20));
        sim.Step(30);
        sim.Enqueue(new TradeBuyCommand("wood", 5));
        return sim;
    }

    /// <summary>Seed of <see cref="BuildV18Sample"/>; part of the frozen save_v18.sav expectations.</summary>
    public const ulong V18SampleSeed = 0x5A5E_0012;

    /// <summary>
    /// Script of <c>Golden/save_v18.sav</c> (caravans and trade, M5 slice C2, 29.10.2026): a normal 64² game; wood and stone
    /// given in tick 1; a campfire and a storage near the hero; a human village (level 0) put into the factions' table in the far
    /// corner; 400 gold and 20 boards put into the storage; a caravan made to stand at the storage (<c>dev_caravan</c>) and its
    /// specialists set to a healer and a blacksmith; 10 wood bought, 20 boards sold and the healer hired (two deals moved the
    /// relation); the save is taken 50 ticks later with three commands pending: buy 5 stone, hire the blacksmith (refused: too
    /// little gold) and sell 1 board (refused: none left).
    /// </summary>
    public static Simulation BuildV18Sample()
    {
        Simulation sim = Simulation.CreateNewGame(SimTestData.Real, new NewGameOptions(V18SampleSeed, 64, Difficulty.Normal));
        sim.Enqueue(new GiveItemCommand("wood", 150));
        sim.Enqueue(new GiveItemCommand("stone", 60));
        sim.Step();
        PlaceAndBuild(sim, "campfire", 2);
        EntityId storage = PlaceAndBuild(sim, "storage", 2);
        War.RaidTestWorld.AddCamp(sim, War.RaidTestWorld.Human, 300, 0);
        Jobs.JobTestWorld.Fill(sim, storage, "gold", 400);
        Jobs.JobTestWorld.Fill(sim, storage, "lumber", 20);
        sim.Enqueue(new DevCaravanCommand());
        sim.Step();
        List<Core.Trade.CaravanRecord> caravans = sim.World!.Factions.CaravansList;
        caravans[0] = caravans[0] with { Specialists = [Jobs.JobTestWorld.Item(sim, "healer"), Jobs.JobTestWorld.Item(sim, "blacksmith")] };
        sim.Enqueue(new TradeBuyCommand("wood", 10));
        sim.Enqueue(new TradeSellCommand("lumber", 20));
        sim.Enqueue(new HireSpecialistCommand("healer"));
        sim.Step(50);
        sim.Enqueue(new TradeBuyCommand("stone", 5));
        sim.Enqueue(new HireSpecialistCommand("blacksmith"));
        sim.Enqueue(new TradeSellCommand("lumber", 1));
        return sim;
    }

    /// <summary>Seed of <see cref="BuildV17Sample"/>; part of the frozen save_v17.sav expectations.</summary>
    public const ulong V17SampleSeed = 0x5A5E_0011;

    /// <summary>
    /// Script of <c>Golden/save_v17.sav</c> (the outpost's convoy, no haulers sent from a barracks; 28.10.2026): a normal 64²
    /// game; wood and stone given in tick 1; a campfire and a storage near the hero, a sword and a bow put into the storage;
    /// a barracks, a tower and an outpost put straight into the world (no era needed); a farmer recruited by choice as a
    /// swordsman and a lumberjack as an archer, both of the barracks; "+" on the tower takes the archer up and "+" on the
    /// outpost the swordsman (both keep their places in the barracks); 25 ore put into the outpost's stock; the save is
    /// taken while the swordsman walks to the outpost for its first load, with two commands pending: "−" on the tower and
    /// "−" on the outpost (both soldiers go home).
    /// </summary>
    public static Simulation BuildV17Sample()
    {
        Simulation sim = Simulation.CreateNewGame(SimTestData.Real, new NewGameOptions(V17SampleSeed, 64, Difficulty.Normal));
        sim.Enqueue(new GiveItemCommand("wood", 150));
        sim.Enqueue(new GiveItemCommand("stone", 60));
        sim.Step();
        PlaceAndBuild(sim, "campfire", 2);
        EntityId storage = PlaceAndBuild(sim, "storage", 2);
        GameWorld world = sim.World!;
        Jobs.JobTestWorld.Fill(sim, storage, "sword", 1);
        Jobs.JobTestWorld.Fill(sim, storage, "bow", 1);
        (int bx, int by) = War.SiegeTestWorld.FlatArea(sim, 12, 4);
        EntityId barracks = War.SiegeTestWorld.Fort(sim, "barracks", bx + 1, by + 1);
        EntityId tower = War.SiegeTestWorld.Fort(sim, "tower", bx + 5, by + 1);
        EntityId outpost = War.SiegeTestWorld.Fort(sim, "outpost", bx + 9, by + 1);
        world.Inventories.Add(outpost, Core.Heroes.Inventory.Create(Core.Buildings.Construction.LevelOf(sim.Content, world.Buildings.Get(outpost)).Storage, 0)); // its stock, as a build gives it
        EntityId farmer = Jobs.JobTestWorld.Spawn(sim, "farmer");
        EntityId lumberjack = Jobs.JobTestWorld.Spawn(sim, "lumberjack");
        sim.Enqueue(new RecruitSoldierCommand(barracks, farmer, "guard"));
        sim.Enqueue(new RecruitSoldierCommand(barracks, lumberjack, "archer"));
        sim.Step();
        sim.Enqueue(new AssignWorkerCommand(tower, 1));
        sim.Enqueue(new AssignWorkerCommand(outpost, 1));
        sim.Step();
        Jobs.JobTestWorld.Fill(sim, outpost, "ore", 25);
        Heroes.HeroTestWorld.StepUntil(sim, () => world.Jobs.Get(farmer) is { Kind: Core.Jobs.JobKind.Haul, Phase: Core.Jobs.JobPhase.ToSource }, limit: 2000);
        sim.Enqueue(new AssignWorkerCommand(tower, -1));
        sim.Enqueue(new AssignWorkerCommand(outpost, -1));
        return sim;
    }

    /// <summary>
    /// Seed of the frozen save_v16.sav (the barracks keeps a place, the outpost's haul; 27.10.2026). Its script, removed with
    /// format v17 together with the command <c>send_haulers</c>: a normal 64² game; wood and stone given in tick 1; a campfire
    /// and a storage near the hero, a sword and a bow put into the storage; a barracks, a tower and an outpost put straight
    /// into the world; a farmer recruited by choice as a swordsman and a lumberjack as an archer, both of the barracks; "+"
    /// on the tower takes the archer up; 25 ore put into the outpost's stock and the swordsman sent to haul it
    /// (<c>send_haulers</c> 1); the save is taken while it walks to the outpost for its first load, with two commands
    /// pending: "−" on the tower and one more <c>send_haulers</c> 1.
    /// </summary>
    public const ulong V16SampleSeed = 0x5A5E_0010;

    /// <summary>Seed of <see cref="BuildV15Sample"/>; part of the frozen save_v15.sav expectations.</summary>
    public const ulong V15SampleSeed = 0x5A5E_000F;

    /// <summary>
    /// Script of <c>Golden/save_v15.sav</c> (workshops and craftsmen, 25.10.2026): a normal 64² game; wood, stone and boards
    /// given in tick 1; a campfire, a storage and a sawmill near the hero; the village era set straight into the world (the
    /// sample has no town hall) and the sawmill upgraded to level 2 (it works one and a half times as fast); 20 wood put
    /// into the storage; a craftsman and a lumberjack spawned, the craftsman assigned to the sawmill with an unlimited order;
    /// the save is taken while it runs a cycle, with two commands pending: a second worker for the sawmill (refused: one
    /// worker per workshop) and the craftsman's priority for chopping (refused: a craftsman crafts only).
    /// </summary>
    public static Simulation BuildV15Sample()
    {
        Simulation sim = Simulation.CreateNewGame(SimTestData.Real, new NewGameOptions(V15SampleSeed, 64, Difficulty.Normal));
        sim.Enqueue(new GiveItemCommand("wood", 150));
        sim.Enqueue(new GiveItemCommand("stone", 60));
        sim.Enqueue(new GiveItemCommand("lumber", 15));
        sim.Step();
        PlaceAndBuild(sim, "campfire", 2);
        EntityId storage = PlaceAndBuild(sim, "storage", 2);
        EntityId sawmill = PlaceAndBuild(sim, "sawmill", 2);
        GameWorld world = sim.World!;
        Assert.True(sim.Content.TryGetId("village", out Core.Content.DefId village));
        world.ReachedEra = village;
        sim.Enqueue(new UpgradeBuildingCommand(sawmill));
        sim.Step();
        Heroes.HeroTestWorld.StepUntil(sim, () => world.Buildings.Get(sawmill) is { Level: 2, State: Core.Buildings.BuildingState.Active });
        Jobs.JobTestWorld.Fill(sim, storage, "wood", 20);
        EntityId craftsman = Jobs.JobTestWorld.Spawn(sim, "craftsman");
        Jobs.JobTestWorld.Spawn(sim, "lumberjack");
        sim.Enqueue(new AssignWorkerCommand(sawmill, 1));
        sim.Enqueue(new SetWorkshopOrderCommand(sawmill, Core.Economy.Workshop.Unlimited));
        sim.Step();
        Heroes.HeroTestWorld.StepUntil(sim, () => world.Jobs.Get(craftsman) is { Kind: Core.Jobs.JobKind.Craft, Phase: Core.Jobs.JobPhase.Working }, limit: 20_000);
        sim.Enqueue(new AssignWorkerCommand(sawmill, 1));
        sim.Enqueue(new SetWorkPriorityCommand(craftsman, "chop", 1));
        return sim;
    }

    /// <summary>Seed of <see cref="BuildV14Sample"/>; part of the frozen save_v14.sav expectations.</summary>
    public const ulong V14SampleSeed = 0x5A5E_000E;

    /// <summary>
    /// Script of <c>Golden/save_v14.sav</c> (the army, wave 2, 25.10.2026): a normal 64² game; wood, stone, a sword and a
    /// bow given in tick 1; a campfire and a storage near the hero, the hero puts the sword and the bow into the storage; a
    /// farmer and a lumberjack spawned and recruited by choice into a barracks put straight into the world (the farmer a
    /// swordsman, the lumberjack an archer); the archer is sent (command_move) to a tile next to the campfire, a post of the
    /// player; squad 1 is the swordsman and the archer, squad 3 the archer alone after it (the archer leaves squad 1); the
    /// save is taken 200 ticks later with two commands pending: squad 1 cleared and the archer released.
    /// </summary>
    public static Simulation BuildV14Sample()
    {
        Simulation sim = Simulation.CreateNewGame(SimTestData.Real, new NewGameOptions(V14SampleSeed, 64, Difficulty.Normal));
        sim.Enqueue(new GiveItemCommand("wood", 150));
        sim.Enqueue(new GiveItemCommand("stone", 60));
        sim.Step();
        PlaceAndBuild(sim, "campfire", 2);
        EntityId storage = PlaceAndBuild(sim, "storage", 2);
        GameWorld world = sim.World!;
        Jobs.JobTestWorld.Fill(sim, storage, "sword", 1);
        Jobs.JobTestWorld.Fill(sim, storage, "bow", 1);
        (int bx, int by) = War.SiegeTestWorld.FlatArea(sim, 5, 4); // no placement check: the sample never reaches the village era
        EntityId barracks = War.SiegeTestWorld.Fort(sim, "barracks", bx + 1, by + 1);
        EntityId farmer = Jobs.JobTestWorld.Spawn(sim, "farmer");
        EntityId lumberjack = Jobs.JobTestWorld.Spawn(sim, "lumberjack");
        sim.Enqueue(new RecruitSoldierCommand(barracks, farmer, "guard"));
        sim.Enqueue(new RecruitSoldierCommand(barracks, lumberjack, "archer"));
        sim.Step();
        Position hero = sim.Positions.Get(world.HeroEntity);
        sim.Enqueue(new CommandMoveCommand(new UnitSelection([lumberjack]), hero.TileX, hero.TileY + 2));
        sim.Enqueue(new SetSquadCommand(1, new UnitSelection([farmer, lumberjack])));
        sim.Enqueue(new SetSquadCommand(3, new UnitSelection([lumberjack])));
        sim.Step(200);
        sim.Enqueue(new ClearSquadCommand(1));
        sim.Enqueue(new CommandReleaseCommand(new UnitSelection([lumberjack])));
        return sim;
    }

    /// <summary>Seed of <see cref="BuildV13Sample"/>; part of the frozen save_v13.sav expectations.</summary>
    public const ulong V13SampleSeed = 0x5A5E_000D;

    /// <summary>
    /// Script of <c>Golden/save_v13.sav</c> (economy wave A, 24.10.2026): a normal 64² game; wood and stone given in tick 1; a
    /// campfire, a storage and a sawmill near the hero; the sawmill switched to bows (P-76) and ordered to make 2; wood and
    /// berries switched off (P-77); a lumberjack spawned, which quarries instead (its fallback work); the save is taken 200
    /// ticks later with two commands pending: wood on again and the sawmill back to boards. The frozen file was written by the
    /// v13 code with <c>set_gather_enabled</c>; since format v22 (wave 1b) the script would use the stock limits instead.
    /// </summary>
    public static Simulation BuildV13Sample()
    {
        Simulation sim = Simulation.CreateNewGame(SimTestData.Real, new NewGameOptions(V13SampleSeed, 64, Difficulty.Normal));
        sim.Enqueue(new GiveItemCommand("wood", 150));
        sim.Enqueue(new GiveItemCommand("stone", 60));
        sim.Step();
        PlaceAndBuild(sim, "campfire", 2);
        PlaceAndBuild(sim, "storage", 2);
        EntityId sawmill = PlaceAndBuild(sim, "sawmill", 2);
        sim.Enqueue(new SetWorkshopRecipeCommand(sawmill, "recipe_bow"));
        sim.Enqueue(new SetWorkshopOrderCommand(sawmill, 2));
        sim.Enqueue(new SetStockLimitCommand("wood", 0));
        sim.Enqueue(new SetStockLimitCommand("food", 0));
        sim.Enqueue(new SpawnResidentCommand("lumberjack"));
        sim.Step(200);
        sim.Enqueue(new SetStockLimitCommand("wood", -1));
        sim.Enqueue(new SetWorkshopRecipeCommand(sawmill, "recipe_lumber"));
        return sim;
    }

    /// <summary>Seed of <see cref="BuildV12Sample"/>; part of the frozen save_v12.sav expectations.</summary>
    public const ulong V12SampleSeed = 0x5A5E_000C;

    /// <summary>
    /// Script of <c>Golden/save_v12.sav</c> (stumps and planting, P-70, 24.10.2026): a normal 64² game; wood and stone
    /// given in tick 1; a campfire and a storage near the hero; a sapling planted straight in the tile layer on the first
    /// free tile of the ring 3 around the hero; on day 2 (the sapling is a young tree) a lumberjack spawned; the save is taken while it plants the sapling it owes
    /// for its first felled tree (its stump stands, the early sapling is a young tree by then), with two commands
    /// pending: planting set to 0 for the lumberjack (its job ends, the debt stays) and a second lumberjack.
    /// </summary>
    public static Simulation BuildV12Sample()
    {
        Simulation sim = Simulation.CreateNewGame(SimTestData.Real, new NewGameOptions(V12SampleSeed, 64, Difficulty.Normal));
        sim.Enqueue(new GiveItemCommand("wood", 120));
        sim.Enqueue(new GiveItemCommand("stone", 40));
        sim.Step();
        PlaceAndBuild(sim, "campfire", 2);
        PlaceAndBuild(sim, "storage", 2);
        GameWorld world = sim.World!;
        Position hero = sim.Positions.Get(world.HeroEntity);
        (int sx, int sy) = Enumerable.Range(-3, 7).SelectMany(dy => Enumerable.Range(-3, 7).Select(dx => (X: hero.TileX + dx, Y: hero.TileY + dy)))
            .First(t => Math.Max(Math.Abs(t.X - hero.TileX), Math.Abs(t.Y - hero.TileY)) == 3 && world.Tiles.CanPlant(t.X, t.Y));
        Assert.True(world.Tiles.Plant(sx, sy));
        Residents.ResidentTestWorld.StepTo(sim, 2L * sim.Calendar.TicksPerDay);
        Assert.Equal(Core.Tiles.FloraState.Young, world.Tiles.GetFlora(sx, sy));
        sim.Enqueue(new SpawnResidentCommand("lumberjack"));
        sim.Step();
        EntityId lumberjack = world.Residents.Entities[^1];
        Heroes.HeroTestWorld.StepUntil(sim, () => world.Jobs.Get(lumberjack) is { Kind: Core.Jobs.JobKind.Plant, Phase: Core.Jobs.JobPhase.Working },
            limit: 200_000);
        sim.Step(5);
        sim.Enqueue(new SetWorkPriorityCommand(lumberjack, "plant", 0));
        sim.Enqueue(new SpawnResidentCommand("lumberjack"));
        return sim;
    }

    /// <summary>Seed of <see cref="BuildV11Sample"/>; part of the frozen save_v11.sav expectations.</summary>
    public const ulong V11SampleSeed = 0x5A5E_000B;

    /// <summary>
    /// Script of <c>Golden/save_v11.sav</c> (soldiers train, 24.10.2026): a normal 64² game; wood and stone given in tick 1;
    /// a campfire, four farmers, a town hall (village) and a barracks near the hero; the barracks wants 2 soldiers and
    /// recruits by itself, so two farmers become guards that remember being farmers; the save is taken while they train,
    /// the first one cycle past its first training cycle, with three commands pending: everyone to the defence, a lower
    /// target by hand and one more soldier by hand.
    /// </summary>
    public static Simulation BuildV11Sample()
    {
        Simulation sim = Simulation.CreateNewGame(SimTestData.Real, new NewGameOptions(V11SampleSeed, 64, Difficulty.Normal));
        sim.Enqueue(new GiveItemCommand("wood", 120));
        sim.Enqueue(new GiveItemCommand("stone", 40));
        sim.Step();
        PlaceAndBuild(sim, "campfire", 2);
        foreach (string profession in new[] { "farmer", "farmer", "farmer", "farmer" })
        {
            sim.Enqueue(new SpawnResidentCommand(profession));
        }

        sim.Step();
        PlaceAndBuild(sim, "town_hall", 4);
        EntityId barracks = PlaceAndBuild(sim, "barracks", 2);
        sim.Enqueue(new SetGarrisonCommand(barracks, 2, true));
        GameWorld world = sim.World!;
        Heroes.HeroTestWorld.StepUntil(sim, () => Core.Jobs.WorkCrews.Of(world, barracks).Count == 2);
        EntityId first = Core.Jobs.WorkCrews.Of(world, barracks)[0];
        Heroes.HeroTestWorld.StepUntil(sim, () => world.Residents.Get(first).TrainCycles == 1, 3000);
        sim.Step(100);
        sim.Enqueue(new CallToArmsCommand(true));
        sim.Enqueue(new SetGarrisonCommand(barracks, 1, false));
        sim.Enqueue(new AssignWorkerCommand(barracks, 1));
        return sim;
    }

    // Places a building near the hero (its cost must be in the backpack) and runs until it is built.
    private static EntityId PlaceAndBuild(Simulation sim, string id, int minDistance)
    {
        (int x, int y) = Buildings.BuildingTestWorld.FindSpot(sim, id, minDistance: minDistance);
        sim.Enqueue(new PlaceBuildingCommand(id, x, y));
        sim.Step();
        EntityId placed = sim.World!.BuildingEvents[^1].Building;
        Heroes.HeroTestWorld.StepUntil(sim, () => sim.World.Buildings.Get(placed).State == Core.Buildings.BuildingState.Active);
        return placed;
    }

    /// <summary>Seed of <see cref="BuildV10Sample"/>; part of the frozen save_v10.sav expectations.</summary>
    public const ulong V10SampleSeed = 0x5A5E_000A;

    /// <summary>
    /// Script of <c>Golden/save_v10.sav</c> (first format of M4, slice C0, ADR 0014 е): a normal 64² game; 60 wood given in
    /// tick 1; a campfire and a house built near the hero; a guard, an archer and a farmer spawned at the center; 20 ticks
    /// later the save is taken with three M4 commands pending: the alarm bell, a move order for the guard and the archer
    /// to the hero's tile, and a console relation change towards the orcs. In C0 the tables are empty and every combatant
    /// is at full health; later M4 slices may refresh the file with fields that have a natural default (ADR 0014 е).
    /// </summary>
    public static Simulation BuildV10Sample()
    {
        Simulation sim = Simulation.CreateNewGame(SimTestData.Real, new NewGameOptions(V10SampleSeed, 64, Difficulty.Normal));
        sim.Enqueue(new GiveItemCommand("wood", 60));
        sim.Step();
        foreach (string building in new[] { "campfire", "house" })
        {
            (int x, int y) = Buildings.BuildingTestWorld.FindSpot(sim, building);
            sim.Enqueue(new PlaceBuildingCommand(building, x, y));
            sim.Step();
            Heroes.HeroTestWorld.StepUntil(sim, () => sim.World!.Buildings.Values[^1].State == Core.Buildings.BuildingState.Active);
        }

        sim.Enqueue(new SpawnResidentCommand("guard"));
        sim.Enqueue(new SpawnResidentCommand("archer"));
        sim.Enqueue(new SpawnResidentCommand("farmer"));
        sim.Step(20);
        GameWorld world = sim.World!;
        Position hero = sim.Positions.Get(world.HeroEntity);
        sim.Enqueue(new SetAlarmCommand(true));
        sim.Enqueue(new CommandMoveCommand(new UnitSelection([world.Residents.Entities[0], world.Residents.Entities[1]]), hero.TileX, hero.TileY));
        sim.Enqueue(new DevRelationCommand("orc", -10));
        return sim;
    }

    /// <summary>Seed of <see cref="BuildV9Sample"/>; part of the frozen save_v9.sav expectations (the loot test map's seed).</summary>
    public const ulong V9SampleSeed = 0x10C2;

    /// <summary>
    /// Script of the frozen <c>Golden/save_v9.sav</c> (first format with opened chests and ruins, K1): a normal 192² game;
    /// the hero opens the chest at (79, 83) near the start (walking up to it), then the whole map is revealed and the hero
    /// is sent to open the ruins at (151, 119); after 40 ticks of that walk the save is taken with a pending order to open
    /// the chest again (it will be rejected: open already).
    /// </summary>
    public static Simulation BuildV9Sample()
    {
        Simulation sim = Simulation.CreateNewGame(SimTestData.Real, new NewGameOptions(V9SampleSeed, 192, Difficulty.Normal));
        sim.Enqueue(new OpenPointOfInterestCommand(79, 83));
        sim.Step();
        Heroes.HeroTestWorld.StepUntil(sim, () => sim.World!.Pois.OpenedCount == 1, limit: 2000);
        sim.Enqueue(new RevealAllCommand());
        sim.Enqueue(new OpenPointOfInterestCommand(151, 119));
        sim.Step(40);
        sim.Enqueue(new OpenPointOfInterestCommand(79, 83));
        return sim;
    }

    /// <summary>
    /// A new 64² game where the hero walks (sprinting) to a node, gathers from it and is then sent elsewhere; a marker
    /// occupies a tile. Runs <paramref name="ticks"/> ticks after the orders.
    /// </summary>
    public static Simulation BuildHeroGame(int ticks)
    {
        Simulation sim = Simulation.CreateNewGame(SimTestData.Real, new NewGameOptions(0x4E50, 64, Difficulty.Normal));
        (int tx, int ty) = Heroes.HeroTestWorld.NearestNode(sim, ResourceKind.Tree);
        sim.Enqueue(new GiveItemCommand("stone", 120));
        sim.Enqueue(new SpawnMarkerCommand(Position.FromTile(4, 4)));
        sim.Enqueue(new GatherCommand(tx, ty));
        sim.Step();
        Assert.True(sim.World!.Tiles.TryOccupy(4, 4, sim.Entities.Registry.AliveEntities().Last()));
        sim.Step(ticks);
        return sim;
    }

    /// <summary>A new 64² game run for <paramref name="ticks"/> ticks with a few markers, ending with a pending reveal.</summary>
    public static Simulation BuildWorld(ulong seed = 0xF06, int ticks = 30, Difficulty difficulty = Difficulty.Normal)
    {
        Simulation sim = Simulation.CreateNewGame(SimTestData.Real, new NewGameOptions(seed, 64, difficulty));
        for (int i = 0; i < ticks; i++)
        {
            if (i % 7 == 0)
            {
                sim.Enqueue(new SpawnMarkerCommand(Position.FromTile(i % 64, (i * 3) % 64)));
            }

            sim.Step();
        }

        sim.Enqueue(new RevealAllCommand());
        return sim;
    }

    /// <summary>A longer busy run (seeded random script) ending with a pending spawn and a pending destroy of a live entity.</summary>
    public static Simulation BuildBusy(ulong seed = 0xBEEF, int ticks = 120)
    {
        var sim = new Simulation(seed, SimTestData.Real);
        var script = new Xoshiro256StarStar(seed ^ 0x1234);
        for (int i = 0; i < ticks; i++)
        {
            if (script.ChancePercent(30))
            {
                sim.Enqueue(new SpawnMarkerCommand(new Position(script.NextInt(-1000, 1000), script.NextInt(-1000, 1000))));
            }

            EntityId[] alive = sim.Entities.Registry.AliveEntities().ToArray();
            if (alive.Length > 0 && script.ChancePercent(15))
            {
                sim.Enqueue(new DestroyEntityCommand(alive[script.NextInt(alive.Length)]));
            }

            sim.Step();
        }

        sim.Rng[RngStreamId.Events].NextUInt64();
        sim.Enqueue(new SpawnMarkerCommand(new Position(1, 2)));
        sim.Enqueue(new DestroyEntityCommand(sim.Entities.Registry.AliveEntities().First()));
        return sim;
    }
}
