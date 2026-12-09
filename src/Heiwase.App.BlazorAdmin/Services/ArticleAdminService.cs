using System.Net.Http.Json;
using Heiwase.App.Shared.Models;

namespace Heiwase.App.BlazorAdmin.Services;

public sealed class ArticleAdminService(HttpClient http)
{
    public async Task<IReadOnlyList<ArticleDto>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        var articles = await http.GetFromJsonAsync<List<ArticleDto>>("api/admin/articles", cancellationToken)
            ?? throw new InvalidDataException("The article list response was null.");
        if (articles.Any(article => article is null || string.IsNullOrWhiteSpace(article.Id)
            || string.IsNullOrWhiteSpace(article.Title) || string.IsNullOrWhiteSpace(article.Version)))
        {
            throw new InvalidDataException("An article is missing required editing data.");
        }

        return articles;
    }

    public async Task UpdateAsync(ArticleDto article, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(article);
        ArgumentException.ThrowIfNullOrWhiteSpace(article.Id);
        using var response = await http.PutAsJsonAsync(
            $"api/admin/articles/{Uri.EscapeDataString(article.Id)}", article, cancellationToken);
        response.EnsureSuccessStatusCode();
    }
}
