using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Hotel_Management_System_Backend_dotNet.Common.Constants;
using Hotel_Management_System_Backend_dotNet.Common.Time;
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
    IPmsAccessService pmsAccessService,
    INotificationDispatcher notificationDispatcher,
    IHotelSettingsService hotelSettingsService,
    ILogger<FoodController> logger) : ControllerBase
{
    private readonly ApplicationDbContext _context = context;
    private readonly UserManager<ApplicationUser> _userManager = userManager;
    private readonly ISSLCommerzService _sslCommerzService = sslCommerzService;
    private readonly IAuditService _auditService = auditService;
    private readonly IPmsAccessService _pmsAccessService = pmsAccessService;
    private readonly INotificationDispatcher _notificationDispatcher = notificationDispatcher;
    private readonly IHotelSettingsService _hotelSettingsService = hotelSettingsService;
    private readonly ILogger<FoodController> _logger = logger;

    private async Task<(bool Allowed, PmsCallerContext? Caller)> EnsureRestaurantAccessAsync(CancellationToken ct)
    {
        var caller = await _pmsAccessService.GetCallerContextAsync(User, ct);
        if (caller is null) return (false, null);
        if (caller.IsAdmin || caller.IsRestaurantManager) return (true, caller);
        if (caller.IsStaff && caller.CanAccessDepartmentScope("Restaurant")) return (true, caller);
        return (false, caller);
    }

    private async Task EnsurePaidRoomServiceFinanceTransactionAsync(RoomServiceOrder order, string? userId, CancellationToken ct)
    {
        if (!string.Equals(order.PaymentStatus, "Paid", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(order.PaymentMethod, "RoomCharge", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var refId = order.Id.ToString();
        var exists = await _context.FinanceTransactions.AnyAsync(
            t => t.ReferenceType == "RoomServiceOrder" && t.ReferenceId == refId, ct);
        if (!exists && order.TotalAmount > 0m)
        {
            _context.FinanceTransactions.Add(new FinanceTransaction
            {
                Type = "Income",
                Category = "RoomService",
                Title = $"Room Service #{order.OrderNumber} — {order.Destination}",
                Description = order.ItemsSummary,
                Amount = order.TotalAmount,
                PaymentMethod = string.IsNullOrWhiteSpace(order.PaymentMethod) ? "Cash" : order.PaymentMethod,
                ReferenceType = "RoomServiceOrder",
                ReferenceId = refId,
                RecordedByUserId = userId,
                TransactionDate = DateTime.UtcNow
            });
        }
    }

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
    // 0. RESTAURANT & F&B DASHBOARD OVERVIEW (PMS)
    // =========================================================
    [HttpGet("dashboard")]
    [Authorize(Roles = $"{Roles.SuperAdmin},{Roles.Admin},{Roles.RestaurantManager},{Roles.Staff}")]
    public async Task<IActionResult> GetDashboard(CancellationToken cancellationToken)
    {
        var (allowed, _) = await EnsureRestaurantAccessAsync(cancellationToken);
        if (!allowed) return Forbid();

        var orders = await _context.RoomServiceOrders
            .AsNoTracking()
            .Include(o => o.Booking)
            .OrderByDescending(o => o.OrderTime)
            .ToListAsync(cancellationToken);

        var foods = await _context.FoodItems
            .AsNoTracking()
            .ToListAsync(cancellationToken);

        var staffMembers = await _context.StaffMembers
            .AsNoTracking()
            .Include(s => s.Department)
            .Where(s => s.Department != null &&
                        (s.Department.ScopeKey == DepartmentScopes.Restaurant ||
                         s.Department.Name.Contains("Restaurant") ||
                         s.Department.Name.Contains("Food") ||
                         s.Department.Name.Contains("Kitchen") ||
                         s.Department.Name.Contains("Beverage")) &&
                        s.Status == "Active")
            .OrderBy(s => s.FirstName)
            .ToListAsync(cancellationToken);

        var restaurantTasks = await _context.StaffTasks
            .AsNoTracking()
            .Where(t => t.Category == "Restaurant" || t.LinkedEntityType == "RoomServiceOrder")
            .ToListAsync(cancellationToken);

        var todayBd = BdTimeHelper.NowBd().Date;
        var nonCancelledOrders = orders.Where(o => !string.Equals(o.Status, "Cancelled", StringComparison.OrdinalIgnoreCase)).ToList();
        var todayOrdersList = nonCancelledOrders.Where(o => BdTimeHelper.ToBdTime(o.OrderTime).Date == todayBd).ToList();

        var totalOrders = orders.Count;
        var pendingOrders = orders.Count(o => string.Equals(o.Status, "Pending", StringComparison.OrdinalIgnoreCase));
        var inPreparationOrders = orders.Count(o => string.Equals(o.Status, "InPreparation", StringComparison.OrdinalIgnoreCase));
        var deliveredOrders = orders.Count(o => string.Equals(o.Status, "Delivered", StringComparison.OrdinalIgnoreCase));
        var cancelledOrders = orders.Count(o => string.Equals(o.Status, "Cancelled", StringComparison.OrdinalIgnoreCase));
        var todayOrders = todayOrdersList.Count;
        var todayRevenue = todayOrdersList.Sum(o => o.TotalAmount);
        var totalRevenue = nonCancelledOrders.Sum(o => o.TotalAmount);
        var directPaidRevenue = nonCancelledOrders
            .Where(o => string.Equals(o.PaymentStatus, "Paid", StringComparison.OrdinalIgnoreCase))
            .Sum(o => o.TotalAmount);
        var roomChargeRevenue = nonCancelledOrders
            .Where(o => string.Equals(o.PaymentMethod, "RoomCharge", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(o.PaymentStatus, "RoomCharge", StringComparison.OrdinalIgnoreCase))
            .Sum(o => o.TotalAmount);

        var totalMenuItems = foods.Count;
        var availableMenuItems = foods.Count(f => f.IsAvailable);
        var unavailableMenuItems = totalMenuItems - availableMenuItems;
        var vegMenuItems = foods.Count(f => f.IsVegetarian);
        var spicyMenuItems = foods.Count(f => f.IsSpicy);
        var averagePrepMinutes = foods.Count > 0 ? Math.Round(foods.Average(f => f.PreparationTimeMinutes), 1) : 0;

        var orderCategories = nonCancelledOrders
            .GroupBy(o => string.IsNullOrWhiteSpace(o.OrderCategory) ? "InRoomDining" : o.OrderCategory)
            .Select(g => new
            {
                Category = g.Key,
                Count = g.Count(),
                Revenue = g.Sum(x => x.TotalAmount)
            })
            .OrderByDescending(x => x.Revenue)
            .ToList();

        var menuCategories = foods
            .GroupBy(f => string.IsNullOrWhiteSpace(f.Category) ? "General" : f.Category)
            .Select(g => new
            {
                Category = g.Key,
                TotalItems = g.Count(),
                AvailableItems = g.Count(f => f.IsAvailable),
                AvgPrice = Math.Round(g.Average(f => f.Price), 0)
            })
            .OrderByDescending(x => x.TotalItems)
            .ToList();

        var staffWorkload = staffMembers.Select(s =>
        {
            var assigned = restaurantTasks.Where(t => !string.IsNullOrWhiteSpace(s.UserId) && t.AssignedToUserId == s.UserId).ToList();
            return new
            {
                s.Id,
                s.StaffCode,
                s.UserId,
                FullName = s.FirstName + " " + s.LastName,
                s.Phone,
                s.Email,
                s.Shift,
                DepartmentName = s.Department?.Name ?? "Restaurant",
                ActiveTasks = assigned.Count(t => !string.Equals(t.Status, "Completed", StringComparison.OrdinalIgnoreCase)),
                CompletedTasks = assigned.Count(t => string.Equals(t.Status, "Completed", StringComparison.OrdinalIgnoreCase))
            };
        }).ToList();

        var recentOrders = orders.Take(10).Select(o => new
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
        }).ToList();

        return Ok(new
        {
            summary = new
            {
                totalOrders,
                pendingOrders,
                inPreparationOrders,
                deliveredOrders,
                cancelledOrders,
                todayOrders,
                todayRevenue,
                totalRevenue,
                directPaidRevenue,
                roomChargeRevenue,
                totalMenuItems,
                availableMenuItems,
                unavailableMenuItems,
                vegMenuItems,
                spicyMenuItems,
                averagePrepMinutes
            },
            orderCategories,
            menuCategories,
            staffWorkload,
            recentOrders
        });
    }

    // =========================================================
    // 6. CHECK ACTIVE STAY IN HOTEL (CHECKED-IN + TODAY COVERED)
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

        var today = DateOnly.FromDateTime(BdTimeHelper.NowBd());

        var activeBooking = await _context.Bookings
            .AsNoTracking()
            .Include(b => b.Room)
            .Where(b => b.UserId == user.Id &&
                        b.Status == BookingStatus.CheckedIn &&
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

        var today = DateOnly.FromDateTime(BdTimeHelper.NowBd());

        // Find active checked-in stay covering today
        var activeBooking = await _context.Bookings
            .Include(b => b.Room)
            .Where(b => b.UserId == user.Id &&
                        b.Status == BookingStatus.CheckedIn &&
                        b.CheckInDate <= today && b.CheckOutDate >= today)
            .OrderByDescending(b => b.CheckInDate)
            .FirstOrDefaultAsync(cancellationToken);

        if (activeBooking is null)
        {
            return BadRequest(new { message = "In-room food ordering is exclusively available for guests who are currently checked in for today's stay." });
        }

        var foodIds = request.Items.Select(i => i.FoodId).Distinct().ToList();
        var foods = await _context.FoodItems
            .Where(f => foodIds.Contains(f.Id))
            .ToDictionaryAsync(f => f.Id, cancellationToken);

        if (foods.Count != foodIds.Count)
        {
            return BadRequest(new { message = "One or more selected food items were not found." });
        }

        var unavailableItem = foods.Values.FirstOrDefault(f => !f.IsAvailable);
        if (unavailableItem is not null)
        {
            return BadRequest(new { message = $"'{unavailableItem.Name}' is currently unavailable." });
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

        var (isRestaurantStaff, _) = await EnsureRestaurantAccessAsync(cancellationToken);

        var query = _context.RoomServiceOrders
            .AsNoTracking()
            .Include(o => o.Booking)
            .AsQueryable();

        if (!isRestaurantStaff)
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
    [Authorize(Roles = $"{Roles.SuperAdmin},{Roles.Admin},{Roles.RestaurantManager},{Roles.Staff}")]
    public async Task<IActionResult> CreateManualOrder([FromBody] ManualOrderRequestDto dto, CancellationToken cancellationToken)
    {
        var (allowed, caller) = await EnsureRestaurantAccessAsync(cancellationToken);
        if (!allowed || caller is null) return Forbid();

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
        await EnsurePaidRoomServiceFinanceTransactionAsync(order, caller.UserId, cancellationToken);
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
    [Authorize(Roles = $"{Roles.SuperAdmin},{Roles.Admin},{Roles.RestaurantManager},{Roles.Staff}")]
    public async Task<IActionResult> UpdateOrder(Guid id, [FromBody] ManualOrderRequestDto dto, CancellationToken cancellationToken)
    {
        var (allowed, caller) = await EnsureRestaurantAccessAsync(cancellationToken);
        if (!allowed || caller is null) return Forbid();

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

        await EnsurePaidRoomServiceFinanceTransactionAsync(order, caller.UserId, cancellationToken);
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
    [Authorize(Roles = $"{Roles.SuperAdmin},{Roles.Admin},{Roles.RestaurantManager}")]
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
    // 8.4 RESTAURANT STAFF LIST & ORDER TASK DISPATCH
    // =========================================================
    [HttpGet("staff")]
    [Authorize(Roles = $"{Roles.SuperAdmin},{Roles.Admin},{Roles.RestaurantManager},{Roles.Staff}")]
    public async Task<IActionResult> GetRestaurantStaff(CancellationToken cancellationToken)
    {
        var (allowed, _) = await EnsureRestaurantAccessAsync(cancellationToken);
        if (!allowed) return Forbid();

        var staff = await _context.StaffMembers
            .AsNoTracking()
            .Include(s => s.Department)
            .Where(s => s.Department != null &&
                        (s.Department.ScopeKey == DepartmentScopes.Restaurant ||
                         s.Department.Name.Contains("Restaurant") ||
                         s.Department.Name.Contains("Food") ||
                         s.Department.Name.Contains("Kitchen") ||
                         s.Department.Name.Contains("Beverage")) &&
                        s.Status == "Active")
            .OrderBy(s => s.FirstName)
            .Select(s => new
            {
                s.Id,
                s.StaffCode,
                s.UserId,
                FullName = s.FirstName + " " + s.LastName,
                s.Email,
                s.Phone,
                s.Shift
            })
            .ToListAsync(cancellationToken);

        return Ok(staff);
    }

    public sealed class AssignOrderDto
    {
        [Required]
        public string UserId { get; set; } = string.Empty;
        public string? Notes { get; set; }
    }

    [HttpPost("orders/{id:guid}/assign")]
    [Authorize(Roles = $"{Roles.SuperAdmin},{Roles.Admin},{Roles.RestaurantManager}")]
    public async Task<IActionResult> AssignOrderTask(Guid id, [FromBody] AssignOrderDto dto, CancellationToken cancellationToken)
    {
        var caller = await _pmsAccessService.GetCallerContextAsync(User, cancellationToken);
        if (caller is null) return Unauthorized();

        var order = await _context.RoomServiceOrders.FirstOrDefaultAsync(o => o.Id == id, cancellationToken);
        if (order is null) return NotFound(new { message = "Order not found." });

        var assignee = await _userManager.FindByIdAsync(dto.UserId.Trim());
        if (assignee is null) return NotFound(new { message = "Staff member account not found." });

        var task = new StaffTask
        {
            Title = $"Deliver Order #{order.OrderNumber} -> {order.Destination}",
            Description = string.IsNullOrWhiteSpace(dto.Notes) ? order.ItemsSummary : $"{order.ItemsSummary}\nNotes: {dto.Notes.Trim()}",
            Category = "Restaurant",
            Priority = "High",
            Status = "Pending",
            DepartmentId = assignee.DepartmentId ?? caller.DepartmentId,
            AssignedToUserId = assignee.Id,
            AssignedByUserId = caller.UserId,
            LinkedEntityType = "RoomServiceOrder",
            LinkedEntityId = order.Id.ToString()
        };

        _context.StaffTasks.Add(task);
        await _context.SaveChangesAsync(cancellationToken);

        await _notificationDispatcher.DispatchToUserAsync(
            assignee.Id,
            new NotificationDispatchRequest(
                Title: $"Order Assigned: #{order.OrderNumber} ({order.Destination})",
                Message: $"{order.ItemsSummary}. Assigned by {caller.FullName}.",
                Type: "task",
                Link: "/pms/tasks/assigned"
            ),
            NotificationCategory.General,
            saveToDatabase: true,
            cancellationToken: cancellationToken);

        return Ok(task);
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
    [Authorize(Roles = $"{Roles.SuperAdmin},{Roles.Admin},{Roles.RestaurantManager},{Roles.Staff}")]
    public async Task<IActionResult> UpdateOrderStatus(Guid id, [FromBody] UpdateOrderStatusDto dto, CancellationToken cancellationToken)
    {
        var (allowed, caller) = await EnsureRestaurantAccessAsync(cancellationToken);
        if (!allowed || caller is null) return Forbid();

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

        await EnsurePaidRoomServiceFinanceTransactionAsync(order, caller.UserId, cancellationToken);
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

        var today = DateOnly.FromDateTime(BdTimeHelper.NowBd());

        // Find recent or active bookings for this user
        var userBookings = await _context.Bookings
            .AsNoTracking()
            .Include(b => b.Room)
            .Where(b => b.UserId == user.Id && b.Status != BookingStatus.Cancelled)
            .OrderByDescending(b => b.CheckInDate)
            .Take(10)
            .ToListAsync(cancellationToken);

        var activeBooking = userBookings.FirstOrDefault(b =>
            b.Status == BookingStatus.CheckedIn &&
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
            .Where(b => b.UserId == user.Id && b.Status != BookingStatus.Cancelled && b.Status != BookingStatus.NoShow)
            .OrderByDescending(b => b.Status == BookingStatus.CheckedIn)
            .ThenByDescending(b => b.CheckInDate)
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

        var hotelSettings = await _hotelSettingsService.GetHotelSettingsAsync(cancellationToken);
        var productName = catCode == "ALL"
            ? $"{hotelSettings.HotelName} - All In-Room Dining ({unpaidOrders.Count} orders)"
            : $"{hotelSettings.HotelName} - {targetCat} ({unpaidOrders.Count} orders)";

        var sslResponse = await _sslCommerzService.InitiateCustomPaymentAsync(
            tranId: tranId,
            amount: totalAmount,
            productName: productName,
            customerName: user.FullName,
            customerEmail: user.Email ?? hotelSettings.FallbackGuestEmail,
            customerPhone: user.PhoneNumber ?? hotelSettings.FallbackGuestPhone,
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

        if (order.Booking != null &&
            order.Booking.UserId != user.Id &&
            !User.IsInRole(Roles.SuperAdmin) &&
            !User.IsInRole(Roles.Admin) &&
            !User.IsInRole(Roles.FrontDeskManager))
        {
            return Forbid();
        }
        if (order.Booking is null && !User.IsInRole(Roles.SuperAdmin) && !User.IsInRole(Roles.Admin))
        {
            return Forbid();
        }

        if (string.Equals(order.Status, "Cancelled", StringComparison.OrdinalIgnoreCase))
        {
            return BadRequest(new { message = "Cancelled orders cannot be paid." });
        }

        if (order.PaymentStatus == "Paid")
        {
            return BadRequest(new { message = "This order has already been paid." });
        }

        var tranId = $"ORDER_{order.Id}_{Guid.NewGuid().ToString("N")[..6]}";
        var hotelSettings = await _hotelSettingsService.GetHotelSettingsAsync(cancellationToken);

        var sslResponse = await _sslCommerzService.InitiateCustomPaymentAsync(
            tranId: tranId,
            amount: order.TotalAmount,
            productName: $"{hotelSettings.HotelName} - Food Order #{order.OrderNumber}",
            customerName: user.FullName,
            customerEmail: user.Email ?? hotelSettings.FallbackGuestEmail,
            customerPhone: user.PhoneNumber ?? hotelSettings.FallbackGuestPhone,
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
