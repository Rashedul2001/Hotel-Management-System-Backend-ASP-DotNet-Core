using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Hotel_Management_System_Backend_dotNet.Common.Constants;
using Hotel_Management_System_Backend_dotNet.Data;
using Hotel_Management_System_Backend_dotNet.Entities;
using Hotel_Management_System_Backend_dotNet.Entities.Authorization;
using Hotel_Management_System_Backend_dotNet.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Hotel_Management_System_Backend_dotNet.Controllers;

[Route("api/[controller]")]
[ApiController]
public class FoodController(
    ApplicationDbContext context,
    UserManager<ApplicationUser> userManager,
    ISSLCommerzService sslCommerzService,
    IAuditService auditService,
    ILogger<FoodController> logger) : ControllerBase
{
    private readonly ApplicationDbContext _context = context;
    private readonly UserManager<ApplicationUser> _userManager = userManager;
    private readonly ISSLCommerzService _sslCommerzService = sslCommerzService;
    private readonly IAuditService _auditService = auditService;
    private readonly ILogger<FoodController> _logger = logger;

    // =========================================================
    // 1. GET MENU ITEMS
    // =========================================================
    [HttpGet]
    [AllowAnonymous]
    public async Task<IActionResult> GetFoodItems(
        [FromQuery] string? category,
        [FromQuery] string? subCategory,
        [FromQuery] string? search,
        [FromQuery] bool includeUnavailable = false,
        CancellationToken cancellationToken = default)
    {
        var query = _context.FoodItems.AsNoTracking().AsQueryable();

        if (!includeUnavailable)
        {
            query = query.Where(f => f.IsAvailable);
        }

        if (!string.IsNullOrWhiteSpace(category) && !category.Equals("All", StringComparison.OrdinalIgnoreCase))
        {
            query = query.Where(f => f.Category.ToLower() == category.Trim().ToLower());
        }

        if (!string.IsNullOrWhiteSpace(subCategory) && !subCategory.Equals("All", StringComparison.OrdinalIgnoreCase))
        {
            query = query.Where(f => f.SubCategory.ToLower() == subCategory.Trim().ToLower());
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(f => f.Name.ToLower().Contains(term) || f.Description.ToLower().Contains(term) || f.SubCategory.ToLower().Contains(term));
        }

        var items = await query
            .OrderBy(f => f.Category)
            .ThenBy(f => f.SubCategory)
            .ThenBy(f => f.Name)
            .ToListAsync(cancellationToken);

        return Ok(items);
    }

    // =========================================================
    // 2. GET SINGLE FOOD ITEM
    // =========================================================
    [HttpGet("{id:guid}")]
    [AllowAnonymous]
    public async Task<IActionResult> GetFoodItem(Guid id, CancellationToken cancellationToken)
    {
        var item = await _context.FoodItems.AsNoTracking().FirstOrDefaultAsync(f => f.Id == id, cancellationToken);
        if (item is null)
        {
            return NotFound(new { message = "Food item not found." });
        }
        return Ok(item);
    }

    // =========================================================
    // 3. CREATE FOOD ITEM (PMS)
    // =========================================================
    public sealed class FoodItemCreateUpdateDto
    {
        [Required]
        [MaxLength(150)]
        public string Name { get; set; } = string.Empty;

        [MaxLength(1000)]
        public string Description { get; set; } = string.Empty;

        [Required]
        [MaxLength(50)]
        public string Category { get; set; } = "Main Courses";

        [MaxLength(100)]
        public string SubCategory { get; set; } = string.Empty;

        [Range(0.01, 100000)]
        public decimal Price { get; set; }

        [MaxLength(500)]
        public string ImageUrl { get; set; } = string.Empty;

        public bool IsAvailable { get; set; } = true;
        public bool IsVegetarian { get; set; } = false;
        public bool IsSpicy { get; set; } = false;

        [Range(1, 180)]
        public int PreparationTimeMinutes { get; set; } = 20;
    }

    // =========================================================
    // 3.1 GET FOOD CATEGORIES & SUBCATEGORIES
    // =========================================================
    [HttpGet("categories")]
    [AllowAnonymous]
    public async Task<IActionResult> GetCategories(CancellationToken cancellationToken)
    {
        var dbItems = await _context.FoodItems
            .AsNoTracking()
            .Select(f => new { f.Category, f.SubCategory })
            .ToListAsync(cancellationToken);

        var defaultCategories = new List<object>
        {
            new {
                category = "Breakfast",
                subCategories = new[] { "Continental", "Bengali Classic", "Pancakes & Waffles", "Eggs & Omelettes", "Healthy Bowls" }
            },
            new {
                category = "Main Courses",
                subCategories = new[] { "Steaks & Grills", "Curries & Rice", "Seafood", "Pasta & Italian", "Biryani Specials" }
            },
            new {
                category = "Snacks",
                subCategories = new[] { "Finger Food", "Soups & Salads", "Sandwiches & Burgers", "Dim Sum" }
            },
            new {
                category = "Curd & Dairy",
                subCategories = new[] { "Traditional Sweet Curd / Mishti Doi", "Greek Yogurt Parfait", "Spiced Masala Raita", "Artisanal Cheese Platter", "Fresh Labneh Bowl" }
            },
            new {
                category = "Desserts",
                subCategories = new[] { "Cakes & Pastries", "Traditional Sweets", "Ice Cream & Sorbets", "Puddings" }
            },
            new {
                category = "Beverages",
                subCategories = new[] { "Fresh Juices & Smoothies", "Signature Mocktails", "Hot Teas & Coffees", "Soft Drinks & Mineral Water" }
            }
        };

        return Ok(defaultCategories);
    }

    [HttpPost]
    [Authorize(Policy = "RestaurantAccess")]
    public async Task<IActionResult> CreateFoodItem([FromBody] FoodItemCreateUpdateDto dto, CancellationToken cancellationToken)
    {
        var food = new FoodItem
        {
            Name = dto.Name.Trim(),
            Description = dto.Description.Trim(),
            Category = dto.Category.Trim(),
            SubCategory = dto.SubCategory?.Trim() ?? string.Empty,
            Price = dto.Price,
            ImageUrl = dto.ImageUrl.Trim(),
            IsAvailable = dto.IsAvailable,
            IsVegetarian = dto.IsVegetarian,
            IsSpicy = dto.IsSpicy,
            PreparationTimeMinutes = dto.PreparationTimeMinutes,
            CreatedAt = DateTime.UtcNow
        };

        _context.FoodItems.Add(food);
        await _context.SaveChangesAsync(cancellationToken);

        await _auditService.LogAsync(
            action: "CreateFoodItem",
            category: "FoodAndBeverage",
            entityName: "FoodItem",
            entityId: food.Id.ToString(),
            details: $"Created food item '{food.Name}' in category '{food.Category}' / '{food.SubCategory}' ({food.Price} BDT)"
        );

        return CreatedAtAction(nameof(GetFoodItem), new { id = food.Id }, food);
    }

    // =========================================================
    // 4. UPDATE FOOD ITEM (PMS)
    // =========================================================
    [HttpPut("{id:guid}")]
    [Authorize(Policy = "RestaurantAccess")]
    public async Task<IActionResult> UpdateFoodItem(Guid id, [FromBody] FoodItemCreateUpdateDto dto, CancellationToken cancellationToken)
    {
        var food = await _context.FoodItems.FirstOrDefaultAsync(f => f.Id == id, cancellationToken);
        if (food is null)
        {
            return NotFound(new { message = "Food item not found." });
        }

        food.Name = dto.Name.Trim();
        food.Description = dto.Description.Trim();
        food.Category = dto.Category.Trim();
        food.SubCategory = dto.SubCategory?.Trim() ?? string.Empty;
        food.Price = dto.Price;
        food.ImageUrl = dto.ImageUrl.Trim();
        food.IsAvailable = dto.IsAvailable;
        food.IsVegetarian = dto.IsVegetarian;
        food.IsSpicy = dto.IsSpicy;
        food.PreparationTimeMinutes = dto.PreparationTimeMinutes;
        food.UpdatedAt = DateTime.UtcNow;

        await _context.SaveChangesAsync(cancellationToken);

        await _auditService.LogAsync(
            action: "UpdateFoodItem",
            category: "FoodAndBeverage",
            entityName: "FoodItem",
            entityId: food.Id.ToString(),
            details: $"Updated food item '{food.Name}'"
        );

        return Ok(food);
    }

    // =========================================================
    // 5. DELETE FOOD ITEM (PMS)
    // =========================================================
    [HttpDelete("{id:guid}")]
    [Authorize(Policy = "RestaurantAccess")]
    public async Task<IActionResult> DeleteFoodItem(Guid id, CancellationToken cancellationToken)
    {
        var food = await _context.FoodItems.FirstOrDefaultAsync(f => f.Id == id, cancellationToken);
        if (food is null)
        {
            return NotFound(new { message = "Food item not found." });
        }

        _context.FoodItems.Remove(food);
        await _context.SaveChangesAsync(cancellationToken);

        await _auditService.LogAsync(
            action: "DeleteFoodItem",
            category: "FoodAndBeverage",
            entityName: "FoodItem",
            entityId: id.ToString(),
            details: $"Deleted food item '{food.Name}'"
        );

        return NoContent();
    }

    // =========================================================
    // 6. CHECK ACTIVE STAY IN HOTEL
    // =========================================================
    [HttpGet("active-stay")]
    [Authorize]
    public async Task<IActionResult> CheckActiveStay(CancellationToken cancellationToken)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user is null)
        {
            return Unauthorized();
        }

        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        var activeBooking = await _context.Bookings
            .AsNoTracking()
            .Include(b => b.Room)
            .Where(b => b.UserId == user.Id &&
                        (b.Status == BookingStatus.Confirmed || b.Status == BookingStatus.CheckedIn) &&
                        b.CheckInDate <= today && b.CheckOutDate >= today)
            .OrderByDescending(b => b.CheckInDate)
            .FirstOrDefaultAsync(cancellationToken);

        if (activeBooking is null)
        {
            return Ok(new
            {
                isInHotel = false
            });
        }

        return Ok(new
        {
            isInHotel = true,
            bookingId = activeBooking.Id,
            roomNumber = activeBooking.Room != null ? activeBooking.Room.RoomNumber.ToString() : "101",
            roomName = activeBooking.Room?.Name ?? "Executive Suite",
            checkIn = activeBooking.CheckInDate.ToString("yyyy-MM-dd"),
            checkOut = activeBooking.CheckOutDate.ToString("yyyy-MM-dd"),
            guestName = user.FullName
        });
    }

    // =========================================================
    // 7. PLACE FOOD / ROOM SERVICE ORDER
    // =========================================================
    public sealed class OrderFoodRequestDto
    {
        [Required]
        [MinLength(1, ErrorMessage = "Please select at least one item.")]
        public List<OrderFoodItemLineDto> Items { get; set; } = [];

        public string PaymentMethod { get; set; } = "RoomCharge"; // "RoomCharge" | "PayInRoom"

        public string? Notes { get; set; }
    }

    public sealed class OrderFoodItemLineDto
    {
        [Required]
        public Guid FoodId { get; set; }

        [Range(1, 20)]
        public int Quantity { get; set; } = 1;

        public string? SpecialInstructions { get; set; }
    }

    [HttpPost("order")]
    [Authorize]
    public async Task<IActionResult> PlaceOrder([FromBody] OrderFoodRequestDto request, CancellationToken cancellationToken)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user is null)
        {
            return Unauthorized();
        }

        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        // Find active in-house stay
        var activeBooking = await _context.Bookings
            .Include(b => b.Room)
            .Where(b => b.UserId == user.Id &&
                        (b.Status == BookingStatus.Confirmed || b.Status == BookingStatus.CheckedIn) &&
                        b.CheckInDate <= today && b.CheckOutDate >= today)
            .OrderByDescending(b => b.CheckInDate)
            .FirstOrDefaultAsync(cancellationToken);

        if (activeBooking is null)
        {
            return BadRequest(new { message = "In-room food ordering is exclusively available for guests currently checked in to Hotel Velora." });
        }

        var foodIds = request.Items.Select(i => i.FoodId).Distinct().ToList();
        var foods = await _context.FoodItems
            .Where(f => foodIds.Contains(f.Id))
            .ToDictionaryAsync(f => f.Id, cancellationToken);

        if (foods.Count == 0)
        {
            return BadRequest(new { message = "Selected food items were not found." });
        }

        decimal total = 0m;
        var summaryLines = new List<string>();

        foreach (var item in request.Items)
        {
            if (foods.TryGetValue(item.FoodId, out var f))
            {
                var linePrice = f.Price * item.Quantity;
                total += linePrice;
                var lineDesc = $"{item.Quantity}x {f.Name}";
                if (!string.IsNullOrWhiteSpace(item.SpecialInstructions))
                {
                    lineDesc += $" ({item.SpecialInstructions.Trim()})";
                }
                summaryLines.Add(lineDesc);
            }
        }

        var roomNum = activeBooking.Room != null ? activeBooking.Room.RoomNumber.ToString() : "101";
        var destination = $"Room {roomNum}";
        var summary = string.Join(", ", summaryLines);
        if (!string.IsNullOrWhiteSpace(request.Notes))
        {
            summary += $" [Notes: {request.Notes.Trim()}]";
        }

        var orderNumber = $"ORD-{Random.Shared.Next(1000, 9999)}";
        var paymentMethod = request.PaymentMethod == "PayInRoom" ? "Cash" : "RoomCharge";
        var paymentStatus = request.PaymentMethod == "PayInRoom" ? "PendingPayment" : "RoomCharge";

        var order = new RoomServiceOrder
        {
            OrderNumber = orderNumber,
            BookingId = activeBooking.Id,
            Destination = destination,
            ItemsSummary = summary.Length > 500 ? summary[..497] + "..." : summary,
            TotalAmount = total,
            Status = "Pending",
            PaymentStatus = paymentStatus,
            PaymentMethod = paymentMethod,
            OrderCategory = "InRoomDining",
            OrderTime = DateTime.UtcNow
        };

        _context.RoomServiceOrders.Add(order);
        await _context.SaveChangesAsync(cancellationToken);

        await _auditService.LogAsync(
            action: "PlaceInRoomFoodOrder",
            category: "RoomService",
            entityName: "RoomServiceOrder",
            entityId: order.Id.ToString(),
            details: $"Guest placed food order #{orderNumber} for {destination} ({total} BDT, {paymentStatus})"
        );

        return Ok(new
        {
            orderId = order.Id,
            orderNumber = order.OrderNumber,
            destination = order.Destination,
            itemsSummary = order.ItemsSummary,
            totalAmount = order.TotalAmount,
            status = order.Status,
            paymentStatus = order.PaymentStatus,
            paymentMethod = order.PaymentMethod,
            orderCategory = order.OrderCategory,
            orderTime = order.OrderTime,
            message = $"Order placed successfully! Delivery to {destination} in approx 25-30 minutes."
        });
    }

    // =========================================================
    // 8. GET ORDERS LIST (Guest & PMS)
    // =========================================================
    [HttpGet("orders")]
    [Authorize]
    public async Task<IActionResult> GetOrders(
        [FromQuery] string? status,
        [FromQuery] string? category,
        CancellationToken cancellationToken)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user is null)
        {
            return Unauthorized();
        }

        var isStaffOrAdmin = User.IsInRole(Roles.Admin) ||
                             User.IsInRole(Roles.SuperAdmin) ||
                             User.IsInRole(Roles.Restaurant) ||
                             User.IsInRole(Roles.HotelService) ||
                             User.IsInRole(Roles.FrontDesk) ||
                             User.IsInRole(Roles.Staff);

        var query = _context.RoomServiceOrders
            .AsNoTracking()
            .Include(o => o.Booking)
            .AsQueryable();

        if (!isStaffOrAdmin)
        {
            query = query.Where(o => o.Booking != null && o.Booking.UserId == user.Id);
        }

        if (!string.IsNullOrWhiteSpace(status) && !status.Equals("all", StringComparison.OrdinalIgnoreCase))
        {
            query = query.Where(o => o.Status.ToLower() == status.Trim().ToLower());
        }

        if (!string.IsNullOrWhiteSpace(category) && !category.Equals("all", StringComparison.OrdinalIgnoreCase))
        {
            query = query.Where(o => o.OrderCategory.ToLower() == category.Trim().ToLower());
        }

        var orders = await query
            .OrderByDescending(o => o.OrderTime)
            .Take(150)
            .Select(o => new
            {
                o.Id,
                o.OrderNumber,
                o.BookingId,
                o.Destination,
                o.ItemsSummary,
                o.TotalAmount,
                o.Status,
                o.PaymentStatus,
                o.PaymentMethod,
                o.OrderCategory,
                o.OrderTime,
                o.DeliveredAt,
                GuestName = o.Booking != null ? o.Booking.GuestName : "Guest"
            })
            .ToListAsync(cancellationToken);

        return Ok(orders);
    }

    // =========================================================
    // 8.1 MANUAL ORDER CREATION (PMS)
    // =========================================================
    public sealed class ManualOrderRequestDto
    {
        [Required]
        [MaxLength(100)]
        public string Destination { get; set; } = "Room 101";

        [Required]
        [MaxLength(500)]
        public string ItemsSummary { get; set; } = string.Empty;

        [Range(1, 1000000)]
        public decimal TotalAmount { get; set; }

        public string PaymentMethod { get; set; } = "RoomCharge"; // "RoomCharge" | "Cash" | "Card" | "SSLCommerz"

        public string OrderCategory { get; set; } = "InRoomDining"; // "InRoomDining" | "Restaurant" | "Snacks & Refreshment" | "Beverages & Bar" | "VIP Amenities"

        public string Status { get; set; } = "Pending"; // "Pending" | "InPreparation" | "Delivered"

        public string? PaymentStatus { get; set; } // "RoomCharge" | "PendingPayment" | "Paid"

        public Guid? BookingId { get; set; }

        public string? GuestName { get; set; }
    }

    [HttpPost("orders/create-manual")]
    [Authorize(Policy = "StaffAccess")]
    public async Task<IActionResult> CreateManualOrder([FromBody] ManualOrderRequestDto dto, CancellationToken cancellationToken)
    {
        var orderNumber = $"ORD-{Random.Shared.Next(1000, 9999)}";
        var isDelivered = dto.Status.Equals("Delivered", StringComparison.OrdinalIgnoreCase);

        var paymentStatus = dto.PaymentStatus;
        if (string.IsNullOrWhiteSpace(paymentStatus))
        {
            if (isDelivered && (dto.PaymentMethod.Equals("Cash", StringComparison.OrdinalIgnoreCase) || dto.PaymentMethod.Equals("Card", StringComparison.OrdinalIgnoreCase)))
            {
                paymentStatus = "Paid";
            }
            else
            {
                paymentStatus = dto.PaymentMethod.Equals("RoomCharge", StringComparison.OrdinalIgnoreCase) ? "RoomCharge" : "PendingPayment";
            }
        }

        var order = new RoomServiceOrder
        {
            OrderNumber = orderNumber,
            BookingId = dto.BookingId,
            Destination = dto.Destination.Trim(),
            ItemsSummary = dto.ItemsSummary.Trim(),
            TotalAmount = dto.TotalAmount,
            Status = dto.Status.Trim(),
            PaymentStatus = paymentStatus,
            PaymentMethod = dto.PaymentMethod.Trim(),
            OrderCategory = string.IsNullOrWhiteSpace(dto.OrderCategory) ? "InRoomDining" : dto.OrderCategory.Trim(),
            OrderTime = DateTime.UtcNow,
            DeliveredAt = isDelivered ? DateTime.UtcNow : null
        };

        _context.RoomServiceOrders.Add(order);
        await _context.SaveChangesAsync(cancellationToken);

        await _auditService.LogAsync(
            action: "CreateManualOrder",
            category: "RoomService",
            entityName: "RoomServiceOrder",
            entityId: order.Id.ToString(),
            details: $"Staff created order #{orderNumber} for {order.Destination} ({order.TotalAmount} BDT, {order.PaymentMethod}, {order.PaymentStatus})"
        );

        return Ok(order);
    }

    // =========================================================
    // 8.2 UPDATE FULL ORDER (PMS)
    // =========================================================
    [HttpPut("orders/{id:guid}")]
    [Authorize(Policy = "StaffAccess")]
    public async Task<IActionResult> UpdateOrder(Guid id, [FromBody] ManualOrderRequestDto dto, CancellationToken cancellationToken)
    {
        var order = await _context.RoomServiceOrders.FirstOrDefaultAsync(o => o.Id == id, cancellationToken);
        if (order is null)
        {
            return NotFound(new { message = "Order not found." });
        }

        order.Destination = dto.Destination.Trim();
        order.ItemsSummary = dto.ItemsSummary.Trim();
        order.TotalAmount = dto.TotalAmount;
        order.Status = dto.Status.Trim();
        order.PaymentMethod = dto.PaymentMethod.Trim();
        if (!string.IsNullOrWhiteSpace(dto.OrderCategory))
        {
            order.OrderCategory = dto.OrderCategory.Trim();
        }

        if (!string.IsNullOrWhiteSpace(dto.PaymentStatus))
        {
            order.PaymentStatus = dto.PaymentStatus.Trim();
        }

        if (order.Status.Equals("Delivered", StringComparison.OrdinalIgnoreCase))
        {
            order.DeliveredAt ??= DateTime.UtcNow;
            if (order.PaymentMethod.Equals("Cash", StringComparison.OrdinalIgnoreCase) ||
                order.PaymentMethod.Equals("Card", StringComparison.OrdinalIgnoreCase) ||
                order.PaymentStatus == "PendingPayment")
            {
                order.PaymentStatus = "Paid";
            }
        }

        if (dto.BookingId.HasValue)
        {
            order.BookingId = dto.BookingId.Value;
        }

        await _context.SaveChangesAsync(cancellationToken);

        await _auditService.LogAsync(
            action: "UpdateOrder",
            category: "RoomService",
            entityName: "RoomServiceOrder",
            entityId: order.Id.ToString(),
            details: $"Staff updated order #{order.OrderNumber} ({order.Status}, {order.PaymentStatus})"
        );

        return Ok(order);
    }

    // =========================================================
    // 8.3 DELETE ORDER (PMS)
    // =========================================================
    [HttpDelete("orders/{id:guid}")]
    [Authorize(Policy = "StaffAccess")]
    public async Task<IActionResult> DeleteOrder(Guid id, CancellationToken cancellationToken)
    {
        var order = await _context.RoomServiceOrders.FirstOrDefaultAsync(o => o.Id == id, cancellationToken);
        if (order is null)
        {
            return NotFound(new { message = "Order not found." });
        }

        _context.RoomServiceOrders.Remove(order);
        await _context.SaveChangesAsync(cancellationToken);

        await _auditService.LogAsync(
            action: "DeleteOrder",
            category: "RoomService",
            entityName: "RoomServiceOrder",
            entityId: id.ToString(),
            details: $"Staff deleted order #{order.OrderNumber}"
        );

        return NoContent();
    }

    // =========================================================
    // 9. UPDATE ORDER STATUS (PMS)
    // =========================================================
    public sealed class UpdateOrderStatusDto
    {
        [Required]
        public string Status { get; set; } = "InPreparation"; // "Pending" | "InPreparation" | "Delivered" | "Cancelled"

        public string? PaymentStatus { get; set; } // "Paid" | "RoomCharge" | "PendingPayment"
    }

    [HttpPut("orders/{id:guid}/status")]
    [Authorize(Policy = "StaffAccess")]
    public async Task<IActionResult> UpdateOrderStatus(Guid id, [FromBody] UpdateOrderStatusDto dto, CancellationToken cancellationToken)
    {
        var order = await _context.RoomServiceOrders.FirstOrDefaultAsync(o => o.Id == id, cancellationToken);
        if (order is null)
        {
            return NotFound(new { message = "Order not found." });
        }

        order.Status = dto.Status.Trim();
        if (!string.IsNullOrWhiteSpace(dto.PaymentStatus))
        {
            order.PaymentStatus = dto.PaymentStatus.Trim();
        }

        if (order.Status.Equals("Delivered", StringComparison.OrdinalIgnoreCase))
        {
            order.DeliveredAt = DateTime.UtcNow;
            if (order.PaymentMethod.Equals("Cash", StringComparison.OrdinalIgnoreCase) ||
                order.PaymentMethod.Equals("Card", StringComparison.OrdinalIgnoreCase) ||
                order.PaymentStatus == "PendingPayment")
            {
                order.PaymentStatus = "Paid";
            }
        }

        await _context.SaveChangesAsync(cancellationToken);

        await _auditService.LogAsync(
            action: "UpdateOrderStatus",
            category: "RoomService",
            entityName: "RoomServiceOrder",
            entityId: order.Id.ToString(),
            details: $"Order #{order.OrderNumber} status updated to '{order.Status}' ({order.PaymentStatus})"
        );

        return Ok(order);
    }

    // =========================================================
    // 10. GUEST PAYABLE SPENDINGS & SSLCOMMERZ SETTLEMENT
    // =========================================================
    [HttpGet("user-spendings")]
    [Authorize]
    public async Task<IActionResult> GetUserSpendings(CancellationToken cancellationToken)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user is null)
        {
            return Unauthorized();
        }

        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        // Find recent or active bookings for this user
        var userBookings = await _context.Bookings
            .AsNoTracking()
            .Include(b => b.Room)
            .Where(b => b.UserId == user.Id && b.Status != BookingStatus.Cancelled)
            .OrderByDescending(b => b.CheckInDate)
            .Take(10)
            .ToListAsync(cancellationToken);

        var activeBooking = userBookings.FirstOrDefault(b =>
            (b.Status == BookingStatus.Confirmed || b.Status == BookingStatus.CheckedIn) &&
            b.CheckInDate <= today && b.CheckOutDate >= today) ?? userBookings.FirstOrDefault();

        var bookingIds = userBookings.Select(b => b.Id).ToList();

        var ordersQuery = _context.RoomServiceOrders
            .AsNoTracking()
            .Where(o => o.BookingId != null && bookingIds.Contains(o.BookingId.Value));

        var allOrders = await ordersQuery
            .OrderByDescending(o => o.OrderTime)
            .Select(o => new
            {
                o.Id,
                o.OrderNumber,
                o.BookingId,
                o.Destination,
                o.ItemsSummary,
                o.TotalAmount,
                o.Status,
                o.PaymentStatus,
                o.PaymentMethod,
                o.OrderCategory,
                o.OrderTime,
                o.DeliveredAt
            })
            .ToListAsync(cancellationToken);

        var unpaidOrders = allOrders.Where(o => o.PaymentStatus != "Paid" && o.Status != "Cancelled").ToList();
        var paidOrders = allOrders.Where(o => o.PaymentStatus == "Paid").ToList();

        var totalUnpaid = unpaidOrders.Sum(o => o.TotalAmount);
        var totalPaid = paidOrders.Sum(o => o.TotalAmount);

        return Ok(new
        {
            hasActiveStay = activeBooking != null,
            roomNumber = activeBooking?.Room?.RoomNumber.ToString() ?? "",
            roomName = activeBooking?.Room?.Name ?? "",
            activeBookingId = activeBooking?.Id,
            totalUnpaid,
            totalPaid,
            unpaidCount = unpaidOrders.Count,
            unpaidOrders,
            paidOrders
        });
    }

    public sealed class PaySpendingsRequestDto
    {
        public string? Category { get; set; }
    }

    [HttpPost("user-spendings/pay")]
    [Authorize]
    public async Task<IActionResult> PayUserSpendings(
        [FromBody] PaySpendingsRequestDto? request,
        [FromQuery] string? category,
        CancellationToken cancellationToken)
    {
        var targetCat = !string.IsNullOrWhiteSpace(request?.Category) ? request.Category.Trim() : category?.Trim();

        var user = await _userManager.GetUserAsync(User);
        if (user is null)
        {
            return Unauthorized();
        }

        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        var activeBooking = await _context.Bookings
            .Include(b => b.Room)
            .Where(b => b.UserId == user.Id && b.Status != BookingStatus.Cancelled)
            .OrderByDescending(b => b.CheckInDate)
            .FirstOrDefaultAsync(cancellationToken);

        if (activeBooking is null)
        {
            return BadRequest(new { message = "No active booking found for spendings settlement." });
        }

        var unpaidQuery = _context.RoomServiceOrders
            .Where(o => o.BookingId == activeBooking.Id && o.PaymentStatus != "Paid" && o.Status != "Cancelled");

        if (!string.IsNullOrWhiteSpace(targetCat) && !targetCat.Equals("All", StringComparison.OrdinalIgnoreCase))
        {
            unpaidQuery = unpaidQuery.Where(o => o.OrderCategory.ToLower() == targetCat.ToLower());
        }

        var unpaidOrders = await unpaidQuery.ToListAsync(cancellationToken);

        if (unpaidOrders.Count == 0)
        {
            return BadRequest(new { message = $"You currently have no unpaid room service spendings{(string.IsNullOrWhiteSpace(targetCat) || targetCat == "All" ? "" : $" in category '{targetCat}'")}." });
        }

        var totalAmount = unpaidOrders.Sum(o => o.TotalAmount);
        var catCode = string.IsNullOrWhiteSpace(targetCat) || targetCat.Equals("All", StringComparison.OrdinalIgnoreCase)
            ? "ALL"
            : targetCat.Replace(" ", "");

        var tranId = $"SPEND_{activeBooking.Id}_{catCode}_{Guid.NewGuid():N}";

        var productName = catCode == "ALL"
            ? $"Hotel Velora - All In-Room Dining ({unpaidOrders.Count} orders)"
            : $"Hotel Velora - {targetCat} ({unpaidOrders.Count} orders)";

        var sslResponse = await _sslCommerzService.InitiateCustomPaymentAsync(
            tranId: tranId,
            amount: totalAmount,
            productName: productName,
            customerName: user.FullName,
            customerEmail: user.Email ?? "guest@velorahotels.com",
            customerPhone: user.PhoneNumber ?? "01700000000",
            customValA: activeBooking.Id.ToString(),
            customValB: catCode,
            cancellationToken: cancellationToken
        );

        if (!string.Equals(sslResponse.Status, "SUCCESS", StringComparison.OrdinalIgnoreCase) ||
            string.IsNullOrWhiteSpace(sslResponse.GatewayPageURL))
        {
            return StatusCode(502, new
            {
                message = "Unable to initialize SSLCommerz gateway. Please try again or pay at check-out.",
                reason = sslResponse.FailedReason
            });
        }

        return Ok(new
        {
            gatewayPageUrl = sslResponse.GatewayPageURL,
            tranId,
            totalAmount,
            category = targetCat ?? "All"
        });
    }

    [HttpPost("orders/{id:guid}/pay")]
    [Authorize]
    public async Task<IActionResult> PaySingleOrder(Guid id, CancellationToken cancellationToken)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user is null)
        {
            return Unauthorized();
        }

        var order = await _context.RoomServiceOrders
            .Include(o => o.Booking)
            .FirstOrDefaultAsync(o => o.Id == id, cancellationToken);

        if (order is null)
        {
            return NotFound(new { message = "Order not found." });
        }

        if (order.PaymentStatus == "Paid")
        {
            return BadRequest(new { message = "This order has already been paid." });
        }

        var tranId = $"ORDER_{order.Id}";

        var sslResponse = await _sslCommerzService.InitiateCustomPaymentAsync(
            tranId: tranId,
            amount: order.TotalAmount,
            productName: $"Hotel Velora - Food Order #{order.OrderNumber}",
            customerName: user.FullName,
            customerEmail: user.Email ?? "guest@velorahotels.com",
            customerPhone: user.PhoneNumber ?? "01700000000",
            customValA: order.Id.ToString(),
            customValB: user.Id,
            cancellationToken: cancellationToken
        );

        if (!string.Equals(sslResponse.Status, "SUCCESS", StringComparison.OrdinalIgnoreCase) ||
            string.IsNullOrWhiteSpace(sslResponse.GatewayPageURL))
        {
            return StatusCode(502, new
            {
                message = "Unable to initialize SSLCommerz gateway.",
                reason = sslResponse.FailedReason
            });
        }

        return Ok(new
        {
            gatewayPageUrl = sslResponse.GatewayPageURL,
            tranId,
            totalAmount = order.TotalAmount
        });
    }
}
