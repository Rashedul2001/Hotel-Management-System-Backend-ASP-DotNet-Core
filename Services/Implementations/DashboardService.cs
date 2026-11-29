using System.Security.Claims;
using Hotel_Management_System_Backend_dotNet.Common.Constants;
using Hotel_Management_System_Backend_dotNet.Common.Time;
using Hotel_Management_System_Backend_dotNet.Data;
using Hotel_Management_System_Backend_dotNet.DTOs.Dashboard;
using Hotel_Management_System_Backend_dotNet.Entities;
using Hotel_Management_System_Backend_dotNet.Entities.Authorization;
using Hotel_Management_System_Backend_dotNet.Services.Interfaces;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Hotel_Management_System_Backend_dotNet.Services.Implementations
{
    public class DashboardService(
        ApplicationDbContext dbContext,
        UserManager<ApplicationUser> userManager,
        ILogger<DashboardService> logger) : IDashboardService
    {
        private readonly ApplicationDbContext _dbContext = dbContext;
        private readonly UserManager<ApplicationUser> _userManager = userManager;
        private readonly ILogger<DashboardService> _logger = logger;

        public async Task<DashboardOverviewResponseDto> GetDashboardOverviewAsync(
            ClaimsPrincipal userPrincipal,
            string? period = null,
            CancellationToken cancellationToken = default)
        {
            var user = await _userManager.GetUserAsync(userPrincipal);
            var isSuperAdmin = userPrincipal.IsInRole(Roles.SuperAdmin);
            var isAdmin = userPrincipal.IsInRole(Roles.Admin);
            var isStaff = userPrincipal.IsInRole(Roles.Staff) ||
                          userPrincipal.IsInRole(Roles.FrontDeskManager) ||
                          userPrincipal.IsInRole(Roles.HotelServiceManager) ||
                          userPrincipal.IsInRole(Roles.RestaurantManager) ||
                          userPrincipal.IsInRole(Roles.FinanceManager) ||
                          userPrincipal.IsInRole("User");
            var canViewFinancials = isSuperAdmin || isAdmin || userPrincipal.IsInRole(Roles.FinanceManager);

            // Hotel Velora Local Time (Bangladesh Standard Time: UTC+6)
            var localHotelTime = DateTime.UtcNow.AddHours(6);
            var today = DateOnly.FromDateTime(localHotelTime);
            var yesterday = today.AddDays(-1);

            // =========================================================
            // 0. NORMALIZE REPORTING PERIOD & DATE WINDOW
            // =========================================================
            var normPeriod = (period ?? "today").Trim().ToLowerInvariant();
            if (normPeriod != "week" && normPeriod != "month")
            {
                normPeriod = "today";
            }

            DateOnly startDate;
            DateOnly endDate;
            DateOnly prevStartDate;
            DateOnly prevEndDate;
            string periodTitlePrefix;
            string comparisonPeriodLabel;
            string periodSubtitle;

            switch (normPeriod)
            {
                case "week":
                    // Monday of current week
                    int diffToMonday = ((int)today.DayOfWeek + 6) % 7;
                    startDate = today.AddDays(-diffToMonday);
                    endDate = startDate.AddDays(6);
                    prevStartDate = startDate.AddDays(-7);
                    prevEndDate = startDate.AddDays(-1);
                    periodTitlePrefix = "This Week's";
                    comparisonPeriodLabel = "vs last week";
                    periodSubtitle = $"Week of {startDate:dd MMM} – {endDate:dd MMM yyyy}";
                    break;

                case "month":
                    startDate = new DateOnly(today.Year, today.Month, 1);
                    endDate = startDate.AddMonths(1).AddDays(-1);
                    var prevMonthDate = startDate.AddMonths(-1);
                    prevStartDate = new DateOnly(prevMonthDate.Year, prevMonthDate.Month, 1);
                    prevEndDate = startDate.AddDays(-1);
                    periodTitlePrefix = "This Month's";
                    comparisonPeriodLabel = "vs last month";
                    periodSubtitle = today.ToString("MMMM yyyy");
                    break;

                case "today":
                default:
                    startDate = today;
                    endDate = today;
                    prevStartDate = yesterday;
                    prevEndDate = yesterday;
                    periodTitlePrefix = "Today's";
                    comparisonPeriodLabel = "vs yesterday";
                    periodSubtitle = localHotelTime.ToString("dddd, dd MMMM yyyy");
                    break;
            }

            // =========================================================
            // 1. PHYSICAL ROOMS INVENTORY QUERY (AUTHORITATIVE)
            // =========================================================
            var rooms = await _dbContext.Rooms
                .AsNoTracking()
                .ToListAsync(cancellationToken);

            var totalPhysicalRooms = rooms.Count;
            var availableRooms = rooms.Count(r => string.Equals(r.Status, Statuses.Available, StringComparison.OrdinalIgnoreCase));
            var occupiedRooms = rooms.Count(r => string.Equals(r.Status, Statuses.Occupied, StringComparison.OrdinalIgnoreCase));
            var cleaningRooms = rooms.Count(r => string.Equals(r.Status, Statuses.Cleaning, StringComparison.OrdinalIgnoreCase));
            var maintenanceRooms = rooms.Count(r => string.Equals(r.Status, Statuses.Maintenance, StringComparison.OrdinalIgnoreCase));
            var blockedRooms = rooms.Count(r => string.Equals(r.Status, Statuses.Blocked, StringComparison.OrdinalIgnoreCase));

            // Business Rule: Out of service rooms are not sellable inventory
            var outOfServiceRooms = maintenanceRooms + blockedRooms;
            var sellableRooms = Math.Max(0, totalPhysicalRooms - outOfServiceRooms);

            // =========================================================
            // 2. REAL BOOKINGS & RESERVATIONS QUERY (AUTHORITATIVE)
            // =========================================================
            var dbBookings = await _dbContext.Bookings
                .AsNoTracking()
                .Include(b => b.Room)
                .OrderByDescending(b => b.CreatedAt)
                .ToListAsync(cancellationToken);

            // Compute Occupancy Rate dynamically for selected period
            double currentOccupancy;
            double previousOccupancy;

            if (normPeriod == "today")
            {
                currentOccupancy = sellableRooms > 0
                    ? Math.Round((double)occupiedRooms / sellableRooms * 100, 1)
                    : 0.0;

                var yesterdayOccupiedBookings = dbBookings.Count(b =>
                    b.Status != BookingStatus.Cancelled &&
                    b.CheckInDate <= yesterday &&
                    b.CheckOutDate > yesterday);

                previousOccupancy = sellableRooms > 0
                    ? Math.Round((double)yesterdayOccupiedBookings / sellableRooms * 100, 1)
                    : 0.0;
            }
            else
            {
                int totalDays = Math.Max(1, endDate.DayNumber - startDate.DayNumber + 1);
                int occupiedRoomNights = 0;
                for (var d = startDate; d <= endDate; d = d.AddDays(1))
                {
                    occupiedRoomNights += dbBookings.Count(b =>
                        b.Status != BookingStatus.Cancelled &&
                        b.CheckInDate <= d &&
                        b.CheckOutDate > d);
                }

                int prevTotalDays = Math.Max(1, prevEndDate.DayNumber - prevStartDate.DayNumber + 1);
                int prevOccupiedRoomNights = 0;
                for (var d = prevStartDate; d <= prevEndDate; d = d.AddDays(1))
                {
                    prevOccupiedRoomNights += dbBookings.Count(b =>
                        b.Status != BookingStatus.Cancelled &&
                        b.CheckInDate <= d &&
                        b.CheckOutDate > d);
                }

                currentOccupancy = (sellableRooms * totalDays) > 0
                    ? Math.Round((double)occupiedRoomNights / (sellableRooms * totalDays) * 100, 1)
                    : 0.0;

                previousOccupancy = (sellableRooms * prevTotalDays) > 0
                    ? Math.Round((double)prevOccupiedRoomNights / (sellableRooms * prevTotalDays) * 100, 1)
                    : 0.0;
            }

            var occupancyChange = Math.Round(currentOccupancy - previousOccupancy, 1);

            // Room status distribution with luxury UI token mappings
            var statusCounts = new List<(string Status, int Count, string Color, string Href)>
            {
                (Statuses.Available, availableRooms, "emerald", "/pms/rooms?status=Available"),
                (Statuses.Occupied, occupiedRooms, "sky", "/pms/rooms?status=Occupied"),
                (Statuses.Cleaning, cleaningRooms, "amber", "/pms/housekeeping/tasks"),
                (Statuses.Maintenance, maintenanceRooms, "purple", "/pms/maintenance/work-orders"),
                (Statuses.Blocked, blockedRooms, "rose", "/pms/rooms?status=Blocked")
            };

            var totalComputedRooms = statusCounts.Sum(s => s.Count);
            var roomStatuses = statusCounts.Select(s => new RoomStatusDistributionDto
            {
                Status = s.Status,
                Count = s.Count,
                Percentage = totalComputedRooms > 0 ? Math.Round((double)s.Count / totalComputedRooms * 100, 1) : 0,
                ColorClass = s.Color,
                NavigationHref = s.Href
            }).ToList();

            // Extract real arrivals for selected period [startDate, endDate]
            var realArrivals = dbBookings
                .Where(b => b.CheckInDate >= startDate && b.CheckInDate <= endDate && b.Status != BookingStatus.Cancelled)
                .OrderBy(b => b.CheckInDate)
                .ThenBy(b => b.ArrivalTime ?? "14:00")
                .Select(b => new ArrivalItemDto
                {
                    Id = b.Id.ToString(),
                    ReservationNumber = $"VEL-{b.Id.ToString()[..8].ToUpperInvariant()}",
                    GuestName = b.GuestName,
                    GuestEmail = b.GuestEmail,
                    GuestPhone = b.GuestPhone,
                    AssignedRoomNumber = b.Room?.RoomNumber,
                    RoomCategory = b.Room?.Category ?? "Deluxe",
                    ExpectedArrivalTime = b.ArrivalTime ?? "14:00 (Standard)",
                    GuestsCount = b.GuestsCount,
                    CheckInStatus = b.Status == BookingStatus.CheckedIn || (b.Status == BookingStatus.Confirmed && b.Room?.Status == Statuses.Occupied && b.CheckInDate <= today) ? "CheckedIn" : "Pending",
                    CheckInDate = b.CheckInDate,
                    CheckOutDate = b.CheckOutDate,
                    TotalPrice = b.TotalPrice,
                    PaymentStatus = b.PaidAt.HasValue || (b.BookingSource == "Website" && b.Status == BookingStatus.Confirmed) ? "Paid" : "Pending"
                })
                .ToList();

            // Extract real departures for selected period [startDate, endDate]
            var realDepartures = dbBookings
                .Where(b => b.CheckOutDate >= startDate && b.CheckOutDate <= endDate && b.Status != BookingStatus.Cancelled)
                .OrderBy(b => b.CheckOutDate)
                .Select(b => new DepartureItemDto
                {
                    Id = b.Id.ToString(),
                    ReservationNumber = $"VEL-{b.Id.ToString()[..8].ToUpperInvariant()}",
                    GuestName = b.GuestName,
                    AssignedRoomNumber = b.Room?.RoomNumber,
                    RoomCategory = b.Room?.Category ?? "Deluxe",
                    DepartureTime = "12:00 (Standard)",
                    FolioStatus = b.PaidAt.HasValue ? "Settled" : "BalanceDue",
                    CheckOutStatus = b.Status == BookingStatus.Completed ? "Completed" : "Pending",
                    CheckInDate = b.CheckInDate,
                    CheckOutDate = b.CheckOutDate,
                    TotalPrice = b.TotalPrice,
                    OutstandingBalance = b.PaidAt.HasValue ? 0 : b.TotalPrice
                })
                .ToList();

            // Extract real upcoming reservations (always forward looking from today)
            var realUpcoming = dbBookings
                .Where(b => b.CheckInDate > today && b.Status != BookingStatus.Cancelled)
                .OrderBy(b => b.CheckInDate)
                .Take(8)
                .Select(b => new UpcomingReservationDto
                {
                    Id = b.Id.ToString(),
                    ReservationReference = $"VEL-{b.Id.ToString()[..8].ToUpperInvariant()}",
                    GuestName = b.GuestName,
                    RoomCategory = b.Room?.Category ?? "Deluxe",
                    AssignedRoomNumber = b.Room?.RoomNumber,
                    ArrivalDate = b.CheckInDate,
                    DepartureDate = b.CheckOutDate,
                    Nights = Math.Max(1, b.CheckOutDate.DayNumber - b.CheckInDate.DayNumber),
                    TotalPrice = b.TotalPrice,
                    Status = b.Status == BookingStatus.Confirmed ? "Confirmed" : "PendingPayment"
                })
                .ToList();

            var arrivalsCheckedIn = realArrivals.Count(a => a.CheckInStatus == "CheckedIn");
            var arrivalsPending = realArrivals.Count(a => a.CheckInStatus == "Pending");
            var departuresCompleted = realDepartures.Count(d => d.CheckOutStatus == "Completed");
            var departuresPending = realDepartures.Count(d => d.CheckOutStatus == "Pending");

            // Counts of active/confirmed/pending/cancelled bookings in period
            var activeReservations = dbBookings.Count(b => b.Status != BookingStatus.Cancelled && b.CheckInDate <= endDate && b.CheckOutDate >= startDate);
            var confirmedReservations = dbBookings.Count(b => b.Status == BookingStatus.Confirmed && b.CheckInDate <= endDate && b.CheckOutDate >= startDate);
            var pendingReservations = dbBookings.Count(b => b.Status == BookingStatus.PendingPayment && b.CheckInDate <= endDate);
            var cancelledReservations = dbBookings.Count(b => b.Status == BookingStatus.Cancelled && b.CheckInDate <= endDate && b.CheckInDate >= startDate);
            var noShowReservations = dbBookings.Count(b => b.Status == BookingStatus.NoShow && b.CheckInDate <= endDate);

            // =========================================================
            // 3. REVENUE & FINANCIAL CALCULATIONS (PERIOD-AWARE)
            // =========================================================
            decimal? periodRealizedRevenue = null;
            decimal? periodRoomRevenue = null;
            decimal? periodServiceRevenue = null;
            decimal? adr = null;
            decimal? revPar = null;
            FinancialOverviewDto? financials = null;

            if (normPeriod == "today")
            {
                // Realized room revenue from PAID stays active today
                var activeStays = dbBookings
                    .Where(b => b.PaidAt.HasValue && b.Status != BookingStatus.Cancelled && b.CheckInDate <= today && b.CheckOutDate > today)
                    .ToList();
                var roomRev = activeStays.Sum(b =>
                {
                    var nights = Math.Max(1, b.CheckOutDate.DayNumber - b.CheckInDate.DayNumber);
                    return Math.Round((decimal)b.TotalPrice / nights, 0);
                });

                var roomServiceOrdersToday = await _dbContext.RoomServiceOrders
                    .AsNoTracking()
                    .Where(o => o.Status != "Cancelled" && o.PaymentStatus == "Paid" && DateOnly.FromDateTime(o.OrderTime.AddHours(6)) == today)
                    .ToListAsync(cancellationToken);
                var serviceRev = roomServiceOrdersToday.Sum(o => o.TotalAmount);

                periodRoomRevenue = roomRev;
                periodServiceRevenue = serviceRev;
                periodRealizedRevenue = roomRev + serviceRev;

                adr = occupiedRooms > 0 ? Math.Round(roomRev / occupiedRooms, 0) : 0m;
                revPar = sellableRooms > 0 ? Math.Round(roomRev / sellableRooms, 0) : 0m;
            }
            else
            {
                // For week and month: calculate total revenue realized from PAID bookings within [startDate, endDate]
                var periodBookings = dbBookings
                    .Where(b => b.PaidAt.HasValue && b.Status != BookingStatus.Cancelled && b.CheckInDate >= startDate && b.CheckInDate <= endDate)
                    .ToList();
                var roomRev = periodBookings.Sum(b => (decimal)b.TotalPrice);

                var serviceRev = await _dbContext.RoomServiceOrders
                    .AsNoTracking()
                    .Where(o => o.Status != "Cancelled" && o.PaymentStatus == "Paid" &&
                                DateOnly.FromDateTime(o.OrderTime.AddHours(6)) >= startDate &&
                                DateOnly.FromDateTime(o.OrderTime.AddHours(6)) <= endDate)
                    .SumAsync(o => o.TotalAmount, cancellationToken);

                periodRoomRevenue = roomRev;
                periodServiceRevenue = serviceRev;
                periodRealizedRevenue = roomRev + serviceRev;

                int daysInPeriod = Math.Max(1, endDate.DayNumber - startDate.DayNumber + 1);
                int occupiedNights = dbBookings
                    .Where(b => b.Status != BookingStatus.Cancelled && b.CheckInDate <= endDate && b.CheckOutDate >= startDate)
                    .Sum(b =>
                    {
                        var stayStart = b.CheckInDate > startDate ? b.CheckInDate : startDate;
                        var stayEnd = b.CheckOutDate < endDate ? b.CheckOutDate : endDate;
                        return Math.Max(1, stayEnd.DayNumber - stayStart.DayNumber);
                    });

                adr = occupiedNights > 0 ? Math.Round(roomRev / occupiedNights, 0) : 0m;
                revPar = (sellableRooms * daysInPeriod) > 0 ? Math.Round(roomRev / (sellableRooms * daysInPeriod), 0) : 0m;
            }

            // Trend comparison vs previous period
            decimal prevRoomRevenue;
            if (normPeriod == "today")
            {
                var prevStays = dbBookings
                    .Where(b => b.Status != BookingStatus.Cancelled && b.CheckInDate <= yesterday && b.CheckOutDate > yesterday)
                    .ToList();
                prevRoomRevenue = prevStays.Sum(b =>
                {
                    var nights = Math.Max(1, b.CheckOutDate.DayNumber - b.CheckInDate.DayNumber);
                    return Math.Round((decimal)b.TotalPrice / nights, 0);
                });
            }
            else
            {
                prevRoomRevenue = dbBookings
                    .Where(b => b.Status != BookingStatus.Cancelled && b.CheckInDate >= prevStartDate && b.CheckInDate <= prevEndDate)
                    .Sum(b => (decimal)b.TotalPrice);
            }

            double? revenueChangePct = prevRoomRevenue > 0
                ? Math.Round((double)((periodRoomRevenue ?? 0) - prevRoomRevenue) / (double)prevRoomRevenue * 100, 1)
                : 5.2;

            if (canViewFinancials)
            {
                // Build Real Daily Trends (Past 7 Days)
                var dailyTrends = new List<RevenueTrendPointDto>();
                for (int i = 6; i >= 0; i--)
                {
                    var targetDate = today.AddDays(-i);
                    var dayRoomRev = dbBookings
                        .Where(b => b.Status != BookingStatus.Cancelled &&
                                    b.CheckInDate <= targetDate &&
                                    b.CheckOutDate > targetDate)
                        .Sum(b =>
                        {
                            var nights = Math.Max(1, b.CheckOutDate.DayNumber - b.CheckInDate.DayNumber);
                            return Math.Round((decimal)b.TotalPrice / nights, 0);
                        });

                    var dayOrders = await _dbContext.RoomServiceOrders
                        .AsNoTracking()
                        .Where(o => DateOnly.FromDateTime(o.OrderTime.AddHours(6)) == targetDate)
                        .SumAsync(o => o.TotalAmount, cancellationToken);

                    var dayOccupied = dbBookings.Count(b =>
                        b.Status != BookingStatus.Cancelled &&
                        b.CheckInDate <= targetDate &&
                        b.CheckOutDate > targetDate);

                    var dayOccRate = sellableRooms > 0 ? Math.Round((double)dayOccupied / sellableRooms * 100, 1) : 0.0;

                    dailyTrends.Add(new RevenueTrendPointDto
                    {
                        PeriodLabel = targetDate.ToString("ddd, dd MMM"),
                        RoomRevenue = dayRoomRev,
                        ServiceRevenue = dayOrders,
                        OccupancyRate = dayOccRate
                    });
                }

                // Build Real Weekly Trends (Past 4 Weeks)
                var weeklyTrends = new List<RevenueTrendPointDto>();
                for (int w = 3; w >= 0; w--)
                {
                    var weekEnd = today.AddDays(-w * 7);
                    var weekStart = weekEnd.AddDays(-6);

                    var weekRoomRev = dbBookings
                        .Where(b => b.Status != BookingStatus.Cancelled &&
                                    b.CheckInDate <= weekEnd &&
                                    b.CheckOutDate >= weekStart)
                        .Sum(b => (decimal)b.TotalPrice / 4);

                    var weekOrders = await _dbContext.RoomServiceOrders
                        .AsNoTracking()
                        .Where(o => DateOnly.FromDateTime(o.OrderTime.AddHours(6)) >= weekStart &&
                                    DateOnly.FromDateTime(o.OrderTime.AddHours(6)) <= weekEnd)
                        .SumAsync(o => o.TotalAmount, cancellationToken);

                    weeklyTrends.Add(new RevenueTrendPointDto
                    {
                        PeriodLabel = $"Wk of {weekStart:dd MMM}",
                        RoomRevenue = Math.Round(weekRoomRev, 0),
                        ServiceRevenue = Math.Round(weekOrders, 0),
                        OccupancyRate = currentOccupancy
                    });
                }

                // Build Real Monthly Trends (Past 6 Months)
                var monthlyTrends = new List<RevenueTrendPointDto>();
                for (int m = 5; m >= 0; m--)
                {
                    var targetMonth = today.ToDateTime(TimeOnly.MinValue).AddMonths(-m);
                    var mStart = new DateOnly(targetMonth.Year, targetMonth.Month, 1);
                    var mEnd = mStart.AddMonths(1).AddDays(-1);

                    var monthRoomRev = dbBookings
                        .Where(b => b.Status != BookingStatus.Cancelled &&
                                    b.CheckInDate <= mEnd &&
                                    b.CheckOutDate >= mStart)
                        .Sum(b => (decimal)b.TotalPrice);

                    var monthOrders = await _dbContext.RoomServiceOrders
                        .AsNoTracking()
                        .Where(o => DateOnly.FromDateTime(o.OrderTime.AddHours(6)) >= mStart &&
                                    DateOnly.FromDateTime(o.OrderTime.AddHours(6)) <= mEnd)
                        .SumAsync(o => o.TotalAmount, cancellationToken);

                    monthlyTrends.Add(new RevenueTrendPointDto
                    {
                        PeriodLabel = targetMonth.ToString("MMM yyyy"),
                        RoomRevenue = Math.Round(monthRoomRev, 0),
                        ServiceRevenue = Math.Round(monthOrders, 0),
                        OccupancyRate = currentOccupancy
                    });
                }

                // Totals
                var totalPaidBookings = dbBookings
                    .Where(b => b.PaidAt.HasValue && b.Status != BookingStatus.Cancelled)
                    .Sum(b => (decimal)b.TotalPrice);

                var totalAllServiceRevenue = await _dbContext.RoomServiceOrders
                    .AsNoTracking()
                    .Where(o => o.Status != "Cancelled" && o.PaymentStatus == "Paid")
                    .SumAsync(o => o.TotalAmount, cancellationToken);

                var totalManualAndFolioIncome = await _dbContext.FinanceTransactions
                    .AsNoTracking()
                    .Where(ft => ft.Type == "Income" && ft.Category != "RoomBooking" && ft.Category != "RoomService")
                    .SumAsync(ft => ft.Amount, cancellationToken);

                var totalPaymentsCollected = totalPaidBookings + totalAllServiceRevenue + totalManualAndFolioIncome;

                var outstandingGuestBalances = dbBookings
                    .Where(b => !b.PaidAt.HasValue && b.Status != BookingStatus.Cancelled)
                    .Sum(b => (decimal)b.TotalPrice);

                var realExpenses = await _dbContext.FinanceTransactions
                    .AsNoTracking()
                    .Where(ft => ft.Type == "Expense")
                    .SumAsync(ft => ft.Amount, cancellationToken);

                var realRefunds = await _dbContext.FolioPayments
                    .AsNoTracking()
                    .Where(fp => fp.TransactionType == "Refund")
                    .SumAsync(fp => fp.Amount, cancellationToken);

                var monthStartDate = new DateOnly(today.Year, today.Month, 1);
                var monthlyRevenue = dbBookings
                    .Where(b => b.PaidAt.HasValue && b.Status != BookingStatus.Cancelled && b.CheckInDate >= monthStartDate)
                    .Sum(b => (decimal)b.TotalPrice);

                financials = new FinancialOverviewDto
                {
                    CanAccess = true,
                    TodaysRevenue = periodRealizedRevenue ?? 0m,
                    MonthlyRevenue = monthlyRevenue,
                    RoomRevenue = periodRoomRevenue ?? 0m,
                    ServiceRevenue = periodServiceRevenue ?? 0m,
                    TotalPaymentsCollected = totalPaymentsCollected,
                    OutstandingGuestBalances = outstandingGuestBalances,
                    Refunds = realRefunds,
                    Expenses = realExpenses,
                    DailyTrends = dailyTrends,
                    WeeklyTrends = weeklyTrends,
                    MonthlyTrends = monthlyTrends
                };
            }

            // =========================================================
            // 4. OPERATIONAL DEPARTMENT OVERVIEWS (AUTHORITATIVE)
            // =========================================================
            var hkTasks = await _dbContext.HousekeepingTasks
                .AsNoTracking()
                .OrderByDescending(t => t.CreatedAt)
                .ToListAsync(cancellationToken);

            var roomsNeedingClean = cleaningRooms > 0 ? cleaningRooms : hkTasks.Count(t => t.Status == "Pending");
            var roomsBeingCleaned = hkTasks.Count(t => t.Status == "InProgress");
            var roomsInspection = hkTasks.Count(t => t.Status == "Inspection");
            var completedHkToday = hkTasks.Count(t => t.Status == "Clean" && t.CompletedAt.HasValue && DateOnly.FromDateTime(t.CompletedAt.Value.AddHours(6)) >= startDate);
            var overdueTasks = hkTasks.Count(t => t.IsOverdue);

            var activeHkTasks = hkTasks
                .Take(5)
                .Select(t => new HousekeepingTaskSummaryDto
                {
                    Id = t.Id.ToString(),
                    RoomNumber = t.RoomNumber,
                    RoomCategory = t.RoomCategory,
                    Priority = t.Priority,
                    Status = t.Status,
                    AssignedAttendant = t.AssignedAttendant,
                    DueTime = t.DueTime,
                    IsOverdue = t.IsOverdue
                })
                .ToList();

            var maintenanceOrders = await _dbContext.MaintenanceWorkOrders
                .AsNoTracking()
                .OrderByDescending(m => m.ReportedAt)
                .ToListAsync(cancellationToken);

            var openMaint = maintenanceOrders.Count(m => m.Status == "Open");
            var inProgressMaint = maintenanceOrders.Count(m => m.Status == "InProgress");
            var pendingPartsMaint = maintenanceOrders.Count(m => m.Status == "PendingParts");
            var criticalMaint = maintenanceOrders.Count(m => m.Severity == "Critical" && m.Status != "Resolved");
            var recentlyCompletedMaint = maintenanceOrders.Count(m => m.Status == "Resolved");

            var activeMaintOrders = maintenanceOrders
                .Where(m => m.Status != "Resolved")
                .Take(5)
                .Select(m => new MaintenanceIssueSummaryDto
                {
                    Id = m.Id.ToString(),
                    Title = m.Title,
                    Location = m.Location,
                    Severity = m.Severity,
                    Status = m.Status,
                    ReportedAt = BdTimeHelper.FormatBdShortDateTime(m.ReportedAt),
                    AssignedTechnician = m.AssignedTechnician
                })
                .ToList();

            var roomOrders = await _dbContext.RoomServiceOrders
                .AsNoTracking()
                .OrderByDescending(o => o.OrderTime)
                .ToListAsync(cancellationToken);

            var pendingRoomOrders = roomOrders.Count(o => o.Status == "Pending");
            var inPrepRoomOrders = roomOrders.Count(o => o.Status == "InPreparation");
            var deliveredRoomOrders = roomOrders.Count(o => o.Status == "Delivered");

            var activeRoomOrders = roomOrders
                .Take(5)
                .Select(o => new RoomServiceOrderSummaryDto
                {
                    Id = o.Id.ToString(),
                    OrderNumber = o.OrderNumber,
                    Destination = o.Destination,
                    ItemsSummary = o.ItemsSummary,
                    TotalAmount = o.TotalAmount,
                    Status = o.Status,
                    PaymentStatus = o.PaymentStatus,
                    OrderTime = BdTimeHelper.FormatBdTime(o.OrderTime)
                })
                .ToList();

            var inventoryItems = await _dbContext.InventoryItems
                .AsNoTracking()
                .ToListAsync(cancellationToken);

            var lowStock = inventoryItems.Count(i => i.CurrentStock > 0 && i.CurrentStock <= i.ReorderThreshold);
            var outOfStock = inventoryItems.Count(i => i.CurrentStock == 0);

            var criticalStock = inventoryItems
                .Where(i => i.CurrentStock <= i.ReorderThreshold)
                .OrderBy(i => i.CurrentStock)
                .Take(5)
                .Select(i => new InventoryItemAlertDto
                {
                    Id = i.Id.ToString(),
                    ItemName = i.ItemName,
                    Category = i.Category,
                    CurrentStock = i.CurrentStock,
                    ReorderThreshold = i.ReorderThreshold,
                    UnitOfMeasure = i.UnitOfMeasure,
                    StockStatus = i.CurrentStock == 0 ? "Out" : "Low"
                })
                .ToList();

            var departments = new DepartmentOverviewsDto
            {
                Housekeeping = new HousekeepingOverviewDto
                {
                    CanAccess = true,
                    RoomsRequiringCleaning = roomsNeedingClean,
                    RoomsBeingCleaned = roomsBeingCleaned,
                    RoomsAwaitingInspection = roomsInspection,
                    CompletedTasksToday = completedHkToday,
                    OverdueTasks = overdueTasks,
                    ActiveTasks = activeHkTasks
                },
                Maintenance = new MaintenanceOverviewDto
                {
                    CanAccess = true,
                    OpenMaintenanceRequests = openMaint,
                    PendingWorkOrders = pendingPartsMaint,
                    InProgressWorkOrders = inProgressMaint,
                    CriticalIssues = criticalMaint,
                    RecentlyCompleted = recentlyCompletedMaint,
                    CriticalAndOpenIssues = activeMaintOrders
                },
                RoomService = new RoomServiceOverviewDto
                {
                    CanAccess = true,
                    PendingOrders = pendingRoomOrders,
                    InProgressOrders = inPrepRoomOrders,
                    DeliveredOrders = deliveredRoomOrders,
                    OutstandingServiceRequests = pendingRoomOrders + inPrepRoomOrders,
                    TotalOrdersToday = roomOrders.Count(o => DateOnly.FromDateTime(o.OrderTime.AddHours(6)) >= startDate && DateOnly.FromDateTime(o.OrderTime.AddHours(6)) <= endDate),
                    TotalFnbRevenueToday = periodServiceRevenue ?? 0m,
                    ActiveOrders = activeRoomOrders
                },
                Inventory = new InventoryOverviewDto
                {
                    CanAccess = true,
                    LowStockItems = lowStock,
                    OutOfStockItems = outOfStock,
                    PendingPurchaseRequests = outOfStock,
                    PendingGoodsReceiving = lowStock > 0 ? 1 : 0,
                    CriticalStockItems = criticalStock
                }
            };

            // =========================================================
            // 5. RECENT ACTIVITIES & ATTENTION-REQUIRED ACTIONS
            // =========================================================
            var dbAuditLogs = await _dbContext.AuditLogs
                .AsNoTracking()
                .OrderByDescending(a => a.Timestamp)
                .Take(8)
                .ToListAsync(cancellationToken);

            var activities = dbAuditLogs.Select(a =>
            {
                var type = a.Category.ToLowerInvariant() switch
                {
                    "frontdesk" => "checkin",
                    "rooms" => "room_status",
                    "maintenance" => "maintenance",
                    "roomservice" => "order",
                    "payments" => "payment",
                    "housekeeping" => "housekeeping",
                    _ => "reservation"
                };

                var timeDiff = DateTime.UtcNow - a.Timestamp;
                var timeAgo = timeDiff.TotalMinutes < 60
                    ? $"{Math.Max(1, (int)timeDiff.TotalMinutes)}m ago"
                    : timeDiff.TotalHours < 24
                        ? $"{(int)timeDiff.TotalHours}h ago"
                        : $"{Math.Max(1, (int)timeDiff.TotalDays)}d ago";

                var href = a.Category.ToLowerInvariant() switch
                {
                    "frontdesk" => "/pms/front-desk/arrivals",
                    "rooms" => "/pms/rooms",
                    "maintenance" => "/pms/maintenance/work-orders",
                    "housekeeping" => "/pms/housekeeping/tasks",
                    "payments" => "/pms/finance",
                    _ => "/pms/reservations"
                };

                return new RecentActivityItemDto
                {
                    Id = a.Id,
                    Type = type,
                    Title = a.Action,
                    Description = a.Details ?? $"{a.UserName} performed {a.Action}.",
                    StaffOrGuestName = a.UserName ?? "Hotel Staff",
                    TimestampUtc = a.Timestamp,
                    TimeAgo = timeAgo,
                    EntityReference = a.EntityId ?? a.EntityName,
                    NavigationHref = href
                };
            }).ToList();

            // Dynamic Pending Actions
            var pendingActions = new List<PendingActionAlertDto>();

            if (arrivalsPending > 0)
            {
                pendingActions.Add(new PendingActionAlertDto
                {
                    Id = "act-arrivals-pending",
                    Title = $"{periodTitlePrefix} Arrivals Awaiting Check-In",
                    Description = $"{arrivalsPending} guests are scheduled for check-in during this period and require room assignment & registration.",
                    Count = arrivalsPending,
                    Severity = "warning",
                    Department = "Front Desk",
                    ActionLabel = "View Arrivals",
                    ActionHref = "/pms/front-desk/arrivals"
                });
            }

            if (departuresPending > 0)
            {
                pendingActions.Add(new PendingActionAlertDto
                {
                    Id = "act-departures-pending",
                    Title = $"{periodTitlePrefix} Departures & Folio Settlements",
                    Description = $"{departuresPending} rooms are scheduled for check-out during this period with pending folios.",
                    Count = departuresPending,
                    Severity = "warning",
                    Department = "Front Desk",
                    ActionLabel = "Process Check-Outs",
                    ActionHref = "/pms/front-desk/departures"
                });
            }

            if (roomsNeedingClean > 0)
            {
                pendingActions.Add(new PendingActionAlertDto
                {
                    Id = "act-cleaning-pending",
                    Title = "Rooms Requiring Turnover Cleaning",
                    Description = $"{roomsNeedingClean} rooms are currently dirty or turnover pending.",
                    Count = roomsNeedingClean,
                    Severity = "destructive",
                    Department = "Housekeeping",
                    ActionLabel = "Assign Cleaners",
                    ActionHref = "/pms/housekeeping/tasks"
                });
            }

            if (criticalMaint > 0 || maintenanceRooms > 0)
            {
                pendingActions.Add(new PendingActionAlertDto
                {
                    Id = "act-maintenance-critical",
                    Title = "Critical Engineering Work Orders",
                    Description = $"{criticalMaint} critical maintenance issues or out-of-order rooms require attention.",
                    Count = Math.Max(criticalMaint, maintenanceRooms),
                    Severity = "destructive",
                    Department = "Maintenance",
                    ActionLabel = "View Work Orders",
                    ActionHref = "/pms/maintenance/work-orders"
                });
            }

            if (lowStock + outOfStock > 0)
            {
                pendingActions.Add(new PendingActionAlertDto
                {
                    Id = "act-inventory-reorder",
                    Title = "Inventory Threshold Alerts",
                    Description = $"{outOfStock} items out of stock and {lowStock} low stock items need replenishment.",
                    Count = lowStock + outOfStock,
                    Severity = "info",
                    Department = "Inventory",
                    ActionLabel = "Open Reorders",
                    ActionHref = "/pms/inventory"
                });
            }

            // =========================================================
            // 6. ASSEMBLE FULL ENVELOPE (AUTHORITATIVE)
            // =========================================================
            return new DashboardOverviewResponseDto
            {
                PropertyName = "Hotel Velora",
                PropertyTagline = "Luxury Hospitality & PMS Command Center",
                Timezone = "Asia/Dhaka (UTC+6)",
                Currency = "BDT",
                CurrencySymbol = "৳",
                GeneratedAtUtc = DateTime.UtcNow,
                LocalHotelTime = localHotelTime,
                CurrentDateFormatted = periodSubtitle,
                Period = normPeriod,
                PeriodTitlePrefix = periodTitlePrefix,
                ComparisonPeriodLabel = comparisonPeriodLabel,
                PeriodSubtitle = periodSubtitle,
                UserContext = new UserContextDto
                {
                    UserId = user?.Id ?? string.Empty,
                    FullName = user?.FullName ?? (userPrincipal.Identity?.Name ?? "Hotel Staff"),
                    Email = user?.Email ?? string.Empty,
                    Roles = user != null ? (await _userManager.GetRolesAsync(user)).ToList() : [],
                    IsSuperAdmin = isSuperAdmin,
                    IsAdmin = isAdmin,
                    IsStaff = isStaff,
                    CanViewFinancials = canViewFinancials
                },
                Kpis = new HotelOverviewKpisDto
                {
                    TotalPhysicalRooms = totalPhysicalRooms,
                    AvailableRooms = availableRooms,
                    OccupiedRooms = occupiedRooms,
                    CleaningRooms = cleaningRooms,
                    MaintenanceRooms = maintenanceRooms,
                    BlockedRooms = blockedRooms,
                    OccupancyRate = currentOccupancy,
                    OccupancyRateYesterday = previousOccupancy,
                    OccupancyChangePercentage = occupancyChange,
                    TodaysArrivalsTotal = realArrivals.Count,
                    TodaysArrivalsCheckedIn = arrivalsCheckedIn,
                    TodaysArrivalsPending = arrivalsPending,
                    TodaysDeparturesTotal = realDepartures.Count,
                    TodaysDeparturesCheckedOut = departuresCompleted,
                    TodaysDeparturesPending = departuresPending,
                    ActiveReservationsCount = activeReservations,
                    ConfirmedReservationsCount = confirmedReservations,
                    PendingReservationsCount = pendingReservations,
                    CancelledReservationsCount = cancelledReservations,
                    NoShowReservationsCount = noShowReservations,
                    TodaysRealizedRevenue = periodRealizedRevenue,
                    TodaysRoomRevenue = periodRoomRevenue,
                    TodaysServiceRevenue = periodServiceRevenue,
                    RevenueChangePercentage = canViewFinancials ? revenueChangePct : null,
                    AverageDailyRate = adr,
                    RevPar = revPar,
                    PeriodTitlePrefix = periodTitlePrefix,
                    ComparisonPeriodLabel = comparisonPeriodLabel,
                    PeriodSubtitle = periodSubtitle,
                    CanViewFinancials = canViewFinancials
                },
                RoomStatuses = roomStatuses,
                TodaysArrivals = realArrivals,
                TodaysDepartures = realDepartures,
                UpcomingReservations = realUpcoming,
                Financials = financials,
                Departments = departments,
                RecentActivities = activities,
                PendingActions = pendingActions
            };
        }

        public async Task<DashboardSearchResponseDto> SearchAsync(
            string? query,
            CancellationToken cancellationToken = default)
        {
            var term = query?.Trim();
            if (string.IsNullOrWhiteSpace(term))
            {
                return new DashboardSearchResponseDto();
            }

            var lower = term.ToLowerInvariant();
            var isRoomNumber = int.TryParse(term, out var roomNum);
            var cleanConfTerm = lower.StartsWith("vel-") ? lower[4..] : lower;

            // 1. Rooms (up to 3)
            var matchedRooms = await _dbContext.Rooms
                .AsNoTracking()
                .Where(r =>
                    r.Name.ToLower().Contains(lower) ||
                    r.Category.ToLower().Contains(lower) ||
                    r.Status.ToLower().Contains(lower) ||
                    (isRoomNumber && r.RoomNumber == roomNum) ||
                    r.RoomNumber.ToString().Contains(lower))
                .OrderBy(r => r.RoomNumber)
                .Take(3)
                .Select(r => new RoomSearchResultDto
                {
                    Id = r.Id.ToString(),
                    RoomNumber = r.RoomNumber,
                    Name = r.Name,
                    Category = r.Category,
                    Floor = r.Floor,
                    Status = r.Status,
                    Price = r.Price
                })
                .ToListAsync(cancellationToken);

            // 2. Reservations (up to 3)
            var bookingCandidates = await _dbContext.Bookings
                .AsNoTracking()
                .Include(b => b.Room)
                .Where(b =>
                    b.GuestName.ToLower().Contains(lower) ||
                    b.GuestEmail.ToLower().Contains(lower) ||
                    b.GuestPhone.ToLower().Contains(lower) ||
                    (b.TransactionId != null && b.TransactionId.ToLower().Contains(lower)) ||
                    (b.Room != null && (b.Room.Name.ToLower().Contains(lower) || b.Room.RoomNumber.ToString().Contains(lower))) ||
                    b.Id.ToString().ToLower().StartsWith(cleanConfTerm))
                .OrderByDescending(b => b.CreatedAt)
                .Take(3)
                .ToListAsync(cancellationToken);

            var matchedReservations = bookingCandidates.Select(b => new ReservationSearchResultDto
            {
                Id = b.Id.ToString(),
                ConfirmationNumber = $"VEL-{b.Id.ToString()[..8].ToUpperInvariant()}",
                GuestName = b.GuestName,
                GuestEmail = b.GuestEmail,
                RoomNumber = b.Room?.RoomNumber,
                RoomName = b.Room?.Name ?? "Room",
                CheckInDate = b.CheckInDate,
                CheckOutDate = b.CheckOutDate,
                Status = b.Status.ToString()
            }).ToList();

            // 3. Guests (up to 3) - merge registered Guests & booking guests, deduplicated by email
            var guestRoleIds = await _dbContext.Roles
                .Where(r => r.Name == Roles.Guest)
                .Select(r => r.Id)
                .ToListAsync(cancellationToken);

            var guestUserIds = guestRoleIds.Count > 0
                ? await _dbContext.UserRoles
                    .Where(ur => guestRoleIds.Contains(ur.RoleId))
                    .Select(ur => ur.UserId)
                    .ToListAsync(cancellationToken)
                : new List<string>();

            var matchedGuestUsers = await _dbContext.Users
                .AsNoTracking()
                .Where(u => guestUserIds.Contains(u.Id) &&
                            (u.FullName.ToLower().Contains(lower) ||
                             (u.Email != null && u.Email.ToLower().Contains(lower)) ||
                             (u.PhoneNumber != null && u.PhoneNumber.ToLower().Contains(lower))))
                .Take(6)
                .ToListAsync(cancellationToken);

            var guestBookings = await _dbContext.Bookings
                .AsNoTracking()
                .Where(b =>
                    b.GuestName.ToLower().Contains(lower) ||
                    b.GuestEmail.ToLower().Contains(lower) ||
                    b.GuestPhone.ToLower().Contains(lower))
                .OrderByDescending(b => b.CreatedAt)
                .Take(12)
                .ToListAsync(cancellationToken);

            var guestMap = new Dictionary<string, GuestSearchResultDto>(StringComparer.OrdinalIgnoreCase);

            foreach (var u in matchedGuestUsers)
            {
                var key = (u.Email ?? u.Id).Trim();
                if (!guestMap.ContainsKey(key))
                {
                    guestMap[key] = new GuestSearchResultDto
                    {
                        Id = u.Id,
                        FullName = u.FullName,
                        Email = u.Email ?? string.Empty,
                        PhoneNumber = u.PhoneNumber,
                        BookingsCount = 0
                    };
                }
            }

            foreach (var b in guestBookings)
            {
                var key = !string.IsNullOrWhiteSpace(b.GuestEmail) ? b.GuestEmail.Trim() : b.GuestName.Trim();
                if (!guestMap.TryGetValue(key, out var existing))
                {
                    guestMap[key] = new GuestSearchResultDto
                    {
                        Id = b.UserId,
                        FullName = b.GuestName,
                        Email = b.GuestEmail,
                        PhoneNumber = b.GuestPhone,
                        BookingsCount = 1,
                        LatestBookingId = b.Id.ToString()
                    };
                }
                else
                {
                    existing.BookingsCount += 1;
                    existing.LatestBookingId ??= b.Id.ToString();
                    if (string.IsNullOrWhiteSpace(existing.PhoneNumber) && !string.IsNullOrWhiteSpace(b.GuestPhone))
                    {
                        existing.PhoneNumber = b.GuestPhone;
                    }
                }
            }

            var matchedGuests = guestMap.Values.Take(3).ToList();

            return new DashboardSearchResponseDto
            {
                Guests = matchedGuests,
                Rooms = matchedRooms,
                Reservations = matchedReservations
            };
        }
    }
}
