using FTN_Skriptarnica_ASPNET.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FTN_Skriptarnica_ASPNET.Controllers
{
    public class ProductsController : Controller
    {
        private readonly ApplicationDbContext _context;

        public ProductsController(ApplicationDbContext context) => _context = context;

        public async Task<IActionResult> Index()
        {
            var products = await _context.Products.AsNoTracking().OrderBy(p => p.Name).ToListAsync();
            return View(products);
        }

        public async Task<IActionResult> Details(int id)
        {
            var product = await _context.Products.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id);
            return product == null ? NotFound() : View(product);
        }
    }
}
