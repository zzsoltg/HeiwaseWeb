using System.Text.Json;

using Heiwase.App.Blazor.Services.Interface;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;
using Microsoft.JSInterop;

namespace Heiwase.App.Blazor.Components.Sections.Home.NewsSection;

public sealed partial class NewsSection : IAsyncDisposable
{
    private const int ColumnCount = 3;
    private const int MaximumArticleCount = 6;

    private readonly CancellationTokenSource _cancellation = new();
    private DotNetObjectReference<NewsSection>? _selfReference;
    private IJSObjectReference? _module;
    private ElementReference _grid;
    private NewsCard[][] _rows = [];
    private string? _activeArticleId;
    private bool _loading = true;
    private bool _error;
    private bool _observePending;

    [Parameter]
    public bool ShowAll { get; set; }

    [Inject]
    public IArticleService Articles { get; set; } = default!;

    [Inject]
    public IArticleMarkdownRenderer Markdown { get; set; } = default!;

    [Inject]
    public IStringLocalizer<ArticleText> L { get; set; } = default!;

    [Inject]
    public ILogger<NewsSection> Logger { get; set; } = default!;

    [Inject]
    public IJSRuntime JS { get; set; } = default!;

    protected override Task OnInitializedAsync() => LoadAsync();

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!_observePending)
        {
            return;
        }

        _observePending = false;

        try
        {
            _module ??= await JS.InvokeAsync<IJSObjectReference>("import", "./js/news-section.js");
            _selfReference ??= DotNetObjectReference.Create(this);
            await _module.InvokeVoidAsync("observe", _grid, _selfReference);
        }
        catch (Exception ex) when (ex is JSException or JSDisconnectedException or InvalidOperationException)
        {
            LogScrollTrackingFailed(Logger, ex);
        }
    }

    [JSInvokable]
    public Task SetActiveArticleAsync(string? articleId)
    {
        _activeArticleId = articleId;
        return InvokeAsync(StateHasChanged);
    }

    public async ValueTask DisposeAsync()
    {
        await _cancellation.CancelAsync();
        _cancellation.Dispose();
        _selfReference?.Dispose();

        if (_module is null)
        {
            return;
        }

        try
        {
            await _module.InvokeVoidAsync("dispose");
            await _module.DisposeAsync();
        }
        catch (Exception ex) when (ex is JSDisconnectedException or OperationCanceledException)
        {
            LogScrollTrackingDisconnected(Logger, ex);
        }
    }

    private async Task LoadAsync()
    {
        _loading = true;
        _error = false;
        try
        {
            var articles = await Articles.GetAllAsync(_cancellation.Token);
            _rows = [.. articles
                .OrderByDescending(a => a.CreatedAt)
                .ThenBy(a => a.Id, StringComparer.Ordinal)
                .Take(ShowAll ? int.MaxValue : MaximumArticleCount)
                .Select(a => new NewsCard(a, Markdown.CreateExcerpt(a.MarkdownContent), Markdown.GetFirstImageUrl(a.MarkdownContent)))
                .Chunk(ColumnCount)];
            _observePending = _rows.Length > 0;
        }
        catch (OperationCanceledException) when (_cancellation.IsCancellationRequested)
        {
            return;
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidDataException or OperationCanceledException)
        {
            LogLoadFailed(Logger, ex);
            _error = true;
        }
        finally
        {
            _loading = false;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Unable to load news articles")]
    private static partial void LogLoadFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Unable to start scroll tracking for news articles")]
    private static partial void LogScrollTrackingFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Debug, Message = "News scroll tracking was already disconnected")]
    private static partial void LogScrollTrackingDisconnected(ILogger logger, Exception exception);
}
