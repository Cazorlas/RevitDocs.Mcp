using Paper.RevitDocs.Mcp.Documents;
using Paper.RevitDocs.Mcp.Sources;

namespace Paper.RevitDocs.Mcp.Search;

public sealed class DocumentSearchService(DocumentSourceRegistry registry)
{
    public async Task<DocumentSearchPage> SearchAsync(DocumentSearchQuery query, bool codeOnly, CancellationToken cancellationToken)
    {
        var results = new List<DocumentReference>();
        var warnings = new List<string>();
        var sources = codeOnly ? registry.CodeSearchSources(query.Sources) : registry.SearchSources(query.Sources);
        foreach (var source in sources)
        {
            try
            {
                var values = await source.SearchAsync(query, cancellationToken);
                if (values.Any(value => value.CacheState == CacheState.CachedStale))
                    warnings.Add($"Source '{source.SourceId}' could not be reached. Its results come from the local cache and may be outdated or incomplete.");
                results.AddRange(codeOnly ? values.Where(value => value.Kind == DocumentKind.Code) : values);
            }
            catch (Exception exception) when (exception is HttpRequestException or IOException or TimeoutException or TaskCanceledException or InvalidDataException)
            {
                // A source outage is isolated; other providers and cached/local sources remain usable.
                // File errors can name local paths, so only their type is reported.
                var reason = exception is IOException ? exception.GetType().Name : exception.Message;
                warnings.Add($"Source '{source.SourceId}' failed and has no cached match for this query. Missing results do not mean the API member does not exist. Reason: {reason}");
            }
        }
        return DocumentResultMerger.Merge(results, query) with { Warnings = warnings };
    }
}
