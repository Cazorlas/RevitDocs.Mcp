using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Paper.RevitDocs.Mcp.Documents;

namespace Paper.RevitDocs.Mcp.Search;

public static partial class DocumentResultMerger
{
    public static DocumentSearchPage Merge(
        IEnumerable<DocumentReference> references,
        DocumentSearchQuery query)
    {
        ArgumentNullException.ThrowIfNull(references);
        ArgumentNullException.ThrowIfNull(query);

        var limit = Math.Clamp(query.Limit, 1, 50);
        var offset = DecodeCursor(query.Cursor);

        var merged = references
            .Where(reference => MatchesMode(reference, query))
            .GroupBy(Identity, StringComparer.OrdinalIgnoreCase)
            .Select(group => MergeGroup(group, query))
            .OrderByDescending(item => Rank(item, query))
            .ThenBy(item => item.Title, StringComparer.OrdinalIgnoreCase)
            .ThenBy(item => item.ResultId, StringComparer.Ordinal)
            .ToArray();

        var page = merged.Skip(offset).Take(limit).ToArray();
        var nextOffset = offset + page.Length;
        return new DocumentSearchPage(page, nextOffset < merged.Length ? EncodeCursor(nextOffset) : null);
    }

    private static string Identity(DocumentReference reference) =>
        string.IsNullOrWhiteSpace(reference.Symbol)
            ? reference.CanonicalUri
            : $"{FullSymbol(reference)}|{reference.RevitVersion?.ToString(CultureInfo.InvariantCulture) ?? "unknown"}";

    /// <summary>
    /// The symbol with its parameter list when the title states one, so overloads stay apart. Spacing around
    /// parentheses and commas is dropped because sources and callers write it differently.
    /// </summary>
    private static string FullSymbol(DocumentReference reference)
    {
        var symbol = Compact(reference.Symbol ?? string.Empty);
        var title = Compact(reference.Title);
        return title.StartsWith(symbol + "(", StringComparison.OrdinalIgnoreCase) && title.LastIndexOf(')') is var end and > 0
            ? title[..(end + 1)]
            : symbol;
    }

    private static string Compact(string value) => SignatureSpacing().Replace(value.Trim(), "$1");

    [GeneratedRegex(@"\s*([(),])\s*")]
    private static partial Regex SignatureSpacing();

    /// <summary>True when the query names this exact overload, with or without its namespace.</summary>
    private static bool IsExactOverload(DocumentReference reference, DocumentSearchQuery query)
    {
        if (string.IsNullOrWhiteSpace(reference.Symbol)) return false;
        var symbol = FullSymbol(reference);
        var wanted = Compact(query.Query);
        return symbol.Contains('(')
               && (wanted.Equals(symbol, StringComparison.OrdinalIgnoreCase)
                   || wanted.EndsWith("." + symbol, StringComparison.OrdinalIgnoreCase));
    }

    private static DocumentReference MergeGroup(
        IGrouping<string, DocumentReference> group,
        DocumentSearchQuery query)
    {
        var best = group
            .OrderByDescending(item => Rank(item, query))
            .ThenBy(item => item.ResultId, StringComparer.Ordinal)
            .First();
        var links = group
            .SelectMany(item => item.SupportingSources)
            .DistinctBy(link => $"{link.SourceId}|{link.Uri}|{link.Revision}", StringComparer.OrdinalIgnoreCase)
            .ToArray();

        return best with { SupportingSources = links };
    }

    private static double Rank(DocumentReference reference, DocumentSearchQuery query)
    {
        var rank = reference.Score;
        var exactSymbol = !string.IsNullOrWhiteSpace(reference.Symbol)
                          && (string.Equals(reference.Symbol.Trim(), query.Query.Trim(),
                                  StringComparison.OrdinalIgnoreCase)
                              || IsExactOverload(reference, query));

        if (exactSymbol && query.QueryMode != DocumentQueryMode.Text) rank += 10_000;
        if (query.QueryMode == DocumentQueryMode.Symbol && !string.IsNullOrWhiteSpace(reference.Symbol)) rank += 2_000;
        if (query.RevitVersion.HasValue && reference.RevitVersion == query.RevitVersion) rank += 1_000;
        else if (exactSymbol && query.RevitVersion.HasValue && reference.RevitVersion.HasValue) rank += 500;

        return rank;
    }

    private static bool MatchesMode(DocumentReference reference, DocumentSearchQuery query) => query.QueryMode switch
    {
        DocumentQueryMode.Symbol => !string.IsNullOrWhiteSpace(reference.Symbol)
                                    && (reference.Symbol.Contains(query.Query.Trim(), StringComparison.OrdinalIgnoreCase)
                                        || (query.Query.Contains('(') && FullSymbol(reference).Contains(Compact(query.Query), StringComparison.OrdinalIgnoreCase))
                                        || IsExactOverload(reference, query)),
        DocumentQueryMode.Text => Compact(reference.Title).Contains(Compact(query.Query), StringComparison.OrdinalIgnoreCase)
                                  || IsExactOverload(reference, query)
                                  || (reference.Summary?.Contains(query.Query.Trim(), StringComparison.OrdinalIgnoreCase) ?? false),
        _ => true
    };

    private static int DecodeCursor(string? cursor)
    {
        if (string.IsNullOrWhiteSpace(cursor)) return 0;

        try
        {
            var value = Encoding.UTF8.GetString(Convert.FromBase64String(cursor));
            return int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var offset)
                ? Math.Max(0, offset)
                : 0;
        }
        catch (FormatException)
        {
            return 0;
        }
    }

    private static string EncodeCursor(int offset) => Convert.ToBase64String(
        Encoding.UTF8.GetBytes(offset.ToString(CultureInfo.InvariantCulture)));
}
