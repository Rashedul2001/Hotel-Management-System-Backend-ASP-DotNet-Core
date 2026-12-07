using System.Text.Json.Serialization;

namespace Hotel_Management_System_Backend_dotNet.DTOs.Dashboard
{
    public class DashboardOverviewResponseDto
    {
        public string PropertyName { get; set; } = "Hotel Velora";
        public string PropertyTagline { get; set; } = "Luxury Hospitality & PMS Command Center";
        public string Timezone { get; set; } = "Asia/Dhaka (UTC+6)";
        public string Currency { get; set; } = "BDT";
        public string CurrencySymbol { get; set; } = "৳";
        public DateTime GeneratedAtUtc { get; set; } = DateTime.UtcNow;
        public DateTime LocalHotelTime { get; set; } = DateTime.UtcNow.AddHours(6);
        public string CurrentDateFormatted { get; set; } = string.Empty;
        public string Period { get; set; } = "today"; // "today" | "week" | "month"
        public string PeriodTitlePrefix { get; set; } = "Today's";
        public string ComparisonPeriodLabel { get; set; } = "vs yesterday";
        public string PeriodSubtitle { get; set; } = string.Empty;
        public string HotelAddress { get; set; } = string.Empty;

        public HotelWeatherDto? Weather { get; set; }
        public UserContextDto UserContext { get; set; } = new();
        public HotelOverviewKpisDto Kpis { get; set; } = new();
        public List<RoomStatusDistributionDto> RoomStatuses { get; set; } = [];
        public List<ArrivalItemDto> TodaysArrivals { get; set; } = [];
        public List<DepartureItemDto> TodaysDepartures { get; set; } = [];
        public List<UpcomingReservationDto> UpcomingReservations { get; set; } = [];
        public FinancialOverviewDto? Financials { get; set; }
        public DepartmentOverviewsDto Departments { get; set; } = new();
        public ExecutivePulseDto Executive { get; set; } = new();
        public SystemGovernanceDto? Governance { get; set; }
        public List<RecentActivityItemDto> RecentActivities { get; set; } = [];
        public List<PendingActionAlertDto> PendingActions { get; set; } = [];
    }

    public class UserContextDto
    {
        public string UserId { get; set; } = string.Empty;
        public string FullName { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public List<string> Roles { get; set; } = [];
        public bool IsSuperAdmin { get; set; }
        public bool IsAdmin { get; set; }
        public bool IsStaff { get; set; }
        public bool CanViewFinancials { get; set; }
    }

    public class HotelOverviewKpisDto
    {
        // 1. Total Physical Rooms
        public int TotalPhysicalRooms { get; set; }
        public int AvailableRooms { get; set; }
        public int OccupiedRooms { get; set; }
        public int CleaningRooms { get; set; }
        public int MaintenanceRooms { get; set; }
        public int BlockedRooms { get; set; }
        public int OutOfServiceRooms => MaintenanceRooms + BlockedRooms;
        public int SellableRooms => Math.Max(0, TotalPhysicalRooms - OutOfServiceRooms);

        // 2. Occupancy Rate
        public double OccupancyRate { get; set; } // e.g. 76.5%
        public double OccupancyRateYesterday { get; set; }
        public double OccupancyChangePercentage { get; set; }

        // 3. Today's Arrivals
        public int TodaysArrivalsTotal { get; set; }
        public int TodaysArrivalsCheckedIn { get; set; }
        public int TodaysArrivalsPending { get; set; }

        // 4. Today's Departures
        public int TodaysDeparturesTotal { get; set; }
        public int TodaysDeparturesCheckedOut { get; set; }
        public int TodaysDeparturesPending { get; set; }

        // 5. Active Reservations
        public int ActiveReservationsCount { get; set; }
        public int ConfirmedReservationsCount { get; set; }
        public int PendingReservationsCount { get; set; }
        public int CancelledReservationsCount { get; set; }
        public int NoShowReservationsCount { get; set; }

