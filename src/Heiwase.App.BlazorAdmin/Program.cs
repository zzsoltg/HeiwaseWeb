using Heiwase.App.BlazorAdmin;
using Heiwase.App.BlazorAdmin.Services;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using Microsoft.AspNetCore.Components.WebAssembly.Authentication;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

builder.Services.AddScoped(sp => new HttpClient { BaseAddress = new Uri(builder.HostEnvironment.BaseAddress) });

builder.Services.AddMsalAuthentication(options =>
{
    builder.Configuration.Bind("AzureAd", options.ProviderOptions.Authentication);
    options.ProviderOptions.DefaultAccessTokenScopes.Add("api://11d473e3-d1e2-4dcd-a9b8-5a225d0c1446/API.Access");
    options.UserOptions.RoleClaim = "roles";
}).AddAccountClaimsPrincipalFactory<RolesAccountClaimsPrincipalFactory>();

var apiBaseUrl = builder.Configuration["ApiBaseUrl"]?.Trim();
if (!Uri.TryCreate(apiBaseUrl, UriKind.Absolute, out var apiOrigin)
    || apiOrigin.Scheme != Uri.UriSchemeHttps
    || !string.IsNullOrEmpty(apiOrigin.UserInfo)
    || apiOrigin.AbsolutePath != "/"
    || !string.IsNullOrEmpty(apiOrigin.Query)
    || !string.IsNullOrEmpty(apiOrigin.Fragment))
{
    throw new InvalidOperationException("ApiBaseUrl must be an absolute HTTPS origin.");
}

builder.Services.AddScoped(sp =>
{
    var handler = new AuthorizationMessageHandler(
        sp.GetRequiredService<IAccessTokenProvider>(), sp.GetRequiredService<NavigationManager>())
        .ConfigureHandler([apiOrigin.AbsoluteUri], ["api://11d473e3-d1e2-4dcd-a9b8-5a225d0c1446/API.Access"]);
    handler.InnerHandler = new HttpClientHandler();
    return new ArticleAdminService(new HttpClient(handler) { BaseAddress = apiOrigin });
});

await builder.Build().RunAsync();
