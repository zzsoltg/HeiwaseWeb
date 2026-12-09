using System.Xml.Linq;
using System.Text.Json;
using System.Globalization;
using Heiwase.App.Api;
using Heiwase.App.Infrastructure.Entities;
using Heiwase.App.Infrastructure.Interface;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using NSubstitute;

namespace Heiwase.App.Tests.Unit.Api;

public sealed class SitemapFunctionTests
{
    [Fact]
    public async Task SitemapContainsCanonicalPublishedUrlsAndKnownModificationDates()
    {
        var repository = Substitute.For<IArticleRepository>();
        repository.GetPublishedAsync(Arg.Any<CancellationToken>()).Returns(
        [
            new ArticleEntity { Id = "first & special", Title = "First", IsPublished = true },
            new ArticleEntity { Id = "second", Title = "Second", IsPublished = true }
        ]);
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Seo:CanonicalBaseUrl"] = "https://example.test/"
        }).Build();
        var context = new DefaultHttpContext();
        var result = Assert.IsType<ContentResult>(await new SitemapFunction(repository, config)
            .GetAsync(context.Request));
        Assert.Equal("application/xml; charset=utf-8", result.ContentType);
        Assert.Equal("no-store", context.Response.Headers.CacheControl.ToString());
        var xml = XDocument.Parse(result.Content!);
        XNamespace ns = "http://www.sitemaps.org/schemas/sitemap/0.9";
        var urls = xml.Root!.Elements(ns + "url").Select(element => (string)element.Element(ns + "loc")!).ToArray();
        Assert.Equal(["https://example.test/", "https://example.test/news", "https://example.test/news/first%20%26%20special", "https://example.test/news/second"], urls);
        Assert.Empty(xml.Descendants(ns + "lastmod"));
    }

    [Fact]
    public async Task SitemapUsesOnlyKnownUtcModificationTimes()
    {
        var repository = Substitute.For<IArticleRepository>();
        var updated = JsonSerializer.Deserialize<ArticleEntity>(
            """{"id":"updated","title":"Updated","isPublished":true,"updatedAt":"2026-12-01T10:30:00Z"}""")!;
        repository.GetPublishedAsync(Arg.Any<CancellationToken>()).Returns([updated]);
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Seo:CanonicalBaseUrl"] = "https://example.test/"
        }).Build();

        var result = Assert.IsType<ContentResult>(await new SitemapFunction(repository, config)
            .GetAsync(new DefaultHttpContext().Request));
        XNamespace ns = "http://www.sitemaps.org/schemas/sitemap/0.9";
        var modified = XDocument.Parse(result.Content!).Descendants(ns + "lastmod").Single().Value;
        Assert.Equal(DateTimeOffset.Parse("2026-12-01T10:30:00Z", CultureInfo.InvariantCulture),
            DateTimeOffset.Parse(modified, CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task RepositoryFailureDoesNotProduceAnEmptySuccessfulSitemap()
    {
        var repository = Substitute.For<IArticleRepository>();
        repository.GetPublishedAsync(Arg.Any<CancellationToken>()).Returns<Task<IReadOnlyList<ArticleEntity>>>(
            _ => throw new InvalidOperationException("Repository unavailable"));
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Seo:CanonicalBaseUrl"] = "https://example.test/"
        }).Build();
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new SitemapFunction(repository, config).GetAsync(new DefaultHttpContext().Request));
    }
}
