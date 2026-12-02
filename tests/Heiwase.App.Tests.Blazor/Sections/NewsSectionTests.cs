using System.Globalization;

using Bunit;

using Heiwase.App.Blazor.Components.Sections.Home.NewsSection;
using Heiwase.App.Blazor.Services.Implementation;
using Heiwase.App.Blazor.Services.Interface;
using Heiwase.App.Shared.Models;
using Heiwase.App.Tests.Blazor.Support;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Heiwase.App.Tests.Blazor.Sections;

public sealed class NewsSectionTests : SiteTestContext
{
    [Fact]
    public void ShowsOnlySixMostRecentArticles()
    {
        var source = new FakeArticles();
        source.List.SetResult([
            .. Enumerable.Range(1, 8).Select(day => new ArticleDto
            {
                Id = day.ToString(CultureInfo.InvariantCulture),
                Title = $"Article {day}",
                MarkdownContent = "Text",
                CreatedAt = new DateTime(2026, 1, day)
            })
        ]);
        Services.AddSingleton<IArticleService>(source);
        Services.AddSingleton<IArticleMarkdownRenderer, ArticleMarkdownRenderer>();

        var cut = Render<NewsSection>();

        Assert.Equal(
            ["Article 8", "Article 7", "Article 6", "Article 5", "Article 4", "Article 3"],
            cut.FindAll(".news-card h3").Select(heading => heading.TextContent));
        Assert.Equal("/news", cut.Find(".news-all-link").GetAttribute("href"));
    }

    [Fact]
    public void NewsPageShowsEveryArticleInDateOrder()
    {
        var source = new FakeArticles();
        source.List.SetResult([
            .. Enumerable.Range(1, 8).Select(day => new ArticleDto
            {
                Id = day.ToString(CultureInfo.InvariantCulture),
                Title = $"Article {day}",
                MarkdownContent = "Text",
                CreatedAt = new DateTime(2026, 1, day)
            })
        ]);
        Services.AddSingleton<IArticleService>(source);
        Services.AddSingleton<IArticleMarkdownRenderer, ArticleMarkdownRenderer>();

        var pageType = typeof(NewsSection).Assembly.GetTypes().SingleOrDefault(type =>
            Attribute.GetCustomAttributes(type, typeof(RouteAttribute))
                .OfType<RouteAttribute>().Any(route => route.Template == "/news"));
        Assert.NotNull(pageType);

        var cut = Render<DynamicComponent>(parameters => parameters.Add(p => p.Type, pageType));

        Assert.Equal(
            ["Article 8", "Article 7", "Article 6", "Article 5", "Article 4", "Article 3", "Article 2", "Article 1"],
            cut.FindAll(".news-card h3").Select(heading => heading.TextContent));
        Assert.Empty(cut.FindAll(".news-all-link"));
    }

    [Fact]
    public void ShowsLoadingThenSortedArticlesWithLinksAndPlainText()
    {
        var source = new FakeArticles();
        Services.AddSingleton<IArticleService>(source);
        Services.AddSingleton<IArticleMarkdownRenderer, ArticleMarkdownRenderer>();
        var cut = Render<NewsSection>();
        Assert.NotEmpty(cut.FindAll("[role=status]"));

        source.List.SetResult([
            new() { Id = "old", Title = "Old", MarkdownContent = "Earlier", CreatedAt = new DateTime(2025, 1, 1) },
            new() { Id = "new", Title = "New", MarkdownContent = "Hello **world**", CreatedAt = new DateTime(2026, 1, 1) }
        ]);
        cut.WaitForAssertion(() => Assert.Equal("New", cut.Find(".news-card h3").TextContent));
        Assert.Equal("/news/new", cut.Find(".news-card").GetAttribute("href"));
        Assert.Contains("Hello world", cut.Find(".news-card").TextContent);
        Assert.Empty(cut.FindAll(".news-card strong"));
    }

