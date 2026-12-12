// Services/Inventory/Inventory.API/Domain/InventoryItem.cs
//
// Inventory service ka apna model. Ek row = ek product ka stock.
//
// ProductId jaanbujh ke sirf ek plain Guid hai, Product entity ka reference
// nahi — Products monolith ke SamagraDb mein hai aur yeh service SamagraInventory
// own karti hai. Do database ke beech foreign key nahi ho sakta. Shipment.OrderId
// aur Payment.OrderId mein bhi yahi pattern hai.
//
// Monolith mein stock Product.Stock (ek int) hai, jo order place hote waqt
// transaction ke andar ghata diya jaata hai. Yahan woh do hisson mein bata hai:
// QuantityOnHand (godaam mein pada maal) aur QuantityReserved (bik chuka hai par
// bheja nahi) — isi liye yeh service alag hai.

namespace Inventory.API.Domain;

public class InventoryItem
{
    public Guid Id { get; set; } = Guid.NewGuid();

    // Monolith ke product ka id. FK nahi — dusre database mein hai.
    public Guid ProductId { get; set; }

    /// <summary>Warehouse ka code, insaan ke padhne ke liye. Unique.</summary>
    public string Sku { get; set; } = string.Empty;

    // private set — quantity sirf neeche ke methods se badalti hai, taaki koi
    // bhi code seedha negative stock ya reserved > on-hand na likh sake.
    // Payment.Status wala hi sabak.
    public int QuantityOnHand   { get; private set; }
    public int QuantityReserved { get; private set; }

    /// <summary>
    /// Bikne ke liye kitna bacha hai. Computed hai — column nahi
    /// (InventoryDbContext mein Ignore kiya hua).
    /// </summary>
    public int QuantityAvailable => QuantityOnHand - QuantityReserved;

    /// <summary>Is level par ya neeche aane par dobara order karna hai. 0 = alert band.</summary>
    public int ReorderLevel { get; set; }

    public bool IsLowStock => QuantityAvailable <= ReorderLevel;

    public DateTime  CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; private set; }

    /// <summary>
    /// SQL Server ka rowversion. Stock par do request ek saath aana aam baat hai
    /// (do buyer, ek hi aakhri piece) — iske bina dono apna padha hua total
    /// likhte hain aur ek update chup-chaap gayab ho jaata hai. Iske saath dusri
    /// SaveChanges DbUpdateConcurrencyException deti hai.
    /// </summary>
    public byte[]? RowVersion { get; private set; }

    // ── Stock ke moves ───────────────────────────────────────────────────────
    // Har move ek hi jagah se guzarta hai, isliye "quantity kabhi negative nahi"
    // aur "reserved kabhi on-hand se zyada nahi" dono yahin enforce hote hain.

    /// <summary>Maal aaya (purchase order, ya return wapas shelf par).</summary>
    public void Receive(int quantity, DateTime at)
    {
        Positive(quantity);

        QuantityOnHand += quantity;
        Touch(at);
    }

    /// <summary>
    /// Order place hua — maal rok diya, par bheja nahi. Available se zyada
    /// reserve nahi ho sakta.
    /// </summary>
    public void Reserve(int quantity, DateTime at)
    {
        Positive(quantity);

        if (quantity > QuantityAvailable)
            throw new InvalidOperationException(
                $"InventoryItem {Id}: {quantity} reserve nahi ho sakta, sirf {QuantityAvailable} available hai.");

        QuantityReserved += quantity;
        Touch(at);
    }

    /// <summary>Order cancel/expire hua — roka hua maal wapas available.</summary>
    public void ReleaseReservation(int quantity, DateTime at)
    {
        Positive(quantity);

        if (quantity > QuantityReserved)
            throw new InvalidOperationException(
                $"InventoryItem {Id}: {quantity} release nahi ho sakta, sirf {QuantityReserved} reserved hai.");

        QuantityReserved -= quantity;
        Touch(at);
    }

    /// <summary>
    /// Maal nikal gaya (shipment ban gayi). Reservation aur on-hand dono ghat
    /// jaate hain — isiliye yeh ReleaseReservation + ek alag "ghatao" nahi hai.
    /// </summary>
    public void Ship(int quantity, DateTime at)
    {
        Positive(quantity);

        if (quantity > QuantityReserved)
            throw new InvalidOperationException(
                $"InventoryItem {Id}: {quantity} ship nahi ho sakta, sirf {QuantityReserved} reserved hai.");

        QuantityReserved -= quantity;
        QuantityOnHand   -= quantity;
        Touch(at);
    }

    /// <summary>
    /// Stock count ke baad admin ki seedhi correction. Reserved se neeche nahi
    /// ja sakta — warna available negative ho jaata.
    /// </summary>
    public void AdjustOnHand(int newQuantityOnHand, DateTime at)
    {
        if (newQuantityOnHand < 0)
            throw new ArgumentOutOfRangeException(nameof(newQuantityOnHand), "Stock negative nahi ho sakta.");

        if (newQuantityOnHand < QuantityReserved)
            throw new InvalidOperationException(
                $"InventoryItem {Id}: on-hand {newQuantityOnHand} nahi ho sakta, {QuantityReserved} pehle se reserved hai.");

        QuantityOnHand = newQuantityOnHand;
        Touch(at);
    }

    private void Touch(DateTime at) => UpdatedAt = at;

    private static void Positive(int quantity)
    {
        if (quantity <= 0)
            throw new ArgumentOutOfRangeException(nameof(quantity), "Quantity 0 se zyada honi chahiye.");
    }
}
