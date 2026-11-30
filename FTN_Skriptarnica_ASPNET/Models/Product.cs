using System.ComponentModel.DataAnnotations;

namespace FTN_Skriptarnica_ASPNET.Models
{
    public class Product
    {
        public int Id { get; set; }
        [Required, StringLength(200)] public string Name { get; set; } = "";
        [Required, StringLength(100)] public string Category { get; set; } = "";
        [Range(typeof(decimal), "0.01", "999999.99")] public decimal Price { get; set; }
        [Required, StringLength(2000)] public string Description { get; set; } = "";
        [Range(0, 1000000)] public int StockQuantity { get; set; }
    }
}
