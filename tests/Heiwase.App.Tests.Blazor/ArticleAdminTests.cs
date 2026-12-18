using System.Net;
using System.Text;
using System.Text.Json;
using Bunit;
using Heiwase.App.BlazorAdmin.Pages;
using Heiwase.App.BlazorAdmin.Services;
using Microsoft.AspNetCore.Components.WebAssembly.Authentication;
using Microsoft.AspNetCore.Components.WebAssembly.Authentication.Internal;
using Microsoft.Extensions.DependencyInjection;

namespace Heiwase.App.Tests.Blazor;

public sealed class ArticleAdminTests : BunitContext
{
    [Theory]
    [InlineData("""{"name":"Admin","roles":["Administrator"]}""", true)]
    [InlineData("""{"name":"Admin","roles":["Other","Administrator"]}""", true)]
    [InlineData("""{"name":"Admin","roles":"Administrator"}""", true)]
    [InlineData("""{"name":"User","roles":["Other"]}""", false)]
    [InlineData("""{"name":"User"}""", false)]
    public async Task EntraRoleClaimsAuthorizeOnlyAssignedAdministrators(string json, bool authorized)
    {
        var account = JsonSerializer.Deserialize<RemoteUserAccount>(json)!;
        var factory = new RolesAccountClaimsPrincipalFactory(new TokenProviderAccessor());
        var principal = await factory.CreateUserAsync(account, new RemoteAuthenticationUserOptions { RoleClaim = "roles" });

        Assert.Equal(authorized, principal.IsInRole("Administrator"));
    }

    [Fact]
    public void AdminCanEditSummaryWithTheArticleVersion()
    {
        var handler = new AdminHandler();
        var http = new HttpClient(handler) { BaseAddress = new Uri("https://example.test/") };
        Services.AddSingleton(new ArticleAdminService(http));

        var page = Render<Articles>();
        page.Find("[data-article-id='a']").Click();
        page.Find("#article-summary").Change("New summary");
        page.Find("form").Submit();

        page.WaitForAssertion(() =>
        {
            Assert.NotNull(handler.SubmittedBody);
            using var json = JsonDocument.Parse(handler.SubmittedBody);
            Assert.Equal("New summary", json.RootElement.GetProperty("summary").GetString());
            Assert.Equal("\"v1\"", json.RootElement.GetProperty("version").GetString());
        });
    }

    [Fact]
    public void ConflictKeepsUnsavedChangesAndReportsTheFailure()
    {
        var handler = new AdminHandler { RejectSave = true };
        var http = new HttpClient(handler) { BaseAddress = new Uri("https://example.test/") };
        Services.AddSingleton(new ArticleAdminService(http));

        var page = Render<Articles>();
        page.Find("[data-article-id='a']").Click();
        page.Find("#article-summary").Change("Unsaved summary");
        page.Find("form").Submit();

        page.WaitForAssertion(() =>
        {
            Assert.NotEmpty(page.FindAll("[role='alert']"));
            Assert.Equal("Unsaved summary", page.Find("#article-summary").GetAttribute("value"));
            Assert.DoesNotContain("sikerült", page.Markup, StringComparison.OrdinalIgnoreCase);
        });
    }

    private sealed class TokenProviderAccessor : IAccessTokenProviderAccessor
    {
        public IAccessTokenProvider TokenProvider => throw new NotSupportedException();
    }

    private sealed class AdminHandler : HttpMessageHandler
    {
        public string? SubmittedBody { get; private set; }
        public bool RejectSave { get; init; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.Method == HttpMethod.Get)
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(
                        """[{"id":"a","title":"Title","markdownContent":"Body","summary":"Old summary","isPublished":true,"version":"\"v1\""}]""",
                        Encoding.UTF8, "application/json")
                };
            }

            Assert.Equal(HttpMethod.Put, request.Method);
            Assert.Equal("/api/admin/articles/a", request.RequestUri!.AbsolutePath);
            SubmittedBody = await request.Content!.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(RejectSave ? HttpStatusCode.Conflict : HttpStatusCode.NoContent);
        }
    }
}
