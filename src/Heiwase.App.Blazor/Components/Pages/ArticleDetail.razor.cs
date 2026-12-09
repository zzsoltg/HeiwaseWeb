using System.Text.Json;

using Heiwase.App.Blazor.Services.Interface;
using Heiwase.App.Shared.Models;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;

namespace Heiwase.App.Blazor.Components.Pages;

public sealed partial class ArticleDetail : IDisposable
{
    private CancellationTokenSource? _request;
    private ArticleDto? _article;
    private string _html = string.Empty;
    private bool _loading = true;
    private bool _error;
    private int _generation;
    private const string DefaultSeoImage = "https://heiwasemedia.blob.core.windows.net/public-media/img/logo.png";

    private string SeoDescription
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(_article?.Summary))
            {
                return _article.Summary;
            }

            var excerpt = Markdown.CreateExcerpt(_article?.MarkdownContent ?? string.Empty);
            return string.IsNullOrWhiteSpace(excerpt) ? _article?.Title ?? string.Empty : excerpt;
        }
    }

    private string SeoImage
    {
        get
        {
            if (PublicMediaUrl.IsAllowedForMetadata(_article?.CoverImageUrl))
            {
                return _article!.CoverImageUrl!;
            }

            var image = Markdown.GetFirstImageUrl(_article?.MarkdownContent ?? string.Empty);
            return PublicMediaUrl.IsAllowedForMetadata(image) ? image! : DefaultSeoImage;
        }
    }

    [Parameter]
    public string Id { get; set; } = string.Empty;

    [Inject]
    public IArticleService Articles { get; set; } = default!;

    [Inject]
    public IArticleMarkdownRenderer Markdown { get; set; } = default!;

    [Inject]
    public IStringLocalizer<ArticleText> L { get; set; } = default!;

    [Inject]
    public ILogger<ArticleDetail> Logger { get; set; } = default!;

    protected override Task OnParametersSetAsync() => LoadAsync();

    private async Task LoadAsync()
    {
        _request?.Cancel();
        _request?.Dispose();
        _request = new CancellationTokenSource();
        var token = _request.Token;
        var generation = ++_generation;
        _article = null;
        _html = string.Empty;
        _loading = true;
        _error = false;
        try
        {
            var article = await Articles.GetByIdAsync(Id, token);
            if (generation != _generation || token.IsCancellationRequested)
            {
                return;
            }

            var html = article is null ? string.Empty : Markdown.Render(article.MarkdownContent);
            _article = article;
            _html = html;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return;
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidDataException or OperationCanceledException or ArgumentException or InvalidOperationException)
        {
            if (generation == _generation)
            {
                LogLoadFailed(Logger, Id, ex);
                _error = true;
            }
        }
        finally
        {
            if (generation == _generation)
            {
                _loading = false;
            }
        }
    }

    public void Dispose()
    {
        _generation++;
        _request?.Cancel();
        _request?.Dispose();
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Unable to load article {ArticleId}")]
    private static partial void LogLoadFailed(ILogger logger, string articleId, Exception exception);
}
