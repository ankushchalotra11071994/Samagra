// BuildingBlocks/Samagra.Outbox/OutboxModelBuilderExtensions.cs
//
// Outbox table ka mapping. Har service apne DbContext ke OnModelCreating mein
// ek line likhti hai — modelBuilder.ApplyOutbox() — aur table uske apne
// database mein ban jaata hai. Yahi poora point hai: event aur business row
// ek hi database mein, isliye ek hi transaction mein commit hote hain.
//
// Mapping yahan hai, alag IEntityTypeConfiguration file mein nahi, kyunki
// ApplyConfigurationsFromAssembly sirf apni assembly scan karta hai — doosri
// assembly ki configuration khud se nahi milti.

using Microsoft.EntityFrameworkCore;

namespace Samagra.Outbox;

public static class OutboxModelBuilderExtensions
{
    public static ModelBuilder ApplyOutbox(this ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<OutboxMessage>(e =>
        {
            e.ToTable("OutboxMessages");

            // Id event ka EventId hai, isliye database se generate NAHI hota.
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever();

            e.Property(x => x.Type).IsRequired().HasMaxLength(200);
            e.Property(x => x.Payload).IsRequired();
            e.Property(x => x.LastError).HasMaxLength(2000);
            e.Property(x => x.LockedBy).HasMaxLength(100);

            // Publisher sirf pending rows dhoondhta hai, OccurredAtUtc ke order mein.
            // Filtered index isliye: processed rows (jo retention tak padi rehti hain)
            // index mein ghusti hi nahi, to claim query table ke size se nahi bigadti.
            e.HasIndex(x => x.OccurredAtUtc)
                .HasDatabaseName("IX_OutboxMessages_OccurredAtUtc_Pending")
                .HasFilter("[ProcessedAtUtc] IS NULL");
        });

        return modelBuilder;
    }
}
