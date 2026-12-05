using System.Net;
using Microsoft.Azure.Cosmos;
using Microsoft.Extensions.Options;
using Newtonsoft.Json;
using Samagra.Application.Interfaces;
using Samagra.Domain.Entities;

namespace Samagra.Infrastructure.Reviews;

/// <summary>
/// IProductReviewRepository ka Cosmos DB implementation.
///
/// Domain entity aur stored document alag hain jaanbujh ke: Cosmos ko JSON
/// mein "id" (lowercase) chahiye, aur partition key path "/productId" hai —
/// to JSON ke naam exact hone zaroori hain. Domain entity ko Cosmos ke naam
/// ke hisaab se mod-na galat hota, isliye mapping yahan hoti hai.
/// </summary>
public sealed class ProductReviewRepository : IProductReviewRepository
{
    private readonly Container _container;

    public ProductReviewRepository(CosmosClient client, IOptions<CosmosOptions> options)
    {
        var o = options.Value;
        _container = client.GetContainer(o.DatabaseName, o.ReviewsContainer);
    }

    public async Task<IReadOnlyList<ProductReview>> ListAsync(
        Guid? productId = null,
        string? status = null,
        int limit = 50,
        CancellationToken ct = default)
    {
        // Clamp: admin UI se koi limit=100000 bhej de to ek query poora
        // free-tier RU budget kha sakti hai.
        limit = Math.Clamp(limit, 1, 200);

        var sql = "SELECT * FROM c WHERE 1 = 1";
        if (productId is not null) sql += " AND c.productId = @productId";
        if (status is not null)    sql += " AND c.status = @status";
        sql += " ORDER BY c.createdAt DESC OFFSET 0 LIMIT @limit";

        var query = new QueryDefinition(sql).WithParameter("@limit", limit);
        if (productId is not null) query.WithParameter("@productId", productId.Value.ToString());
        if (status is not null)    query.WithParameter("@status", status);

        var requestOptions = new QueryRequestOptions { MaxItemCount = limit };

        // productId pata hai to query ek partition tak simit — bahut sasta.
        // Warna cross-partition fan-out, jo admin list ke liye hi theek hai.
        if (productId is not null)
            requestOptions.PartitionKey = new PartitionKey(productId.Value.ToString());

        var results = new List<ProductReview>();
        using var iterator = _container.GetItemQueryIterator<ReviewDocument>(query, requestOptions: requestOptions);

        while (iterator.HasMoreResults && results.Count < limit)
        {
            foreach (var doc in await iterator.ReadNextAsync(ct))
                results.Add(doc.ToDomain());
        }

        return results;
    }

