using System.Text;
using System.Text.Json.Nodes;
using Core.Combat;
using Core.Entities;
using Core.Save;
using Core.Sim;
using static Core.Tests.War.CombatTestWorld;

namespace Core.Tests.Save;

/// <summary>
/// Save format v13 → v14 (the army, wave 2, 25.10.2026, FR-SAVE-02/04): the squads moved into the save, a post of the player
/// outlasts the alarm (the orders' <c>byPlayer</c>) and the command <c>promote_archer</c> is gone. A v13 save (made from a v14
/// game, the v14 members taken out of the JSON) with a player's order outside an alarm, an alarm post of a soldier inside one
/// and a waiting <c>promote_archer</c> loads with no squads, the player's order a post, the alarm's order not, and the
/// command dropped.
/// </summary>
public sealed class SaveArmyTests
{
    [Fact]
    [Trait("Req", "FR-SAVE-02")]
    [Trait("Req", "FR-SAVE-04")]
    [Trait("Req", "FR-WAR-02")]
    public void AV13SaveGetsPostsForThePlayersOrdersNoSquadsAndLosesItsPromotions()
    {
        Simulation sim = War.SiegeTestWorld.NewSiege();
        (int mx, int my) = MeetingTile(sim);
        EntityId guard = Soldier(sim, "guard", mx, my);
        sim.Enqueue(new CommandHoldCommand(new UnitSelection([guard])));
        sim.Step();
        Assert.True(sim.World!.CombatOrders.Get(guard).ByPlayer);

        // In peace: the player's hold becomes a post; the promotion is dropped, the other command stays.
        byte[] v13 = AsV13(SaveGame.ToBytes(sim, new SaveWriteOptions(Indented: true)), body => AddPromotion(body, guard));
        SaveLoadResult loaded = SaveGame.Read(v13, sim.Content);
        Assert.True(loaded.Succeeded, loaded.Error?.ToString());
        Assert.Equal(13, loaded.SourceFormatVersion);
        Simulation migrated = loaded.Simulation!;
        Assert.True(migrated.World!.CombatOrders.Get(guard).ByPlayer);
        Assert.Empty(Squads.Of(migrated));
        Assert.Equal([new SetAlarmCommand(true)], migrated.PendingCommands.Select(p => p.Command));

        // In an alarm: the soldier's order there is the alarm's, which the alarm's end takes away as in v13.
        sim.Enqueue(new CommandReleaseCommand(new UnitSelection([guard])));
        sim.Enqueue(new SetAlarmCommand(true));
        sim.Step(3);
        Assert.True(sim.World.CombatOrders.Has(guard));
        byte[] alarmed = AsV13(SaveGame.ToBytes(sim, new SaveWriteOptions(Indented: true)), _ => { });
        Simulation inAlarm = SaveGame.Read(alarmed, sim.Content).Simulation!;
        Assert.False(inAlarm.World!.CombatOrders.Get(guard).ByPlayer);
        inAlarm.Enqueue(new SetAlarmCommand(false));
        inAlarm.Step();
        Assert.False(inAlarm.World.CombatOrders.Has(guard));
    }

    // A pending promote_archer (a v13 command) and a bell ringing, both for the next tick.
    private static void AddPromotion(JsonObject body, EntityId guard)
    {
        JsonObject commands = body["commands"]!.AsObject();
        long next = (long)commands["nextSequence"]!;
        long tick = (long)body["tick"]! + 1;
        JsonArray pending = commands["pending"]!.AsArray();
        pending.Add(new JsonObject
        {
            ["executeTick"] = tick,
            ["sequence"] = next,
            ["command"] = new JsonObject { ["kind"] = "promote_archer", ["index"] = 7, ["generation"] = 1, ["residentIndex"] = guard.Index, ["residentGeneration"] = guard.Generation },
        });
        pending.Add(new JsonObject
        {
            ["executeTick"] = tick,
            ["sequence"] = next + 1,
            ["command"] = new JsonObject { ["kind"] = "set_alarm", ["on"] = true },
        });
        commands["nextSequence"] = next + 2;
    }

    // Today's save turned into format v13 (the header's version, the v14 members out, and the edits of the caller).
    private static byte[] AsV13(byte[] indented, Action<JsonObject> edit)
    {
        int newline = Array.IndexOf(indented, (byte)'\n');
        JsonObject header = JsonNode.Parse(Encoding.UTF8.GetString(indented, 0, newline))!.AsObject();
        header["formatVersion"] = 13;
        JsonObject body = JsonNode.Parse(Encoding.UTF8.GetString(indented, newline + 1, indented.Length - newline - 1))!.AsObject();
        SaveTestData.UndoV14(body);
        edit(body);
        return [.. Encoding.UTF8.GetBytes(header.ToJsonString() + "\n"), .. Encoding.UTF8.GetBytes(body.ToJsonString())];
    }
}