    [Fact]
    public void ExposesFirstArticleImageAsCardBackgroundAndTracksActiveCard()
    {
        const string image = "https://heiwasemedia.blob.core.windows.net/public-media/img/one.jpg";
        var source = new FakeArticles();
        source.List.SetResult([
            new() { Id = "a", Title = "With", MarkdownContent = $"Text\n\n![One]({image})", CreatedAt = new DateTime(2026, 1, 1) },
            new() { Id = "b", Title = "Without", MarkdownContent = "Text", CreatedAt = new DateTime(2025, 1, 1) }
        ]);
        Services.AddSingleton<IArticleService>(source);
        Services.AddSingleton<IArticleMarkdownRenderer, ArticleMarkdownRenderer>();
        var cut = Render<NewsSection>();
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".news-card").Count));
        Assert.Contains(image, cut.FindAll(".news-card")[0].GetAttribute("style"));
        Assert.Null(cut.FindAll(".news-card")[1].GetAttribute("style"));

        cut.InvokeAsync(() => cut.Instance.SetActiveArticleAsync("b"));
        Assert.DoesNotContain("is-active", cut.FindAll(".news-card")[0].ClassName);
        Assert.Contains("is-active", cut.FindAll(".news-card")[1].ClassName);
    }

    [Fact]
    public void ShowsEmptyState()
    {
        var source = new FakeArticles();
        source.List.SetResult([]);
        Services.AddSingleton<IArticleService>(source);
        Services.AddSingleton<IArticleMarkdownRenderer, ArticleMarkdownRenderer>();
        var cut = Render<NewsSection>();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".news-empty")));
    }

    [Fact]
    public void ReportsFailedRequestRatherThanAnEmptyFeed()
    {
        var source = new FakeArticles();
        source.List.SetException(new HttpRequestException("offline"));
        Services.AddSingleton<IArticleService>(source);
        Services.AddSingleton<IArticleMarkdownRenderer, ArticleMarkdownRenderer>();
        var cut = Render<NewsSection>();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[role=alert]")));
        Assert.Empty(cut.FindAll(".news-empty"));
    }

    [Fact]
    public void RetryAfterFailureLoadsArticles()
    {
        Services.AddSingleton<IArticleService>(new RetryArticles());
        Services.AddSingleton<IArticleMarkdownRenderer, ArticleMarkdownRenderer>();
        var cut = Render<NewsSection>();
        cut.Find(".news-retry").Click();
        cut.WaitForAssertion(() => Assert.Equal("Recovered", cut.Find(".news-card h3").TextContent));
    }

    [Fact]
    public void EscapesArticleTitleAndLocalizesLabels()
    {
        UseCulture(Hungarian);
        var source = new FakeArticles();
        source.List.SetResult([new() { Id = "a", Title = "<img src=x onerror=alert(1)>", MarkdownContent = "Text" }]);
        Services.AddSingleton<IArticleService>(source);
        Services.AddSingleton<IArticleMarkdownRenderer, ArticleMarkdownRenderer>();
        var cut = Render<NewsSection>();
        Assert.Equal("Hírek", cut.Find("h2").TextContent);
        Assert.Contains("Összes hír", cut.Find(".news-all-link").TextContent);
        Assert.Empty(cut.FindAll(".news-card img"));
        Assert.Equal("<img src=x onerror=alert(1)>", cut.Find(".news-card h3").TextContent);
    }

    private sealed class RetryArticles : IArticleService
    {
        private int _attempts;
        public Task<IReadOnlyList<ArticleDto>> GetAllAsync(CancellationToken cancellationToken = default)
        {
            if (_attempts++ == 0)
            {
                throw new HttpRequestException("offline");
            }

            return Task.FromResult<IReadOnlyList<ArticleDto>>([new() { Id = "a", Title = "Recovered", MarkdownContent = "Text" }]);
        }

        public Task<ArticleDto?> GetByIdAsync(string id, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();
    }
}

internal sealed class FakeArticles : IArticleService
{
    public TaskCompletionSource<IReadOnlyList<ArticleDto>> List { get; } = new();
    public TaskCompletionSource<ArticleDto?> Detail { get; } = new();
    public Task<IReadOnlyList<ArticleDto>> GetAllAsync(CancellationToken cancellationToken = default) => List.Task;
    public Task<ArticleDto?> GetByIdAsync(string id, CancellationToken cancellationToken = default) => Detail.Task;
}
