using System.Timers;

using Heiwase.App.Blazor.Components.Shared.Dialogs.CompetitorResultsDialog;
using Heiwase.App.Blazor.Components.Shared.Dialogs.SenpaiResultsDialog;
using Heiwase.App.Blazor.Helpers;
using Heiwase.App.Blazor.Services.Interface;
using Heiwase.App.Shared.Models;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;
using Microsoft.JSInterop;

using Radzen;

namespace Heiwase.App.Blazor.Components.Sections.Home.HallOfFameSection;

public partial class HallOfFameSection : IAsyncDisposable
{
    [Inject]
    public IStringLocalizer<HallOfFameSectionResource> L { get; set; } = default!;
    [Inject]
    public IJSRuntime JS { get; set; } = default!;

    [Inject]
    public IHallOfFameService HallOfFameService { get; set; } = default!;

    [Inject]
    public DialogService DialogService { get; set; } = default!;

    protected IJSObjectReference? Module { get; set; }
    protected List<HallOfFameMemberDto> Competitors { get; set; } = [];
    protected List<HallOfFameMemberDto> Senpais { get; set; } = [];
    protected System.Timers.Timer? Timer { get; set; }
    protected System.Timers.Timer? ResumeTimer { get; set; }

    protected bool TrackInitialized { get; set; }
    protected bool TrackResetPending { get; set; }
    protected bool IsAnimating { get; set; }
    protected bool UserInteractionPaused { get; set; }
    protected int CompetitorIndex { get; set; }
    protected int SenpaiIndex { get; set; }

