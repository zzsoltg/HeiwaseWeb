using Heiwase.App.Infrastructure.Configuration;
using Heiwase.App.Infrastructure.DataAccess;
using Heiwase.App.Infrastructure.Entities;
using Heiwase.App.Infrastructure.Interface;

using Microsoft.Extensions.Options;
using Microsoft.Azure.Cosmos;

namespace Heiwase.App.Infrastructure.Repository;

internal sealed class ArticleRepository : Repository<ArticleEntity>, IArticleRepository
{
    public ArticleRepository(ICosmosContainerProvider containerProvider, IOptions<CosmosDbOptions> options)
        : base(containerProvider, options.Value.ArticlesContainerName)
    {
    }

    public Task<IReadOnlyList<ArticleEntity>> GetPublishedAsync(CancellationToken cancellationToken = default)
        => QueryAsync(
            query => query.Where(article => article.IsPublished).OrderByDescending(article => article.CreatedAt),
            cancellationToken);

    public async Task UpdateIfVersionAsync(ArticleEntity entity, string expectedVersion, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentException.ThrowIfNullOrWhiteSpace(entity.Id);
        ArgumentException.ThrowIfNullOrWhiteSpace(expectedVersion);

        var container = await GetContainerAsync(cancellationToken).ConfigureAwait(false);
        await container.ReplaceItemAsync(entity, entity.Id, new PartitionKey(entity.Id),
            new ItemRequestOptions { IfMatchEtag = expectedVersion }, cancellationToken).ConfigureAwait(false);
    }
}
