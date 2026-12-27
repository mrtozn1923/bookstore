namespace Bookstore.Data.Entities;

public class SupplierPrice
{
    public int Id { get; set; }
    public string Isbn { get; set; } = null!;
    public string Title { get; set; } = null!;
    public decimal Cost { get; set; }
    public DateTime ValidFrom { get; private set; }
    public DateTime ValidTo { get; private set; }
}
