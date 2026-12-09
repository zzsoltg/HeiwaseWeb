using Bunit;
using System.Text.Json;

using Heiwase.App.Blazor.Components.Pages;
using Heiwase.App.Blazor.Services.Implementation;
using Heiwase.App.Blazor.Services.Interface;
using Heiwase.App.Shared.Models;
using Heiwase.App.Tests.Blazor.Support;

using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace Heiwase.App.Tests.Blazor.Sections;

public sealed class ArticleDetailTests : SiteTestContext
{
    [Fact]
    public void LoadsAndRendersArticleMarkdown()
    {
        var source = new FakeArticles();
        Services.AddSingleton<IArticleService>(source);
        Services.AddSingleton<IArticleMarkdownRenderer, ArticleMarkdownRenderer>();
        var cut = Render<ArticleDetail>(parameters => parameters.Add(p => p.Id, "first"));
        Assert.NotEmpty(cut.FindAll("[role=status]"));

        source.Detail.SetResult(new ArticleDto { Id = "first", Title = "Article title", MarkdownContent = "Hello **world**" });
        cut.WaitForAssertion(() => Assert.Equal("Article title", cut.Find("h1").TextContent));
        Assert.Equal("world", cut.Find(".article-content strong").TextContent);
        Assert.All(cut.FindAll(".article-back"), link => Assert.Equal("/news", link.GetAttribute("href")));
        Assert.NotEmpty(cut.FindAll(".article-page > main"));
        Assert.NotEmpty(cut.FindAll(".article-page > footer"));
    }

    [Fact]
    public void ArticleMetadataUsesItsSummaryAndCover()
    {
        var source = new FakeArticles();
        Services.AddSingleton<IArticleService>(source);
        Services.AddSingleton<IArticleMarkdownRenderer, ArticleMarkdownRenderer>();
        var head = Render<HeadOutlet>();
        Render<ArticleDetail>(parameters => parameters.Add(p => p.Id, "first"));
        source.Detail.SetResult(new ArticleDto
        {
            Id = "first",
            Title = "Article title",
            MarkdownContent = "Body",
            Summary = "Article summary",
            CoverImageUrl = "https://heiwasemedia.blob.core.windows.net/public-media/img/logo.png"
        });

        head.WaitForAssertion(() =>
        {
            Assert.Equal("Article title", head.Find("meta[property='og:title']").GetAttribute("content"));
            Assert.Equal("Article summary", head.Find("meta[name='description']").GetAttribute("content"));
            Assert.Equal("https://heiwasemedia.blob.core.windows.net/public-media/img/logo.png",
                head.Find("meta[property='og:image']").GetAttribute("content"));
            Assert.Equal("https://example.test/news/first",
                head.Find("link[rel='canonical']").GetAttribute("href"));
        });
    }

    [Fact]
    public void EmptyExcerptFallsBackToTheArticleTitle()
    {
        var source = new FakeArticles();
        Services.AddSingleton<IArticleService>(source);
        Services.AddSingleton<IArticleMarkdownRenderer, ArticleMarkdownRenderer>();
        var head = Render<HeadOutlet>();
        Render<ArticleDetail>(parameters => parameters.Add(p => p.Id, "first"));
        source.Detail.SetResult(new ArticleDto { Id = "first", Title = "Article title", MarkdownContent = "# Heading" });

        head.WaitForAssertion(() =>
            Assert.Equal("Article title", head.Find("meta[name='description']").GetAttribute("content")));
    }

    [Fact]
    public void NonCanonicalHostIsMarkedNoIndex()
    {
        var source = new FakeArticles();
        Services.AddSingleton<IArticleService>(source);
        Services.AddSingleton<IArticleMarkdownRenderer, ArticleMarkdownRenderer>();
        var head = Render<HeadOutlet>();
        Render<ArticleDetail>(parameters => parameters.Add(p => p.Id, "first"));
        source.Detail.SetResult(new ArticleDto { Id = "first", Title = "Article title", MarkdownContent = "Body" });

        head.WaitForAssertion(() =>
            Assert.Equal("noindex", head.Find("meta[name='robots']").GetAttribute("content")));
    }

    [Fact]
    public void MetadataDoesNotPublishSignedImageUrls()
    {
        var source = new FakeArticles();
        Services.AddSingleton<IArticleService>(source);
        Services.AddSingleton<IArticleMarkdownRenderer, ArticleMarkdownRenderer>();
        var head = Render<HeadOutlet>();
        Render<ArticleDetail>(parameters => parameters.Add(p => p.Id, "first"));
        source.Detail.SetResult(new ArticleDto
        {
            Id = "first",
            Title = "Title",
            MarkdownContent = "Body",
            CoverImageUrl = "https://heiwasemedia.blob.core.windows.net/public-media/image.jpg?token=example"
        });

        head.WaitForAssertion(() =>
            Assert.Equal("https://heiwasemedia.blob.core.windows.net/public-media/img/logo.png",
                head.Find("meta[property='og:image']").GetAttribute("content")));
    }

