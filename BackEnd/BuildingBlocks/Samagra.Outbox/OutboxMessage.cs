// BuildingBlocks/Samagra.Outbox/OutboxMessage.cs
//
// Ek pending event, business data ke saath hi commit hua.
//
// Id event ka apna EventId hai, naya Guid nahi: Samagra.Contracts ka har event
// EventId rakhta hai aur wahi idempotency key hai (dekho EventIdAccessor). Isse
// PK hi duplicate-publish ke khilaf pehli guard ban jaata hai — ek event do baar
// outbox mein daalne ki koshish SaveChanges par hi phat jaayegi.
//
// Lease wale do column (LockedUntilUtc / LockedBy) tab kaam aate hain jab ek se
// zyada instance chal rahe ho: claim karne wala instance row par apna naam aur
// ek expiry daal deta hai, baaki use chhod kar aage badh jaate hain. Lease expire
// ho gayi to row apne aap dobara claimable ho jaati hai, matlab instance mar
// jaane par bhi message phansa nahi rehta.

namespace Samagra.Outbox;

public sealed class OutboxMessage
{
    /// <summary>Event ka EventId — yahi primary key hai.</summary>
    public Guid Id { get; init; }

    /// <summary>Routing key, matlab event ka type name — e.g. "OrderPlaced".</summary>
    public string Type { get; init; } = "";

    /// <summary>Serialized event (JSON), waise hi bytes jaise seedha publish karne par jaate.</summary>
    public string Payload { get; init; } = "";

    /// <summary>Kab hua — publish order isi se tay hota hai.</summary>
    public DateTime OccurredAtUtc { get; init; }

    /// <summary>Broker ne kab le liya. null = abhi pending.</summary>
    public DateTime? ProcessedAtUtc { get; set; }

    /// <summary>Kitni baar publish try hua. MaxAttempts par rok di jaati hai.</summary>
    public int Attempts { get; set; }

    /// <summary>Pichhli failure ka message (2000 chars par truncate).</summary>
    public string? LastError { get; set; }

    /// <summary>Lease kab tak hai. Is waqt tak koi doosra instance ise nahi uthayega.</summary>
    public DateTime? LockedUntilUtc { get; set; }

    /// <summary>Kis instance ne claim kiya — sirf debugging ke liye.</summary>
    public string? LockedBy { get; set; }
}
