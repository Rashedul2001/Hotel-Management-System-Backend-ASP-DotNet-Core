using Hotel_Management_System_Backend_dotNet.DTOs.Dashboard;

namespace Hotel_Management_System_Backend_dotNet.Data.MockData
{
    public static class DashboardDemoDataProvider
    {
        public static List<ArrivalItemDto> GetDemoArrivals(DateOnly today)
        {
            return
            [
                new ArrivalItemDto
                {
                    Id = Guid.NewGuid().ToString(),
                    ReservationNumber = "VEL-7A8901BC",
                    GuestName = "Mahmudur Rahman",
                    GuestEmail = "mahmud.r@gmail.com",
                    GuestPhone = "+880 1712-345678",
                    AssignedRoomNumber = 302,
                    RoomCategory = "Executive Suite",
                    ExpectedArrivalTime = "14:00 (2:00 PM)",
                    GuestsCount = 2,
                    CheckInStatus = "Pending",
                    CheckInDate = today,
                    CheckOutDate = today.AddDays(3),
                    TotalPrice = 36000,
                    PaymentStatus = "Paid"
                },
                new ArrivalItemDto
                {
                    Id = Guid.NewGuid().ToString(),
                    ReservationNumber = "VEL-3F4567DE",
                    GuestName = "Nusrat Jahan",
                    GuestEmail = "nusrat.jahan@corporate.bd",
                    GuestPhone = "+880 1823-456789",
                    AssignedRoomNumber = 405,
                    RoomCategory = "Deluxe King",
                    ExpectedArrivalTime = "15:30 (3:30 PM)",
                    GuestsCount = 1,
                    CheckInStatus = "Pending",
                    CheckInDate = today,
                    CheckOutDate = today.AddDays(2),
                    TotalPrice = 17000,
                    PaymentStatus = "Paid"
                },
                new ArrivalItemDto
                {
                    Id = Guid.NewGuid().ToString(),
                    ReservationNumber = "VEL-9D1234EF",
                    GuestName = "Dr. Tariqul Islam",
                    GuestEmail = "tariq.md@bma.org.bd",
                    GuestPhone = "+880 1911-223344",
                    AssignedRoomNumber = 508,
                    RoomCategory = "Presidential Suite",
                    ExpectedArrivalTime = "12:15 (12:15 PM)",
                    GuestsCount = 3,
                    CheckInStatus = "CheckedIn",
                    CheckInDate = today,
                    CheckOutDate = today.AddDays(4),
                    TotalPrice = 98000,
                    PaymentStatus = "Paid"
                },
                new ArrivalItemDto
                {
                    Id = Guid.NewGuid().ToString(),
                    ReservationNumber = "VEL-5C8902GH",
                    GuestName = "Sarah Jenkins",
                    GuestEmail = "s.jenkins@unicef.org",
                    GuestPhone = "+880 1677-889900",
                    AssignedRoomNumber = 204,
                    RoomCategory = "Deluxe Twin",
                    ExpectedArrivalTime = "18:00 (6:00 PM)",
                    GuestsCount = 2,
                    CheckInStatus = "Pending",
                    CheckInDate = today,
                    CheckOutDate = today.AddDays(5),
                    TotalPrice = 42500,
                    PaymentStatus = "Paid"
                },
                new ArrivalItemDto
                {
                    Id = Guid.NewGuid().ToString(),
                    ReservationNumber = "VEL-2B3456IJ",
                    GuestName = "Ahmed Kamal",
                    GuestEmail = "kamal.tex@dhaka.net",
                    GuestPhone = "+880 1715-998877",
                    AssignedRoomNumber = 108,
                    RoomCategory = "Standard Single",
                    ExpectedArrivalTime = "11:00 (11:00 AM)",
                    GuestsCount = 1,
                    CheckInStatus = "CheckedIn",
                    CheckInDate = today,
                    CheckOutDate = today.AddDays(1),
                    TotalPrice = 6500,
                    PaymentStatus = "Paid"
                }
            ];
        }

