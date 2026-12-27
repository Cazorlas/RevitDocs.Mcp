using System.Net;
using Microsoft.Data.Sqlite;
using NUnit.Framework;
using Paper.RevitDocs.Mcp.Documents;
using Paper.RevitDocs.Mcp.Http;
using Paper.RevitDocs.Mcp.Search;
using Paper.RevitDocs.Mcp.Sources;
using Paper.RevitDocs.Mcp.Sources.RevitApi;
using Paper.RevitDocs.Mcp.Storage;
using Paper.RevitDocs.Mcp.Tools;

namespace Paper.RevitDocs.Mcp.Tests.Tools;

/// <summary>The search and read tools over the real RvtDocs adapter, cache and merger; only HTTP is faked.</summary>
[TestFixture]
public sealed class RevitDocsSearchPipelineTests
{
    private const string Wanted = "FamilyManager.AddParameter(String, ForgeTypeId, ForgeTypeId, Boolean) Method";
    private string _root = null!;
    private FakeRvtDocs _site = null!;
    private HttpClient _http = null!;
    private RevitDocsTools _tools = null!;

    [SetUp]
    public async Task SetUp()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperSearchPipelineTests", Guid.NewGuid().ToString("N"));
        var store = new DocumentStore(new CachePaths(_root));
        await store.InitializeAsync(default);
        _site = new FakeRvtDocs(await File.ReadAllTextAsync(Path.Combine(
            TestContext.CurrentContext.TestDirectory, "Fixtures", "rvtdocs-overloads.json")));
        _http = new HttpClient(_site);
        var live = new RvtDocsSource(new BoundedHttpClient(_http));
        var registry = new DocumentSourceRegistry([new CachedDocumentSource(live, live, store, TimeSpan.FromHours(1))]);
        _tools = new RevitDocsTools(new DocumentSearchService(registry), new DocumentReadService(registry), registry);
    }

    [TearDown]
    public void TearDown()
    {
        _http.Dispose();
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    [Test]
    public async Task Search_ReturnsEveryOverloadAndEachOpensItsOwnPage()
    {
        var response = await _tools.SearchAsync("FamilyManager.AddParameter", 2025);

        Assert.That(response.Results.Select(result => result.Title), Is.EqualTo(new[]
        {
            "FamilyManager.AddParameter Method",
            "FamilyManager.AddParameter(ExternalDefinition, ForgeTypeId, Boolean) Method",
            "FamilyManager.AddParameter(String, ForgeTypeId, Category, Boolean) Method",
            Wanted
        }));
        foreach (var result in response.Results)
        {
            var page = await _tools.ReadAsync(result.ResultId);
            Assert.That(page.Document?.Content, Is.EqualTo("Page " + new Uri(result.CanonicalUri).AbsolutePath));
        }
    }

    [Test]
    public async Task Search_ExactSignatureRanksItsOverloadFirst(
        [Values("FamilyManager.AddParameter(String, ForgeTypeId, ForgeTypeId, Boolean)",
            "FamilyManager.AddParameter(String,ForgeTypeId,ForgeTypeId,Boolean)",
            "Autodesk.Revit.DB.FamilyManager.AddParameter(String,ForgeTypeId,ForgeTypeId,Boolean)")] string query,
        [Values("auto", "symbol")] string mode)
    {
        var response = await _tools.SearchAsync(query, 2025, queryMode: mode);

        Assert.That(response.Results.Select(result => result.Title).FirstOrDefault(), Is.EqualTo(Wanted));
    }

    [Test]
    public async Task Search_TextModeMatchesASignatureWrittenWithoutSpaces()
    {
        var response = await _tools.SearchAsync(
            "FamilyManager.AddParameter(String,ForgeTypeId,ForgeTypeId,Boolean)", 2025, queryMode: "text");

        Assert.That(response.Results.Select(result => result.Title), Is.EqualTo(new[] { Wanted }));
    }

    [Test]
    public async Task Search_OfflineWithoutCachedMatch_WarnsThatTheSourceFailed()
    {
        _site.Offline = true;

        var response = await _tools.SearchAsync("FamilyManager.AddParameter", 2025);

        Assert.Multiple(() =>
        {
            Assert.That(response.Results, Is.Empty);
            Assert.That(response.Warnings, Has.Count.EqualTo(1));
            Assert.That(response.Warnings.Single(), Does.Contain("rvtdocs").And.Contain("no cached match"));
        });
    }

    [Test]
    public async Task Search_OfflineWithCachedMatch_WarnsThatResultsComeFromTheCache()
    {
        await _tools.SearchAsync("FamilyManager.AddParameter", 2025);
        _site.Offline = true;

        var response = await _tools.SearchAsync(
            "FamilyManager.AddParameter(String,ForgeTypeId,ForgeTypeId,Boolean)", 2025);

        Assert.Multiple(() =>
        {
            Assert.That(response.Results.Select(result => result.Title), Is.EqualTo(new[] { Wanted }));
            Assert.That(response.Results.Single().CacheState, Is.EqualTo(CacheState.CachedStale));
            Assert.That(response.Warnings, Has.Count.EqualTo(1));
            Assert.That(response.Warnings.Single(), Does.Contain("rvtdocs").And.Contain("local cache"));
        });
    }

    [Test]
    public async Task Search_UnknownMemberOnline_IsEmptyWithoutWarning_EvenAfterAnOutage()
    {
        _site.Offline = true;
        await _tools.SearchAsync("FamilyManager.NoSuchMember", 2025);
        _site.Offline = false;
        _site.SearchJson = """{"results": [], "total": 0}""";

        var response = await _tools.SearchAsync("FamilyManager.NoSuchMember", 2025);

        Assert.Multiple(() =>
        {
            Assert.That(response.Results, Is.Empty);
            Assert.That(response.Warnings, Is.Empty);
        });
    }

    private sealed class FakeRvtDocs(string searchJson) : HttpMessageHandler
    {
        public bool Offline { get; set; }
        public string SearchJson { get; set; } = searchJson;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (Offline) throw new HttpRequestException("offline");
            var path = request.RequestUri!.AbsolutePath;
            var body = path.StartsWith("/search/", StringComparison.Ordinal)
                ? SearchJson : $"<main>Page {path}</main>";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) });
        }
    }
}
