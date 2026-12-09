using System.Xml.Linq;
using System.Globalization;
using Heiwase.App.Infrastructure.Interface;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Configuration;

namespace Heiwase.App.Api;

public sealed class SitemapFunction(IArticleRepository repository, IConfiguration configuration)
{
    [Function("GetSitemap")]
    public async Task<IActionResult> GetAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "sitemap.xml")] HttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var configuredOrigin = configuration["Seo:CanonicalBaseUrl"];
        if (!Uri.TryCreate(configuredOrigin, UriKind.Absolute, out var origin)
            || origin.Scheme != Uri.UriSchemeHttps
            || !string.IsNullOrEmpty(origin.UserInfo)
            || origin.AbsolutePath != "/"
            || !string.IsNullOrEmpty(origin.Query)
            || !string.IsNullOrEmpty(origin.Fragment))
        {
            throw new InvalidOperationException("Seo:CanonicalBaseUrl must be an absolute HTTPS origin.");
        }

        var articles = await repository.GetPublishedAsync(request.HttpContext.RequestAborted).ConfigureAwait(false);
        if (articles.Count > 49998)
        {
            throw new InvalidOperationException("The sitemap exceeds the maximum URL count.");
        }

        XNamespace ns = "http://www.sitemaps.org/schemas/sitemap/0.9";
        var root = new XElement(ns + "urlset",
            new XElement(ns + "url", new XElement(ns + "loc", origin.AbsoluteUri)),
            new XElement(ns + "url", new XElement(ns + "loc", origin.AbsoluteUri + "news")));

        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var article in articles)
        {
            if (string.IsNullOrWhiteSpace(article.Id) || article.Id is "." or ".." || !ids.Add(article.Id))
            {
                throw new InvalidDataException("A published article has an invalid ID.");
            }

            var url = origin.AbsoluteUri + "news/" + Uri.EscapeDataString(article.Id);
            var entry = new XElement(ns + "url", new XElement(ns + "loc", url));
            if (article.UpdatedAt is { Kind: DateTimeKind.Utc } updatedAt)
            {
                entry.Add(new XElement(ns + "lastmod", updatedAt.ToString("O", CultureInfo.InvariantCulture)));
            }

            root.Add(entry);
        }

        request.HttpContext.Response.Headers.CacheControl = "no-store";
        return new ContentResult
        {
            ContentType = "application/xml; charset=utf-8",
            Content = new XDocument(root).ToString(),
            StatusCode = StatusCodes.Status200OK
        };
    }
}
