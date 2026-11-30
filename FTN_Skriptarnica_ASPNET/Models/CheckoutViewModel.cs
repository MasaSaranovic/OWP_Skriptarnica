using System.ComponentModel.DataAnnotations;

namespace FTN_Skriptarnica_ASPNET.Models
{
    public class CheckoutViewModel
    {
        [Required, StringLength(120, MinimumLength = 2, ErrorMessage = "Unesite ime i prezime.")]
        [Display(Name = "Ime i prezime")]
        public string FullName { get; set; } = "";

        [Required, StringLength(200)]
        [Display(Name = "Ulica i broj")]
        public string AddressLine { get; set; } = "";

        [Required, StringLength(100)]
        [Display(Name = "Grad")]
        public string City { get; set; } = "";

        [Required, StringLength(20)]
        [Display(Name = "Poštanski broj")]
        public string PostalCode { get; set; } = "";

        [Required, StringLength(2, MinimumLength = 2)]
        [Display(Name = "Država (ISO kod, npr. RS)")]
        public string CountryCode { get; set; } = "RS";
    }
}
