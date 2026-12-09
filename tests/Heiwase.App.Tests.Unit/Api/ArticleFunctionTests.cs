using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Net;

using Heiwase.App.Api;
using Heiwase.App.Api.Services;
using Heiwase.App.Infrastructure.Entities;
using Heiwase.App.Infrastructure.Interface;
using Heiwase.App.Shared.Models;

using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Microsoft.Azure.Cosmos;

using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Heiwase.App.Tests.Unit.Api;

public sealed class ArticleFunctionTests
{
    private const string Issuer = "https://issuer.example.test";
    private const string Audience = "article-api";
    private static readonly SymmetricSecurityKey SigningKey = new(Encoding.UTF8.GetBytes("a-test-signing-key-with-at-least-32-bytes"));

    [Theory]
    [InlineData(null)]
    [InlineData("invalid-token")]
    public async Task Create_Rejects_Missing_Or_Invalid_Bearer_Token(string? token)
    {
        var repository = Substitute.For<IArticleRepository>();
        var request = CreateRequest(token);
        request.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim("roles", "Administrator")], "untrusted", "name", "roles"));

        var result = await new ArticleFunction(repository).CreateAsync(request);

        Assert.IsType<UnauthorizedResult>(result);
        await repository.DidNotReceive().AddAsync(Arg.Any<ArticleEntity>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Create_Rejects_Expired_Administrator_Token()
    {
        var repository = Substitute.For<IArticleRepository>();
        var request = CreateRequest(CreateToken("Administrator", DateTime.UtcNow.AddMinutes(-5)));

        var result = await new ArticleFunction(repository).CreateAsync(request);

        Assert.IsType<UnauthorizedResult>(result);
        await repository.DidNotReceive().AddAsync(Arg.Any<ArticleEntity>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Create_Rejects_Authenticated_Non_Administrator()
    {
        var repository = Substitute.For<IArticleRepository>();
        var request = CreateRequest(CreateToken("Member", DateTime.UtcNow.AddMinutes(5)));

        var result = await new ArticleFunction(repository).CreateAsync(request);

        Assert.IsType<ForbidResult>(result);
        await result.ExecuteResultAsync(new ActionContext { HttpContext = request.HttpContext });
        Assert.Equal(StatusCodes.Status403Forbidden, request.HttpContext.Response.StatusCode);
        await repository.DidNotReceive().AddAsync(Arg.Any<ArticleEntity>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Create_Allows_Authenticated_Administrator()
    {
        var repository = Substitute.For<IArticleRepository>();
        var request = CreateRequest(CreateToken("Administrator", DateTime.UtcNow.AddMinutes(5)));

        var result = await new ArticleFunction(repository).CreateAsync(request);

        Assert.IsType<CreatedResult>(result);
        await repository.Received(1).AddAsync(
            Arg.Is<ArticleEntity>(article => article.Title == "News" && article.MarkdownContent == "Content"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Create_Preserves_Article_Seo_Fields()
    {
        var repository = Substitute.For<IArticleRepository>();
        var request = CreateRequest(CreateToken("Administrator", DateTime.UtcNow.AddMinutes(5)));
        request.Body = new MemoryStream(Encoding.UTF8.GetBytes(
            """{"title":"News","markdownContent":"Content","summary":"A summary","coverImageUrl":"https://heiwasemedia.blob.core.windows.net/public-media/news/cover.jpg"}"""));

        var result = await new ArticleFunction(repository).CreateAsync(request);

        var created = Assert.IsType<CreatedResult>(result);
        using var json = JsonDocument.Parse(JsonSerializer.Serialize(created.Value));
        Assert.Equal("A summary", json.RootElement.GetProperty("summary").GetString());
        Assert.Equal("https://heiwasemedia.blob.core.windows.net/public-media/news/cover.jpg",
            json.RootElement.GetProperty("coverImageUrl").GetString());
    }

    [Fact]
    public async Task Create_Rejects_An_Untrusted_Cover_Image()
    {
        var repository = Substitute.For<IArticleRepository>();
        var request = CreateRequest(CreateToken("Administrator", DateTime.UtcNow.AddMinutes(5)));
        request.Body = new MemoryStream(Encoding.UTF8.GetBytes(
            """{"title":"News","markdownContent":"Content","coverImageUrl":"https://example.com/image.jpg"}"""));

        var result = await new ArticleFunction(repository).CreateAsync(request);

        Assert.IsType<BadRequestObjectResult>(result);
        await repository.DidNotReceive().AddAsync(Arg.Any<ArticleEntity>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Create_Rejects_Cover_Urls_With_Query_Parameters()
    {
        var repository = Substitute.For<IArticleRepository>();
        var request = CreateRequest(CreateToken("Administrator", DateTime.UtcNow.AddMinutes(5)));
        request.Body = new MemoryStream(Encoding.UTF8.GetBytes(
            """{"title":"News","markdownContent":"Content","coverImageUrl":"https://heiwasemedia.blob.core.windows.net/public-media/image.jpg?token=example"}"""));

        Assert.IsType<BadRequestObjectResult>(await new ArticleFunction(repository).CreateAsync(request));
        await repository.DidNotReceive().AddAsync(Arg.Any<ArticleEntity>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Create_Uses_Server_Time_Instead_Of_Client_Modification_Time()
    {
        var repository = Substitute.For<IArticleRepository>();
        var request = CreateRequest(CreateToken("Administrator", DateTime.UtcNow.AddMinutes(5)));
        request.Body = new MemoryStream(Encoding.UTF8.GetBytes(
            """{"title":"News","markdownContent":"Content","updatedAt":"2000-01-01T00:00:00Z"}"""));
        var before = DateTime.UtcNow;

        var result = Assert.IsType<CreatedResult>(await new ArticleFunction(repository).CreateAsync(request));

        var article = Assert.IsType<ArticleDto>(result.Value);
        Assert.NotNull(article.UpdatedAt);
        Assert.InRange(article.UpdatedAt.Value, before, DateTime.UtcNow);
        Assert.Equal(DateTimeKind.Utc, article.UpdatedAt.Value.Kind);
    }

    [Fact]
    public async Task Update_Rejects_Missing_Administrator_Token()
    {
        var repository = Substitute.For<IArticleRepository>();
        Assert.IsType<UnauthorizedResult>(await new ArticleFunction(repository).UpdateAsync(CreateRequest(null), "article"));
        await repository.DidNotReceive().GetByIdAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AdminList_RequiresAdministratorAndIncludesDrafts()
    {
        var repository = Substitute.For<IArticleRepository>();
        repository.GetAllAsync(Arg.Any<CancellationToken>()).Returns([
            new ArticleEntity { Id = "draft", Title = "Draft", IsPublished = false, Version = "\"v1\"" }
        ]);
        var function = new ArticleFunction(repository);
        Assert.IsType<ForbidResult>(await function.GetAdminAsync(CreateRequest(CreateToken("Member", DateTime.UtcNow.AddMinutes(5)))));

        var result = Assert.IsType<OkObjectResult>(await function.GetAdminAsync(CreateRequest(CreateToken("Administrator", DateTime.UtcNow.AddMinutes(5)))));
        var article = Assert.Single(Assert.IsType<List<ArticleDto>>(result.Value));
        Assert.False(article.IsPublished);
        Assert.Equal("\"v1\"", article.Version);
    }

    [Fact]
    public async Task PublicArticleDoesNotExposeTheEditingVersion()
    {
        var repository = Substitute.For<IArticleRepository>();
        repository.GetByIdAsync("published", Arg.Any<CancellationToken>()).Returns(
            new ArticleEntity { Id = "published", Title = "Public", IsPublished = true, Version = "\"v1\"" });

        var result = Assert.IsType<OkObjectResult>(await new ArticleFunction(repository)
            .GetByIdAsync(CreateRequest(null), "published"));

        using var json = JsonDocument.Parse(JsonSerializer.Serialize(result.Value));
        Assert.False(json.RootElement.TryGetProperty("version", out _));
    }

    [Fact]
    public async Task Update_UsesStoredCreationTimeAndConditionalVersion()
    {
        var repository = Substitute.For<IArticleRepository>();
        var created = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        repository.GetByIdAsync("article", Arg.Any<CancellationToken>()).Returns(
            new ArticleEntity { Id = "article", CreatedAt = created, Version = "\"v1\"" });
        var request = CreateRequest(CreateToken("Administrator", DateTime.UtcNow.AddMinutes(5)));
        request.Body = new MemoryStream(Encoding.UTF8.GetBytes(
            """{"title":"Updated","markdownContent":"Text","summary":"Summary","isPublished":true,"version":"\"v1\"","createdAt":"2000-01-01T00:00:00Z","updatedAt":"2000-01-01T00:00:00Z"}"""));
        var before = DateTime.UtcNow;

        var result = await new ArticleFunction(repository).UpdateAsync(request, "article");

        Assert.IsType<NoContentResult>(result);
        await repository.Received(1).UpdateIfVersionAsync(
            Arg.Is<ArticleEntity>(article => article.Id == "article" && article.Title == "Updated"
                && article.Summary == "Summary" && article.IsPublished && article.CreatedAt == created
                && article.UpdatedAt >= before && article.Version == null),
            "\"v1\"", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Update_RejectsStaleVersionWithoutWriting()
    {
        var repository = Substitute.For<IArticleRepository>();
        repository.GetByIdAsync("article", Arg.Any<CancellationToken>()).Returns(
            new ArticleEntity { Id = "article", Version = "\"v2\"" });
        var request = CreateRequest(CreateToken("Administrator", DateTime.UtcNow.AddMinutes(5)));
        request.Body = new MemoryStream(Encoding.UTF8.GetBytes(
            """{"title":"Updated","markdownContent":"Text","version":"\"v1\""}"""));

        Assert.IsType<ConflictObjectResult>(await new ArticleFunction(repository).UpdateAsync(request, "article"));
        await repository.DidNotReceive().UpdateIfVersionAsync(Arg.Any<ArticleEntity>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Update_DoesNotChangeModificationTimeForUnchangedContent()
    {
        var repository = Substitute.For<IArticleRepository>();
        repository.GetByIdAsync("article", Arg.Any<CancellationToken>()).Returns(new ArticleEntity
        {
            Id = "article", Title = "Title", MarkdownContent = "Text", Version = "\"v1\""
        });
        var request = CreateRequest(CreateToken("Administrator", DateTime.UtcNow.AddMinutes(5)));
        request.Body = new MemoryStream(Encoding.UTF8.GetBytes(
            """{"title":"Title","markdownContent":"Text","version":"\"v1\""}"""));

        Assert.IsType<NoContentResult>(await new ArticleFunction(repository).UpdateAsync(request, "article"));
        await repository.DidNotReceive().UpdateIfVersionAsync(Arg.Any<ArticleEntity>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Update_ReturnsConflictWhenConcurrentWriteWins()
    {
        var repository = Substitute.For<IArticleRepository>();
        repository.GetByIdAsync("article", Arg.Any<CancellationToken>()).Returns(
            new ArticleEntity { Id = "article", Version = "\"v1\"" });
        repository.UpdateIfVersionAsync(Arg.Any<ArticleEntity>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new CosmosException("Precondition failed", HttpStatusCode.PreconditionFailed, 0, "test", 0));
        var request = CreateRequest(CreateToken("Administrator", DateTime.UtcNow.AddMinutes(5)));
        request.Body = new MemoryStream(Encoding.UTF8.GetBytes(
            """{"title":"Updated","markdownContent":"Text","version":"\"v1\""}"""));

        Assert.IsType<ConflictObjectResult>(await new ArticleFunction(repository).UpdateAsync(request, "article"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Administrator_Guard_Does_Not_Execute_Unauthorized_Action(bool authenticated)
    {
        var token = authenticated ? CreateToken("Member", DateTime.UtcNow.AddMinutes(5)) : null;
        var request = CreateRequest(token);
        var executed = false;

        var result = await AdministratorAuthorization.ExecuteAsync(request, () =>
        {
            executed = true;
            return Task.FromResult<IActionResult>(new OkResult());
        });

        if (authenticated)
        {
            Assert.IsType<ForbidResult>(result);
        }
        else
        {
            Assert.IsType<UnauthorizedResult>(result);
        }

        Assert.False(executed);
    }

    [Fact]
    public async Task Administrator_Guard_Returns_Protected_Action_Result()
    {
        var request = CreateRequest(CreateToken("Administrator", DateTime.UtcNow.AddMinutes(5)));
        var expected = new OkObjectResult("protected");

        var result = await AdministratorAuthorization.ExecuteAsync(
            request, () => Task.FromResult<IActionResult>(expected));

        Assert.Same(expected, result);
    }

    private static HttpRequest CreateRequest(string? token)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options =>
        {
            options.MapInboundClaims = false;
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidIssuer = Issuer,
                ValidAudience = Audience,
                IssuerSigningKey = SigningKey,
                ValidateIssuerSigningKey = true,
                ValidateIssuer = true,
                ValidateAudience = true,
                ValidateLifetime = true,
                ClockSkew = TimeSpan.Zero,
                RoleClaimType = "roles"
            };
        });

        var context = new DefaultHttpContext { RequestServices = services.BuildServiceProvider() };
        context.Request.ContentType = "application/json";
        context.Request.Body = new MemoryStream(JsonSerializer.SerializeToUtf8Bytes(
            new ArticleDto { Title = "News", MarkdownContent = "Content" }));
        if (token is not null)
        {
            context.Request.Headers.Authorization = $"Bearer {token}";
        }

        return context.Request;
    }

    private static string CreateToken(string role, DateTime expires)
    {
        var token = new JwtSecurityToken(
            Issuer,
            Audience,
            [new Claim("roles", role)],
            expires: expires,
            signingCredentials: new SigningCredentials(SigningKey, SecurityAlgorithms.HmacSha256));
        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