        // 6. Today's Revenue (null if unauthorized)
        public decimal? TodaysRealizedRevenue { get; set; }
        public decimal? TodaysRoomRevenue { get; set; }
        public decimal? TodaysServiceRevenue { get; set; }
        public double? RevenueChangePercentage { get; set; }

        // 6b. Period Operating Expenses (null if unauthorized)
        public decimal? TodaysExpenses { get; set; }
        public decimal? TodaysPayrollExpenses { get; set; }
        public decimal? TodaysOperationalExpenses { get; set; }
        public double? ExpensesChangePercentage { get; set; }

        // 7. Average Daily Rate (ADR)
        public decimal? AverageDailyRate { get; set; }

        // 8. Revenue Per Available Room (RevPAR)
        public decimal? RevPar { get; set; }

        public string PeriodTitlePrefix { get; set; } = "Today's";
        public string ComparisonPeriodLabel { get; set; } = "vs yesterday";
        public string PeriodSubtitle { get; set; } = string.Empty;

        public bool CanViewFinancials { get; set; }
    }

    public class RoomStatusDistributionDto
    {
        public string Status { get; set; } = string.Empty;
        public int Count { get; set; }
        public double Percentage { get; set; }
        public string ColorClass { get; set; } = string.Empty;
        public string NavigationHref { get; set; } = string.Empty;
    }

    public class ArrivalItemDto
    {
        public string Id { get; set; } = string.Empty;
        public string ReservationNumber { get; set; } = string.Empty;
        public string GuestName { get; set; } = string.Empty;
        public string GuestEmail { get; set; } = string.Empty;
        public string GuestPhone { get; set; } = string.Empty;
        public int? AssignedRoomNumber { get; set; }
        public string RoomCategory { get; set; } = string.Empty;
        public string? ExpectedArrivalTime { get; set; }
        public int GuestsCount { get; set; } = 1;
        public string CheckInStatus { get; set; } = "Pending"; // "Pending" | "CheckedIn"
        public DateOnly CheckInDate { get; set; }
        public DateOnly CheckOutDate { get; set; }
        public decimal TotalPrice { get; set; }
        public string PaymentStatus { get; set; } = "Paid"; // "Paid" | "Pending" | "Partial"
    }

    public class DepartureItemDto
    {
        public string Id { get; set; } = string.Empty;
        public string ReservationNumber { get; set; } = string.Empty;
        public string GuestName { get; set; } = string.Empty;
        public int? AssignedRoomNumber { get; set; }
        public string RoomCategory { get; set; } = string.Empty;
        public string? DepartureTime { get; set; }
        public string FolioStatus { get; set; } = "Settled"; // "Settled" | "BalanceDue" | "PendingReview"
        public string CheckOutStatus { get; set; } = "Pending"; // "Pending" | "Completed"
        public DateOnly CheckInDate { get; set; }
        public DateOnly CheckOutDate { get; set; }
        public decimal TotalPrice { get; set; }
        public decimal OutstandingBalance { get; set; } = 0;
    }

    public class UpcomingReservationDto
    {
        public string Id { get; set; } = string.Empty;
        public string ReservationReference { get; set; } = string.Empty;
        public string GuestName { get; set; } = string.Empty;
        public string RoomCategory { get; set; } = string.Empty;
        public int? AssignedRoomNumber { get; set; }
        public DateOnly ArrivalDate { get; set; }
        public DateOnly DepartureDate { get; set; }
        public int Nights { get; set; }
        public decimal TotalPrice { get; set; }
        public string Status { get; set; } = "Confirmed";
    }

