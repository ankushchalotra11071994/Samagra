// Services/Payment/Payment.API/Data/PaymentDbContext.cs
//
// Payment apna database khud own karta hai (SamagraPayments), SamagraDb nahi.
// Isliye yahan Identity, Products ya Orders ka koi DbSet nahi hai — ShippingDbContext
// wala hi niyam.
//
// Note: "Payment" is both this project's root namespace and the entity's name, so
// a bare `Payment` here would bind to the namespace (CS0118). `Domain.Payment`
// resolves through the enclosing Payment.API namespace and needs no alias.

using Microsoft.EntityFrameworkCore;

namespace Payment.API.Data;

public class PaymentDbContext(DbContextOptions<PaymentDbContext> options) : DbContext(options)
{
    public DbSet<Domain.Payment> Payments => Set<Domain.Payment>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);

        b.Entity<Domain.Payment>(e =>
        {
            e.ToTable("Payments");
            e.HasKey(p => p.Id);

            // Monolith ke PaymentConfiguration se copy — precision aur lambai same.
            e.Property(p => p.Amount).HasPrecision(18, 2);
            e.Property(p => p.Status).IsRequired().HasMaxLength(20);
            e.Property(p => p.PaymentMethod).IsRequired().HasMaxLength(20);
            e.Property(p => p.CardLast4).HasMaxLength(4).IsFixedLength();

            // Is service ke apne columns.
            e.Property(p => p.BuyerId).IsRequired().HasMaxLength(450);   // Identity key ki length
            e.Property(p => p.Currency).IsRequired().HasMaxLength(3);
            e.Property(p => p.ProviderReference).HasMaxLength(200);
            e.Property(p => p.FailureReason).HasMaxLength(500);

            // Lookup ke liye — "is order ki payments" wala query.
            e.HasIndex(p => p.OrderId, "IX_Payments_OrderId");

            // Ek order par ek hi SUCCESS payment. Pehle ye check controller ke
            // step 4 mein tha (duplicate payment check); ab database khud rokta
            // hai, to do parallel POST bhi do charge nahi bana sakte. Filter
            // lagaya hai taaki FAILED ke baad retry allowed rahe.
            e.HasIndex(p => p.OrderId, "UX_Payments_OrderId_Success")
             .IsUnique()
             .HasFilter($"[Status] = '{Domain.PaymentStatuses.Success}'");

            e.HasIndex(p => p.BuyerId, "IX_Payments_BuyerId");
            e.HasIndex(p => p.Status, "IX_Payments_Status");
        });
    }
}
