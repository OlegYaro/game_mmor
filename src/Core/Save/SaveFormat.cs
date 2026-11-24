namespace Core.Save;

/// <summary>
/// Constants of the save file container (ADR 0007).
/// </summary>
/// <remarks>
/// <para>Layout: line 1 is the header, a compact UTF-8 JSON object (<see cref="SaveHeader"/>) followed by
/// <c>'\n'</c>. Compact JSON never contains a raw newline, so the first <c>'\n'</c> always ends the header. The rest
/// of the file is the body (<see cref="SaveBodyDto"/>) encoded as the header's <c>codec</c> says.</para>
/// <para>Changing anything the body or header contain means bumping <see cref="CurrentVersion"/> and adding an
/// <see cref="ISaveMigration"/> from the previous version, plus a sample file of the old version in the tests.</para>
/// </remarks>
public static class SaveFormat
{
    /// <summary>Format version written by this build. Older versions are migrated on load; newer ones are rejected.</summary>
    /// <remarks>
    /// v1 (M0): simulation core only. v2 (M1): adds <c>game</c> (difficulty, map size, map hash), <c>fog</c> (explored
    /// runs) and the <c>revealer</c> component store; <see cref="SaveMigrations"/> brings v1 files up to v2 as games
    /// without a world. v3 (M2): adds <c>tiles</c> (tile changes) and the <c>hero</c>, <c>inventory</c> and
    /// <c>mover</c> stores; v2 files get empty ones, and their hero revealer becomes the hero on load. v4 (M3a): adds
    /// <c>settlement</c> (the reached era) and the <c>resident</c> store; v3 files get no residents and the first era.
    /// v5 (MVP wave 3): no <c>workOutput</c> store, no <c>output</c> reservations, no <c>haul</c> job or priority (farmers
    /// carry their harvest, the <c>deliver</c> job carries a resident's own load), no carrier profession. v6 (M3b): adds
    /// the <c>workshop</c> store (order and input buffer), the <c>workBonus</c> store (a pasture's cycles and waiting
    /// hides), the <c>craft</c> job with its <c>to_source</c> phase, the <c>mine</c> job and the <c>stock</c> reservation
    /// layer; v5 files get a workshop without an order for each built workshop, no bonuses, and the <c>craft</c> and
    /// <c>mine</c> priorities of their profession for every resident that works at all. v7 (M3b, assigned workers): adds
    /// the <c>workCrew</c> store (the residents assigned to a building) and allows -1 (unlimited) as a workshop order;
    /// v6 files get no crews and keep their orders. v8 (MVP without the leather and cloth chains, 22.10.2026): no
    /// <c>workBonus</c> store; v7 files lose their tanneries, weavers and pastures (entities, tiles, crews, jobs at them)
    /// and every hide, wool, leather and cloth (stocks, loads, buffers, reservations) in <see cref="SaveMigrationV7ToV8"/>.
    /// v9 (chests and ruins, K1, 23.10.2026): adds <c>pois</c> (the opened points of interest) and the <c>loot</c> RNG
    /// stream; v8 files get no opened points and a fresh <c>loot</c> stream derived from the header's seed
    /// (<see cref="SaveMigrationV8ToV9"/>), as a new game would have. v10 (M4 framework, slice C0, ADR 0014 е, 23.10.2026):
    /// adds <c>factions</c> (the factions' table), <c>combat</c> (alarm, projectiles), the <c>combatant</c>,
    /// <c>combatOrder</c>, <c>partyMember</c>, <c>durability</c> and <c>ladder</c> stores and the <c>raid</c> RNG stream; v9
    /// files get empty stores, an empty table, the alarm off and a fresh <c>raid</c> stream (<see cref="SaveMigrationV9ToV10"/>),
    /// and on load the hero and the residents get their combatants at full health. Later M4 slices may only add fields
    /// with a natural default to v10 (ADR 0014 е); v10 freezes at the acceptance of M4. v11 (soldiers, villagers fight,
    /// healing, 24.10.2026): adds the <c>garrisonOrder</c> store, the residents' <c>formerProfession</c> and
    /// <c>trainCycles</c>, the alarm's <c>callToArms</c> and the <c>train</c> job; v10 files get none, zeros and false, and
    /// their guards and archers train instead of working (<see cref="SaveMigrationV10ToV11"/>). v12 (stumps and planting,
    /// P-70, 24.10.2026): adds the jobs' <c>felledTrees</c> and <c>replantTile</c> and the flora state <c>young</c>; stumps
    /// disappear a day after the felling instead of growing back. v11 files get 0 and -1, and their stumps count their day
    /// from the save's tick (<see cref="SaveMigrationV11ToV12"/>). v13 (economy wave A, 24.10.2026): adds the settlement's
    /// <c>disabledGather</c> (the gathering toggles, P-77), and the item coal is gone (P-74); v12 files get no toggles and
    /// lose every coal (stocks, loads, buffers, reservations) in <see cref="SaveMigrationV12ToV13"/>. The new commands
    /// <c>set_workshop_recipe</c> and <c>set_gather_enabled</c> appear in v13 files only (the latter up to v21). v14 (the army, wave 2, 25.10.2026):
    /// adds the player's squads (<c>combat.squads</c>) and the orders' <c>byPlayer</c> (a post of the player that the alarm's
    /// end leaves), and the command <c>promote_archer</c> is gone (archers are recruited with a bow, <c>recruit_soldier</c>);
    /// v13 files get no squads, <c>byPlayer</c> true for the player's fighters' orders outside an alarm (only the player gives
    /// them then) and false in an alarm, and lose their waiting <c>promote_archer</c> commands (<see cref="SaveMigrationV13ToV14"/>).
    /// The new commands <c>recruit_soldier</c>, <c>command_station</c>, <c>set_squad</c> and <c>clear_squad</c> appear in v14
    /// files only. v15 (workshops and craftsmen, 25.10.2026): the body keeps its shape, but a workshop has one worker and a
    /// craftsman crafts only; v14 files keep the first worker of each workshop's crew and one craft job per workshop, and
    /// their craftsmen keep the craft priority alone (<see cref="SaveMigrationV14ToV15"/>). v16 (the barracks keeps a place,
    /// the outpost's haul, 27.10.2026): every resident gets <c>homeBarracksIndex/Generation</c> (the barracks it was recruited
    /// into, kept while it stands on a tower or at an outpost) and <c>haulForIndex/Generation</c> (the outpost it was sent
    /// to haul for); the job <c>haul</c> and the command <c>send_haulers</c> appear in v16 files only. v15 files give every
    /// soldier of a barracks' crew that barracks as its home, every soldier on a tower or at an outpost the first barracks
    /// with a free place, and nobody a haul (<see cref="SaveMigrationV15ToV16"/>). v17 (the outpost's convoy, 28.10.2026):
    /// the player no longer sends barracks soldiers to haul, so the residents lose <c>haulForIndex/Generation</c> and the
    /// command <c>send_haulers</c> is gone; v16 files drop both (<see cref="SaveMigrationV16ToV17"/>). v18 (M5 slice C2, caravans
    /// and trade, 29.10.2026): the factions' table gets <c>caravans</c>, <c>nextCaravanId</c>, <c>nextCaravanTick</c>,
    /// <c>tradeBonusDay</c> and <c>tradeBonusCount</c>, and the commands <c>trade_buy</c>, <c>trade_sell</c>,
    /// <c>hire_specialist</c> and <c>dev_caravan</c> appear; v17 files get a table without caravans whose first caravan follows
    /// the trade data (<see cref="SaveMigrationV17ToV18"/>). v19 (M5 slice C3, human towns on the map and trade in town,
    /// 29.10.2026): the factions' table gets <c>markets</c> (what a town's market has left on the day the player traded there);
    /// the town's buildings, garrison and peaceful figures are ordinary entities while it is on the map; v18 files get no
    /// markets, so every town has its full stock (<see cref="SaveMigrationV18ToV19"/>). v20 (M5 slice C4, poaching specialists,
    /// 29.10.2026): the factions' table gets <c>specialists</c> (per settlement that lost some: specialists per profession, the
    /// ticks of the player's poachings, the next refill tick), and the command <c>poach</c> appears; v19 files get none, so every
    /// settlement has its level's full stock from the trade data (<see cref="SaveMigrationV19ToV20"/>). v21 (M5 slice C5, travel
    /// across the world map, 29.10.2026): the factions' table gets <c>travels</c> (none or one travelling party: start and arrival
    /// ticks, start and target tiles, members, route), the hero activity and the resident state <c>travelling</c> and the
    /// commands <c>travel</c> and <c>travel_cancel</c> appear; v20 files get no travelling party
    /// (<see cref="SaveMigrationV20ToV21"/>). v22 (wave 1b, frame K-1, 02.11.2026, ADR 0021): the settlement gets
    /// <c>treasury</c> (gold outside the storages), <c>stockLimits</c> (the holds "hold N", replacing <c>disabledGather</c>),
    /// <c>wants</c> (the "want N" per trade) and <c>yard</c> (goods waiting at the storages); the job kinds <c>build</c> and
    /// <c>tidy</c>, the reservation layer <c>yard</c> and the commands <c>set_stock_limit</c>, <c>set_want</c> and
    /// <c>assign_resident</c> appear, and <c>set_gather_enabled</c> is gone. v21 files move their gold into the treasury, turn
    /// their toggles into holds, want the residents each trade has and lose the old default priority 4 of foreign work
    /// (<see cref="SaveMigrationV21ToV22"/>). With it the world generator went from v7 to v8 (a vein near the start), so a v21
    /// save of a v7 world no longer opens (the one break the plan allows, K-1). v23 (wave 2, frame K-2 «война и мир»,
    /// 03.11.2026, ADR 0022): the whole shape of the war records for the waves up to K-3 at once — the faction states get
    /// <c>adaptPermille</c>, <c>tributePerDay</c> and <c>tributeSinceTick</c>, the settlements <c>might</c> and
    /// <c>razedUntilTick</c>, the parties <c>habit</c>, <c>assaultTile</c>, <c>soldiersLost</c>, <c>residentsLost</c>,
    /// <c>goldTaken</c>, <c>stacksTaken</c>, <c>fallen</c> and the campaign's <c>phase</c>, <c>phaseTick</c>, <c>campTile</c>, <c>supplies</c>,
    /// <c>wagonIndex/Generation</c>, the table <c>captives</c> and <c>nextCaptiveId</c>, the projectiles <c>targetTile</c> and
    /// <c>splash</c>, the combat state <c>burning</c>. Only the raid's habit, assault tile, losses and gold, the adaptation and
    /// the might are in use; the campaign, the tribute, the captives, the stones of v1 and the fire are switched off by the data
    /// and keep their defaults. v22 files get the defaults (<see cref="SaveMigrationV22ToV23"/>). v24 (wave 5a, frame K-3 «вождь»,
    /// 03.11.2026, ADR 0026): the body gets <c>chief</c> — fame, the talents chosen, the armory of spare gear, the blueprints known,
    /// the forge's orders, the freed captives waiting for a house (AP6), the places' wounds (AP5), the day's big deals, the trophies
    /// given — and the frame of wave 5b (the decrees in force, the party's goal, mode, milestone and outcome, with their defaults);
    /// the hero's equipment slots hold gear; the commands <c>choose_talent</c>, <c>equip_gear</c>, <c>unequip_gear</c> and
    /// <c>forge_gear</c> appear. v23 files get a chief with nothing earned (<see cref="SaveMigrationV23ToV24"/>). The world generator
    /// stays v8. After K-3 the plan allows no more bumps: waves 5b and 6 add fields with defaults only. Wave 5b (04.11.2026, ADR
    /// 0027) fills the frame without a bump: the decrees in force or at rest, the goal, the mode, the milestones and the outcome
    /// are used; the chief gets two fields with a natural default, written only when used (<c>ruinTick</c>, <c>setbacks</c>); the
    /// commands <c>issue_edict</c>, <c>choose_goal</c>, <c>choose_mode</c> and <c>dev_party</c> appear. v25 (iteration 2, wave 3b-1,
    /// 10.11.2026, ADR 0034; 06_plan §1.7): the squad becomes an entity of every faction — <c>combat.squads</c> holds the squads by id
    /// (faction, party, hotkey, role, formation, facing, members, order and queue, morale and its state, the turn, the charge) and
    /// <c>combat.nextSquadId</c>; the commands <c>gather_squad</c> and <c>squad_order</c> appear. v24 files keep the player's squads as
    /// squads of the player, judged at the load (<see cref="SaveMigrationV24ToV25"/>); every other fighter finds its squad by barracks,
    /// unit and party at the next think. From v25 on the new state of iteration 2 (the scouts' intel of 3b-2, the engines and crews,
    /// the walls' strength, the camps' technologies, the charter, the horde) comes as tail blocks of v25 with a natural default, written
    /// only when used (ADR 0028), as the battle theatres of v24 did. Wave 4b-1 (ADR 0037) adds three such blocks: <c>charter</c> (the town hall's
    /// charter and the tick its effects start), <c>tavern</c> (the last rumour and veteran, the living veterans) and <c>eraFeast</c> (the last
    /// era whose feast was held), and the commands <c>choose_charter</c>, <c>buy_rumour</c> and <c>hire_veteran</c>.
    /// </remarks>
    public const int CurrentVersion = 25;