    public class FinancialOverviewDto
    {
        public bool CanAccess { get; set; }
        public string PeriodLabel { get; set; } = "Today";
        public decimal TodaysRevenue { get; set; }
        public decimal MonthlyRevenue { get; set; }
        public decimal RoomRevenue { get; set; }
        public decimal ServiceRevenue { get; set; }
        public decimal OtherIncome { get; set; }
        public decimal TotalPaymentsCollected { get; set; }
        public decimal OutstandingGuestBalances { get; set; }
        public decimal Refunds { get; set; }
        public int RefundsCount { get; set; }
        public decimal Expenses { get; set; }
        public decimal PayrollExpenses { get; set; }
        public decimal OperationalExpenses { get; set; }
        public decimal MonthlyExpenses { get; set; }
        public int ExpensesCount { get; set; }
        public string TopExpenseCategory { get; set; } = "None";
        public decimal TopExpenseCategoryAmount { get; set; }
        public decimal NetOperatingProfit => TotalPaymentsCollected - Refunds - Expenses;

        public List<RevenueTrendPointDto> DailyTrends { get; set; } = [];
        public List<RevenueTrendPointDto> WeeklyTrends { get; set; } = [];
        public List<RevenueTrendPointDto> MonthlyTrends { get; set; } = [];
    }

    public class RevenueTrendPointDto
    {
        public string PeriodLabel { get; set; } = string.Empty; // e.g. "Mon", "Nov 12", "Week 45"
        public decimal RoomRevenue { get; set; }
        public decimal ServiceRevenue { get; set; }
        public decimal TotalRevenue => RoomRevenue + ServiceRevenue;
        public decimal PayrollExpenses { get; set; }
        public decimal OperationalExpenses { get; set; }
        public decimal TotalExpenses => PayrollExpenses + OperationalExpenses;
        public double OccupancyRate { get; set; }
    }

    public class DepartmentOverviewsDto
    {
        public HousekeepingOverviewDto Housekeeping { get; set; } = new();
        public MaintenanceOverviewDto Maintenance { get; set; } = new();
        public RoomServiceOverviewDto RoomService { get; set; } = new();
        public InventoryOverviewDto Inventory { get; set; } = new();
    }

    public class HousekeepingOverviewDto
    {
        public bool CanAccess { get; set; }
        public int RoomsRequiringCleaning { get; set; }
        public int RoomsBeingCleaned { get; set; }
        public int RoomsAwaitingInspection { get; set; }
        public int CompletedTasksToday { get; set; }
        public int OverdueTasks { get; set; }
        public List<HousekeepingTaskSummaryDto> ActiveTasks { get; set; } = [];
    }

    public class HousekeepingTaskSummaryDto
    {
        public string Id { get; set; } = string.Empty;
        public int RoomNumber { get; set; }
        public string RoomCategory { get; set; } = string.Empty;
        public string Priority { get; set; } = "Normal"; // "High" | "Normal" | "Urgent"
        public string Status { get; set; } = "Pending"; // "Pending" | "InProgress" | "Inspection" | "Clean"
        public string AssignedAttendant { get; set; } = string.Empty;
        public string DueTime { get; set; } = string.Empty;
        public bool IsOverdue { get; set; }
    }

    public class MaintenanceOverviewDto
    {
        public bool CanAccess { get; set; }
        public int OpenMaintenanceRequests { get; set; }
        public int PendingWorkOrders { get; set; }
        public int InProgressWorkOrders { get; set; }
        public int CriticalIssues { get; set; }
        public int RecentlyCompleted { get; set; }
        public List<MaintenanceIssueSummaryDto> CriticalAndOpenIssues { get; set; } = [];
    }

    public class MaintenanceIssueSummaryDto
    {
        public string Id { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string Location { get; set; } = string.Empty; // e.g. "Room 304", "2nd Floor Corridor"
        public string Severity { get; set; } = "Medium"; // "Critical" | "High" | "Medium" | "Low"
        public string Status { get; set; } = "Open"; // "Open" | "InProgress" | "PendingParts" | "Resolved"
        public string ReportedAt { get; set; } = string.Empty;
        public string AssignedTechnician { get; set; } = string.Empty;
    }

