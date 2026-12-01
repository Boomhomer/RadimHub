using System.Net;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;
using static Checks;

internal static class H1Sources
{
    internal static async Task Run(string root, WorkerClient worker)
    {
        var catalog = new FeedCatalog(Path.Combine(root, "h1-catalog"));
        string file = Path.Combine(root, "primary.xml"), alternate = Path.Combine(root, "alternative.xml");
        await File.WriteAllTextAsync(file, "<shop><row score='1'><name>Ukázka</name></row></shop>");
        await File.WriteAllTextAsync(alternate, "<shop><row score='1'><name>Ukázka</name></row></shop>");
        var first = new Source(Guid.NewGuid(), SourceKind.File, file);
        var next = new Source(Guid.NewGuid(), SourceKind.File, alternate);
        var feed = new Feed(Guid.NewGuid(), "Příklad zdrojů", [first, next], []);
        var viewer = new ViewerWorkspace(catalog, worker);
        var policy = new UpdatePolicy(new(IndexMode.Structural));
        catalog.ConfigureFeed(feed, policy, null);
        var definition = catalog.Load(feed.Id);
        That(definition.Definition.Sources.All(s => !s.ApprovalRequired), "reviewed local file is immediately usable");
        var acquired = await new FeedAcquirer(catalog, worker).AcquireAsync(feed.Id);
        That(acquired.SourceId == first.Id, "first priority acquired");
        That((await viewer.CompareAlternativeAsync(feed.Id, definition.Revision, first, next)).SameContent, "same bytes");
        await File.WriteAllTextAsync(alternate, "<shop><row score='1'><name>Jiné zboží</name></row></shop>");
        var equivalent = await viewer.CompareAlternativeAsync(feed.Id, definition.Revision, first, next);
        That(!equivalent.SameContent && equivalent.Changes.Count == 0, "structure alone is not equal content");
        await File.WriteAllTextAsync(alternate, "<shop><row score='1'><different>Jiná struktura</different></row></shop>");
        That((await viewer.CompareAlternativeAsync(feed.Id, definition.Revision, first, next)).Changes.Count > 0 &&
            catalog.Load(feed.Id).LastSuccess?.AcquisitionId == acquired.AcquisitionId && catalog.ActiveGeneration(feed.Id) == null,
            "preview does not activate or replace the stored snapshot");
        catalog.ConfigureFeed(feed with { Sources = [next, first] }, policy, definition.Revision);
        That((await new FeedAcquirer(catalog, worker).AcquireAsync(feed.Id)).SourceId == next.Id, "saved priority determines next acquisition");
        await Fails<InvalidOperationException>(() => viewer.CompareAlternativeAsync(feed.Id, definition.Revision, first, next));

        const string query = "same=%61&same=%2f&space=x+y&utf=%C4%8D";
        That(SourceQuery.IsEscaped(query) && !SourceQuery.IsEscaped("a=%2") && !SourceQuery.IsEscaped("a=#frag") &&
            !SourceQuery.IsEscaped("a=\r\n"), "valid escaped query only");
        var web = new Source(Guid.NewGuid(), SourceKind.Http, "https://public.invalid/feed", PrivateQuery: true);
        var https = new Feed(Guid.NewGuid(), "Veřejné HTTPS", [web], []);
        catalog.ConfigureFeed(https, policy, null, new Dictionary<Guid, SourceSecret> { [web.Id] = new(Query: query) });
        var trusted = catalog.Load(https.Id).Definition.Sources.Single();
        That(!trusted.ApprovalRequired && trusted.SecretId is Guid secret && new SecretVault(catalog).Get(secret).Query == query &&
            !catalog.Export().Contains(query, StringComparison.Ordinal), "encrypted exact query and reviewed public HTTPS");
        var imported = new Feed(Guid.NewGuid(), "Import", [web with { Id = Guid.NewGuid(), PrivateQuery = false }], []);
        catalog.Import(FeedCatalog.Pack(new Configuration(1, [], [imported])));
        var pending = catalog.Load(imported.Id);
        catalog.ConfigureFeed(pending.Definition, policy, pending.Revision);
        That(catalog.Load(imported.Id).Definition.Sources[0].ApprovalRequired, "metadata edit cannot approve an import");
        foreach (Source source in new[]
        {
            new Source(Guid.NewGuid(), SourceKind.Http, "http://public.invalid/feed", PublicHttp: true),
            new Source(Guid.NewGuid(), SourceKind.Http, "https://127.0.0.1/feed"),
            new Source(Guid.NewGuid(), SourceKind.Http, "https://public.invalid/feed", RedirectOrigins: ["https://alternate.invalid"])
        })
        {
            var protectedFeed = new Feed(Guid.NewGuid(), "Chráněný přístup", [source], []);
            catalog.ConfigureFeed(protectedFeed, policy, null);
            That(catalog.Load(protectedFeed.Id).Definition.Sources[0].ApprovalRequired, "special source requires approval");
        }
        That(!HttpSource.AllowsAddress(trusted, new(trusted.Location), IPAddress.Loopback), "public source rejects private resolved address");
        await HttpChecks.Authentication(catalog);
        Console.WriteLine("PASS H1 source origin, DPAPI, exact HTTPS request target, cross-origin restrictions, permissions, source priority and read-only compatibility");
    }
}
