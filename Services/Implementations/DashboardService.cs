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
        IWeatherService weatherService,
        ILogger<DashboardService> logger) : IDashboardService
    {
        private readonly ApplicationDbContext _dbContext = dbContext;
        private readonly UserManager<ApplicationUser> _userManager = userManager;
        private readonly IWeatherService _weatherService = weatherService;
        private readonly ILogger<DashboardService> _logger = logger;

        private static readonly HashSet<string> SensitiveAuditCategories = new(StringComparer.OrdinalIgnoreCase)
        {
            "Security",
            "Authentication",
            "Users",
            "UsersManagement",
            "Roles",
            "Permissions",
            "SystemSettings",
            "Finance",
            "Staff"
        };

        public async Task<DashboardOverviewResponseDto> GetDashboardOverviewAsync(
            ClaimsPrincipal userPrincipal,
            string? period = null,
            CancellationToken cancellationToken = default)
        {
            var user = await _userManager.GetUserAsync(userPrincipal);
            var roles = user is not null ? (await _userManager.GetRolesAsync(user)).ToList() : [];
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
            var localHotelTime = BdTimeHelper.NowBd();
            var today = DateOnly.FromDateTime(localHotelTime);
            var yesterday = today.AddDays(-1);

            // =========================================================
            // 0. HOTEL SETTINGS, WEATHER & REPORTING PERIOD
            // =========================================================
            var hotelSettings = await _dbContext.SystemSettings
                .AsNoTracking()
                .Where(s => s.Key.StartsWith("Hotel_"))
                .ToDictionaryAsync(s => s.Key, s => s.Value, cancellationToken);

            var propertyName = hotelSettings.GetValueOrDefault("Hotel_Name", "Hotel Velora");
            var propertyTagline = hotelSettings.GetValueOrDefault("Hotel_Tagline", "Luxury Hospitality & PMS Command Center");
            var hotelAddress = hotelSettings.GetValueOrDefault("Hotel_Address", "Sobujbag, Savar Bus Stand, Savar, Dhaka, Bangladesh");
            var currency = hotelSettings.GetValueOrDefault("Hotel_Currency", "BDT");

            var weatherTask = _weatherService.GetWeatherForAddressAsync(hotelAddress, cancellationToken);

            var window = ResolvePeriodWindow(period, today, localHotelTime);

            // =========================================================
            // 1. PHYSICAL ROOMS INVENTORY (AUTHORITATIVE)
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

            var outOfServiceRooms = maintenanceRooms + blockedRooms;
            var sellableRooms = Math.Max(0, totalPhysicalRooms - outOfServiceRooms);

            var statusCounts = new List<(string Status, int Count, string Color, string Href)>
            {
                (Statuses.Available, availableRooms, "emerald", "/pms/rooms?status=Available"),
                (Statuses.Occupied, occupiedRooms, "sky", "/pms/rooms?status=Occupied"),
                (Statuses.Cleaning, cleaningRooms, "amber", "/pms/housekeeping/tasks"),
                (Statuses.Maintenance, maintenanceRooms, "purple", "/pms/maintenance/work-orders"),
                (Statuses.Blocked, blockedRooms, "rose", "/pms/rooms?status=Blocked")
            };

            var roomStatuses = statusCounts.Select(s => new RoomStatusDistributionDto
            {
                Status = s.Status,
                Count = s.Count,
                Percentage = totalPhysicalRooms > 0 ? Math.Round((double)s.Count / totalPhysicalRooms * 100, 1) : 0,
                ColorClass = s.Color,
                NavigationHref = s.Href
            }).ToList();

            // =========================================================
            // 2. BOOKINGS, FOLIO BALANCES & ROOM SERVICE ORDERS
            // =========================================================
            var dbBookings = await _dbContext.Bookings
                .AsNoTracking()
                .Include(b => b.Room)
                .Include(b => b.FolioCharges)
                .Include(b => b.FolioPayments)
                .OrderByDescending(b => b.CreatedAt)
                .ToListAsync(cancellationToken);

            var roomOrders = await _dbContext.RoomServiceOrders
                .AsNoTracking()
                .OrderByDescending(o => o.OrderTime)
                .ToListAsync(cancellationToken);

            var ordersByBooking = roomOrders
                .Where(o => o.BookingId.HasValue)
                .GroupBy(o => o.BookingId!.Value)
                .ToDictionary(g => g.Key, g => g.ToList());

            // Occupancy computation (live key ratio for today, night-utilization average for week/month)
            double currentOccupancy;
            double previousOccupancy;

            if (window.NormPeriod == "today")
            {
                currentOccupancy = sellableRooms > 0
                    ? Math.Round((double)occupiedRooms / sellableRooms * 100, 1)
                    : 0.0;

                var prevOccCount = CountOccupiedRoomNights(dbBookings, yesterday, yesterday);
                previousOccupancy = sellableRooms > 0
                    ? Math.Round((double)prevOccCount / sellableRooms * 100, 1)
                    : 0.0;
            }
            else
            {
                int totalDays = Math.Max(1, window.EndDate.DayNumber - window.StartDate.DayNumber + 1);
                int occupiedNightsInPeriod = CountOccupiedRoomNights(dbBookings, window.StartDate, window.EndDate);
                currentOccupancy = (sellableRooms * totalDays) > 0
                    ? Math.Round((double)occupiedNightsInPeriod / (sellableRooms * totalDays) * 100, 1)
                    : 0.0;

                int prevTotalDays = Math.Max(1, window.PrevEndDate.DayNumber - window.PrevStartDate.DayNumber + 1);
                int prevOccupiedNights = CountOccupiedRoomNights(dbBookings, window.PrevStartDate, window.PrevEndDate);
                previousOccupancy = (sellableRooms * prevTotalDays) > 0
                    ? Math.Round((double)prevOccupiedNights / (sellableRooms * prevTotalDays) * 100, 1)
                    : 0.0;
            }

            var occupancyChange = Math.Round(currentOccupancy - previousOccupancy, 1);

            // Real arrivals for selected period
            var realArrivals = dbBookings
                .Where(b => b.CheckInDate >= window.StartDate && b.CheckInDate <= window.EndDate && b.Status != BookingStatus.Cancelled)
                .OrderBy(b => b.CheckInDate)
                .ThenBy(b => b.ArrivalTime ?? "14:00")
                .Select(b =>
                {
                    ordersByBooking.TryGetValue(b.Id, out var linkedOrders);
                    var folio = ComputeFolioNumbers(b, linkedOrders ?? []);
                    return new ArrivalItemDto
                    {
                        Id = b.Id.ToString(),
                        ReservationNumber = $"VEL-{b.Id.ToString()[..8].ToUpperInvariant()}",
                        GuestName = b.GuestName,
                        GuestEmail = b.GuestEmail,
                        GuestPhone = b.GuestPhone,
                        AssignedRoomNumber = b.Room?.RoomNumber,
                        RoomCategory = b.Room?.Category ?? "Deluxe",
                        ExpectedArrivalTime = BdTimeHelper.NormalizeToBdAmPm(b.ArrivalTime, "2:00 PM"),
                        GuestsCount = b.GuestsCount,
                        CheckInStatus = b.Status == BookingStatus.CheckedIn || b.Status == BookingStatus.Completed ||
                                        (b.Status == BookingStatus.Confirmed && b.Room?.Status == Statuses.Occupied && b.CheckInDate <= today)
                            ? "CheckedIn"
                            : "Pending",
                        CheckInDate = b.CheckInDate,
                        CheckOutDate = b.CheckOutDate,
                        TotalPrice = folio.TotalCharges,
                        PaymentStatus = folio.PaymentStatus
                    };
                })
                .ToList();

            // Real departures for selected period
            var realDepartures = dbBookings
                .Where(b => b.CheckOutDate >= window.StartDate && b.CheckOutDate <= window.EndDate && b.Status != BookingStatus.Cancelled)
                .OrderBy(b => b.CheckOutDate)
                .Select(b =>
                {
                    ordersByBooking.TryGetValue(b.Id, out var linkedOrders);
                    var folio = ComputeFolioNumbers(b, linkedOrders ?? []);
                    return new DepartureItemDto
                    {
                        Id = b.Id.ToString(),
                        ReservationNumber = $"VEL-{b.Id.ToString()[..8].ToUpperInvariant()}",
                        GuestName = b.GuestName,
                        AssignedRoomNumber = b.Room?.RoomNumber,
                        RoomCategory = b.Room?.Category ?? "Deluxe",
                        DepartureTime = "12:00 PM",
                        FolioStatus = folio.BalanceDue <= 0m ? "Settled" : "BalanceDue",
                        CheckOutStatus = b.Status == BookingStatus.Completed ? "Completed" : "Pending",
                        CheckInDate = b.CheckInDate,
                        CheckOutDate = b.CheckOutDate,
                        TotalPrice = folio.TotalCharges,
                        OutstandingBalance = folio.BalanceDue
                    };
                })
                .ToList();

            // Upcoming reservations forward from tomorrow
            var realUpcoming = dbBookings
                .Where(b => b.CheckInDate > today && b.Status != BookingStatus.Cancelled && b.Status != BookingStatus.NoShow)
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

            var activeReservations = dbBookings.Count(b => b.Status != BookingStatus.Cancelled && b.Status != BookingStatus.NoShow && b.CheckInDate <= window.EndDate && b.CheckOutDate >= window.StartDate);
            var confirmedReservations = dbBookings.Count(b => b.Status == BookingStatus.Confirmed && b.CheckInDate <= window.EndDate && b.CheckOutDate >= window.StartDate);
            var pendingReservations = dbBookings.Count(b => b.Status == BookingStatus.PendingPayment && b.CheckInDate <= window.EndDate);
            var cancelledReservations = dbBookings.Count(b => b.Status == BookingStatus.Cancelled && b.CheckInDate <= window.EndDate && b.CheckInDate >= window.StartDate);
            var noShowReservations = dbBookings.Count(b => b.Status == BookingStatus.NoShow && b.CheckInDate <= window.EndDate && b.CheckInDate >= window.StartDate);

            // =========================================================
            // 3. PERIOD-COHERENT REVENUE, ADR, REVPAR & FINANCIALS
            // =========================================================
            var financeTransactions = await _dbContext.FinanceTransactions
                .AsNoTracking()
                .ToListAsync(cancellationToken);

            var folioPayments = await _dbContext.FolioPayments
                .AsNoTracking()
                .ToListAsync(cancellationToken);

            decimal? periodRealizedRevenue = null;
            decimal? periodRoomRevenue = null;
            decimal? periodServiceRevenue = null;
            decimal? adr = null;
            decimal? revPar = null;
            double? revenueChangePct = null;
            decimal? periodTotalExpenses = null;
            decimal? periodPayrollExpenses = null;
            decimal? periodOperationalExpenses = null;
            double? expensesChangePct = null;
            FinancialOverviewDto? financials = null;

            if (canViewFinancials)
            {
                var roomRev = ComputeProRatedRoomRevenue(dbBookings, window.StartDate, window.EndDate);
                var serviceRev = SumPaidServiceRevenue(roomOrders, window.StartDate, window.EndDate);
                var otherIncome = financeTransactions
                    .Where(ft => ft.Type == "Income" &&
                                 ft.Category != "RoomBooking" &&
                                 ft.Category != "RoomService" &&
                                 DateOnly.FromDateTime(BdTimeHelper.ToBdTime(ft.TransactionDate)) >= window.StartDate &&
                                 DateOnly.FromDateTime(BdTimeHelper.ToBdTime(ft.TransactionDate)) <= window.EndDate)
                    .Sum(ft => ft.Amount);

                periodRoomRevenue = roomRev;
                periodServiceRevenue = serviceRev;
                periodRealizedRevenue = roomRev + serviceRev + otherIncome;

                var periodExp = ComputeExpenseBreakdown(financeTransactions, window.StartDate, window.EndDate);
                periodTotalExpenses = periodExp.TotalExpenses;
                periodPayrollExpenses = periodExp.PayrollExpenses;
                periodOperationalExpenses = periodExp.OperationalExpenses;

                var prevExp = ComputeExpenseBreakdown(financeTransactions, window.PrevStartDate, window.PrevEndDate).TotalExpenses;
                if (prevExp > 0m)
                {
                    expensesChangePct = Math.Round(
                        (double)(periodExp.TotalExpenses - prevExp) / (double)prevExp * 100,
                        1);
                }

                if (window.NormPeriod == "today")
                {
                    adr = occupiedRooms > 0 ? Math.Round(roomRev / occupiedRooms, 0) : 0m;
                    revPar = sellableRooms > 0 ? Math.Round(roomRev / sellableRooms, 0) : 0m;
                }
                else
                {
                    int daysInPeriod = Math.Max(1, window.EndDate.DayNumber - window.StartDate.DayNumber + 1);
                    int occupiedNights = CountOccupiedRoomNights(dbBookings, window.StartDate, window.EndDate);
                    adr = occupiedNights > 0 ? Math.Round(roomRev / occupiedNights, 0) : 0m;
                    revPar = (sellableRooms * daysInPeriod) > 0
                        ? Math.Round(roomRev / (sellableRooms * daysInPeriod), 0)
                        : 0m;
                }

                // Compare strictly paid period revenue against previous period paid revenue (no synthetic fallback)
                var prevPeriodRev = ComputeProRatedRoomRevenue(dbBookings, window.PrevStartDate, window.PrevEndDate)
                                    + SumPaidServiceRevenue(roomOrders, window.PrevStartDate, window.PrevEndDate);

                if (prevPeriodRev > 0)
                {
                    revenueChangePct = Math.Round(
                        (double)(periodRealizedRevenue.Value - prevPeriodRev) / (double)prevPeriodRev * 100,
                        1);
                }

                financials = BuildFinancialOverview(
                    window,
                    today,
                    sellableRooms,
                    dbBookings,
                    roomOrders,
                    ordersByBooking,
                    financeTransactions,
                    folioPayments,
                    periodRealizedRevenue.Value,
                    roomRev,
                    serviceRev,
                    otherIncome);
            }

            // =========================================================
            // 4. OPERATIONAL DEPARTMENTS, EXECUTIVE PULSE & GOVERNANCE
            // =========================================================
            var departments = await BuildDepartmentsOverviewAsync(
                window.StartDate,
                window.EndDate,
                cleaningRooms,
                roomOrders,
                periodServiceRevenue ?? 0m,
                cancellationToken);

            var executive = await BuildExecutivePulseAsync(today, window.StartDate, window.EndDate, cancellationToken);

            SystemGovernanceDto? governance = isSuperAdmin
                ? await BuildSystemGovernanceAsync(cancellationToken)
                : null;

            // =========================================================
            // 5. RECENT ACTIVITIES & ACTION ALERTS
            // =========================================================
            var dbAuditLogs = await _dbContext.AuditLogs
                .AsNoTracking()
                .OrderByDescending(a => a.Timestamp)
                .Take(10)
                .ToListAsync(cancellationToken);

            var activities = dbAuditLogs.Select(MapAuditLogItem).ToList();

            var pendingActions = BuildPendingActions(
                window.PeriodTitlePrefix,
                arrivalsPending,
                departuresPending,
                departments.Housekeeping.RoomsRequiringCleaning,
                departments.Maintenance.CriticalIssues,
                maintenanceRooms,
                departments.Inventory.LowStockItems,
                departments.Inventory.OutOfStockItems,
                executive,
                governance);

            var weather = await weatherTask;

            // =========================================================
            // 6. ASSEMBLE RESPONSE ENVELOPE
            // =========================================================
            return new DashboardOverviewResponseDto
            {
                PropertyName = propertyName,
                PropertyTagline = propertyTagline,
                Timezone = "Asia/Dhaka (UTC+6)",
                Currency = currency,
                CurrencySymbol = currency == "USD" ? "$" : "৳",
                GeneratedAtUtc = DateTime.UtcNow,
                LocalHotelTime = localHotelTime,
                CurrentDateFormatted = window.PeriodSubtitle,
                Period = window.NormPeriod,
                PeriodTitlePrefix = window.PeriodTitlePrefix,
                ComparisonPeriodLabel = window.ComparisonPeriodLabel,
                PeriodSubtitle = window.PeriodSubtitle,
                HotelAddress = hotelAddress,
                Weather = weather,
                UserContext = new UserContextDto
                {
                    UserId = user?.Id ?? string.Empty,
                    FullName = user?.FullName ?? (userPrincipal.Identity?.Name ?? "Hotel Staff"),
                    Email = user?.Email ?? string.Empty,
                    Roles = roles,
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
                    RevenueChangePercentage = revenueChangePct,
                    TodaysExpenses = periodTotalExpenses,
                    TodaysPayrollExpenses = periodPayrollExpenses,
                    TodaysOperationalExpenses = periodOperationalExpenses,
                    ExpensesChangePercentage = expensesChangePct,
                    AverageDailyRate = adr,
                    RevPar = revPar,
                    PeriodTitlePrefix = window.PeriodTitlePrefix,
                    ComparisonPeriodLabel = window.ComparisonPeriodLabel,
                    PeriodSubtitle = window.PeriodSubtitle,
                    CanViewFinancials = canViewFinancials
                },
                RoomStatuses = roomStatuses,
                TodaysArrivals = realArrivals,
                TodaysDepartures = realDepartures,
                UpcomingReservations = realUpcoming,
                Financials = financials,
                Departments = departments,
                Executive = executive,
                Governance = governance,
                RecentActivities = activities,
                PendingActions = pendingActions
            };
        }

        private async Task<DepartmentOverviewsDto> BuildDepartmentsOverviewAsync(
            DateOnly startDate,
            DateOnly endDate,
            int cleaningRooms,
            List<RoomServiceOrder> roomOrders,
            decimal periodServiceRevenue,
            CancellationToken cancellationToken)
        {
            var hkTasks = await _dbContext.HousekeepingTasks
                .AsNoTracking()
                .OrderByDescending(t => t.CreatedAt)
                .ToListAsync(cancellationToken);

            var roomsNeedingClean = Math.Max(cleaningRooms, hkTasks.Count(t => t.Status == "Pending"));
            var roomsBeingCleaned = hkTasks.Count(t => t.Status == "InProgress");
            var roomsInspection = hkTasks.Count(t => t.Status == "Inspection");
            var completedHkInPeriod = hkTasks.Count(t =>
                t.Status == "Clean" &&
                t.CompletedAt.HasValue &&
                DateOnly.FromDateTime(BdTimeHelper.ToBdTime(t.CompletedAt.Value)) >= startDate &&
                DateOnly.FromDateTime(BdTimeHelper.ToBdTime(t.CompletedAt.Value)) <= endDate);
            var overdueTasks = hkTasks.Count(t => t.IsOverdue && t.Status != "Clean");

            var activeHkTasks = hkTasks
                .Where(t => t.Status != "Clean")
                .Take(4)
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
            var resolvedMaintInPeriod = maintenanceOrders.Count(m =>
                m.Status == "Resolved" &&
                m.ResolvedAt.HasValue &&
                DateOnly.FromDateTime(BdTimeHelper.ToBdTime(m.ResolvedAt.Value)) >= startDate &&
                DateOnly.FromDateTime(BdTimeHelper.ToBdTime(m.ResolvedAt.Value)) <= endDate);

            var activeMaintOrders = maintenanceOrders
                .Where(m => m.Status != "Resolved")
                .Take(4)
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

            var pendingRoomOrders = roomOrders.Count(o => o.Status == "Pending");
            var inPrepRoomOrders = roomOrders.Count(o => o.Status == "InPreparation");
            var deliveredInPeriod = roomOrders.Count(o =>
                o.Status == "Delivered" &&
                DateOnly.FromDateTime(BdTimeHelper.ToBdTime(o.OrderTime)) >= startDate &&
                DateOnly.FromDateTime(BdTimeHelper.ToBdTime(o.OrderTime)) <= endDate);

            var activeRoomOrders = roomOrders
                .Where(o => o.Status != "Delivered" && o.Status != "Cancelled")
                .Take(4)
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
                .Take(4)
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

            var pendingInvFundRequests = await _dbContext.FundRequests
                .AsNoTracking()
                .CountAsync(f => f.Status == "Pending" && f.Category == "InventoryPurchase", cancellationToken);

            var approvedAwaitingReceiving = await _dbContext.FundRequests
                .AsNoTracking()
                .CountAsync(f => f.Status == "Approved" && f.Category == "InventoryPurchase", cancellationToken);

            return new DepartmentOverviewsDto
            {
                Housekeeping = new HousekeepingOverviewDto
                {
                    CanAccess = true,
                    RoomsRequiringCleaning = roomsNeedingClean,
                    RoomsBeingCleaned = roomsBeingCleaned,
                    RoomsAwaitingInspection = roomsInspection,
                    CompletedTasksToday = completedHkInPeriod,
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
                    RecentlyCompleted = resolvedMaintInPeriod,
                    CriticalAndOpenIssues = activeMaintOrders
                },
                RoomService = new RoomServiceOverviewDto
                {
                    CanAccess = true,
                    PendingOrders = pendingRoomOrders,
                    InProgressOrders = inPrepRoomOrders,
                    DeliveredOrders = deliveredInPeriod,
                    OutstandingServiceRequests = pendingRoomOrders + inPrepRoomOrders,
                    TotalOrdersToday = roomOrders.Count(o =>
                        o.Status != "Cancelled" &&
                        DateOnly.FromDateTime(BdTimeHelper.ToBdTime(o.OrderTime)) >= startDate &&
                        DateOnly.FromDateTime(BdTimeHelper.ToBdTime(o.OrderTime)) <= endDate),
                    TotalFnbRevenueToday = periodServiceRevenue,
                    ActiveOrders = activeRoomOrders
                },
                Inventory = new InventoryOverviewDto
                {
                    CanAccess = true,
                    LowStockItems = lowStock,
                    OutOfStockItems = outOfStock,
                    PendingPurchaseRequests = pendingInvFundRequests,
                    PendingGoodsReceiving = approvedAwaitingReceiving,
                    CriticalStockItems = criticalStock
                }
            };
        }

        private async Task<ExecutivePulseDto> BuildExecutivePulseAsync(
            DateOnly today,
            DateOnly startDate,
            DateOnly endDate,
            CancellationToken cancellationToken)
        {
            var pendingFunds = await _dbContext.FundRequests
                .AsNoTracking()
                .Where(f => f.Status == "Pending")
                .OrderByDescending(f => f.CreatedAt)
                .ToListAsync(cancellationToken);

            var recentFundDtos = pendingFunds
                .Take(4)
                .Select(f => new FundRequestSummaryDto
                {
                    Id = f.Id.ToString(),
                    RequestCode = f.RequestCode,
                    Title = f.Title,
                    DepartmentName = string.IsNullOrWhiteSpace(f.DepartmentName) ? "General" : f.DepartmentName,
                    Category = f.Category,
                    Amount = f.Amount,
                    Status = f.Status,
                    CreatedAtLabel = BdTimeHelper.FormatBdShortDateTime(f.CreatedAt)
                })
                .ToList();

            var contactMessages = await _dbContext.ContactMessages
                .AsNoTracking()
                .Select(c => new { c.Status, c.CreatedAt })
                .ToListAsync(cancellationToken);

            var unreadInquiries = contactMessages.Count(c => c.Status == ContactStatus.Pending);
            var inquiriesInPeriod = contactMessages.Count(c =>
            {
                var d = DateOnly.FromDateTime(BdTimeHelper.ToBdTime(c.CreatedAt));
                return d >= startDate && d <= endDate;
            });

            var reviews = await _dbContext.Reviews
                .AsNoTracking()
                .Select(r => new { r.Rating, r.CreatedAt })
                .ToListAsync(cancellationToken);

            var avgRating = reviews.Count > 0 ? Math.Round(reviews.Average(r => r.Rating), 1) : 0.0;
            var lowRatingCutoff = DateTime.UtcNow.AddDays(-30);
            var lowRatings30d = reviews.Count(r => r.Rating <= 3 && r.CreatedAt >= lowRatingCutoff);

            var staffList = await _dbContext.StaffMembers
                .AsNoTracking()
                .Select(s => new { s.Id, s.Status })
                .ToListAsync(cancellationToken);

            var activeStaffCount = staffList.Count(s => string.Equals(s.Status, "Active", StringComparison.OrdinalIgnoreCase));
            var payrollEligibleIds = staffList
                .Where(s =>
                    !string.Equals(s.Status, "Terminated", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(s.Status, "Suspended", StringComparison.OrdinalIgnoreCase))
                .Select(s => s.Id)
                .ToList();
            var onLeaveStaff = staffList.Count(s => string.Equals(s.Status, "On Leave", StringComparison.OrdinalIgnoreCase));

            var currentPayPeriod = $"{today.Year:D4}-{today.Month:D2}";
            var paidStaffIds = await _dbContext.SalaryPayments
                .AsNoTracking()
                .Where(sp => sp.PayPeriod == currentPayPeriod && sp.Status == "Paid")
                .Select(sp => sp.StaffMemberId)
                .Distinct()
                .ToListAsync(cancellationToken);

            var unpaidPayrollCount = payrollEligibleIds.Count(id => !paidStaffIds.Contains(id));

            var activeOffersCount = await _dbContext.Offers
                .AsNoTracking()
                .CountAsync(o => o.IsActive, cancellationToken);

            return new ExecutivePulseDto
            {
                PendingFundRequestsCount = pendingFunds.Count,
                PendingFundRequestsAmount = pendingFunds.Sum(f => f.Amount),
                RecentPendingFundRequests = recentFundDtos,
                UnreadInquiriesCount = unreadInquiries,
                TotalInquiriesInPeriod = inquiriesInPeriod,
                AverageGuestRating = avgRating,
                TotalReviewsCount = reviews.Count,
                RecentLowRatingCount = lowRatings30d,
                TotalStaffCount = staffList.Count,
                ActiveStaffCount = activeStaffCount,
                OnLeaveStaffCount = onLeaveStaff,
                UnpaidPayrollCountThisMonth = unpaidPayrollCount,
                ActiveOffersCount = activeOffersCount
            };
        }

        private async Task<SystemGovernanceDto> BuildSystemGovernanceAsync(CancellationToken cancellationToken)
        {
            var cutoff24h = DateTime.UtcNow.AddHours(-24);

            var serverErrors24h = await _dbContext.SystemLogs
                .AsNoTracking()
                .CountAsync(s => s.Timestamp >= cutoff24h && (s.LogLevel == "Error" || s.LogLevel == "Fatal"), cancellationToken);

            var serverWarnings24h = await _dbContext.SystemLogs
                .AsNoTracking()
                .CountAsync(s => s.Timestamp >= cutoff24h && s.LogLevel == "Warning", cancellationToken);

            var totalClientErrors = await _dbContext.ClientErrorLogs
                .AsNoTracking()
                .CountAsync(cancellationToken);

            var unhandledClientErrors24h = await _dbContext.ClientErrorLogs
                .AsNoTracking()
                .CountAsync(c => c.Timestamp >= cutoff24h && !c.Handled, cancellationToken);

            var nowOffset = DateTimeOffset.UtcNow;
            var totalUsersCount = await _dbContext.Users
                .AsNoTracking()
                .CountAsync(cancellationToken);

            var lockedOutUsersCount = await _dbContext.Users
                .AsNoTracking()
                .CountAsync(u => u.LockoutEnd.HasValue && u.LockoutEnd > nowOffset, cancellationToken);

            var privilegedRoleNames = new[]
            {
                Roles.SuperAdmin,
                Roles.Admin,
                Roles.FrontDeskManager,
                Roles.HotelServiceManager,
                Roles.RestaurantManager,
                Roles.FinanceManager
            };

            var privilegedRoleIds = await _dbContext.Roles
                .AsNoTracking()
                .Where(r => r.Name != null && privilegedRoleNames.Contains(r.Name))
                .Select(r => r.Id)
                .ToListAsync(cancellationToken);

            var privilegedUsersCount = privilegedRoleIds.Count > 0
                ? await _dbContext.UserRoles
                    .AsNoTracking()
                    .Where(ur => privilegedRoleIds.Contains(ur.RoleId))
                    .Select(ur => ur.UserId)
                    .Distinct()
                    .CountAsync(cancellationToken)
                : 0;

            var recentAudits = await _dbContext.AuditLogs
                .AsNoTracking()
                .OrderByDescending(a => a.Timestamp)
                .Take(100)
                .ToListAsync(cancellationToken);

            var failedLogins24h = recentAudits.Count(a =>
                a.Timestamp >= cutoff24h &&
                string.Equals(a.Action, "LoginFailed", StringComparison.OrdinalIgnoreCase));

            var sensitiveEvents = recentAudits
                .Where(a => SensitiveAuditCategories.Contains(a.Category) ||
                            string.Equals(a.Action, "LoginFailed", StringComparison.OrdinalIgnoreCase))
                .ToList();

            var sensitiveCount24h = sensitiveEvents.Count(a => a.Timestamp >= cutoff24h);

            return new SystemGovernanceDto
            {
                ServerErrors24h = serverErrors24h,
                ServerWarnings24h = serverWarnings24h,
                TotalClientErrors = totalClientErrors,
                UnhandledClientErrors24h = unhandledClientErrors24h,
                TotalUsersCount = totalUsersCount,
                PrivilegedUsersCount = privilegedUsersCount,
                LockedOutUsersCount = lockedOutUsersCount,
                FailedLogins24h = failedLogins24h,
                SensitiveAuditCount24h = sensitiveCount24h,
                RecentSecurityEvents = sensitiveEvents.Take(5).Select(MapAuditLogItem).ToList()
            };
        }

        private static FinancialOverviewDto BuildFinancialOverview(
            PeriodWindow window,
            DateOnly today,
            int sellableRooms,
            List<Booking> dbBookings,
            List<RoomServiceOrder> roomOrders,
            Dictionary<Guid, List<RoomServiceOrder>> ordersByBooking,
            List<FinanceTransaction> financeTransactions,
            List<FolioPayment> folioPayments,
            decimal periodRealizedRevenue,
            decimal periodRoomRevenue,
            decimal periodServiceRevenue,
            decimal periodOtherIncome)
        {
            var dailyTrends = new List<RevenueTrendPointDto>();
            for (int i = 6; i >= 0; i--)
            {
                var targetDate = today.AddDays(-i);
                var dayRoomRev = ComputeProRatedRoomRevenue(dbBookings, targetDate, targetDate);
                var dayOrders = SumPaidServiceRevenue(roomOrders, targetDate, targetDate);
                var dayExp = ComputeExpenseBreakdown(financeTransactions, targetDate, targetDate);
                var dayOccupied = CountOccupiedRoomNights(dbBookings, targetDate, targetDate);
                var dayOccRate = sellableRooms > 0 ? Math.Round((double)dayOccupied / sellableRooms * 100, 1) : 0.0;

                dailyTrends.Add(new RevenueTrendPointDto
                {
                    PeriodLabel = targetDate.ToString("ddd, dd MMM"),
                    RoomRevenue = dayRoomRev,
                    ServiceRevenue = dayOrders,
                    PayrollExpenses = dayExp.PayrollExpenses,
                    OperationalExpenses = dayExp.OperationalExpenses,
                    OccupancyRate = dayOccRate
                });
            }

            var weeklyTrends = new List<RevenueTrendPointDto>();
            for (int w = 3; w >= 0; w--)
            {
                var weekEnd = today.AddDays(-w * 7);
                var weekStart = weekEnd.AddDays(-6);
                var weekRoomRev = ComputeProRatedRoomRevenue(dbBookings, weekStart, weekEnd);
                var weekOrders = SumPaidServiceRevenue(roomOrders, weekStart, weekEnd);
                var weekExp = ComputeExpenseBreakdown(financeTransactions, weekStart, weekEnd);
                var weekOccNights = CountOccupiedRoomNights(dbBookings, weekStart, weekEnd);
                var weekOccRate = (sellableRooms * 7) > 0
                    ? Math.Round((double)weekOccNights / (sellableRooms * 7) * 100, 1)
                    : 0.0;

                weeklyTrends.Add(new RevenueTrendPointDto
                {
                    PeriodLabel = $"Wk of {weekStart:dd MMM}",
                    RoomRevenue = Math.Round(weekRoomRev, 0),
                    ServiceRevenue = Math.Round(weekOrders, 0),
                    PayrollExpenses = Math.Round(weekExp.PayrollExpenses, 0),
                    OperationalExpenses = Math.Round(weekExp.OperationalExpenses, 0),
                    OccupancyRate = weekOccRate
                });
            }

            var monthlyTrends = new List<RevenueTrendPointDto>();
            for (int m = 5; m >= 0; m--)
            {
                var targetMonth = today.ToDateTime(TimeOnly.MinValue).AddMonths(-m);
                var mStart = new DateOnly(targetMonth.Year, targetMonth.Month, 1);
                var mEnd = mStart.AddMonths(1).AddDays(-1);
                var mDays = Math.Max(1, mEnd.DayNumber - mStart.DayNumber + 1);

                var monthRoomRev = ComputeProRatedRoomRevenue(dbBookings, mStart, mEnd);
                var monthOrders = SumPaidServiceRevenue(roomOrders, mStart, mEnd);
                var monthExp = ComputeExpenseBreakdown(financeTransactions, mStart, mEnd);
                var mOccNights = CountOccupiedRoomNights(dbBookings, mStart, mEnd);
                var mOccRate = (sellableRooms * mDays) > 0
                    ? Math.Round((double)mOccNights / (sellableRooms * mDays) * 100, 1)
                    : 0.0;

                monthlyTrends.Add(new RevenueTrendPointDto
                {
                    PeriodLabel = targetMonth.ToString("MMM yyyy"),
                    RoomRevenue = Math.Round(monthRoomRev, 0),
                    ServiceRevenue = Math.Round(monthOrders, 0),
                    PayrollExpenses = Math.Round(monthExp.PayrollExpenses, 0),
                    OperationalExpenses = Math.Round(monthExp.OperationalExpenses, 0),
                    OccupancyRate = mOccRate
                });
            }

            var monthStart = new DateOnly(today.Year, today.Month, 1);
            var monthEnd = monthStart.AddMonths(1).AddDays(-1);
            var monthlyRevenue = ComputeProRatedRoomRevenue(dbBookings, monthStart, monthEnd)
                                 + SumPaidServiceRevenue(roomOrders, monthStart, monthEnd);

            var periodExpBreakdown = ComputeExpenseBreakdown(financeTransactions, window.StartDate, window.EndDate);
            var monthlyExpenses = ComputeExpenseBreakdown(financeTransactions, monthStart, monthEnd).TotalExpenses;

            var periodRefundRows = folioPayments
                .Where(fp => string.Equals(fp.TransactionType, "Refund", StringComparison.OrdinalIgnoreCase) &&
                             DateOnly.FromDateTime(BdTimeHelper.ToBdTime(fp.PaidAt)) >= window.StartDate &&
                             DateOnly.FromDateTime(BdTimeHelper.ToBdTime(fp.PaidAt)) <= window.EndDate)
                .ToList();

            var outstandingGuestBalances = dbBookings
                .Where(b => b.Status != BookingStatus.Cancelled && b.Status != BookingStatus.NoShow)
                .Sum(b =>
                {
                    ordersByBooking.TryGetValue(b.Id, out var linkedOrders);
                    return ComputeFolioNumbers(b, linkedOrders ?? []).BalanceDue;
                });

            return new FinancialOverviewDto
            {
                CanAccess = true,
                PeriodLabel = window.ShortLabel,
                TodaysRevenue = periodRealizedRevenue,
                MonthlyRevenue = monthlyRevenue,
                RoomRevenue = periodRoomRevenue,
                ServiceRevenue = periodServiceRevenue,
                OtherIncome = periodOtherIncome,
                TotalPaymentsCollected = periodRealizedRevenue,
                OutstandingGuestBalances = outstandingGuestBalances,
                Refunds = periodRefundRows.Sum(r => r.Amount),
                RefundsCount = periodRefundRows.Count,
                Expenses = periodExpBreakdown.TotalExpenses,
                PayrollExpenses = periodExpBreakdown.PayrollExpenses,
                OperationalExpenses = periodExpBreakdown.OperationalExpenses,
                MonthlyExpenses = monthlyExpenses,
                ExpensesCount = periodExpBreakdown.Count,
                TopExpenseCategory = periodExpBreakdown.TopCategory,
                TopExpenseCategoryAmount = periodExpBreakdown.TopCategoryAmount,
                DailyTrends = dailyTrends,
                WeeklyTrends = weeklyTrends,
                MonthlyTrends = monthlyTrends
            };
        }

        private static List<PendingActionAlertDto> BuildPendingActions(
            string periodTitlePrefix,
            int arrivalsPending,
            int departuresPending,
            int roomsNeedingClean,
            int criticalMaint,
            int maintenanceRooms,
            int lowStock,
            int outOfStock,
            ExecutivePulseDto executive,
            SystemGovernanceDto? governance)
        {
            var pendingActions = new List<PendingActionAlertDto>();

            if (arrivalsPending > 0)
            {
                pendingActions.Add(new PendingActionAlertDto
                {
                    Id = "act-arrivals-pending",
                    Title = $"{periodTitlePrefix} Arrivals Pending",
                    Description = $"{arrivalsPending} guest check-in(s) awaiting arrival registration.",
                    Count = arrivalsPending,
                    Severity = "warning",
                    Department = "Front Desk",
                    ActionLabel = "Arrivals",
                    ActionHref = "/pms/front-desk/arrivals"
                });
            }

            if (departuresPending > 0)
            {
                pendingActions.Add(new PendingActionAlertDto
                {
                    Id = "act-departures-pending",
                    Title = $"{periodTitlePrefix} Check-Outs Pending",
                    Description = $"{departuresPending} room(s) scheduled for departure & folio settlement.",
                    Count = departuresPending,
                    Severity = "warning",
                    Department = "Front Desk",
                    ActionLabel = "Departures",
                    ActionHref = "/pms/front-desk/departures"
                });
            }

            if (roomsNeedingClean > 0)
            {
                pendingActions.Add(new PendingActionAlertDto
                {
                    Id = "act-cleaning-pending",
                    Title = "Dirty / Turnover Rooms",
                    Description = $"{roomsNeedingClean} room(s) require housekeeping turnaround.",
                    Count = roomsNeedingClean,
                    Severity = "destructive",
                    Department = "Housekeeping",
                    ActionLabel = "Housekeeping",
                    ActionHref = "/pms/housekeeping/tasks"
                });
            }

            if (criticalMaint > 0 || maintenanceRooms > 0)
            {
                pendingActions.Add(new PendingActionAlertDto
                {
                    Id = "act-maintenance-critical",
                    Title = "Critical Maintenance",
                    Description = $"{Math.Max(criticalMaint, maintenanceRooms)} critical work order(s) or out-of-order rooms.",
                    Count = Math.Max(criticalMaint, maintenanceRooms),
                    Severity = "destructive",
                    Department = "Maintenance",
                    ActionLabel = "Work Orders",
                    ActionHref = "/pms/maintenance/work-orders"
                });
            }

            if (executive.PendingFundRequestsCount > 0)
            {
                pendingActions.Add(new PendingActionAlertDto
                {
                    Id = "act-fund-requests",
                    Title = "Fund Approvals Waiting",
                    Description = $"{executive.PendingFundRequestsCount} departmental fund request(s) awaiting decision.",
                    Count = executive.PendingFundRequestsCount,
                    Severity = "warning",
                    Department = "Finance",
                    ActionLabel = "Review Funds",
                    ActionHref = "/pms/finance/fund-requests"
                });
            }

            if (executive.UnreadInquiriesCount > 0)
            {
                pendingActions.Add(new PendingActionAlertDto
                {
                    Id = "act-inquiries",
                    Title = "Unread Guest Inquiries",
                    Description = $"{executive.UnreadInquiriesCount} guest message(s) awaiting concierge reply.",
                    Count = executive.UnreadInquiriesCount,
                    Severity = "info",
                    Department = "Front Desk",
                    ActionLabel = "Messages",
                    ActionHref = "/pms/contact-messages"
                });
            }

            if (lowStock + outOfStock > 0)
            {
                pendingActions.Add(new PendingActionAlertDto
                {
                    Id = "act-inventory-reorder",
                    Title = "Low / Out Inventory",
                    Description = $"{outOfStock} out-of-stock and {lowStock} low-stock item(s).",
                    Count = lowStock + outOfStock,
                    Severity = "info",
                    Department = "Inventory",
                    ActionLabel = "Inventory",
                    ActionHref = "/pms/inventory"
                });
            }

            if (governance is not null && (governance.ServerErrors24h > 0 || governance.UnhandledClientErrors24h > 0))
            {
                var errTotal = governance.ServerErrors24h + governance.UnhandledClientErrors24h;
                pendingActions.Add(new PendingActionAlertDto
                {
                    Id = "act-system-errors",
                    Title = "System & Client Errors (24h)",
                    Description = $"{governance.ServerErrors24h} backend and {governance.UnhandledClientErrors24h} UI errors logged.",
                    Count = errTotal,
                    Severity = "destructive",
                    Department = "Platform",
                    ActionLabel = "Inspect Logs",
                    ActionHref = "/pms/audit-logs/client-errors"
                });
            }

            return pendingActions;
        }

        private static PeriodWindow ResolvePeriodWindow(string? period, DateOnly today, DateTime localHotelTime)
        {
            var norm = (period ?? "today").Trim().ToLowerInvariant();
            if (norm != "week" && norm != "month")
            {
                norm = "today";
            }

            return norm switch
            {
                "week" => BuildWeekWindow(today),
                "month" => BuildMonthWindow(today),
                _ => new PeriodWindow(
                    "today",
                    today,
                    today,
                    today.AddDays(-1),
                    today.AddDays(-1),
                    "Today's",
                    "vs yesterday",
                    localHotelTime.ToString("dddd, dd MMMM yyyy"),
                    "Today")
            };
        }

        private static PeriodWindow BuildWeekWindow(DateOnly today)
        {
            int diffToMonday = ((int)today.DayOfWeek + 6) % 7;
            var startDate = today.AddDays(-diffToMonday);
            var endDate = startDate.AddDays(6);
            return new PeriodWindow(
                "week",
                startDate,
                endDate,
                startDate.AddDays(-7),
                startDate.AddDays(-1),
                "This Week's",
                "vs last week",
                $"Week of {startDate:dd MMM} – {endDate:dd MMM yyyy}",
                "This Week");
        }

        private static PeriodWindow BuildMonthWindow(DateOnly today)
        {
            var startDate = new DateOnly(today.Year, today.Month, 1);
            var endDate = startDate.AddMonths(1).AddDays(-1);
            var prevMonthDate = startDate.AddMonths(-1);
            var prevStartDate = new DateOnly(prevMonthDate.Year, prevMonthDate.Month, 1);
            return new PeriodWindow(
                "month",
                startDate,
                endDate,
                prevStartDate,
                startDate.AddDays(-1),
                "This Month's",
                "vs last month",
                today.ToString("MMMM yyyy"),
                "This Month");
        }

        private static int CountOccupiedRoomNights(
            IEnumerable<Booking> bookings,
            DateOnly rangeStart,
            DateOnly rangeEnd)
        {
            int total = 0;
            for (var d = rangeStart; d <= rangeEnd; d = d.AddDays(1))
            {
                total += bookings.Count(b =>
                    b.Status != BookingStatus.Cancelled &&
                    b.Status != BookingStatus.NoShow &&
                    b.CheckInDate <= d &&
                    b.CheckOutDate > d);
            }
            return total;
        }

        private static decimal ComputeProRatedRoomRevenue(
            IEnumerable<Booking> bookings,
            DateOnly rangeStart,
            DateOnly rangeEnd)
        {
            var rangeExclusiveEnd = rangeEnd.AddDays(1);
            decimal total = 0m;

            foreach (var b in bookings)
            {
                if (!IsBookingPaidForRevenue(b))
                {
                    continue;
                }

                if (b.CheckInDate == b.CheckOutDate)
                {
                    if (b.CheckInDate >= rangeStart && b.CheckInDate <= rangeEnd)
                    {
                        total += b.TotalPrice;
                    }
                    continue;
                }

                var overlapStart = b.CheckInDate > rangeStart ? b.CheckInDate : rangeStart;
                var overlapEnd = b.CheckOutDate < rangeExclusiveEnd ? b.CheckOutDate : rangeExclusiveEnd;
                var overlapNights = overlapEnd.DayNumber - overlapStart.DayNumber;
                if (overlapNights <= 0)
                {
                    continue;
                }

                var totalStayNights = Math.Max(1, b.CheckOutDate.DayNumber - b.CheckInDate.DayNumber);
                total += Math.Round((decimal)b.TotalPrice * overlapNights / totalStayNights, 0);
            }

            return total;
        }

        private static bool IsBookingPaidForRevenue(Booking b)
        {
            if (b.Status == BookingStatus.Cancelled || b.Status == BookingStatus.NoShow)
            {
                return false;
            }

            if (b.PaidAt.HasValue)
            {
                return true;
            }

            var hasPayment = b.FolioPayments.Any(p => !string.Equals(p.TransactionType, "Refund", StringComparison.OrdinalIgnoreCase));
            var isConfirmedWebsite = string.Equals(b.BookingSource, "Website", StringComparison.OrdinalIgnoreCase) &&
                                     (b.Status == BookingStatus.Confirmed || b.Status == BookingStatus.CheckedIn || b.Status == BookingStatus.Completed);

            return hasPayment || isConfirmedWebsite;
        }

        private static decimal SumPaidServiceRevenue(
            IEnumerable<RoomServiceOrder> orders,
            DateOnly rangeStart,
            DateOnly rangeEnd)
        {
            return orders
                .Where(o =>
                    o.Status != "Cancelled" &&
                    string.Equals(o.PaymentStatus, "Paid", StringComparison.OrdinalIgnoreCase) &&
                    DateOnly.FromDateTime(BdTimeHelper.ToBdTime(o.OrderTime)) >= rangeStart &&
                    DateOnly.FromDateTime(BdTimeHelper.ToBdTime(o.OrderTime)) <= rangeEnd)
                .Sum(o => o.TotalAmount);
        }

        private readonly record struct ExpenseBreakdown(
            decimal TotalExpenses,
            decimal PayrollExpenses,
            decimal OperationalExpenses,
            int Count,
            string TopCategory,
            decimal TopCategoryAmount);

        private static ExpenseBreakdown ComputeExpenseBreakdown(
            IEnumerable<FinanceTransaction> financeTransactions,
            DateOnly rangeStart,
            DateOnly rangeEnd)
        {
            var matched = financeTransactions
                .Where(ft =>
                    string.Equals(ft.Type, "Expense", StringComparison.OrdinalIgnoreCase) &&
                    DateOnly.FromDateTime(BdTimeHelper.ToBdTime(ft.TransactionDate)) >= rangeStart &&
                    DateOnly.FromDateTime(BdTimeHelper.ToBdTime(ft.TransactionDate)) <= rangeEnd)
                .ToList();

            if (matched.Count == 0)
            {
                return new ExpenseBreakdown(0m, 0m, 0m, 0, "None", 0m);
            }

            var payroll = matched
                .Where(ft => string.Equals(ft.Category, "Payroll", StringComparison.OrdinalIgnoreCase))
                .Sum(ft => ft.Amount);
            var total = matched.Sum(ft => ft.Amount);
            var operational = Math.Max(0m, total - payroll);

            var topGroup = matched
                .GroupBy(ft => string.IsNullOrWhiteSpace(ft.Category) ? "Other" : ft.Category.Trim())
                .Select(g => new { Category = g.Key, Amount = g.Sum(x => x.Amount) })
                .OrderByDescending(g => g.Amount)
                .First();

            return new ExpenseBreakdown(total, payroll, operational, matched.Count, topGroup.Category, topGroup.Amount);
        }

        private static (decimal TotalCharges, decimal BalanceDue, string PaymentStatus) ComputeFolioNumbers(
            Booking b,
            List<RoomServiceOrder> roomServiceOrders)
        {
            var roomCharges = (decimal)b.TotalPrice + b.TaxAmount;
            var incidentalCharges = b.FolioCharges.Where(c => c.Amount >= 0m).Sum(c => c.Amount);
            var chargeDiscounts = Math.Abs(b.FolioCharges.Where(c => c.Amount < 0m).Sum(c => c.Amount));
            var totalDiscounts = b.DiscountAmount + chargeDiscounts;
            var roomServiceCharges = roomServiceOrders
                .Where(o => o.Status != "Cancelled" && string.Equals(o.PaymentStatus, "RoomCharge", StringComparison.OrdinalIgnoreCase))
                .Sum(o => o.TotalAmount);

            var totalCharges = Math.Max(0m, roomCharges + incidentalCharges + roomServiceCharges - totalDiscounts);

            var paidRows = b.FolioPayments
                .Where(p => !string.Equals(p.TransactionType, "Refund", StringComparison.OrdinalIgnoreCase))
                .Sum(p => p.Amount);
            var refundRows = b.FolioPayments
                .Where(p => string.Equals(p.TransactionType, "Refund", StringComparison.OrdinalIgnoreCase))
                .Sum(p => p.Amount);

            var isLegacyWebsite = string.Equals(b.BookingSource, "Website", StringComparison.OrdinalIgnoreCase) &&
                                  (b.Status == BookingStatus.Confirmed || b.Status == BookingStatus.CheckedIn || b.Status == BookingStatus.Completed);

            if ((b.PaidAt.HasValue || isLegacyWebsite) && b.FolioPayments.Count == 0)
            {
                paidRows = Math.Max(0m, roomCharges - b.DiscountAmount);
            }

            var netPaid = paidRows - refundRows;
            var balanceDue = Math.Max(0m, totalCharges - netPaid);

            var paymentStatus = refundRows > 0m && netPaid <= 0m
                ? "Refunded"
                : balanceDue <= 0m && (netPaid > 0m || totalCharges == 0m)
                    ? "Paid"
                    : netPaid > 0m
                        ? "Partial"
                        : "Pending";

            return (totalCharges, balanceDue, paymentStatus);
        }

        private static RecentActivityItemDto MapAuditLogItem(AuditLog a)
        {
            var cat = a.Category.ToLowerInvariant();
            var type = cat switch
            {
                "frontdesk" => "checkin",
                "rooms" => "room_status",
                "maintenance" => "maintenance",
                "roomservice" => "order",
                "payments" or "billing" or "finance" => "payment",
                "housekeeping" => "housekeeping",
                "security" or "authentication" or "users" or "usersmanagement" or "roles" or "permissions" or "systemsettings" => "security",
                _ => "reservation"
            };

            var timeDiff = DateTime.UtcNow - a.Timestamp;
            var timeAgo = timeDiff.TotalMinutes < 1
                ? "Just now"
                : timeDiff.TotalMinutes < 60
                    ? $"{Math.Max(1, (int)timeDiff.TotalMinutes)}m ago"
                    : timeDiff.TotalHours < 24
                        ? $"{(int)timeDiff.TotalHours}h ago"
                        : $"{Math.Max(1, (int)timeDiff.TotalDays)}d ago";

            var href = cat switch
            {
                "frontdesk" => "/pms/front-desk/arrivals",
                "rooms" => "/pms/rooms",
                "maintenance" => "/pms/maintenance/work-orders",
                "housekeeping" => "/pms/housekeeping/tasks",
                "payments" or "billing" => "/pms/billing",
                "finance" => "/pms/finance",
                "users" or "usersmanagement" or "roles" or "permissions" or "security" or "authentication" => "/pms/audit-logs",
                "systemsettings" => "/pms/settings/hotel-info",
                "staff" => "/pms/staff",
                "communications" => "/pms/contact-messages",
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
        }

        private sealed record PeriodWindow(
            string NormPeriod,
            DateOnly StartDate,
            DateOnly EndDate,
            DateOnly PrevStartDate,
            DateOnly PrevEndDate,
            string PeriodTitlePrefix,
            string ComparisonPeriodLabel,
            string PeriodSubtitle,
            string ShortLabel);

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

            // 3. Guests (up to 3)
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