    public class RoomServiceOverviewDto
    {
        public bool CanAccess { get; set; }
        public int PendingOrders { get; set; }
        public int InProgressOrders { get; set; }
        public int DeliveredOrders { get; set; }
        public int OutstandingServiceRequests { get; set; }
        public int TotalOrdersToday { get; set; }
        public decimal TotalFnbRevenueToday { get; set; }
        public List<RoomServiceOrderSummaryDto> ActiveOrders { get; set; } = [];
    }

    public class RoomServiceOrderSummaryDto
    {
        public string Id { get; set; } = string.Empty;
        public string OrderNumber { get; set; } = string.Empty;
        public string Destination { get; set; } = string.Empty; // e.g. "Room 402"
        public string ItemsSummary { get; set; } = string.Empty; // e.g. "Club Sandwich, Fresh Mango Juice"
        public decimal TotalAmount { get; set; }
        public string Status { get; set; } = "Pending"; // "Pending" | "InPreparation" | "Delivered"
        public string PaymentStatus { get; set; } = "RoomCharge"; // "Paid" | "RoomCharge" | "PendingPayment"
        public string OrderTime { get; set; } = string.Empty;
    }

    public class InventoryOverviewDto
    {
        public bool CanAccess { get; set; }
        public int LowStockItems { get; set; }
        public int OutOfStockItems { get; set; }
        public int PendingPurchaseRequests { get; set; }
        public int PendingGoodsReceiving { get; set; }
        public List<InventoryItemAlertDto> CriticalStockItems { get; set; } = [];
    }

    public class InventoryItemAlertDto
    {
        public string Id { get; set; } = string.Empty;
        public string ItemName { get; set; } = string.Empty;
        public string Category { get; set; } = string.Empty; // "Housekeeping Supplies" | "Food & Beverage" | "Linens"
        public int CurrentStock { get; set; }
        public int ReorderThreshold { get; set; }
        public string UnitOfMeasure { get; set; } = string.Empty;
        public string StockStatus { get; set; } = "Low"; // "Low" | "Out"
    }

    public class RecentActivityItemDto
    {
        public string Id { get; set; } = string.Empty;
        public string Type { get; set; } = string.Empty; // "reservation" | "checkin" | "checkout" | "payment" | "room_status" | "housekeeping" | "maintenance" | "order"
        public string Title { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string StaffOrGuestName { get; set; } = string.Empty;
        public DateTime TimestampUtc { get; set; }
        public string TimeAgo { get; set; } = string.Empty;
        public string? EntityReference { get; set; }
        public string NavigationHref { get; set; } = string.Empty;
    }

    public class PendingActionAlertDto
    {
        public string Id { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public int Count { get; set; }
        public string Severity { get; set; } = "warning"; // "warning" | "destructive" | "info" | "success"
        public string Department { get; set; } = string.Empty;
        public string ActionLabel { get; set; } = string.Empty;
        public string ActionHref { get; set; } = string.Empty;
    }

    public class HotelWeatherDto
    {
        public string LocationName { get; set; } = string.Empty;
        public string ConfiguredAddress { get; set; } = string.Empty;
        public double Latitude { get; set; }
        public double Longitude { get; set; }
        public double CurrentTempC { get; set; }
        public double FeelsLikeC { get; set; }
        public int HumidityPercent { get; set; }
        public double WindSpeedKmh { get; set; }
        public int WeatherCode { get; set; }
        public string Condition { get; set; } = "Clear";
        public string WeatherKind { get; set; } = "clear";
        public bool IsDay { get; set; } = true;
        public string ChangeSummary { get; set; } = string.Empty;
        public List<HourlyWeatherPointDto> UpcomingHours { get; set; } = [];
        public List<DailyWeatherPointDto> DailyForecast { get; set; } = [];
        public DateTime FetchedAtUtc { get; set; }
    }