    public async Task<ProductReview?> GetAsync(Guid id, Guid productId, CancellationToken ct = default)
    {
        try
        {
            var response = await _container.ReadItemAsync<ReviewDocument>(
                id.ToString(),
                new PartitionKey(productId.ToString()),
                cancellationToken: ct);

            return response.Resource.ToDomain();
        }
        catch (CosmosException e) when (e.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    public async Task<ProductReview> CreateAsync(ProductReview review, CancellationToken ct = default)
    {
        var response = await _container.CreateItemAsync(
            ReviewDocument.FromDomain(review),
            new PartitionKey(review.ProductId.ToString()),
            cancellationToken: ct);

        return response.Resource.ToDomain();
    }

    public async Task<ProductReview?> ReplaceAsync(ProductReview review, CancellationToken ct = default)
    {
        try
        {
            var response = await _container.ReplaceItemAsync(
                ReviewDocument.FromDomain(review),
                review.Id.ToString(),
                new PartitionKey(review.ProductId.ToString()),
                cancellationToken: ct);

            return response.Resource.ToDomain();
        }
        catch (CosmosException e) when (e.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    public async Task<bool> DeleteAsync(Guid id, Guid productId, CancellationToken ct = default)
    {
        try
        {
            await _container.DeleteItemAsync<ReviewDocument>(
                id.ToString(),
                new PartitionKey(productId.ToString()),
                cancellationToken: ct);

            return true;
        }
        catch (CosmosException e) when (e.StatusCode == HttpStatusCode.NotFound)
        {
            return false;
        }
    }

    public async Task<(int Count, double AverageRating)> GetRatingSummaryAsync(
        Guid productId,
        CancellationToken ct = default)
    {
        // Aggregate Cosmos ke andar hota hai — saare documents client pe
        // laakar count/average karna RU aur memory dono barbaad karta.
        // Sirf PUBLISHED gine jaate hain: pending/hidden public rating
        // ko hila nahi sakte.
        // Aggregates ko object literal ke andar nahi rakh sakte - Cosmos
        // "Compositions of aggregates and other expressions are not allowed"
        // deta hai. Flat SELECT with aliases chalta hai.
        var query = new QueryDefinition(
                "SELECT COUNT(1) AS reviewCount, AVG(c.rating) AS averageRating " +
                "FROM c WHERE c.productId = @productId AND c.status = @status")
            .WithParameter("@productId", productId.ToString())
            .WithParameter("@status", ReviewStatuses.Published);

        using var iterator = _container.GetItemQueryIterator<RatingSummaryDocument>(
            query,
            requestOptions: new QueryRequestOptions
            {
                PartitionKey = new PartitionKey(productId.ToString())
            });

        if (!iterator.HasMoreResults) return (0, 0);

        var page = await iterator.ReadNextAsync(ct);
        var row = page.FirstOrDefault();

        // Koi published review nahi -> AVG null deta hai, count 0
        return (row?.Count ?? 0, Math.Round(row?.Average ?? 0, 2));
    }

    // ── Stored document shapes ───────────────────────────────────────────
    // JSON ke naam yahan fix hote hain. "id" Cosmos ka required field hai
    // aur "productId" partition key path se exactly match karna chahiye.

    private sealed class ReviewDocument
    {
        [JsonProperty("id")]         public string Id         { get; set; } = string.Empty;
        [JsonProperty("productId")]  public string ProductId  { get; set; } = string.Empty;
        [JsonProperty("userId")]     public string UserId     { get; set; } = string.Empty;
        [JsonProperty("userName")]   public string UserName   { get; set; } = string.Empty;
        [JsonProperty("rating")]     public int    Rating     { get; set; }
        [JsonProperty("title")]      public string Title      { get; set; } = string.Empty;
        [JsonProperty("body")]       public string Body       { get; set; } = string.Empty;
        [JsonProperty("status")]     public string Status     { get; set; } = string.Empty;
        [JsonProperty("adminReply")] public string? AdminReply { get; set; }
        [JsonProperty("createdAt")]  public DateTime CreatedAt { get; set; }
        [JsonProperty("updatedAt")]  public DateTime? UpdatedAt { get; set; }

        public static ReviewDocument FromDomain(ProductReview r) => new()
        {
            Id         = r.Id.ToString(),
            ProductId  = r.ProductId.ToString(),
            UserId     = r.UserId,
            UserName   = r.UserName,
            Rating     = r.Rating,
            Title      = r.Title,
            Body       = r.Body,
            Status     = r.Status,
            AdminReply = r.AdminReply,
            CreatedAt  = r.CreatedAt,
            UpdatedAt  = r.UpdatedAt
        };

        public ProductReview ToDomain() => new()
        {
            Id         = Guid.TryParse(Id, out var id) ? id : Guid.Empty,
            ProductId  = Guid.TryParse(ProductId, out var pid) ? pid : Guid.Empty,
            UserId     = UserId,
            UserName   = UserName,
            Rating     = Rating,
            Title      = Title,
            Body       = Body,
            Status     = Status,
            AdminReply = AdminReply,
            CreatedAt  = CreatedAt,
            UpdatedAt  = UpdatedAt
        };
    }

    private sealed class RatingSummaryDocument
    {
        [JsonProperty("reviewCount")]   public int Count { get; set; }
        [JsonProperty("averageRating")] public double? Average { get; set; }
    }
}