    /// <summary>
    /// Version of the world generator the save's seed must be fed to (ADR 0006), written into every new header. It is
    /// <see cref="WorldGen.WorldGenerator.Version"/>: loading regenerates the map from the seed with that generator.
    /// </summary>
    public const int WorldGenVersion = WorldGen.WorldGenerator.Version;

    /// <summary>
    /// <c>worldGenVersion</c> of saves written before the world generator existed (M0, e.g. the committed
    /// <c>save_v1.sav</c> sample): they hold no world, only the simulation core, and keep loading as such.
    /// Any other value that this build's generator cannot reproduce is rejected with
    /// <see cref="SaveErrorKind.UnsupportedWorldGenVersion"/>.
    /// </summary>
    public const int NoWorldGenVersion = 0;

    /// <summary>True when a save with header <c>worldGenVersion</c> = <paramref name="worldGenVersion"/> can be loaded.</summary>
    public static bool IsLoadableWorldGenVersion(int worldGenVersion) =>
        worldGenVersion == NoWorldGenVersion || WorldGen.WorldGenerator.IsSupportedVersion(worldGenVersion);

    /// <summary>Codec of normal saves: canonical compact JSON, Brotli-compressed.</summary>
    public const string CodecBrotliJson = "json-brotli";

    /// <summary>Codec of developer saves (<see cref="SaveWriteOptions.Indented"/>): indented JSON, uncompressed.</summary>
    public const string CodecJson = "json";

    /// <summary>Recommended file extension.</summary>
    public const string FileExtension = ".sav";

    /// <summary>Longest header line accepted; anything longer is not a save file.</summary>
    public const int MaxHeaderBytes = 4096;

    /// <summary>Brotli quality (0–11). 5 balances speed and size (docs/research/save-format.md).</summary>
    internal const int BrotliQuality = 5;

    /// <summary>Brotli window (log2 of bytes). Fixed so output does not depend on encoder defaults.</summary>
    internal const int BrotliWindow = 22;
}