    [Fact]
    public void ArticleStructuredDataContainsRealMetadataAndEscapesHtml()
    {
        var source = new FakeArticles();
        Services.AddSingleton<IArticleService>(source);
        Services.AddSingleton<IArticleMarkdownRenderer, ArticleMarkdownRenderer>();
        var head = Render<HeadOutlet>();
        Render<ArticleDetail>(parameters => parameters.Add(p => p.Id, "first"));
        source.Detail.SetResult(new ArticleDto
        {
            Id = "first",
            Title = "Title </script><script>alert(1)</script>",
            MarkdownContent = "Body",
            CreatedAt = new DateTime(2026, 12, 1, 10, 30, 0, DateTimeKind.Utc)
        });

        head.WaitForAssertion(() =>
        {
            var script = head.Find("script[type='application/ld+json']");
            var content = script.TextContent;
            Assert.DoesNotContain("</script>", content, StringComparison.OrdinalIgnoreCase);
            using var json = JsonDocument.Parse(content);
            Assert.Equal("Article", json.RootElement.GetProperty("@type").GetString());
            Assert.Equal("Title </script><script>alert(1)</script>", json.RootElement.GetProperty("headline").GetString());
            Assert.Equal("https://example.test/news/first", json.RootElement.GetProperty("url").GetString());
            Assert.False(json.RootElement.TryGetProperty("datePublished", out _));
            Assert.False(json.RootElement.TryGetProperty("dateModified", out _));
        });
    }

    [Fact]
    public void ShowsMissingArticle()
    {
        var source = new FakeArticles();
        source.Detail.SetResult(null);
        Services.AddSingleton<IArticleService>(source);
        Services.AddSingleton<IArticleMarkdownRenderer, ArticleMarkdownRenderer>();
        var cut = Render<ArticleDetail>(parameters => parameters.Add(p => p.Id, "missing"));
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".article-not-found")));
    }

    [Fact]
    public void MissingArticleClearsArticleMetadataAndIsNotIndexable()
    {
        var source = new FakeArticles();
        Services.AddSingleton<IArticleService>(source);
        Services.AddSingleton<IArticleMarkdownRenderer, ArticleMarkdownRenderer>();
        var head = Render<HeadOutlet>();
        Render<ArticleDetail>(parameters => parameters.Add(p => p.Id, "missing"));
        source.Detail.SetResult(null);

        head.WaitForAssertion(() =>
        {
            Assert.Equal("noindex", head.Find("meta[name='robots']").GetAttribute("content"));
            Assert.Empty(head.FindAll("meta[property='og:title']"));
        });
    }

    [Fact]
    public void ReportsNetworkFailureInsteadOfShowingNotFound()
    {
        var source = new FakeArticles();
        source.Detail.SetException(new HttpRequestException("offline"));
        Services.AddSingleton<IArticleService>(source);
        Services.AddSingleton<IArticleMarkdownRenderer, ArticleMarkdownRenderer>();
        var cut = Render<ArticleDetail>(parameters => parameters.Add(p => p.Id, "first"));
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[role=alert]")));
        Assert.Empty(cut.FindAll(".article-not-found"));
    }

    [Fact]
    public void LateResponseCannotReplaceNewArticle()
    {
        var source = new SwitchingArticles();
        Services.AddSingleton<IArticleService>(source);
        Services.AddSingleton<IArticleMarkdownRenderer, ArticleMarkdownRenderer>();
        var cut = Render<ArticleDetail>(parameters => parameters.Add(p => p.Id, "old"));
        cut.Render(parameters => parameters.Add(p => p.Id, "new"));

        source.New.SetResult(new ArticleDto { Id = "new", Title = "New", MarkdownContent = "New text" });
        cut.WaitForAssertion(() => Assert.Equal("New", cut.Find("h1").TextContent));
        source.Old.SetResult(new ArticleDto { Id = "old", Title = "Old", MarkdownContent = "Old text" });
        cut.WaitForAssertion(() => Assert.Equal("New", cut.Find("h1").TextContent));
    }

    [Fact]
    public void RendererFailureShowsErrorWithoutUnsafeContent()
    {
        var source = new FakeArticles();
        source.Detail.SetResult(new ArticleDto { Id = "a", Title = "Title", MarkdownContent = "<script>alert(1)</script>" });
        Services.AddSingleton<IArticleService>(source);
        Services.AddSingleton<IArticleMarkdownRenderer>(new FailingRenderer());
        var cut = Render<ArticleDetail>(parameters => parameters.Add(p => p.Id, "a"));
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[role=alert]")));
        Assert.Empty(cut.FindAll(".article-content, script"));
    }

    private sealed class FailingRenderer : IArticleMarkdownRenderer
    {
        public string Render(string markdown) => throw new InvalidOperationException("Sanitization failed");
        public string CreateExcerpt(string markdown, int maxTextElements = 160) => throw new NotSupportedException();
        public string? GetFirstImageUrl(string markdown) => throw new NotSupportedException();
    }

    private sealed class SwitchingArticles : IArticleService
    {
        public TaskCompletionSource<ArticleDto?> Old { get; } = new();
        public TaskCompletionSource<ArticleDto?> New { get; } = new();
        public Task<IReadOnlyList<ArticleDto>> GetAllAsync(CancellationToken cancellationToken = default)
            => throw new NotSupportedException();
        public Task<ArticleDto?> GetByIdAsync(string id, CancellationToken cancellationToken = default)
            => id == "old" ? Old.Task : New.Task;
    }
}