    protected const string CompetitorGridId = "competitors-grid";
    protected const string SenpaiGridId = "senpais-grid";

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            try
            {
                Module = await JS.InvokeAsync<IJSObjectReference>("import", "./js/animations.js");

                if (Module is not null)
                {
                    await Module.InvokeVoidAsync("initAnimations");
                }
            }
            catch (JSException ex)
            {
                Console.WriteLine($"Hiba az animációk betöltésekor: {ex.Message}");
            }
        }

        if (!TrackInitialized && Module is not null && Competitors.Count > 0)
        {
            try
            {
                await Module.InvokeVoidAsync("initTrack", CompetitorGridId);
                await Module.InvokeVoidAsync("initTrack", SenpaiGridId);
                TrackInitialized = true;
                StartTimer();
            }
            catch (JSException ex)
            {
                Console.WriteLine($"Hiba a csúszkák inicializálásakor: {ex.Message}");
            }
        }

        if (TrackResetPending)
        {
            TrackResetPending = false;

            try
            {
                if (Module is not null)
                {
                    await Module.InvokeVoidAsync("resetTrack", CompetitorGridId);
                    await Module.InvokeVoidAsync("resetTrack", SenpaiGridId);
                }

                if (!UserInteractionPaused)
                {
                    Timer?.Start();
                }
            }
            catch (JSException ex)
            {
                Console.WriteLine($"Hiba a csúszkák visszaállításakor: {ex.Message}");
            }
            finally
            {
                IsAnimating = false;
            }
        }
    }

    protected override async Task OnInitializedAsync()
    {
        try
        {
            var data = await HallOfFameService.GetAsync();

            if (data != null)
            {
                Competitors = data.Competitors;
                Senpais = data.Senpais;
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Hiba a Hall of Fame adatok betöltésekor: {ex.Message}");
        }
    }

    protected void StartTimer()
    {
        Timer = new System.Timers.Timer(3000);
        Timer.Elapsed += OnTimerElapsed;
        Timer.AutoReset = true;
        Timer.Enabled = true;
    }

    protected async void OnTimerElapsed(object? sender, ElapsedEventArgs e)
    {
        Timer!.Stop();
        IsAnimating = true;

        if (Module is not null)
        {
            try
            {
                var compTask = Module.InvokeVoidAsync("slideTrackRight", CompetitorGridId).AsTask();
                var senpTask = Module.InvokeVoidAsync("slideTrackLeft", SenpaiGridId).AsTask();
                await Task.WhenAll(compTask, senpTask);
            }
            catch (JSException ex)
            {
                Console.WriteLine($"Hiba az automatikus lapozás animációjakor: {ex.Message}");
            }
        }

        PrevCompetitor();
        NextSenpai();
        TrackResetPending = true;
        await InvokeAsync(StateHasChanged);
    }

    public async ValueTask DisposeAsync()
    {
        Timer?.Dispose();
        ResumeTimer?.Dispose();
        GC.SuppressFinalize(this);

        if (Module is not null)
        {
            await Module.DisposeAsync();
        }
    }

    protected List<HallOfFameMemberDto> GetCompetitorItems()
    {
        if (Competitors.Count == 0)
        {
            return [];
        }

        var count = Competitors.Count;
        return
        [
            Competitors[( CompetitorIndex - 1 + count ) % count],
            Competitors[CompetitorIndex % count],
            Competitors[( CompetitorIndex + 1 ) % count],
            Competitors[( CompetitorIndex + 2 ) % count],
            Competitors[( CompetitorIndex + 3 ) % count]
        ];
    }

    protected List<HallOfFameMemberDto> GetSenpaiItems()
    {
        if (Senpais.Count == 0)
        {
            return [];
        }

        var count = Senpais.Count;
        return
        [
            Senpais[( SenpaiIndex - 1 + count ) % count],
            Senpais[SenpaiIndex % count],
            Senpais[( SenpaiIndex + 1 ) % count],
            Senpais[( SenpaiIndex + 2 ) % count],
            Senpais[( SenpaiIndex + 3 ) % count]
        ];
    }

    protected void PauseAutoAnimation()
    {
        UserInteractionPaused = true;
        Timer?.Stop();

        ResumeTimer?.Stop();
        ResumeTimer?.Dispose();
        ResumeTimer = new System.Timers.Timer(15_000);
        ResumeTimer.Elapsed += OnResumeTimerElapsed;
        ResumeTimer.AutoReset = false;
        ResumeTimer.Enabled = true;
    }

    protected void OnResumeTimerElapsed(object? sender, ElapsedEventArgs e)
    {
        UserInteractionPaused = false;

        if (!IsAnimating)
        {
            Timer?.Start();
        }
    }

    protected Task OnCompetitorLeftClick()
        => PerformCompetitorSlide(slidesLeft: true);

    protected Task OnCompetitorRightClick()
        => PerformCompetitorSlide(slidesLeft: false);

    protected Task OnSenpaiLeftClick()
        => PerformSenpaiSlide(slidesLeft: true);

    protected Task OnSenpaiRightClick()
        => PerformSenpaiSlide(slidesLeft: false);

    protected async Task PerformCompetitorSlide(bool slidesLeft)
    {
        PauseAutoAnimation();

        if (IsAnimating)
        {
            return;
        }

        IsAnimating = true;

        if (Module is not null)
        {
            try
            {
                await Module.InvokeVoidAsync(slidesLeft ? "slideTrackLeft" : "slideTrackRight", CompetitorGridId).AsTask();
            }
            catch (JSException ex)
            {
                Console.WriteLine($"Hiba a versenyzők lapozásának animációjakor: {ex.Message}");
            }
        }

        if (slidesLeft)
        {
            NextCompetitor();
        }
        else
        {
            PrevCompetitor();
        }

        TrackResetPending = true;
        await InvokeAsync(StateHasChanged);
    }

    protected async Task PerformSenpaiSlide(bool slidesLeft)
    {
        PauseAutoAnimation();

        if (IsAnimating)
        {
            return;
        }

        IsAnimating = true;

        if (Module is not null)
        {
            try
            {
                await Module.InvokeVoidAsync(slidesLeft ? "slideTrackLeft" : "slideTrackRight", SenpaiGridId).AsTask();
            }
            catch (JSException ex)
            {
                Console.WriteLine($"Hiba a senpaiok lapozásának animációjakor: {ex.Message}");
            }
        }

        if (slidesLeft)
        {
            NextSenpai();
        }
        else
        {
            PrevSenpai();
        }

        TrackResetPending = true;
        await InvokeAsync(StateHasChanged);
    }

    protected void NextCompetitor()
    {
        if (Competitors.Count > 0)
        {
            CompetitorIndex = (CompetitorIndex + 1) % Competitors.Count;
        }
    }

    protected void PrevCompetitor()
    {
        if (Competitors.Count > 0)
        {
            CompetitorIndex = (CompetitorIndex - 1 + Competitors.Count) % Competitors.Count;
        }
    }

    protected void NextSenpai()
    {
        if (Senpais.Count > 0)
        {
            SenpaiIndex = (SenpaiIndex + 1) % Senpais.Count;
        }
    }

    protected void PrevSenpai()
    {
        if (Senpais.Count > 0)
        {
            SenpaiIndex = (SenpaiIndex - 1 + Senpais.Count) % Senpais.Count;
        }
    }

    protected Task OpenCompetitorResultsDialogAsync(HallOfFameMemberDto member) =>
        DialogService.OpenAsync<CompetitorResultsDialog>(
            $"{member.Name}{L["Achievements"]}",
            new Dictionary<string, object?> { { "Member", member } },
            DialogDefaults.Options());

    protected Task OpenSenpaiResultsDialogAsync(HallOfFameMemberDto member) =>
        DialogService.OpenAsync<SenpaiResultsDialog>(
            $"{member.Name}{L["Achievements"]}",
            new Dictionary<string, object?> { { "Member", member } },
            DialogDefaults.Options());
}
