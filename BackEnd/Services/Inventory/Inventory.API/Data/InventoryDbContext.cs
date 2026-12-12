// Services/Inventory/Inventory.API/Data/InventoryDbContext.cs
//
// Inventory apna database khud own karta hai (SamagraInventory), SamagraDb nahi.
// Isliye yahan Identity, Products ya Orders ka koi DbSet nahi hai —
// ShippingDbContext aur PaymentDbContext wala hi niyam.

using Inventory.API.Domain;
using Microsoft.EntityFrameworkCore;

namespace Inventory.API.Data;

public class InventoryDbContext(DbContextOptions<InventoryDbContext> options) : DbContext(options)
{
    public DbSet<InventoryItem> InventoryItems => Set<InventoryItem>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);

        b.Entity<InventoryItem>(e =>
        {
            e.ToTable("InventoryItems");
            e.HasKey(i => i.Id);

            // Ek product ki ek hi stock row. Do row ban jaayein to "available"
            // ka koi ek jawab hi nahi rehta, isliye database hi rok deta hai.
            e.HasIndex(i => i.ProductId, "UX_InventoryItems_ProductId").IsUnique();

            e.Property(i => i.Sku).IsRequired().HasMaxLength(64);
            e.HasIndex(i => i.Sku, "UX_InventoryItems_Sku").IsUnique();

            e.Property(i => i.QuantityOnHand).IsRequired();
            e.Property(i => i.QuantityReserved).IsRequired();
            e.Property(i => i.ReorderLevel).IsRequired();

            // Lost update se bachne ke liye — Domain/InventoryItem.cs mein wajah likhi hai.
            e.Property(i => i.RowVersion).IsRowVersion();

            // Computed properties, column nahi.
            e.Ignore(i => i.QuantityAvailable);
            e.Ignore(i => i.IsLowStock);

            // "Kaunsa maal khatam hone wala hai" wala admin query.
            e.HasIndex(i => i.QuantityOnHand, "IX_InventoryItems_QuantityOnHand");
        });
    }
}
