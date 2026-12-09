using System.Text.Json;
using System.Net;

using Heiwase.App.Api.Mappers;
using Heiwase.App.Api.Services;
using Heiwase.App.Infrastructure.Interface;
using Heiwase.App.Shared.Models;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Cosmos;

namespace Heiwase.App.Api;

public sealed class ArticleFunction
{
    private readonly IArticleRepository _repository;

    public ArticleFunction(IArticleRepository repository)
    {
        ArgumentNullException.ThrowIfNull(repository);
        _repository = repository;
    }

    [Function("GetArticles")]
    public async Task<IActionResult> GetAllAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "articles")]
        HttpRequest req)
    {
        ArgumentNullException.ThrowIfNull(req);

        var articles = await _repository.GetPublishedAsync(req.HttpContext.RequestAborted).ConfigureAwait(false);

        return new OkObjectResult(articles.Select(ArticleMapper.ToDto).ToList());
    }

    [Function("GetArticleById")]
    public async Task<IActionResult> GetByIdAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "articles/{id}")]
        HttpRequest req,
        string id)
    {
        ArgumentNullException.ThrowIfNull(req);

        var article = await _repository.GetByIdAsync(id, req.HttpContext.RequestAborted).ConfigureAwait(false);

        return article is { IsPublished: true }
            ? new OkObjectResult(article.ToDto())
            : new NotFoundResult();
    }

    [Authorize(Roles = "Administrator")]
    [Function("CreateArticle")]
    public async Task<IActionResult> CreateAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "articles")]
        HttpRequest req)
    {
        ArgumentNullException.ThrowIfNull(req);

        return await AdministratorAuthorization.ExecuteAsync(req, async () =>
        {
            ArticleDto? dto;
            try
            {
                dto = await req.ReadFromJsonAsync<ArticleDto>(cancellationToken: req.HttpContext.RequestAborted).ConfigureAwait(false);
            }
            catch (JsonException)
            {
                return new BadRequestObjectResult("Invalid JSON body.");
            }

            if (dto is null || string.IsNullOrWhiteSpace(dto.Title) || string.IsNullOrWhiteSpace(dto.MarkdownContent))
            {
                return new BadRequestObjectResult("Title and markdownContent are required.");
            }

            if (!string.IsNullOrWhiteSpace(dto.CoverImageUrl) && !PublicMediaUrl.IsAllowedForMetadata(dto.CoverImageUrl))
            {
                return new BadRequestObjectResult("coverImageUrl must be a public media HTTPS URL.");
            }

            var entity = dto.ToEntity();
            entity.UpdatedAt = DateTime.UtcNow;
            await _repository.AddAsync(entity, req.HttpContext.RequestAborted).ConfigureAwait(false);

            return new CreatedResult($"/api/articles/{entity.Id}", entity.ToDto());
        }).ConfigureAwait(false);
    }

    [Authorize(Roles = "Administrator")]
    [Function("GetAdminArticles")]
    public Task<IActionResult> GetAdminAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "admin/articles")] HttpRequest req)
    {
        ArgumentNullException.ThrowIfNull(req);
        return AdministratorAuthorization.ExecuteAsync(req, async () =>
        {
            var articles = await _repository.GetAllAsync(req.HttpContext.RequestAborted).ConfigureAwait(false);
            return new OkObjectResult(articles.Select(ArticleMapper.ToAdminDto).ToList());
        });
    }

    [Authorize(Roles = "Administrator")]
    [Function("UpdateArticle")]
    public Task<IActionResult> UpdateAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "put", Route = "admin/articles/{id}")] HttpRequest req,
        string id)
    {
        ArgumentNullException.ThrowIfNull(req);
        return AdministratorAuthorization.ExecuteAsync(req, async () =>
        {
            ArticleDto? dto;
            try
            {
                dto = await req.ReadFromJsonAsync<ArticleDto>(cancellationToken: req.HttpContext.RequestAborted).ConfigureAwait(false);
            }
            catch (JsonException)
            {
                return new BadRequestObjectResult("Invalid JSON body.");
            }

            if (string.IsNullOrWhiteSpace(id) || dto is null || string.IsNullOrWhiteSpace(dto.Title)
                || string.IsNullOrWhiteSpace(dto.MarkdownContent) || string.IsNullOrWhiteSpace(dto.Version))
            {
                return new BadRequestObjectResult("Title, markdownContent and version are required.");
            }

            if (!string.IsNullOrWhiteSpace(dto.CoverImageUrl) && !PublicMediaUrl.IsAllowedForMetadata(dto.CoverImageUrl))
            {
                return new BadRequestObjectResult("coverImageUrl must be a public media HTTPS URL.");
            }

            var existing = await _repository.GetByIdAsync(id, req.HttpContext.RequestAborted).ConfigureAwait(false);
            if (existing is null)
            {
                return new NotFoundResult();
            }

            if (string.IsNullOrWhiteSpace(existing.Version)
                || !string.Equals(existing.Version, dto.Version, StringComparison.Ordinal))
            {
                return new ConflictObjectResult("The article has changed. Reload it before saving.");
            }

            if (string.Equals(existing.Title, dto.Title, StringComparison.Ordinal)
                && string.Equals(existing.MarkdownContent, dto.MarkdownContent, StringComparison.Ordinal)
                && string.Equals(existing.Summary, dto.Summary, StringComparison.Ordinal)
                && string.Equals(existing.CoverImageUrl, dto.CoverImageUrl, StringComparison.Ordinal)
                && existing.IsPublished == dto.IsPublished)
            {
                return new NoContentResult();
            }

            var entity = dto.ToEntity();
            entity.Id = existing.Id;
            entity.CreatedAt = existing.CreatedAt;
            entity.UpdatedAt = DateTime.UtcNow;
            try
            {
                await _repository.UpdateIfVersionAsync(entity, dto.Version, req.HttpContext.RequestAborted).ConfigureAwait(false);
            }
            catch (CosmosException ex) when (ex.StatusCode == HttpStatusCode.PreconditionFailed)
            {
                return new ConflictObjectResult("The article has changed. Reload it before saving.");
            }

            return new NoContentResult();
        });
    }
}