    public class HourlyWeatherPointDto
    {
        public string TimeLabel { get; set; } = string.Empty;
        public double TempC { get; set; }
        public int WeatherCode { get; set; }
        public string Condition { get; set; } = string.Empty;
        public string WeatherKind { get; set; } = "clear";
        public int PrecipitationProbability { get; set; }
    }

    public class DailyWeatherPointDto
    {
        public string DayLabel { get; set; } = string.Empty;
        public string DateIso { get; set; } = string.Empty;
        public double MinTempC { get; set; }
        public double MaxTempC { get; set; }
        public int WeatherCode { get; set; }
        public string Condition { get; set; } = string.Empty;
        public string WeatherKind { get; set; } = "clear";
        public int PrecipitationProbabilityMax { get; set; }
    }

    public class ExecutivePulseDto
    {
        public int PendingFundRequestsCount { get; set; }
        public decimal PendingFundRequestsAmount { get; set; }
        public List<FundRequestSummaryDto> RecentPendingFundRequests { get; set; } = [];

        public int UnreadInquiriesCount { get; set; }
        public int TotalInquiriesInPeriod { get; set; }

        public double AverageGuestRating { get; set; }
        public int TotalReviewsCount { get; set; }
        public int RecentLowRatingCount { get; set; }

        public int TotalStaffCount { get; set; }
        public int ActiveStaffCount { get; set; }
        public int OnLeaveStaffCount { get; set; }
        public int UnpaidPayrollCountThisMonth { get; set; }

        public int ActiveOffersCount { get; set; }
    }

    public class FundRequestSummaryDto
    {
        public string Id { get; set; } = string.Empty;
        public string RequestCode { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string DepartmentName { get; set; } = string.Empty;
        public string Category { get; set; } = string.Empty;
        public decimal Amount { get; set; }
        public string Status { get; set; } = "Pending";
        public string CreatedAtLabel { get; set; } = string.Empty;
    }

    public class SystemGovernanceDto
    {
        public int ServerErrors24h { get; set; }
        public int ServerWarnings24h { get; set; }
        public int TotalClientErrors { get; set; }
        public int UnhandledClientErrors24h { get; set; }
        public int TotalUsersCount { get; set; }
        public int PrivilegedUsersCount { get; set; }
        public int LockedOutUsersCount { get; set; }
        public int FailedLogins24h { get; set; }
        public int SensitiveAuditCount24h { get; set; }
        public List<RecentActivityItemDto> RecentSecurityEvents { get; set; } = [];
    }

    public class DashboardSearchResponseDto
    {
        public List<GuestSearchResultDto> Guests { get; set; } = [];
        public List<RoomSearchResultDto> Rooms { get; set; } = [];
        public List<ReservationSearchResultDto> Reservations { get; set; } = [];
    }

    public class GuestSearchResultDto
    {
        public string Id { get; set; } = string.Empty;
        public string FullName { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string? PhoneNumber { get; set; }
        public int BookingsCount { get; set; }
        public string? LatestBookingId { get; set; }
    }

    public class RoomSearchResultDto
    {
        public string Id { get; set; } = string.Empty;
        public int RoomNumber { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Category { get; set; } = string.Empty;
        public int Floor { get; set; }
        public string Status { get; set; } = string.Empty;
        public int Price { get; set; }
    }

    public class ReservationSearchResultDto
    {
        public string Id { get; set; } = string.Empty;
        public string ConfirmationNumber { get; set; } = string.Empty;
        public string GuestName { get; set; } = string.Empty;
        public string GuestEmail { get; set; } = string.Empty;
        public int? RoomNumber { get; set; }
        public string RoomName { get; set; } = string.Empty;
        public DateOnly CheckInDate { get; set; }
        public DateOnly CheckOutDate { get; set; }
        public string Status { get; set; } = string.Empty;
    }
}
