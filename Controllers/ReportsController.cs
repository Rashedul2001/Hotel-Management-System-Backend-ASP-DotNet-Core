using Hotel_Management_System_Backend_dotNet.Data;
using Hotel_Management_System_Backend_dotNet.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Hotel_Management_System_Backend_dotNet.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize(Policy = "FinanceAccess")]
    public class ReportsController(ApplicationDbContext dbContext) : ControllerBase
    {
        private readonly ApplicationDbContext _dbContext = dbContext;

        [HttpGet("revenue")]
        public async Task<IActionResult> GetRevenueReport(
            [FromQuery] DateTime? from,
            [FromQuery] DateTime? to,
            CancellationToken cancellationToken)
        {
            var start = (from ?? DateTime.UtcNow.AddDays(-29)).Date;
            var end = (to ?? DateTime.UtcNow).Date.AddDays(1).AddTicks(-1);
            var startOnly = DateOnly.FromDateTime(start);
            var endOnly = DateOnly.FromDateTime(end);
            var dayCount = Math.Max(1, (end.Date - start.Date).Days + 1);

            var bookings = await _dbContext.Bookings
                .AsNoTracking()
                .Include(b => b.Room)
                .Where(b => b.Status != BookingStatus.Cancelled && b.Status != BookingStatus.NoShow)
                .ToListAsync(cancellationToken);

            var periodBookings = bookings
                .Where(b => b.CheckInDate <= endOnly && b.CheckOutDate >= startOnly)
                .ToList();

            var roomsCount = await _dbContext.Rooms.CountAsync(cancellationToken);
            var availableRoomNights = Math.Max(1, roomsCount * dayCount);

            var occupiedRoomNights = periodBookings.Sum(b =>
            {
                var overlapStart = b.CheckInDate > startOnly ? b.CheckInDate : startOnly;
                var overlapEnd = b.CheckOutDate < endOnly ? b.CheckOutDate : endOnly;
                return Math.Max(1, overlapEnd.DayNumber - overlapStart.DayNumber);
            });

            var financeTx = await _dbContext.FinanceTransactions
                .AsNoTracking()
                .Where(t => t.TransactionDate >= start && t.TransactionDate <= end)
                .ToListAsync(cancellationToken);

            var folioPayments = await _dbContext.FolioPayments
                .AsNoTracking()
                .Where(p => p.PaidAt >= start && p.PaidAt <= end)
                .ToListAsync(cancellationToken);

            // Realized room revenue from paid bookings without duplicate FinanceTransactions vs recorded FinanceTransactions
            var paidRoomRevenueFromTx = financeTx
                .Where(t => t.Type == "Income" && t.Category == "RoomBooking")
                .Sum(t => t.Amount);

            var paidBookingsNoFolio = bookings
                .Where(b => b.PaidAt.HasValue && b.PaidAt.Value >= start && b.PaidAt.Value <= end)
                .ToList();

            var legacyPaidRoomAmount = paidBookingsNoFolio
                .Where(b => !financeTx.Any(t => t.ReferenceType == "Booking" && t.ReferenceId == b.Id.ToString()))
                .Sum(b => (decimal)b.TotalPrice);

            var roomRevenue = paidRoomRevenueFromTx + legacyPaidRoomAmount;
            var diningRevenue = financeTx
                .Where(t => t.Type == "Income" && t.Category == "RoomService")
                .Sum(t => t.Amount);
            var otherIncome = financeTx
                .Where(t => t.Type == "Income" && t.Category != "RoomBooking" && t.Category != "RoomService")
                .Sum(t => t.Amount);

            var totalRevenue = roomRevenue + diningRevenue + otherIncome;
            var totalExpenses = financeTx.Where(t => t.Type == "Expense").Sum(t => t.Amount);
            var payrollExpenses = financeTx.Where(t => t.Type == "Expense" && t.Category == "Payroll").Sum(t => t.Amount);
            var fundDisbursements = financeTx.Where(t => t.Type == "Expense" && t.Category == "FundRequest").Sum(t => t.Amount);

            var occupancyRate = Math.Round((double)occupiedRoomNights / availableRoomNights * 100.0, 1);
            var adr = occupiedRoomNights > 0 ? Math.Round(roomRevenue / occupiedRoomNights, 2) : 0m;
            var revPar = Math.Round(roomRevenue / availableRoomNights, 2);

            var categoryRevenue = periodBookings
                .GroupBy(b => b.Room?.Category ?? "Standard")
                .Select(g => new
                {
                    category = g.Key,
                    bookings = g.Count(),
                    revenue = g.Sum(x => (decimal)x.TotalPrice)
                })
                .OrderByDescending(x => x.revenue)
                .ToList();

            var dailySeries = Enumerable.Range(0, Math.Min(dayCount, 60))
                .Select(offset =>
                {
                    var d = start.Date.AddDays(offset);
                    var dayIncome = financeTx.Where(t => t.Type == "Income" && t.TransactionDate.Date == d).Sum(t => t.Amount)
                        + paidBookingsNoFolio.Where(b => b.PaidAt!.Value.Date == d && !financeTx.Any(t => t.ReferenceType == "Booking" && t.ReferenceId == b.Id.ToString())).Sum(b => (decimal)b.TotalPrice);
                    var dayExpense = financeTx.Where(t => t.Type == "Expense" && t.TransactionDate.Date == d).Sum(t => t.Amount);

                    return new
                    {
                        date = d.ToString("yyyy-MM-dd"),
                        income = dayIncome,
                        expense = dayExpense,
                        net = dayIncome - dayExpense
                    };
                })
                .ToList();

            return Ok(new
            {
                range = new { from = start.ToString("yyyy-MM-dd"), to = end.ToString("yyyy-MM-dd"), days = dayCount },
                kpis = new
                {
                    totalRevenue,
                    roomRevenue,
                    diningRevenue,
                    otherIncome,
                    totalExpenses,
                    payrollExpenses,
                    fundDisbursements,
                    netProfit = totalRevenue - totalExpenses,
                    occupiedRoomNights,
                    availableRoomNights,
                    occupancyRate,
                    adr,
                    revPar,
                    folioTransactionsCount = folioPayments.Count
                },
                categoryRevenue,
                dailySeries
            });
        }

        [HttpGet("operations")]
        public async Task<IActionResult> GetOperationsReport(
            [FromQuery] DateTime? from,
            [FromQuery] DateTime? to,
            CancellationToken cancellationToken)
        {
            var start = (from ?? DateTime.UtcNow.AddDays(-29)).Date;
            var end = (to ?? DateTime.UtcNow).Date.AddDays(1).AddTicks(-1);

            var bookings = await _dbContext.Bookings
                .AsNoTracking()
                .Where(b => b.CreatedAt >= start && b.CreatedAt <= end)
                .ToListAsync(cancellationToken);

            var housekeeping = await _dbContext.HousekeepingTasks
                .AsNoTracking()
                .Where(t => t.CreatedAt >= start && t.CreatedAt <= end)
                .ToListAsync(cancellationToken);

            var maintenance = await _dbContext.MaintenanceWorkOrders
                .AsNoTracking()
                .Where(w => w.ReportedAt >= start && w.ReportedAt <= end)
                .ToListAsync(cancellationToken);

            var inventory = await _dbContext.InventoryItems
                .AsNoTracking()
                .ToListAsync(cancellationToken);

            var fundRequests = await _dbContext.FundRequests
                .AsNoTracking()
                .Where(f => f.CreatedAt >= start && f.CreatedAt <= end)
                .ToListAsync(cancellationToken);

            var payroll = await _dbContext.SalaryPayments
                .AsNoTracking()
                .Where(p => p.PaidAt >= start && p.PaidAt <= end)
                .ToListAsync(cancellationToken);

            return Ok(new
            {
                range = new { from = start.ToString("yyyy-MM-dd"), to = end.ToString("yyyy-MM-dd") },
                reservations = new
                {
                    total = bookings.Count,
                    byStatus = bookings.GroupBy(b => b.Status.ToString()).Select(g => new { status = g.Key, count = g.Count() }),
                    bySource = bookings.GroupBy(b => b.BookingSource).Select(g => new { source = g.Key, count = g.Count() })
                },
                housekeeping = new
                {
                    total = housekeeping.Count,
                    clean = housekeeping.Count(t => t.Status == "Clean"),
                    pending = housekeeping.Count(t => t.Status != "Clean")
                },
                maintenance = new
                {
                    total = maintenance.Count,
                    resolved = maintenance.Count(w => w.Status == "Resolved"),
                    open = maintenance.Count(w => w.Status != "Resolved")
                },
                inventory = new
                {
                    totalItems = inventory.Count,
                    lowStock = inventory.Count(i => i.CurrentStock <= i.ReorderThreshold),
                    totalValue = inventory.Sum(i => i.CurrentStock * i.UnitCost),
                    byDepartment = inventory.GroupBy(i => i.DepartmentScope).Select(g => new
                    {
                        department = g.Key,
                        items = g.Count(),
                        lowStock = g.Count(x => x.CurrentStock <= x.ReorderThreshold),
                        value = g.Sum(x => x.CurrentStock * x.UnitCost)
                    })
                },
                finance = new
                {
                    fundRequestsCount = fundRequests.Count,
                    fundRequestsDisbursed = fundRequests.Where(f => f.Status == "Disbursed").Sum(f => f.Amount),
                    payrollDisbursed = payroll.Where(p => p.Status == "Paid").Sum(p => p.NetAmount),
                    payrollCount = payroll.Count(p => p.Status == "Paid")
                }
            });
        }
    }
}
