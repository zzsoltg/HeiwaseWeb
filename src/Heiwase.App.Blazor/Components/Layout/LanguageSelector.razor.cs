using System.Globalization;

using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Heiwase.App.Blazor.Components.Layout;

public partial class LanguageSelector
{
    [Inject]
    public IJSRuntime JS { get; set; } = default!;
    [Inject]
    public NavigationManager NavManager { get; set; } = default!;

    private async Task ChangeLanguageAsync()
    {
        var newCulture = CultureInfo.CurrentCulture.Name == "hu-HU" ? "en-US" : "hu-HU";

        try
        {
            await JS.InvokeVoidAsync("localStorage.setItem", "blazorCulture", newCulture);
        }
        catch (JSException ex)
        {
            Console.WriteLine($"Hiba a nyelvbeállítás mentésekor: {ex.Message}");
            return;
        }

        NavManager.NavigateTo(NavManager.Uri, forceLoad: true);
    }

    private static string GetCurrentPicturePath()
        => CultureInfo.CurrentCulture.Name == "hu-HU" ? "img/eng-lang-ico.svg" : "img/hun-lang-ico.svg";
}
