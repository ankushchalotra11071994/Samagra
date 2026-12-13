// BuildingBlocks/Samagra.Outbox/OutboxOptions.cs
//
// RabbitMqOptions wala hi pattern: DataAnnotations + ValidateOnStart, taaki
// galat value startup par pakdi jaaye. Farq sirf itna ki yahan defaults hain —
// in numbers mein kuch secret ya environment-specific nahi hai, aur bina
// "Outbox" section ke bhi publisher theek chalna chahiye.

using System.ComponentModel.DataAnnotations;

namespace Samagra.Outbox;

public sealed class OutboxOptions
{
    public const string SectionName = "Outbox";

    /// <summary>Do poll ke beech ka gap. Chhota = kam latency, zyada DB queries.</summary>
    [Range(1, 300)] public int PollingIntervalSeconds { get; init; } = 2;

    /// <summary>Ek poll mein kitne message claim karne hain.</summary>
    [Range(1, 1000)] public int BatchSize { get; init; } = 20;

    /// <summary>
    /// Claim kitni der ka hai. Itna bada ho ki ek batch publish ho jaaye, aur itna
    /// chhota ki instance marne par message jaldi wapas uthaya jaa sake.
    /// </summary>
    [Range(5, 3600)] public int LeaseSeconds { get; init; } = 30;

    /// <summary>Itni failures ke baad message chhod diya jaata hai (CRITICAL log ke saath).</summary>
    [Range(1, 100)] public int MaxAttempts { get; init; } = 10;

    /// <summary>Publish ho chuke rows kitne din rakhne hain (audit/debug ke liye).</summary>
    [Range(1, 365)] public int RetentionDays { get; init; } = 7;
}
