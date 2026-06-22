using System.Security.Claims;
using BanCaPheNuocGiaiKhat.Data;
using BanCaPheNuocGiaiKhat.Helpers;
using BanCaPheNuocGiaiKhat.Models;
using BanCaPheNuocGiaiKhat.Models.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BanCaPheNuocGiaiKhat.Controllers;

public class GioHangController : Controller
{
    private readonly AppDbContext _db;

    public GioHangController(AppDbContext db)
    {
        _db = db;
    }

    private int? GetUserId()
    {
        var claim = User.FindFirstValue(ClaimTypes.NameIdentifier);
        return claim != null ? int.Parse(claim) : null;
    }

    // GET /GioHang
    public async Task<IActionResult> Index()
    {
        var userId = GetUserId();
        List<GioHangItemViewModel> items;

        if (userId.HasValue)
        {
            items = await _db.CartItems
                .Where(c => c.UserId == userId.Value)
                .Include(c => c.Product)
                .Select(c => new GioHangItemViewModel
                {
                    CartItemId   = c.CartItemId,
                    ProductId    = c.ProductId,
                    ProductName  = c.Product != null ? c.Product.Name : "(Sản phẩm không còn)",
                    ThumbnailUrl = c.Product != null ? c.Product.ThumbnailUrl : null,
                    UnitPrice    = c.Product != null ? (c.Product.PromotionPrice ?? c.Product.BasePrice) : 0,
                    Quantity     = c.Quantity,
                    StockQty     = c.Product != null ? c.Product.StockQty : 0
                })
                .ToListAsync();
        }
        else
        {
            var sessionItems = SessionCartHelper.GetCart(HttpContext.Session);
            if (sessionItems.Any())
            {
                var productIds = sessionItems.Select(s => s.ProductId).ToList();
                var products = await _db.Products
                    .Where(p => productIds.Contains(p.ProductId))
                    .ToDictionaryAsync(p => p.ProductId);

                items = sessionItems
                    .Where(s => products.ContainsKey(s.ProductId))
                    .Select(s =>
                    {
                        var p = products[s.ProductId];
                        return new GioHangItemViewModel
                        {
                            // Dùng ProductId làm CartItemId cho session cart
                            CartItemId   = s.ProductId,
                            ProductId    = s.ProductId,
                            ProductName  = p.Name,
                            ThumbnailUrl = p.ThumbnailUrl,
                            UnitPrice    = p.PromotionPrice ?? p.BasePrice,
                            Quantity     = s.Quantity,
                            StockQty     = p.StockQty
                        };
                    })
                    .ToList();
            }
            else
            {
                items = new();
            }
        }

        return View(new GioHangViewModel { Items = items });
    }

