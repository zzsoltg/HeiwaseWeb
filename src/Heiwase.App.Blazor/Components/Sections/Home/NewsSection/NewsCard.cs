using Heiwase.App.Shared.Models;

namespace Heiwase.App.Blazor.Components.Sections.Home.NewsSection;

internal sealed record NewsCard(ArticleDto Article, string Excerpt, string? ImageUrl)
{
    public string? BackgroundStyle => ImageUrl is null
        ? null
        : $"--news-image: url(\"{ImageUrl.Replace("\\", "%5C").Replace("\"", "%22").Replace("'", "%27").Replace("(", "%28").Replace(")", "%29")}\")";
}
