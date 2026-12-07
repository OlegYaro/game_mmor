using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace Core.Content;

/// <summary>
/// Step 3a, wave 3а.3 (A1-09 «Достаток»): how the town's prosperity is counted, <c>data/balance/prosperity.json</c>. Prosperity is a
/// number from 0 to <see cref="Economy.Prosperity.Max"/> worked out from the state whenever it is read (<see cref="Economy.Prosperity"/>,
/// never saved): each part gives up to its <see cref="ProsperityPartDef.Weight"/> as its measure nears <see cref="ProsperityPartDef.Full"/>.
/// All numbers are provisional.
/// </summary>
/// <param name="Id">Definition id.</param>
/// <param name="Parts">The parts in the order the game lists them (each kind once; the weights add up to at most 1000).</param>
/// <param name="VarietyMinUnits">A kind of food counts for the variety once the storages hold at least this many of it.</param>
/// <param name="TrailPermille">A house by a trail (trodden or built) counts this share of a house by a road for the roads part.</param>
/// <param name="Lifts">
/// The buildings that lift the services and the decor, in the order the advisor suggests them (its «Исправить» of «мало достатка»
/// places the first one the town lacks and may build).
/// </param>
/// <param name="PosadDecor">
/// Step 3a, wave 3а.5 (A1-26 «Посад»): decor points a house outside the town's walls gets for its room («простор»), while the walls close the
/// center in (<see cref="Buildings.Enclosure.Walled"/>): living in the posad is a little better, and the raiders take its storages first.
/// </param>
public sealed record ProsperityBalanceDef(
    [property: RegularExpression(ContentId.Pattern)] string Id,
    [property: MinLength(1)] [property: Description("The parts of prosperity in the order the game lists them; each kind once, the weights add up to at most 1000.")]
    IReadOnlyList<ProsperityPartDef> Parts,
    [property: Range(1, 100000)] [property: Description("A kind of food counts for the variety once the storages hold at least this many of it (provisional).")] int VarietyMinUnits,
    [property: Range(0, 1000)] [property: Description("A house by a trail (trodden or built) counts this share of a house by a road for the roads part, in thousandths (provisional).")] int TrailPermille,
    [property: Description("The buildings that lift the services and the decor, in the order the advisor suggests them.")] IReadOnlyList<string> Lifts,
    [property: Range(0, 100)] [property: Description("Decor points of a house outside the walls that close the center in (the posad, step 3a A1-26: room around it) (provisional).")] int PosadDecor = 0) : IContentDef
{
    /// <summary>The part names of the data, in the order of <see cref="Economy.ProsperityPart"/>.</summary>
    public static IReadOnlyList<string> PartNames { get; } = ["food", "housing", "variety", "services", "roads", "decor"];

    /// <summary>Checks the cross-field rules that attributes cannot express.</summary>
    /// <returns>(JSON path below the definition, message) per problem.</returns>
    public IEnumerable<(string Path, string Message)> CheckConsistency()
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        long weights = 0;
        for (int i = 0; i < Parts.Count; i++)
        {
            if (!seen.Add(Parts[i].Kind))
            {
                yield return ($"parts[{i}].kind", $"The part '{Parts[i].Kind}' is listed twice.");
            }

            weights += Parts[i].Weight;
        }

        if (weights > Economy.Prosperity.Max)
        {
            yield return ("parts", $"The weights of the parts add up to {weights}, above {Economy.Prosperity.Max}.");
        }

        for (int i = 0; i < Lifts.Count; i++)
        {
            if (Lifts.Take(i).Contains(Lifts[i], StringComparer.Ordinal))
            {
                yield return ($"lifts[{i}]", $"The building '{Lifts[i]}' is listed twice.");
            }
        }
    }
}

/// <summary>One part of prosperity (<see cref="ProsperityBalanceDef.Parts"/>).</summary>
/// <param name="Kind">
/// <c>food</c> (days of stored food), <c>housing</c> (residents under a roof, in thousandths), <c>variety</c> (kinds of food in store),
/// <c>services</c> (the mean service points that reach the houses), <c>roads</c> (the share of houses by a trail or road, in thousandths)
/// or <c>decor</c> (the mean decor points that reach the houses).
/// </param>
/// <param name="Weight">Points the part gives at most.</param>
/// <param name="Full">The measure at which the part gives its whole weight (a house's points are counted up to it).</param>
public sealed record ProsperityPartDef(
    [property: RegularExpression("^(food|housing|variety|services|roads|decor)$")] string Kind,
    [property: Range(0, 1000)] [property: Description("Points the part gives at most (provisional).")] int Weight,
    [property: Range(1, 100000)] [property: Description("The measure at which the part gives its whole weight; a house's points count up to it (provisional).")] int Full) : IContentSection;

