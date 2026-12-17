using Core.Content;

namespace Core.Factions;

/// <summary>
/// Faction ids (ADR 0014 a): a byte, 0 for the player, 1..N for the races in catalog order (by id: <c>human</c> = 1,
/// <c>orc</c> = 2 with today's data). Saves name a faction by <see cref="NameOf"/> (<c>player</c> or the race id), so
/// adding a race never shifts a saved faction.
/// </summary>
public static class FactionIds
{
    /// <summary>The player's faction.</summary>
    public const byte Player = 0;

    /// <summary>Number of factions: the player and one per race.</summary>
    public static int Count(ContentCatalog content)
    {
        ArgumentNullException.ThrowIfNull(content);
        return content.Races.Count + 1;
    }

    /// <summary>True when <paramref name="faction"/> is the player or one of the races.</summary>
    public static bool IsValid(ContentCatalog content, int faction) => faction >= 0 && faction < Count(content);

    /// <summary>True when <paramref name="faction"/> is a race (an AI faction).</summary>
    public static bool IsAi(ContentCatalog content, int faction) => faction > Player && faction < Count(content);

    /// <summary>True when <paramref name="faction"/> is a race of the evil side (the orcs, whose camps are war camps), never a human town.</summary>
    public static bool IsEvil(ContentCatalog content, int faction) =>
        IsAi(content, faction) && string.Equals(RaceOf(content, faction).Side, RaceDef.EvilSide, StringComparison.Ordinal);

    /// <summary>The race of AI faction <paramref name="faction"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Not an AI faction.</exception>
    public static RaceDef RaceOf(ContentCatalog content, int faction)
    {
        ArgumentNullException.ThrowIfNull(content);
        return IsAi(content, faction)
            ? content.Races[faction - 1]
            : throw new ArgumentOutOfRangeException(nameof(faction), faction, "Not an AI faction.");
    }

    /// <summary>The faction of race <paramref name="raceId"/>, or false when there is no such race.</summary>
    public static bool TryOfRace(ContentCatalog content, string raceId, out byte faction)
    {
        ArgumentNullException.ThrowIfNull(content);
        for (int i = 0; i < content.Races.Count; i++)
        {
            if (string.Equals(content.Races[i].Id, raceId, StringComparison.Ordinal))
            {
                faction = (byte)(i + 1);
                return true;
            }
        }

        faction = Player;
        return false;
    }

    /// <summary>Save and console name: <c>player</c> or the race id.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Unknown faction.</exception>
    public static string NameOf(ContentCatalog content, int faction) =>
        faction == Player ? RaceDef.PlayerFactionName : RaceOf(content, faction).Id;

    /// <summary>Parses <see cref="NameOf"/>; false for anything else.</summary>
    public static bool TryParse(ContentCatalog content, string? name, out byte faction)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (string.Equals(name, RaceDef.PlayerFactionName, StringComparison.Ordinal))
        {
            faction = Player;
            return true;
        }

        return TryOfRace(content, name ?? string.Empty, out faction);
    }
}
