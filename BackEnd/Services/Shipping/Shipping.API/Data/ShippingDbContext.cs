// Services/Shipping/Shipping.API/Data/ShippingDbContext.cs
//
// Shipping apna database khud own karta hai (SamagraShipping), SamagraDb nahi.
// Isliye yahan Identity, Products ya Orders ka koi DbSet nahi hai.

using Microsoft.EntityFrameworkCore;
using Shipping.API.Domain;

namespace Shipping.API.Data;

public class ShippingDbContext(DbContextOptions<ShippingDbContext> options) : DbContext(options)
{
    public DbSet<Shipment>     Shipments     => Set<Shipment>();
    public DbSet<ShipmentItem> ShipmentItems => Set<ShipmentItem>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);

        b.Entity<Shipment>(e =>
        {
            e.HasKey(s => s.Id);

            // Ek order ka ek hi shipment. Event redeliver ho ya admin do baar
            // POST kare — database hi duplicate rok deta hai.
            e.HasIndex(s => s.OrderId).IsUnique();

            e.Property(s => s.BuyerId).IsRequired().HasMaxLength(450);   // Identity key ki length
            e.Property(s => s.BuyerName).IsRequired().HasMaxLength(200);
            e.Property(s => s.BuyerEmail).IsRequired().HasMaxLength(256);

            e.Property(s => s.Status).IsRequired().HasMaxLength(20);
            e.HasIndex(s => s.Status);

            e.Property(s => s.Carrier).HasMaxLength(100);
            e.Property(s => s.TrackingNumber).HasMaxLength(100);

            // Address ko alag table mein nahi, Shipments ke columns mein rakha hai.
            e.OwnsOne(s => s.Address, a =>
            {
                a.Property(p => p.Name).IsRequired().HasMaxLength(200).HasColumnName("ShipToName");
                a.Property(p => p.Line1).IsRequired().HasMaxLength(200).HasColumnName("ShipToLine1");
                a.Property(p => p.Line2).HasMaxLength(200).HasColumnName("ShipToLine2");
                a.Property(p => p.City).IsRequired().HasMaxLength(100).HasColumnName("ShipToCity");
                a.Property(p => p.State).IsRequired().HasMaxLength(100).HasColumnName("ShipToState");
                a.Property(p => p.PostalCode).IsRequired().HasMaxLength(20).HasColumnName("ShipToPostalCode");
                a.Property(p => p.Country).IsRequired().HasMaxLength(100).HasColumnName("ShipToCountry");
                a.Property(p => p.Phone).IsRequired().HasMaxLength(30).HasColumnName("ShipToPhone");
            });

            e.HasMany(s => s.Items)
             .WithOne(i => i.Shipment!)
             .HasForeignKey(i => i.ShipmentId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<ShipmentItem>(e =>
        {
            e.HasKey(i => i.Id);
            e.Property(i => i.ProductName).IsRequired().HasMaxLength(200);
        });
    }
}