        public static List<DepartureItemDto> GetDemoDepartures(DateOnly today)
        {
            return
            [
                new DepartureItemDto
                {
                    Id = Guid.NewGuid().ToString(),
                    ReservationNumber = "VEL-1E8972KL",
                    GuestName = "Kabir Hossain",
                    AssignedRoomNumber = 301,
                    RoomCategory = "Executive Suite",
                    DepartureTime = "11:30 (11:30 AM)",
                    FolioStatus = "Settled",
                    CheckOutStatus = "Completed",
                    CheckInDate = today.AddDays(-3),
                    CheckOutDate = today,
                    TotalPrice = 36000,
                    OutstandingBalance = 0
                },
                new DepartureItemDto
                {
                    Id = Guid.NewGuid().ToString(),
                    ReservationNumber = "VEL-8H2341MN",
                    GuestName = "Farzana Chowdhury",
                    AssignedRoomNumber = 210,
                    RoomCategory = "Deluxe King",
                    DepartureTime = "12:00 (12:00 PM)",
                    FolioStatus = "BalanceDue",
                    CheckOutStatus = "Pending",
                    CheckInDate = today.AddDays(-2),
                    CheckOutDate = today,
                    TotalPrice = 19500,
                    OutstandingBalance = 2500 // Minibar / room service balance due
                },
                new DepartureItemDto
                {
                    Id = Guid.NewGuid().ToString(),
                    ReservationNumber = "VEL-4K9812OP",
                    GuestName = "Michael Chang",
                    AssignedRoomNumber = 402,
                    RoomCategory = "Deluxe Twin",
                    DepartureTime = "10:15 (10:15 AM)",
                    FolioStatus = "Settled",
                    CheckOutStatus = "Completed",
                    CheckInDate = today.AddDays(-4),
                    CheckOutDate = today,
                    TotalPrice = 34000,
                    OutstandingBalance = 0
                },
                new DepartureItemDto
                {
                    Id = Guid.NewGuid().ToString(),
                    ReservationNumber = "VEL-6M5432QR",
                    GuestName = "Sadia Afreen",
                    AssignedRoomNumber = 105,
                    RoomCategory = "Standard Double",
                    DepartureTime = "12:30 (12:30 PM)",
                    FolioStatus = "Settled",
                    CheckOutStatus = "Pending",
                    CheckInDate = today.AddDays(-1),
                    CheckOutDate = today,
                    TotalPrice = 8500,
                    OutstandingBalance = 0
                }
            ];
        }

        public static List<UpcomingReservationDto> GetDemoUpcomingReservations(DateOnly today)
        {
            return
            [
                new UpcomingReservationDto
                {
                    Id = Guid.NewGuid().ToString(),
                    ReservationReference = "VEL-99A102ZX",
                    GuestName = "Syed Mansoor Ali",
                    RoomCategory = "Presidential Suite",
                    AssignedRoomNumber = 501,
                    ArrivalDate = today.AddDays(1),
                    DepartureDate = today.AddDays(4),
                    Nights = 3,
                    TotalPrice = 75000,
                    Status = "Confirmed"
                },
                new UpcomingReservationDto
                {
                    Id = Guid.NewGuid().ToString(),
                    ReservationReference = "VEL-88B203YW",
                    GuestName = "Elena Petrova",
                    RoomCategory = "Executive Suite",
                    AssignedRoomNumber = 305,
                    ArrivalDate = today.AddDays(2),
                    DepartureDate = today.AddDays(5),
                    Nights = 3,
                    TotalPrice = 36000,
                    Status = "Confirmed"
                },
                new UpcomingReservationDto
                {
                    Id = Guid.NewGuid().ToString(),
                    ReservationReference = "VEL-77C304Xv",
                    GuestName = "Tanvir Hasan",
                    RoomCategory = "Deluxe King",
                    AssignedRoomNumber = 206,
                    ArrivalDate = today.AddDays(2),
                    DepartureDate = today.AddDays(3),
                    Nights = 1,
                    TotalPrice = 8500,
                    Status = "Confirmed"
                },
                new UpcomingReservationDto
                {
                    Id = Guid.NewGuid().ToString(),
                    ReservationReference = "VEL-66D405UT",
                    GuestName = "Anika Tabassum",
                    RoomCategory = "Deluxe Twin",
                    AssignedRoomNumber = 212,
                    ArrivalDate = today.AddDays(3),
                    DepartureDate = today.AddDays(7),
                    Nights = 4,
                    TotalPrice = 34000,
                    Status = "PendingPayment"
                },
                new UpcomingReservationDto
                {
                    Id = Guid.NewGuid().ToString(),
                    ReservationReference = "VEL-55E506SR",
                    GuestName = "Zubair Al-Mahmood",
                    RoomCategory = "Standard Double",
                    AssignedRoomNumber = 109,
                    ArrivalDate = today.AddDays(4),
                    DepartureDate = today.AddDays(6),
                    Nights = 2,
                    TotalPrice = 17000,
                    Status = "Confirmed"
                }
            ];
        }

