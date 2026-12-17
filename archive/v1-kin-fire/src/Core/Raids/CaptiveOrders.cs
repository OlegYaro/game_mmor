namespace Core.Raids;

/// <summary>
/// What the player orders about a captive (<see cref="Sim.CaptiveOrderCommand"/>; wave 6, step 3b wave 3б.6, A2-20, A2-21). Append only: saves
/// and replays name it by <see cref="CaptiveOrderNames.Orders"/>.
/// </summary>
public enum CaptiveOrder : byte
{
    /// <summary>Set it free: it goes home and the relation with its faction grows (<see cref="CaptiveRules.Release"/>).</summary>
    Release = 0,

    /// <summary>Hand it back for a ransom from its faction's treasury (<see cref="CaptiveRules.Ransom"/>).</summary>
    Ransom = 1,

    /// <summary>Intimidate it: it answers at once, the relation falls (<see cref="Interrogation"/>).</summary>
    Intimidate = 2,

    /// <summary>Bribe it with gold: it answers after some hours (<see cref="Interrogation"/>).</summary>
    Bribe = 3,

    /// <summary>Feed it well: it answers after some days, the relation grows (<see cref="Interrogation"/>).</summary>
    Feed = 4,

    /// <summary>Set it free and send a scout after it (<see cref="CaptiveFollow"/>).</summary>
    ReleaseFollow = 5,

    /// <summary>Step 4, wave 4.18 (A3-30): make it a master: it stays and teaches the next technology (<see cref="CaptiveRules.Apprentice"/>).</summary>
    Apprentice = 6,
}

/// <summary>How a captive was asked (step 3b, wave 3б.6, A2-20; <see cref="Factions.CaptiveRecord.Way"/>). Append only: saves name it by <see cref="CaptiveOrderNames.Ways"/>.</summary>
public enum InterrogationWay : byte
{
    /// <summary>Not asked yet.</summary>
    None = 0,

    /// <summary>Intimidated.</summary>
    Intimidate = 1,

    /// <summary>Bribed.</summary>
    Bribe = 2,

    /// <summary>Fed.</summary>
    Feed = 3,
}

/// <summary>Save names of the captives' orders and ways of asking (snake_case, indexed by value, append only).</summary>
public static class CaptiveOrderNames
{
    /// <summary>Names of <see cref="CaptiveOrder"/>.</summary>
    public static IReadOnlyList<string> Orders { get; } = ["release", "ransom", "intimidate", "bribe", "feed", "release_follow", "apprentice"];

    /// <summary>Names of <see cref="InterrogationWay"/>.</summary>
    public static IReadOnlyList<string> Ways { get; } = ["none", "intimidate", "bribe", "feed"];

    /// <summary>The way of asking an order is (<see cref="InterrogationWay.None"/> for an order that asks nothing).</summary>
    public static InterrogationWay WayOf(CaptiveOrder order) => order switch
    {
        CaptiveOrder.Intimidate => InterrogationWay.Intimidate,
        CaptiveOrder.Bribe => InterrogationWay.Bribe,
        CaptiveOrder.Feed => InterrogationWay.Feed,
        _ => InterrogationWay.None,
    };
}
