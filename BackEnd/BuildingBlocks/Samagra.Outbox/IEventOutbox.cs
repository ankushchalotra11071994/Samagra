// BuildingBlocks/Samagra.Outbox/IEventOutbox.cs
//
// Business code isi ko dekhta hai. Jaanbujh ke sirf Add hai, SaveChanges nahi:
// outbox row ko usi SaveChanges/transaction mein jaana hai jisme business data
// jaa raha hai. Agar yeh interface khud save karta, to wahi dual write wapas aa
// jaata jisse bachna tha.
//
// Matlab call hamesha SaveChangesAsync se PEHLE hota hai:
//     _outbox.Add(new OrderPlaced(...));
//     await _db.SaveChangesAsync();

namespace Samagra.Outbox;

public interface IEventOutbox
{
    /// <summary>
    /// Event ko current DbContext mein add karta hai. Commit caller karta hai.
    /// </summary>
    void Add<T>(T @event) where T : class;
}