        public static HousekeepingOverviewDto GetDemoHousekeeping()
        {
            return new HousekeepingOverviewDto
            {
                CanAccess = true,
                RoomsRequiringCleaning = 6,
                RoomsBeingCleaned = 3,
                RoomsAwaitingInspection = 2,
                CompletedTasksToday = 14,
                OverdueTasks = 1,
                ActiveTasks =
                [
                    new HousekeepingTaskSummaryDto
                    {
                        Id = "HK-TASK-101",
                        RoomNumber = 301,
                        RoomCategory = "Executive Suite",
                        Priority = "Urgent",
                        Status = "Pending",
                        AssignedAttendant = "Nasrin Akter",
                        DueTime = "13:30 (Departed Guest)",
                        IsOverdue = true
                    },
                    new HousekeepingTaskSummaryDto
                    {
                        Id = "HK-TASK-102",
                        RoomNumber = 204,
                        RoomCategory = "Deluxe Twin",
                        Priority = "High",
                        Status = "InProgress",
                        AssignedAttendant = "Rafiqul Islam",
                        DueTime = "14:15 (Arrival Ready)",
                        IsOverdue = false
                    },
                    new HousekeepingTaskSummaryDto
                    {
                        Id = "HK-TASK-103",
                        RoomNumber = 405,
                        RoomCategory = "Deluxe King",
                        Priority = "High",
                        Status = "Inspection",
                        AssignedAttendant = "Shirin Sultana",
                        DueTime = "14:00 (Arrival Ready)",
                        IsOverdue = false
                    },
                    new HousekeepingTaskSummaryDto
                    {
                        Id = "HK-TASK-104",
                        RoomNumber = 102,
                        RoomCategory = "Standard Single",
                        Priority = "Normal",
                        Status = "Clean",
                        AssignedAttendant = "Nasrin Akter",
                        DueTime = "Completed 11:45",
                        IsOverdue = false
                    }
                ]
            };
        }

        public static MaintenanceOverviewDto GetDemoMaintenance()
        {
            return new MaintenanceOverviewDto
            {
                CanAccess = true,
                OpenMaintenanceRequests = 4,
                PendingWorkOrders = 2,
                InProgressWorkOrders = 2,
                CriticalIssues = 1,
                RecentlyCompleted = 7,
                CriticalAndOpenIssues =
                [
                    new MaintenanceIssueSummaryDto
                    {
                        Id = "MNT-901",
                        Title = "HVAC Chilled Water Valve Leakage",
                        Location = "Room 305 (Executive Suite)",
                        Severity = "Critical",
                        Status = "InProgress",
                        ReportedAt = "Today 09:15 AM",
                        AssignedTechnician = "Engr. Mostafa Kamal"
                    },
                    new MaintenanceIssueSummaryDto
                    {
                        Id = "MNT-902",
                        Title = "Jacuzzi Pressure Sensor Calibration",
                        Location = "Room 501 (Presidential Suite)",
                        Severity = "High",
                        Status = "PendingParts",
                        ReportedAt = "Yesterday 04:30 PM",
                        AssignedTechnician = "Biplob Chandra"
                    },
                    new MaintenanceIssueSummaryDto
                    {
                        Id = "MNT-903",
                        Title = "Smart Keycard Lock Firmware Sync",
                        Location = "Room 214",
                        Severity = "Medium",
                        Status = "Open",
                        ReportedAt = "Today 11:00 AM",
                        AssignedTechnician = "Sharif Ahmed"
                    },
                    new MaintenanceIssueSummaryDto
                    {
                        Id = "MNT-904",
                        Title = "Balcony Sliding Door Alignment",
                        Location = "Room 408",
                        Severity = "Low",
                        Status = "Open",
                        ReportedAt = "Today 10:20 AM",
                        AssignedTechnician = "Sharif Ahmed"
                    }
                ]
            };
        }