/// <summary>
/// Step 3a, wave 3а.3 (A1-10 «Три просьбы горожан»): the townsfolk's requests, <c>data/balance/city_requests.json</c>. Every
/// <see cref="EveryHours"/> game hours a request whose wish came true is fulfilled (its reward is paid) and, while fewer than
/// <see cref="Open"/> are open, one more opens: drawn by weight from the <see cref="Requests"/> that are not open, whose era is reached
/// and whose wish is not true already (<see cref="Economy.CityRequests"/>, its own random stream). No deadline, no penalty. Provisional.
/// </summary>
/// <param name="Id">Definition id.</param>
/// <param name="Open">Requests open at most at once.</param>
/// <param name="EveryHours">Game hours between two looks (from midnight on).</param>
/// <param name="Requests">The catalogue.</param>
/// <param name="ExpireDays">A request open this many days without coming true is withdrawn quietly (a soft deadline, no penalty); 0: never.</param>
public sealed record CityRequestsBalanceDef(
    [property: RegularExpression(ContentId.Pattern)] string Id,
    [property: Range(1, 8)] [property: Description("Requests open at most at once (provisional).")] int Open,
    [property: Range(1, 24)] [property: Description("Game hours between two looks at the requests, from midnight on (provisional).")] int EveryHours,
    [property: Description("The catalogue of the requests.")] IReadOnlyList<CityRequestDef> Requests,
    [property: Range(0, 1000)] [property: Description("A request open this many days without coming true is withdrawn quietly (a soft deadline, no penalty); 0: never (provisional).")] int ExpireDays = 0) : IContentDef
{
    /// <summary>The most requests the catalogue may hold (a bound of the save's check).</summary>
    public const int MaxRequests = 64;

    /// <summary>The kinds of the requests' wishes, as the data names them.</summary>
    public static IReadOnlyList<string> KindNames { get; } = ["building", "road_to", "free_places", "food_days", "prosperity"];

    /// <summary>The index of request <paramref name="id"/> in <see cref="Requests"/>, or -1.</summary>
    public int IndexOf(string id)
    {
        for (int i = 0; i < Requests.Count; i++)
        {
            if (string.Equals(Requests[i].Id, id, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>Checks the cross-field rules that attributes cannot express.</summary>
    /// <returns>(JSON path below the definition, message) per problem.</returns>
    public IEnumerable<(string Path, string Message)> CheckConsistency()
    {
        if (Requests.Count > MaxRequests)
        {
            yield return ("requests", $"At most {MaxRequests} requests.");
        }

        for (int i = 0; i < Requests.Count; i++)
        {
            CityRequestDef request = Requests[i];
            if (IndexOf(request.Id) != i)
            {
                yield return ($"requests[{i}].id", $"The request '{request.Id}' is listed twice.");
            }

            bool named = request.Kind is "building" or "road_to";
            if (named != !string.IsNullOrEmpty(request.Target))
            {
                yield return ($"requests[{i}].target", $"The request '{request.Id}' {(named ? "needs" : "takes no")} target.");
            }
        }
    }
}

/// <summary>One request of the townsfolk (<see cref="CityRequestsBalanceDef.Requests"/>): its wish and its reward.</summary>
/// <param name="Id">Id (also the text keys <c>request.&lt;id&gt;.title</c> and <c>.why</c>).</param>
/// <param name="Kind">
/// The wish: <c>building</c> — <paramref name="Count"/> finished buildings of <paramref name="Target"/>; <c>road_to</c> — a road the
/// player built next to a finished <paramref name="Target"/>; <c>free_places</c> — <paramref name="Count"/> free places in the houses;
/// <c>food_days</c> — food in store for <paramref name="Count"/> days; <c>prosperity</c> — prosperity at least <paramref name="Count"/>.
/// </param>
/// <param name="Count">How many the wish asks for (1 for <c>road_to</c>).</param>
/// <param name="Weight">How likely it is drawn against the other candidates.</param>
/// <param name="Gold">Gold the town gives when the wish comes true.</param>
/// <param name="Fame">Fame the chief earns when the wish comes true.</param>
/// <param name="Target">The building the wish names (<c>building</c>, <c>road_to</c> only).</param>
/// <param name="Era">The era the settlement must have reached for the request to open; null for any.</param>
public sealed record CityRequestDef(
    [property: RegularExpression(ContentId.Pattern)] string Id,
    [property: RegularExpression("^(building|road_to|free_places|food_days|prosperity)$")] string Kind,
    [property: Range(1, 100000)] [property: Description("How many the wish asks for: buildings, free places, days of food, prosperity; 1 for road_to (provisional).")] int Count,
    [property: Range(1, 1000)] [property: Description("How likely the request is drawn against the other candidates (provisional).")] int Weight,
    [property: Range(0, 10000)] [property: Description("Gold the town gives when the wish comes true (provisional).")] int Gold,
    [property: Range(0, 10000)] [property: Description("Fame the chief earns when the wish comes true (provisional).")] int Fame,
    [property: RegularExpression(ContentId.Pattern)] [property: Description("The building the wish names (building, road_to only).")] string? Target = null,
    [property: RegularExpression(ContentId.Pattern)] [property: Description("The era the settlement must have reached for the request to open; omitted for any.")] string? Era = null) : IContentSection;

/// <summary>File envelope for <c>data/balance/prosperity.json</c>.</summary>
/// <param name="Items">Definitions in the file.</param>
/// <param name="Schema">Optional <c>$schema</c> reference.</param>
public sealed record ProsperityBalanceFile(
    IReadOnlyList<ProsperityBalanceDef> Items,
    [property: JsonPropertyName("$schema")] string? Schema = null);

/// <summary>File envelope for <c>data/balance/city_requests.json</c>.</summary>
/// <param name="Items">Definitions in the file.</param>
/// <param name="Schema">Optional <c>$schema</c> reference.</param>
public sealed record CityRequestsBalanceFile(
    IReadOnlyList<CityRequestsBalanceDef> Items,
    [property: JsonPropertyName("$schema")] string? Schema = null);
