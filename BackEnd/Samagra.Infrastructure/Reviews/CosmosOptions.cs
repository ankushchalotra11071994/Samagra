namespace Samagra.Infrastructure.Reviews;

/// <summary>
/// Cosmos DB settings. Endpoint/Key/DatabaseName Key Vault se aate hain
/// (Cosmos--Endpoint, Cosmos--Key, Cosmos--DatabaseName); ContainerName
/// secret nahi hai, woh appsettings mein rehta hai.
/// </summary>
public sealed class CosmosOptions
{
    public const string SectionName = "Cosmos";

    public string Endpoint      { get; set; } = string.Empty;
    public string Key           { get; set; } = string.Empty;
    public string DatabaseName  { get; set; } = "samagra";

    /// <summary>Reviews container. Partition key /productId.</summary>
    public string ReviewsContainer { get; set; } = "reviews";
}