        public static RoomServiceOverviewDto GetDemoRoomService()
        {
            return new RoomServiceOverviewDto
            {
                CanAccess = true,
                PendingOrders = 3,
                InProgressOrders = 4,
                DeliveredOrders = 18,
                OutstandingServiceRequests = 2,
                TotalOrdersToday = 25,
                TotalFnbRevenueToday = 48500,
                ActiveOrders =
                [
                    new RoomServiceOrderSummaryDto
                    {
                        Id = "ORD-701",
                        OrderNumber = "VEL-RS-1082",
                        Destination = "Room 302",
                        ItemsSummary = "Grilled Ribeye Steak, Truffle Mash, Perrier Sparkling",
                        TotalAmount = 4800,
                        Status = "Pending",
                        PaymentStatus = "RoomCharge",
                        OrderTime = "12:45 PM (8 mins ago)"
                    },
                    new RoomServiceOrderSummaryDto
                    {
                        Id = "ORD-702",
                        OrderNumber = "VEL-RS-1081",
                        Destination = "Room 508",
                        ItemsSummary = "Velora Signature Seafood Platter, Fresh Mango Juice x2",
                        TotalAmount = 7200,
                        Status = "InPreparation",
                        PaymentStatus = "RoomCharge",
                        OrderTime = "12:35 PM (18 mins ago)"
                    },
                    new RoomServiceOrderSummaryDto
                    {
                        Id = "ORD-703",
                        OrderNumber = "VEL-RS-1080",
                        Destination = "Room 204",
                        ItemsSummary = "Club Sandwich with Herb Fries, Cappuccino x2",
                        TotalAmount = 2100,
                        Status = "InPreparation",
                        PaymentStatus = "Paid",
                        OrderTime = "12:30 PM (23 mins ago)"
                    },
                    new RoomServiceOrderSummaryDto
                    {
                        Id = "ORD-704",
                        OrderNumber = "VEL-RS-1079",
                        Destination = "Room 108",
                        ItemsSummary = "Traditional Chicken Biryani, Raita, Shahi Tukra",
                        TotalAmount = 1850,
                        Status = "Delivered",
                        PaymentStatus = "Paid",
                        OrderTime = "12:10 PM (Delivered)"
                    }
                ]
            };
        }

        public static InventoryOverviewDto GetDemoInventory()
        {
            return new InventoryOverviewDto
            {
                CanAccess = true,
                LowStockItems = 4,
                OutOfStockItems = 1,
                PendingPurchaseRequests = 3,
                PendingGoodsReceiving = 2,
                CriticalStockItems =
                [
                    new InventoryItemAlertDto
                    {
                        Id = "INV-001",
                        ItemName = "Organic Bamboo Bath Towels (700 GSM)",
                        Category = "Linens & Housekeeping",
                        CurrentStock = 12,
                        ReorderThreshold = 30,
                        UnitOfMeasure = "Pieces",
                        StockStatus = "Low"
                    },
                    new InventoryItemAlertDto
                    {
                        Id = "INV-002",
                        ItemName = "L'Occitane Verbena Body Wash (100ml)",
                        Category = "Guest Amenities",
                        CurrentStock = 45,
                        ReorderThreshold = 100,
                        UnitOfMeasure = "Bottles",
                        StockStatus = "Low"
                    },
                    new InventoryItemAlertDto
                    {
                        Id = "INV-003",
                        ItemName = "Whole Bean Arabica Roast (Signature Blend)",
                        Category = "Food & Beverage",
                        CurrentStock = 3,
                        ReorderThreshold = 15,
                        UnitOfMeasure = "Kilograms",
                        StockStatus = "Low"
                    },
                    new InventoryItemAlertDto
                    {
                        Id = "INV-004",
                        ItemName = "Smart RFID Keycard Blanks (Velora Branded)",
                        Category = "Front Desk Consumables",
                        CurrentStock = 0,
                        ReorderThreshold = 150,
                        UnitOfMeasure = "Cards",
                        StockStatus = "Out"
                    }
                ]
            };
        }

