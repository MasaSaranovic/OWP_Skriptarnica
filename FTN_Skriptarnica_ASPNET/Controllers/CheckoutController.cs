using System.Security.Claims;
using System.Data;
using System.Text.Json;
using FTN_Skriptarnica_ASPNET.Data;
using FTN_Skriptarnica_ASPNET.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Stripe;
using Stripe.Checkout;

namespace FTN_Skriptarnica_ASPNET.Controllers
{
    [Authorize]
    public class CheckoutController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly IConfiguration _configuration;

        public CheckoutController(ApplicationDbContext context, IConfiguration configuration)
        {
            _context = context;
            _configuration = configuration;
        }

        private List<CartItem> GetCart() =>
            JsonSerializer.Deserialize<List<CartItem>>(HttpContext.Session.GetString("Cart") ?? "[]") ?? new();

        [HttpGet]
        public IActionResult Index()
        {
            var cart = GetCart();
            if (cart.Count == 0) return RedirectToAction("Index", "Cart");
            return View(new CheckoutViewModel());
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Index(CheckoutViewModel model)
        {
            var cart = GetCart();
            if (cart.Count == 0) return RedirectToAction("Index", "Cart");
            if (!ModelState.IsValid) return View(model);

            var secretKey = _configuration["Stripe:SecretKey"];
            if (string.IsNullOrWhiteSpace(secretKey))
            {
                ModelState.AddModelError(string.Empty, "Plaćanje još nije podešeno. Administrator treba da unese Stripe test ključ.");
                return View(model);
            }

            var productIds = cart.Select(i => i.ProductId).Distinct().ToList();
            var products = await _context.Products.Where(p => productIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id);
            if (cart.Any(i => i.Quantity < 1 || !products.ContainsKey(i.ProductId) || products[i.ProductId].StockQuantity < i.Quantity))
            {
                TempData["Error"] = "Neki proizvodi više nisu dostupni u traženoj količini. Proverite korpu.";
                return RedirectToAction("Index", "Cart");
            }

            var order = new Order
            {
                UserId = User.FindFirstValue(ClaimTypes.NameIdentifier)!,
                Status = "Pending",
                FullName = model.FullName.Trim(),
                AddressLine = model.AddressLine.Trim(),
                City = model.City.Trim(),
                PostalCode = model.PostalCode.Trim(),
                CountryCode = model.CountryCode.Trim().ToUpperInvariant(),
                Items = cart.Select(i =>
                {
                    var product = products[i.ProductId];
                    return new OrderItem { ProductId = product.Id, ProductName = product.Name, UnitPrice = product.Price, Quantity = i.Quantity };
                }).ToList()
            };
            order.Total = order.Items.Sum(i => i.UnitPrice * i.Quantity);
            _context.Orders.Add(order);
            await _context.SaveChangesAsync();

            try
            {
                var lineItems = order.Items.Select(i => new SessionLineItemOptions
                {
                    Quantity = i.Quantity,
                    PriceData = new SessionLineItemPriceDataOptions
                    {
                        Currency = "rsd",
                        UnitAmount = decimal.ToInt64(decimal.Round(i.UnitPrice * 100m, 0)),
                        ProductData = new SessionLineItemPriceDataProductDataOptions { Name = i.ProductName }
                    }
                }).ToList();

                var options = new SessionCreateOptions
                {
                    Mode = "payment",
                    PaymentMethodTypes = new List<string> { "card" },
                    LineItems = lineItems,
                    ClientReferenceId = order.Id.ToString(),
                    SuccessUrl = Url.Action(nameof(Success), "Checkout", new { orderId = order.Id }, Request.Scheme) + "&session_id={CHECKOUT_SESSION_ID}",
                    CancelUrl = Url.Action(nameof(Cancel), "Checkout", new { orderId = order.Id }, Request.Scheme),
                    Metadata = new Dictionary<string, string> { ["orderId"] = order.Id.ToString() },
                    CustomerEmail = User.FindFirstValue(ClaimTypes.Email)
                };
                var session = await new SessionService(new StripeClient(secretKey)).CreateAsync(options);
                order.StripeSessionId = session.Id;
                await _context.SaveChangesAsync();
                return Redirect(session.Url);
            }
            catch (StripeException)
            {
                _context.Orders.Remove(order);
                await _context.SaveChangesAsync();
                ModelState.AddModelError(string.Empty, "Stripe nije uspeo da pokrene plaćanje. Proverite Stripe podešavanja i pokušajte ponovo.");
                return View(model);
            }
        }

        [HttpGet]
        public async Task<IActionResult> Success(int orderId, string? session_id)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var order = await _context.Orders.AsNoTracking().FirstOrDefaultAsync(o => o.Id == orderId && o.UserId == userId);
            if (order == null || string.IsNullOrEmpty(session_id) || order.StripeSessionId != session_id) return NotFound();
            if (order.Status == "Paid") HttpContext.Session.Remove("Cart");
            return View(order);
        }

        [HttpGet]
        public async Task<IActionResult> Cancel(int orderId)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var order = await _context.Orders.AsNoTracking().FirstOrDefaultAsync(o => o.Id == orderId && o.UserId == userId);
            if (order == null) return NotFound();
            return View(order);
        }

        // Stripe Dashboard webhook endpoint: /Checkout/Webhook
        [AllowAnonymous, HttpPost, IgnoreAntiforgeryToken]
        public async Task<IActionResult> Webhook()
        {
            var webhookSecret = _configuration["Stripe:WebhookSecret"];
            if (string.IsNullOrWhiteSpace(webhookSecret)) return StatusCode(503);

            using var reader = new StreamReader(HttpContext.Request.Body);
            var json = await reader.ReadToEndAsync();
            Event stripeEvent;
            try
            {
                stripeEvent = EventUtility.ConstructEvent(json, Request.Headers["Stripe-Signature"], webhookSecret);
            }
            catch (StripeException)
            {
                return BadRequest();
            }

            if (stripeEvent.Type == "checkout.session.completed" && stripeEvent.Data.Object is Session session && session.PaymentStatus == "paid"
                && session.Metadata != null && session.Metadata.TryGetValue("orderId", out var rawOrderId) && int.TryParse(rawOrderId, out var orderId))
            {
                await using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable);
                var order = await _context.Orders.Include(o => o.Items).FirstOrDefaultAsync(o => o.Id == orderId);
                if (order != null && order.Status != "Paid" && order.StripeSessionId == session.Id)
                {
                    var expectedAmount = decimal.ToInt64(decimal.Round(order.Total * 100m, 0));
                    if (session.Mode != "payment" || !string.Equals(session.Currency, "rsd", StringComparison.OrdinalIgnoreCase)
                        || session.AmountTotal != expectedAmount || session.ClientReferenceId != order.Id.ToString())
                    {
                        return BadRequest();
                    }

                    var ids = order.Items.Select(i => i.ProductId).Distinct().ToList();
                    var stock = await _context.Products.Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id);
                    if (order.Items.All(i => stock.TryGetValue(i.ProductId, out var p) && p.StockQuantity >= i.Quantity))
                    {
                        foreach (var item in order.Items) stock[item.ProductId].StockQuantity -= item.Quantity;
                        order.Status = "Paid";
                        await _context.SaveChangesAsync();
                    }
                    else
                    {
                        order.Status = "StockIssue";
                        await _context.SaveChangesAsync();
                    }
                }
                await transaction.CommitAsync();
            }
            return Ok();
        }
    }
}
