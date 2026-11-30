using System.ComponentModel.DataAnnotations;

namespace FTN_Skriptarnica_ASPNET.Models
{
    public class Order
    {
        public int Id { get; set; }
        [Required, StringLength(450)] public string UserId { get; set; } = "";
        [Required, StringLength(30)] public string Status { get; set; } = "Pending";
        [StringLength(255)] public string? StripeSessionId { get; set; }
        [Required, StringLength(120)] public string FullName { get; set; } = "";
        [Required, StringLength(200)] public string AddressLine { get; set; } = "";
        [Required, StringLength(100)] public string City { get; set; } = "";
        [Required, StringLength(20)] public string PostalCode { get; set; } = "";
        [Required, StringLength(2)] public string CountryCode { get; set; } = "RS";
        public decimal Total { get; set; }
        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
        public List<OrderItem> Items { get; set; } = new();
    }

    public class OrderItem
    {
        public int Id { get; set; }
        public int OrderId { get; set; }
        public Order Order { get; set; } = null!;
        public int ProductId { get; set; }
        [Required, StringLength(200)] public string ProductName { get; set; } = "";
        public decimal UnitPrice { get; set; }
        public int Quantity { get; set; }
    }
}