        public static FinancialOverviewDto GetDemoFinancials(decimal todayRealizedRevenue, decimal todayRoomRevenue)
        {
            var serviceRev = 48500m;
            var roomRev = todayRoomRevenue > 0 ? todayRoomRevenue : 142000m;
            var todayTotal = todayRealizedRevenue > 0 ? todayRealizedRevenue + serviceRev : roomRev + serviceRev;

            return new FinancialOverviewDto
            {
                CanAccess = true,
                TodaysRevenue = todayTotal,
                MonthlyRevenue = 3840000m,
                RoomRevenue = roomRev,
                ServiceRevenue = serviceRev,
                TotalPaymentsCollected = todayTotal,
                OutstandingGuestBalances = 42500m,
                Refunds = 0m,
                Expenses = 54200m,
                DailyTrends =
                [
                    new RevenueTrendPointDto { PeriodLabel = "Thu", RoomRevenue = 128000, ServiceRevenue = 32000, OccupancyRate = 68.0 },
                    new RevenueTrendPointDto { PeriodLabel = "Fri", RoomRevenue = 175000, ServiceRevenue = 54000, OccupancyRate = 84.0 },
                    new RevenueTrendPointDto { PeriodLabel = "Sat", RoomRevenue = 192000, ServiceRevenue = 61000, OccupancyRate = 92.0 },
                    new RevenueTrendPointDto { PeriodLabel = "Sun", RoomRevenue = 164000, ServiceRevenue = 43000, OccupancyRate = 78.0 },
                    new RevenueTrendPointDto { PeriodLabel = "Mon", RoomRevenue = 135000, ServiceRevenue = 38000, OccupancyRate = 70.0 },
                    new RevenueTrendPointDto { PeriodLabel = "Tue", RoomRevenue = 148000, ServiceRevenue = 41000, OccupancyRate = 74.0 },
                    new RevenueTrendPointDto { PeriodLabel = "Today", RoomRevenue = roomRev, ServiceRevenue = serviceRev, OccupancyRate = 78.0 }
                ],
                WeeklyTrends =
                [
                    new RevenueTrendPointDto { PeriodLabel = "W43", RoomRevenue = 840000, ServiceRevenue = 210000, OccupancyRate = 69.5 },
                    new RevenueTrendPointDto { PeriodLabel = "W44", RoomRevenue = 920000, ServiceRevenue = 245000, OccupancyRate = 74.0 },
                    new RevenueTrendPointDto { PeriodLabel = "W45", RoomRevenue = 1050000, ServiceRevenue = 280000, OccupancyRate = 81.2 },
                    new RevenueTrendPointDto { PeriodLabel = "W46 (Current)", RoomRevenue = 980000, ServiceRevenue = 265000, OccupancyRate = 78.0 }
                ],
                MonthlyTrends =
                [
                    new RevenueTrendPointDto { PeriodLabel = "Jun", RoomRevenue = 3100000, ServiceRevenue = 740000, OccupancyRate = 66.0 },
                    new RevenueTrendPointDto { PeriodLabel = "Jul", RoomRevenue = 3350000, ServiceRevenue = 810000, OccupancyRate = 71.0 },
                    new RevenueTrendPointDto { PeriodLabel = "Aug", RoomRevenue = 3200000, ServiceRevenue = 780000, OccupancyRate = 69.0 },
                    new RevenueTrendPointDto { PeriodLabel = "Sep", RoomRevenue = 3600000, ServiceRevenue = 890000, OccupancyRate = 76.5 },
                    new RevenueTrendPointDto { PeriodLabel = "Oct", RoomRevenue = 4100000, ServiceRevenue = 1020000, OccupancyRate = 83.0 },
                    new RevenueTrendPointDto { PeriodLabel = "Nov (MTD)", RoomRevenue = 2950000, ServiceRevenue = 890000, OccupancyRate = 78.0 }
                ]
            };
        }