    // POST /GioHang/Them
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Them(ThemVaoGioHangInput input)
    {
        if (!ModelState.IsValid)
        {
            TempData["Error"] = "Thông tin không hợp lệ.";
            return RedirectToAction("Detail", "SanPham", new { id = input.ProductId });
        }

        var product = await _db.Products.FindAsync(input.ProductId);
        if (product == null || product.Status != "active")
        {
            TempData["Error"] = "Sản phẩm không tồn tại.";
            return RedirectToAction("Index", "SanPham");
        }

        if (input.Quantity > product.StockQty)
        {
            TempData["Error"] = $"Chỉ còn {product.StockQty} sản phẩm trong kho.";
            return RedirectToAction("Detail", "SanPham", new { slug = product.Slug });
        }

        var userId = GetUserId();

        if (userId.HasValue)
        {
            var existing = await _db.CartItems
                .FirstOrDefaultAsync(c => c.UserId == userId.Value && c.ProductId == input.ProductId);

            var now = DateTime.UtcNow;
            if (existing != null)
            {
                var newQty = existing.Quantity + input.Quantity;
                if (newQty > product.StockQty)
                {
                    TempData["Error"] = $"Tổng số lượng vượt tồn kho (còn {product.StockQty}).";
                    return RedirectToAction("Detail", "SanPham", new { slug = product.Slug });
                }
                existing.Quantity  = newQty;
                existing.UpdatedAt = now;
            }
            else
            {
                _db.CartItems.Add(new CartItem
                {
                    UserId    = userId.Value,
                    ProductId = input.ProductId,
                    Quantity  = input.Quantity,
                    CreatedAt = now,
                    UpdatedAt = now
                });
            }
            await _db.SaveChangesAsync();
        }
        else
        {
            var cart = SessionCartHelper.GetCart(HttpContext.Session);
            var existing = cart.FirstOrDefault(c => c.ProductId == input.ProductId);
            if (existing != null)
            {
                var newQty = existing.Quantity + input.Quantity;
                if (newQty > product.StockQty)
                {
                    TempData["Error"] = $"Tổng số lượng vượt tồn kho (còn {product.StockQty}).";
                    return RedirectToAction("Detail", "SanPham", new { slug = product.Slug });
                }
                existing.Quantity = newQty;
            }
            else
            {
                cart.Add(new SessionCartItem { ProductId = input.ProductId, Quantity = input.Quantity });
            }
            SessionCartHelper.SaveCart(HttpContext.Session, cart);
        }

        TempData["Success"] = $"Đã thêm «{product.Name}» vào giỏ hàng.";
        return RedirectToAction(nameof(Index));
    }

    // POST /GioHang/CapNhat
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CapNhat(CapNhatGioHangInput input)
    {
        var userId = GetUserId();

        if (userId.HasValue)
        {
            var item = await _db.CartItems
                .Include(c => c.Product)
                .FirstOrDefaultAsync(c => c.CartItemId == input.CartItemId && c.UserId == userId.Value);

            if (item == null) return NotFound();

            if (item.Product != null && input.Quantity > item.Product.StockQty)
            {
                TempData["Error"] = $"Chỉ còn {item.Product.StockQty} sản phẩm trong kho.";
                return RedirectToAction(nameof(Index));
            }

            item.Quantity  = input.Quantity;
            item.UpdatedAt = DateTime.UtcNow;
            await _db.SaveChangesAsync();
        }
        else
        {
            // Với session cart, CartItemId chính là ProductId
            var cart = SessionCartHelper.GetCart(HttpContext.Session);
            var item = cart.FirstOrDefault(c => c.ProductId == input.CartItemId);
            if (item == null) return NotFound();

            var product = await _db.Products.FindAsync(input.CartItemId);
            if (product != null && input.Quantity > product.StockQty)
            {
                TempData["Error"] = $"Chỉ còn {product.StockQty} sản phẩm trong kho.";
                return RedirectToAction(nameof(Index));
            }

            item.Quantity = input.Quantity;
            SessionCartHelper.SaveCart(HttpContext.Session, cart);
        }

        TempData["Success"] = "Đã cập nhật số lượng.";
        return RedirectToAction(nameof(Index));
    }

    // POST /GioHang/Xoa
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Xoa(int cartItemId)
    {
        var userId = GetUserId();

        if (userId.HasValue)
        {
            var item = await _db.CartItems
                .FirstOrDefaultAsync(c => c.CartItemId == cartItemId && c.UserId == userId.Value);

            if (item != null)
            {
                _db.CartItems.Remove(item);
                await _db.SaveChangesAsync();
                TempData["Success"] = "Đã xóa sản phẩm khỏi giỏ hàng.";
            }
        }
        else
        {
            // Với session cart, cartItemId chính là ProductId
            var cart = SessionCartHelper.GetCart(HttpContext.Session);
            var item = cart.FirstOrDefault(c => c.ProductId == cartItemId);
            if (item != null)
            {
                cart.Remove(item);
                SessionCartHelper.SaveCart(HttpContext.Session, cart);
                TempData["Success"] = "Đã xóa sản phẩm khỏi giỏ hàng.";
            }
        }

        return RedirectToAction(nameof(Index));
    }
}