        public static List<RecentActivityItemDto> GetDemoActivities()
        {
            var now = DateTime.UtcNow;
            return
            [
                new RecentActivityItemDto
                {
                    Id = "ACT-101",
                    Type = "checkin",
                    Title = "Guest Checked In",
                    Description = "Dr. Tariqul Islam checked into Room 508 (Presidential Suite).",
                    StaffOrGuestName = "Rashedul Islam (Front Desk)",
                    TimestampUtc = now.AddMinutes(-22),
                    TimeAgo = "22m ago",
                    EntityReference = "VEL-9D1234EF",
                    NavigationHref = "/pms/front-desk/in-house"
                },
                new RecentActivityItemDto
                {
                    Id = "ACT-102",
                    Type = "payment",
                    Title = "Payment Received (SSLCommerz)",
                    Description = "৳36,000 received for 3-night stay at Executive Suite 302.",
                    StaffOrGuestName = "Automated SSLCommerz Gateway",
                    TimestampUtc = now.AddMinutes(-45),
                    TimeAgo = "45m ago",
                    EntityReference = "VEL-7A8901BC",
                    NavigationHref = "/pms/billing/transactions"
                },
                new RecentActivityItemDto
                {
                    Id = "ACT-103",
                    Type = "order",
                    Title = "Room Service Order Placed",
                    Description = "Order #VEL-RS-1082 received for Room 302 (৳4,800 charged to room folio).",
                    StaffOrGuestName = "F&B Dispatch Desk",
                    TimestampUtc = now.AddMinutes(-58),
                    TimeAgo = "58m ago",
                    EntityReference = "VEL-RS-1082",
                    NavigationHref = "/pms/room-service/orders"
                },
                new RecentActivityItemDto
                {
                    Id = "ACT-104",
                    Type = "housekeeping",
                    Title = "Room Inspection Cleared",
                    Description = "Room 102 marked Clean & Available after supervisor inspection.",
                    StaffOrGuestName = "Shirin Sultana (HK Supervisor)",
                    TimestampUtc = now.AddHours(-1).AddMinutes(-15),
                    TimeAgo = "1h 15m ago",
                    EntityReference = "Room 102",
                    NavigationHref = "/pms/housekeeping/inspections"
                },
                new RecentActivityItemDto
                {
                    Id = "ACT-105",
                    Type = "maintenance",
                    Title = "Critical Work Order Created",
                    Description = "HVAC valve malfunction reported in Room 305. Assigned to Engr. Mostafa.",
                    StaffOrGuestName = "Duty Manager",
                    TimestampUtc = now.AddHours(-2),
                    TimeAgo = "2h ago",
                    EntityReference = "MNT-901",
                    NavigationHref = "/pms/maintenance/work-orders"
                },
                new RecentActivityItemDto
                {
                    Id = "ACT-106",
                    Type = "reservation",
                    Title = "New Booking Confirmed",
                    Description = "Syed Mansoor Ali confirmed reservation for Presidential Suite (Arrival Nov 19).",
                    StaffOrGuestName = "Web Booking Engine",
                    TimestampUtc = now.AddHours(-3).AddMinutes(-10),
                    TimeAgo = "3h ago",
                    EntityReference = "VEL-99A102ZX",
                    NavigationHref = "/pms/reservations"
                }
            ];
        }

        public static List<PendingActionAlertDto> GetDemoPendingActions(int pendingArrivals, int pendingDepartures, int cleaningRooms, int blockedRooms)
        {
            return
            [
                new PendingActionAlertDto
                {
                    Id = "PA-01",
                    Title = "Today's Arrivals Awaiting Check-In",
                    Description = $"{pendingArrivals} guests expected to arrive today have not completed check-in.",
                    Count = pendingArrivals,
                    Severity = "warning",
                    Department = "FrontDesk",
                    ActionLabel = "Process Check-Ins",
                    ActionHref = "/pms/front-desk/arrivals"
                },
                new PendingActionAlertDto
                {
                    Id = "PA-02",
                    Title = "Pending Check-Outs & Folio Settlement",
                    Description = $"{pendingDepartures} rooms scheduled for departure today require checkout & key return.",
                    Count = pendingDepartures,
                    Severity = "warning",
                    Department = "FrontDesk",
                    ActionLabel = "Review Departures",
                    ActionHref = "/pms/front-desk/departures"
                },
                new PendingActionAlertDto
                {
                    Id = "PA-03",
                    Title = "Rooms Requiring Housekeeping Turnaround",
                    Description = $"{cleaningRooms} rooms currently in dirty/cleaning status need turnover before check-in peak.",
                    Count = cleaningRooms,
                    Severity = "destructive",
                    Department = "Housekeeping",
                    ActionLabel = "Assign HK Tasks",
                    ActionHref = "/pms/housekeeping/tasks"
                },
                new PendingActionAlertDto
                {
                    Id = "PA-04",
                    Title = "Critical Maintenance Work Orders",
                    Description = $"{blockedRooms} rooms are out of service or blocked pending technical clearance.",
                    Count = blockedRooms,
                    Severity = "destructive",
                    Department = "Maintenance",
                    ActionLabel = "View Work Orders",
                    ActionHref = "/pms/maintenance/work-orders"
                },
                new PendingActionAlertDto
                {
                    Id = "PA-05",
                    Title = "Low Stock Consumable Requisitions",
                    Description = "4 inventory items are below reorder threshold (Towels, Amenities, Coffee).",
                    Count = 4,
                    Severity = "info",
                    Department = "Inventory",
                    ActionLabel = "Approve Purchases",
                    ActionHref = "/pms/inventory/low-stock"
                }
            ];
        }
    }
}
