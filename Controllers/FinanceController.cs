using System.ComponentModel.DataAnnotations;
using Hotel_Management_System_Backend_dotNet.Common.Constants;
using Hotel_Management_System_Backend_dotNet.Data;
using Hotel_Management_System_Backend_dotNet.Entities;
using Hotel_Management_System_Backend_dotNet.Entities.Authorization;
using Hotel_Management_System_Backend_dotNet.Hubs;
using Hotel_Management_System_Backend_dotNet.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace Hotel_Management_System_Backend_dotNet.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    public class FinanceController(
        ApplicationDbContext dbContext,
        IPmsAccessService pmsAccessService,
        INotificationDispatcher notificationDispatcher,
        IAuditService auditService,
        IHubContext<DashboardHub> hubContext) : ControllerBase
    {
        private readonly ApplicationDbContext _dbContext = dbContext;
        private readonly IPmsAccessService _pmsAccessService = pmsAccessService;
        private readonly INotificationDispatcher _notificationDispatcher = notificationDispatcher;
        private readonly IAuditService _auditService = auditService;
        private readonly IHubContext<DashboardHub> _hubContext = hubContext;

        public sealed class CreateTransactionDto
        {
            [Required, MaxLength(30)]
            public string Type { get; set; } = "Income"; // Income | Expense

            [Required, MaxLength(80)]
            public string Category { get; set; } = "Other";

            [Required, MaxLength(200)]
            public string Title { get; set; } = string.Empty;

            [MaxLength(800)]
            public string? Description { get; set; }

            [Range(0.01, 100000000)]
            public decimal Amount { get; set; }

            [MaxLength(50)]
            public string PaymentMethod { get; set; } = "Cash";

            public string? DepartmentId { get; set; }
            public DateTime? TransactionDate { get; set; }
        }

        public sealed class CreateFundRequestDto
        {
            [Required, MaxLength(200)]
            public string Title { get; set; } = string.Empty;

            [MaxLength(1000)]
            public string? Description { get; set; }

            [MaxLength(80)]
            public string Category { get; set; } = "InventoryPurchase";

            [Range(1, 50000000)]
            public decimal Amount { get; set; }

            public string? DepartmentId { get; set; }
        }

        public sealed class ReviewFundRequestDto
        {
            [Required, MaxLength(30)]
            public string Action { get; set; } = "Disburse"; // Approve | Disburse | Reject

            [MaxLength(500)]
            public string? Notes { get; set; }

            [MaxLength(50)]
            public string PaymentMethod { get; set; } = "BankTransfer";
        }

        public sealed class IndividualPayrollDto
        {
            [Required]
            public string StaffMemberId { get; set; } = string.Empty;

            [MaxLength(30)]
            public string? PayPeriod { get; set; } // yyyy-MM

            public decimal? Bonus { get; set; }
            public decimal? Deductions { get; set; }
            public string? PaymentMethod { get; set; }
            public string? Notes { get; set; }
        }

        public sealed class BulkPayrollDto
        {
            [MaxLength(30)]
            public string? PayPeriod { get; set; }
            public List<string>? StaffMemberIds { get; set; }
            public decimal? Bonus { get; set; }
            public decimal? Deductions { get; set; }
            public string? PaymentMethod { get; set; }
            public string? Notes { get; set; }
        }

        [HttpGet("summary")]
        [Authorize(Policy = "FinanceAccess")]
        public async Task<IActionResult> GetSummary(CancellationToken cancellationToken)
        {
            var transactions = await _dbContext.FinanceTransactions
                .AsNoTracking()
                .OrderByDescending(t => t.TransactionDate)
                .ToListAsync(cancellationToken);

            var totalIncome = transactions.Where(t => t.Type == "Income").Sum(t => t.Amount);
            var totalExpenses = transactions.Where(t => t.Type == "Expense").Sum(t => t.Amount);

            var pendingFunds = await _dbContext.FundRequests
                .AsNoTracking()
                .Where(f => f.Status == "Pending" || f.Status == "Approved")
                .ToListAsync(cancellationToken);

            var currentPeriod = DateTime.UtcNow.ToString("yyyy-MM");
            var payrollThisMonth = await _dbContext.SalaryPayments
                .AsNoTracking()
                .Where(p => p.PayPeriod == currentPeriod && p.Status == "Paid")
                .SumAsync(p => (decimal?)p.NetAmount, cancellationToken) ?? 0m;

            return Ok(new
            {
                totalIncome,
                totalExpenses,
                netProfit = totalIncome - totalExpenses,
                pendingFundRequestsCount = pendingFunds.Count,
                pendingFundRequestsAmount = pendingFunds.Sum(f => f.Amount),
                payrollPaidThisMonth = payrollThisMonth,
                currentPeriod,
                incomeByCategory = transactions
                    .Where(t => t.Type == "Income")
                    .GroupBy(t => t.Category)
                    .Select(g => new { category = g.Key, amount = g.Sum(x => x.Amount), count = g.Count() })
                    .OrderByDescending(x => x.amount),
                expenseByCategory = transactions
                    .Where(t => t.Type == "Expense")
                    .GroupBy(t => t.Category)
                    .Select(g => new { category = g.Key, amount = g.Sum(x => x.Amount), count = g.Count() })
                    .OrderByDescending(x => x.amount),
                recentTransactions = transactions.Take(10)
            });
        }

        [HttpGet("transactions")]
        [Authorize(Policy = "FinanceAccess")]
        public async Task<IActionResult> GetTransactions(
            [FromQuery] string? type,
            [FromQuery] string? category,
            [FromQuery] DateTime? from,
            [FromQuery] DateTime? to,
            [FromQuery] string? search,
            [FromQuery] int limit = 200,
            CancellationToken cancellationToken = default)
        {
            var query = _dbContext.FinanceTransactions
                .AsNoTracking()
                .Include(t => t.Department)
                .AsQueryable();

            if (!string.IsNullOrWhiteSpace(type) && !type.Equals("all", StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(t => t.Type.ToLower() == type.Trim().ToLower());
            }

            if (!string.IsNullOrWhiteSpace(category) && !category.Equals("all", StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(t => t.Category.ToLower() == category.Trim().ToLower());
            }

            if (from.HasValue) query = query.Where(t => t.TransactionDate >= from.Value);
            if (to.HasValue) query = query.Where(t => t.TransactionDate <= to.Value);

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim().ToLower();
                query = query.Where(t =>
                    t.Title.ToLower().Contains(term) ||
                    t.Category.ToLower().Contains(term) ||
                    (t.Description != null && t.Description.ToLower().Contains(term)));
            }

            var list = await query
                .OrderByDescending(t => t.TransactionDate)
                .Take(limit)
                .Select(t => new
                {
                    t.Id,
                    t.Type,
                    t.Category,
                    t.Title,
                    t.Description,
                    t.Amount,
                    t.PaymentMethod,
                    t.DepartmentId,
                    DepartmentName = t.Department != null ? t.Department.Name : null,
                    t.ReferenceType,
                    t.ReferenceId,
                    t.TransactionDate,
                    t.CreatedAt
                })
                .ToListAsync(cancellationToken);

            return Ok(list);
        }

        [HttpPost("transactions")]
        [Authorize(Policy = "FinanceAccess")]
        public async Task<IActionResult> CreateTransaction([FromBody] CreateTransactionDto dto, CancellationToken cancellationToken)
        {
            var caller = await _pmsAccessService.GetCallerContextAsync(User, cancellationToken);
            if (caller is null) return Unauthorized();

            var txDate = dto.TransactionDate.HasValue
                ? dto.TransactionDate.Value.Kind == DateTimeKind.Unspecified
                    ? DateTime.SpecifyKind(dto.TransactionDate.Value, DateTimeKind.Utc)
                    : dto.TransactionDate.Value.ToUniversalTime()
                : DateTime.UtcNow;

            var typeNormalized = dto.Type.Trim().Equals("Expense", StringComparison.OrdinalIgnoreCase) ? "Expense" : "Income";
            var tx = new FinanceTransaction
            {
                Type = typeNormalized,
                Category = dto.Category.Trim(),
                Title = dto.Title.Trim(),
                Description = dto.Description?.Trim(),
                Amount = dto.Amount,
                PaymentMethod = string.IsNullOrWhiteSpace(dto.PaymentMethod) ? "Cash" : dto.PaymentMethod.Trim(),
                DepartmentId = dto.DepartmentId,
                ReferenceType = "Manual",
                RecordedByUserId = caller.UserId,
                TransactionDate = txDate
            };

            _dbContext.FinanceTransactions.Add(tx);
            await _dbContext.SaveChangesAsync(cancellationToken);

            await _auditService.LogAsync(
                action: "CreateFinanceTransaction",
                category: "Finance",
                entityName: "FinanceTransaction",
                entityId: tx.Id.ToString(),
                details: $"Recorded {tx.Type} of ৳{tx.Amount:N0} ({tx.Category}: {tx.Title})"
            );

            await _hubContext.Clients.Group(DashboardHub.GroupName).SendAsync("DashboardUpdated", new { type = "finance" }, cancellationToken);
            return Ok(new
            {
                tx.Id,
                tx.Type,
                tx.Category,
                tx.Title,
                tx.Description,
                tx.Amount,
                tx.PaymentMethod,
                tx.DepartmentId,
                tx.ReferenceType,
                tx.ReferenceId,
                tx.TransactionDate,
                tx.CreatedAt
            });
        }

        [HttpDelete("transactions/{id:guid}")]
        [Authorize(Policy = "FinanceAccess")]
        public async Task<IActionResult> DeleteTransaction(Guid id, CancellationToken cancellationToken)
        {
            var tx = await _dbContext.FinanceTransactions.FirstOrDefaultAsync(t => t.Id == id, cancellationToken);
            if (tx is null) return NotFound(new { message = "Transaction not found." });

            _dbContext.FinanceTransactions.Remove(tx);
            await _dbContext.SaveChangesAsync(cancellationToken);
            return NoContent();
        }

        // =========================================================================
        // FUND REQUESTS (Dept Managers submit -> FinanceManager / Admin review & disburse)
        // =========================================================================
        [HttpGet("fund-requests")]
        [Authorize(Policy = "ManagerAccess")]
        public async Task<IActionResult> GetFundRequests([FromQuery] string? status, CancellationToken cancellationToken)
        {
            var caller = await _pmsAccessService.GetCallerContextAsync(User, cancellationToken);
            if (caller is null) return Unauthorized();

            var query = _dbContext.FundRequests
                .AsNoTracking()
                .Include(f => f.Department)
                .Include(f => f.RequestedByUser)
                .AsQueryable();

            if (!caller.IsAdmin && !caller.IsFinanceManager)
            {
                query = query.Where(f =>
                    f.RequestedByUserId == caller.UserId ||
                    (caller.DepartmentId != null && f.DepartmentId == caller.DepartmentId));
            }

            if (!string.IsNullOrWhiteSpace(status) && !status.Equals("all", StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(f => f.Status.ToLower() == status.Trim().ToLower());
            }

            var list = await query
                .OrderByDescending(f => f.CreatedAt)
                .Take(150)
                .Select(f => new
                {
                    f.Id,
                    f.RequestCode,
                    f.Title,
                    f.Description,
                    f.Category,
                    f.Amount,
                    f.DepartmentId,
                    DepartmentName = f.Department != null ? f.Department.Name : (f.DepartmentName ?? "Operations"),
                    f.RequestedByUserId,
                    RequestedByName = f.RequestedByUser != null ? f.RequestedByUser.FullName : "Manager",
                    f.Status,
                    f.RejectionReason,
                    f.DisbursementNotes,
                    f.FinanceTransactionId,
                    f.ReviewedAt,
                    f.CreatedAt
                })
                .ToListAsync(cancellationToken);

            return Ok(list);
        }

        [HttpPost("fund-requests")]
        [Authorize(Policy = "ManagerAccess")]
        public async Task<IActionResult> CreateFundRequest([FromBody] CreateFundRequestDto dto, CancellationToken cancellationToken)
        {
            var caller = await _pmsAccessService.GetCallerContextAsync(User, cancellationToken);
            if (caller is null) return Unauthorized();

            var deptId = !string.IsNullOrWhiteSpace(dto.DepartmentId) ? dto.DepartmentId : caller.DepartmentId;
            var deptName = deptId != null
                ? (await _dbContext.Departments.AsNoTracking().FirstOrDefaultAsync(d => d.Id == deptId, cancellationToken))?.Name ?? caller.DepartmentName
                : caller.DepartmentName ?? "Operations";

            var req = new FundRequest
            {
                RequestCode = $"FR-{DateTime.UtcNow:yyMM}-{Random.Shared.Next(1000, 9999)}",
                Title = dto.Title.Trim(),
                Description = dto.Description?.Trim(),
                Category = string.IsNullOrWhiteSpace(dto.Category) ? "InventoryPurchase" : dto.Category.Trim(),
                Amount = dto.Amount,
                DepartmentId = deptId,
                DepartmentName = deptName,
                RequestedByUserId = caller.UserId,
                Status = "Pending"
            };

            _dbContext.FundRequests.Add(req);
            await _dbContext.SaveChangesAsync(cancellationToken);

            await _notificationDispatcher.DispatchToStaffAsync(
                new NotificationDispatchRequest(
                    Title: $"New Fund Request ({req.RequestCode}): ৳{req.Amount:N0}",
                    Message: $"{caller.FullName} ({deptName}) requested ৳{req.Amount:N0} for '{req.Title}'.",
                    Type: "finance",
                    Link: "/pms/finance/fund-requests"
                ),
                targetRole: $"{Roles.FinanceManager},{Roles.Admin}",
                saveToDatabase: true,
                cancellationToken: cancellationToken);

            await _auditService.LogAsync(
                action: "CreateFundRequest",
                category: "Finance",
                entityName: "FundRequest",
                entityId: req.Id.ToString(),
                details: $"Manager {caller.FullName} requested ৳{req.Amount:N0} ({req.Category}: {req.Title})"
            );

            return Ok(new
            {
                req.Id,
                req.RequestCode,
                req.Title,
                req.Description,
                req.Category,
                req.Amount,
                req.DepartmentId,
                req.DepartmentName,
                req.RequestedByUserId,
                req.Status,
                req.CreatedAt
            });
        }

        [HttpPost("fund-requests/{id:guid}/review")]
        [Authorize(Policy = "FinanceAccess")]
        public async Task<IActionResult> ReviewFundRequest(Guid id, [FromBody] ReviewFundRequestDto dto, CancellationToken cancellationToken)
        {
            var caller = await _pmsAccessService.GetCallerContextAsync(User, cancellationToken);
            if (caller is null) return Unauthorized();

            var req = await _dbContext.FundRequests
                .Include(f => f.Department)
                .FirstOrDefaultAsync(f => f.Id == id, cancellationToken);

            if (req is null) return NotFound(new { message = "Fund request not found." });

            if (req.Status == "Disbursed" || req.Status == "Rejected")
            {
                return BadRequest(new { message = $"Fund request is already finalized ({req.Status})." });
            }

            var action = dto.Action.Trim();
            req.ReviewedByUserId = caller.UserId;
            req.ReviewedAt = DateTime.UtcNow;
            req.UpdatedAt = DateTime.UtcNow;

            if (action.Equals("Reject", StringComparison.OrdinalIgnoreCase))
            {
                req.Status = "Rejected";
                req.RejectionReason = dto.Notes?.Trim() ?? "Rejected by Finance.";
            }
            else if (action.Equals("Approve", StringComparison.OrdinalIgnoreCase))
            {
                req.Status = "Approved";
                req.DisbursementNotes = dto.Notes?.Trim();
            }
            else if (action.Equals("Disburse", StringComparison.OrdinalIgnoreCase))
            {
                req.Status = "Disbursed";
                req.DisbursementNotes = dto.Notes?.Trim() ?? $"Disbursed via {dto.PaymentMethod}";

                var tx = new FinanceTransaction
                {
                    Type = "Expense",
                    Category = "FundRequest",
                    Title = $"Fund Disbursed ({req.RequestCode}): {req.Title}",
                    Description = $"{req.DepartmentName ?? "Operations"} — {req.DisbursementNotes}",
                    Amount = req.Amount,
                    PaymentMethod = string.IsNullOrWhiteSpace(dto.PaymentMethod) ? "BankTransfer" : dto.PaymentMethod.Trim(),
                    DepartmentId = req.DepartmentId,
                    ReferenceType = "FundRequest",
                    ReferenceId = req.Id.ToString(),
                    RecordedByUserId = caller.UserId,
                    TransactionDate = DateTime.UtcNow
                };

                _dbContext.FinanceTransactions.Add(tx);
                req.FinanceTransactionId = tx.Id;
            }
            else
            {
                return BadRequest(new { message = "Action must be Approve, Disburse, or Reject." });
            }

            await _dbContext.SaveChangesAsync(cancellationToken);

            await _notificationDispatcher.DispatchToUserAsync(
                req.RequestedByUserId,
                new NotificationDispatchRequest(
                    Title: $"Fund Request {req.Status}: {req.RequestCode}",
                    Message: req.Status == "Rejected"
                        ? $"Your request '{req.Title}' (৳{req.Amount:N0}) was rejected: {req.RejectionReason}"
                        : $"Your request '{req.Title}' (৳{req.Amount:N0}) is now {req.Status}.",
                    Type: "finance",
                    Link: "/pms/finance/fund-requests"
                ),
                NotificationCategory.General,
                saveToDatabase: true,
                cancellationToken: cancellationToken);

            await _auditService.LogAsync(
                action: $"FundRequest{req.Status}",
                category: "Finance",
                entityName: "FundRequest",
                entityId: req.Id.ToString(),
                details: $"Finance {req.Status} fund request {req.RequestCode} for ৳{req.Amount:N0}"
            );

            await _hubContext.Clients.Group(DashboardHub.GroupName).SendAsync("DashboardUpdated", new { type = "finance" }, cancellationToken);
            return Ok(new
            {
                req.Id,
                req.RequestCode,
                req.Title,
                req.Description,
                req.Category,
                req.Amount,
                req.DepartmentId,
                DepartmentName = req.Department?.Name ?? req.DepartmentName ?? "Operations",
                req.RequestedByUserId,
                req.Status,
                req.RejectionReason,
                req.DisbursementNotes,
                req.FinanceTransactionId,
                req.ReviewedByUserId,
                req.ReviewedAt,
                req.CreatedAt,
                req.UpdatedAt
            });
        }

        // =========================================================================
        // STAFF PAYROLL (INDIVIDUAL & BULK)
        // =========================================================================
        [HttpGet("payroll")]
        [Authorize(Policy = "FinanceAccess")]
        public async Task<IActionResult> GetPayroll([FromQuery] string? payPeriod, CancellationToken cancellationToken)
        {
            var targetPeriod = string.IsNullOrWhiteSpace(payPeriod) ? DateTime.UtcNow.ToString("yyyy-MM") : payPeriod.Trim();

            var staffList = await _dbContext.StaffMembers
                .AsNoTracking()
                .Include(s => s.Department)
                .Include(s => s.Designation)
                .Where(s => s.Status != "Terminated")
                .OrderBy(s => s.FirstName)
                .ToListAsync(cancellationToken);

            var periodPayments = await _dbContext.SalaryPayments
                .AsNoTracking()
                .Where(p => p.PayPeriod == targetPeriod)
                .ToListAsync(cancellationToken);

            var paidStaffSet = periodPayments.Where(p => p.Status == "Paid").Select(p => p.StaffMemberId).ToHashSet();

            var employees = staffList.Select(s =>
            {
                var baseSalary = s.Salary ?? s.Designation?.BaseSalary ?? 0m;
                var paidRecord = periodPayments.FirstOrDefault(p => p.StaffMemberId == s.Id);
                var netSalary = paidRecord?.NetAmount ?? baseSalary;

                return new
                {
                    s.Id,
                    s.StaffCode,
                    s.UserId,
                    FullName = s.FullName,
                    s.Email,
                    s.Phone,
                    DepartmentName = s.Department?.Name ?? "General",
                    DesignationTitle = s.Designation?.Title ?? "Staff",
                    s.Status,
                    BaseSalary = baseSalary,
                    s.BonusAllowance,
                    s.Deductions,
                    NetSalary = netSalary,
                    PaymentMethod = string.IsNullOrWhiteSpace(s.PaymentMethod) ? "BankTransfer" : s.PaymentMethod,
                    s.BankName,
                    s.BankAccountNumber,
                    s.BankRoutingOrBranch,
                    s.LastPaidAt,
                    PaidForPeriod = paidStaffSet.Contains(s.Id),
                    LastPaymentRecord = paidRecord is null ? null : new
                    {
                        paidRecord.Id,
                        paidRecord.Bonus,
                        paidRecord.Deductions,
                        paidRecord.NetAmount,
                        paidRecord.PaymentMethod,
                        paidRecord.PaidAt
                    }
                };
            }).ToList();

            var history = await _dbContext.SalaryPayments
                .AsNoTracking()
                .Include(p => p.StaffMember)
                .OrderByDescending(p => p.PaidAt)
                .Take(100)
                .Select(p => new
                {
                    p.Id,
                    p.StaffMemberId,
                    StaffName = p.StaffMember != null ? p.StaffMember.FirstName + " " + p.StaffMember.LastName : "Staff",
                    StaffCode = p.StaffMember != null ? p.StaffMember.StaffCode : "",
                    p.PayPeriod,
                    p.BaseSalary,
                    p.Bonus,
                    p.Deductions,
                    p.NetAmount,
                    p.PaymentMethod,
                    p.Status,
                    p.Notes,
                    p.PaidAt
                })
                .ToListAsync(cancellationToken);

            return Ok(new
            {
                payPeriod = targetPeriod,
                totalMonthlyLiability = employees
                    .Where(e => !string.Equals(e.Status, "Suspended", StringComparison.OrdinalIgnoreCase))
                    .Sum(e => e.BaseSalary),
                totalPaidThisPeriod = periodPayments.Where(p => p.Status == "Paid").Sum(p => p.NetAmount),
                pendingEmployeesCount = employees.Count(e =>
                    !e.PaidForPeriod &&
                    e.BaseSalary > 0m &&
                    !string.Equals(e.Status, "Suspended", StringComparison.OrdinalIgnoreCase)),
                employees,
                history
            });
        }

        [HttpPost("payroll/pay-individual")]
        [Authorize(Policy = "FinanceAccess")]
        public async Task<IActionResult> PayIndividual([FromBody] IndividualPayrollDto dto, CancellationToken cancellationToken)
        {
            var caller = await _pmsAccessService.GetCallerContextAsync(User, cancellationToken);
            if (caller is null) return Unauthorized();

            var targetPeriod = string.IsNullOrWhiteSpace(dto.PayPeriod) ? DateTime.UtcNow.ToString("yyyy-MM") : dto.PayPeriod.Trim();

            var staff = await _dbContext.StaffMembers
                .Include(s => s.Designation)
                .Include(s => s.Department)
                .FirstOrDefaultAsync(s => s.Id == dto.StaffMemberId, cancellationToken);

            if (staff is null) return NotFound(new { message = "Staff member not found." });

            if (string.Equals(staff.Status, "Terminated", StringComparison.OrdinalIgnoreCase))
            {
                return BadRequest(new { message = $"Cannot process payroll for terminated employee {staff.FullName}." });
            }

            var alreadyPaid = await _dbContext.SalaryPayments.AnyAsync(
                p => p.StaffMemberId == staff.Id && p.PayPeriod == targetPeriod && p.Status == "Paid", cancellationToken);
            if (alreadyPaid)
            {
                return Conflict(new { message = $"{staff.FullName} has already been paid for period {targetPeriod}." });
            }

            var baseSalary = staff.Salary ?? staff.Designation?.BaseSalary ?? 0m;
            var bonus = dto.Bonus ?? 0m;
            var deductions = dto.Deductions ?? 0m;

            if (bonus < 0m || deductions < 0m)
            {
                return BadRequest(new { message = "Bonus and deductions cannot be negative." });
            }

            var netAmount = Math.Max(0m, baseSalary + bonus - deductions);
            var method = string.IsNullOrWhiteSpace(dto.PaymentMethod)
                ? (string.IsNullOrWhiteSpace(staff.PaymentMethod) ? "BankTransfer" : staff.PaymentMethod.Trim())
                : dto.PaymentMethod.Trim();

            if (netAmount <= 0m) return BadRequest(new { message = "Net salary must be greater than zero. Update staff salary first." });

            var tx = new FinanceTransaction
            {
                Type = "Expense",
                Category = "Payroll",
                Title = $"Salary ({targetPeriod}): {staff.FullName}",
                Description = $"Base ৳{baseSalary:N0} + Bonus ৳{bonus:N0} - Ded ৳{deductions:N0}",
                Amount = netAmount,
                PaymentMethod = method,
                DepartmentId = staff.DepartmentId,
                ReferenceType = "SalaryPayment",
                RecordedByUserId = caller.UserId,
                TransactionDate = DateTime.UtcNow
            };
            _dbContext.FinanceTransactions.Add(tx);

            var payment = new SalaryPayment
            {
                StaffMemberId = staff.Id,
                UserId = staff.UserId,
                PayPeriod = targetPeriod,
                BaseSalary = baseSalary,
                Bonus = bonus,
                Deductions = deductions,
                NetAmount = netAmount,
                PaymentMethod = method,
                Status = "Paid",
                Notes = dto.Notes?.Trim(),
                PaidByUserId = caller.UserId,
                FinanceTransactionId = tx.Id,
                PaidAt = DateTime.UtcNow
            };
            tx.ReferenceId = payment.Id.ToString();

            _dbContext.SalaryPayments.Add(payment);
            staff.LastPaidAt = payment.PaidAt;
            await _dbContext.SaveChangesAsync(cancellationToken);

            if (!string.IsNullOrWhiteSpace(staff.UserId))
            {
                await _notificationDispatcher.DispatchToUserAsync(
                    staff.UserId,
                    new NotificationDispatchRequest(
                        Title: $"Salary Credited ({targetPeriod}): ৳{netAmount:N0}",
                        Message: $"Your salary payment of ৳{netAmount:N0} via {method} has been disbursed.",
                        Type: "finance",
                        Link: "/pms/my-profile"
                    ),
                    NotificationCategory.General,
                    saveToDatabase: true,
                    cancellationToken: cancellationToken);
            }

            await _auditService.LogAsync(
                action: "PayIndividualSalary",
                category: "Finance",
                entityName: "SalaryPayment",
                entityId: payment.Id.ToString(),
                details: $"Disbursed {targetPeriod} salary of ৳{netAmount:N0} to {staff.FullName}"
            );

            await _hubContext.Clients.Group(DashboardHub.GroupName).SendAsync("DashboardUpdated", new { type = "payroll" }, cancellationToken);
            return Ok(new
            {
                payment.Id,
                payment.StaffMemberId,
                StaffName = staff.FullName,
                staff.StaffCode,
                payment.PayPeriod,
                payment.BaseSalary,
                payment.Bonus,
                payment.Deductions,
                payment.NetAmount,
                payment.PaymentMethod,
                payment.Status,
                payment.Notes,
                payment.PaidByUserId,
                payment.FinanceTransactionId,
                payment.PaidAt,
                payment.CreatedAt,
                message = $"Disbursed {targetPeriod} salary of ৳{netAmount:N0} to {staff.FullName}."
            });
        }

        [HttpPost("payroll/pay-bulk")]
        [Authorize(Policy = "FinanceAccess")]
        public async Task<IActionResult> PayBulk([FromBody] BulkPayrollDto dto, CancellationToken cancellationToken)
        {
            var caller = await _pmsAccessService.GetCallerContextAsync(User, cancellationToken);
            if (caller is null) return Unauthorized();

            var targetPeriod = string.IsNullOrWhiteSpace(dto.PayPeriod) ? DateTime.UtcNow.ToString("yyyy-MM") : dto.PayPeriod.Trim();

            var bulkBonus = dto.Bonus ?? 0m;
            var bulkDeductions = dto.Deductions ?? 0m;
            if (bulkBonus < 0m || bulkDeductions < 0m)
            {
                return BadRequest(new { message = "Bonus and deductions cannot be negative." });
            }

            var staffQuery = _dbContext.StaffMembers
                .Include(s => s.Designation)
                .Where(s => s.Status != "Terminated" && s.Status != "Suspended");

            if (dto.StaffMemberIds != null && dto.StaffMemberIds.Count > 0)
            {
                staffQuery = staffQuery.Where(s => dto.StaffMemberIds.Contains(s.Id));
            }

            var candidates = await staffQuery.ToListAsync(cancellationToken);
            var alreadyPaidIds = (await _dbContext.SalaryPayments
                .Where(p => p.PayPeriod == targetPeriod && p.Status == "Paid")
                .Select(p => p.StaffMemberId)
                .ToListAsync(cancellationToken))
                .ToHashSet();

            var paidCount = 0;
            decimal totalDisbursed = 0m;
            var notifyUsers = new List<(string UserId, decimal Net, string Method)>();

            foreach (var staff in candidates)
            {
                if (alreadyPaidIds.Contains(staff.Id)) continue;

                var baseSalary = staff.Salary ?? staff.Designation?.BaseSalary ?? 0m;
                var netAmount = Math.Max(0m, baseSalary + bulkBonus - bulkDeductions);
                if (netAmount <= 0m) continue;

                var method = string.IsNullOrWhiteSpace(dto.PaymentMethod)
                    ? (string.IsNullOrWhiteSpace(staff.PaymentMethod) ? "BankTransfer" : staff.PaymentMethod.Trim())
                    : dto.PaymentMethod.Trim();

                var tx = new FinanceTransaction
                {
                    Type = "Expense",
                    Category = "Payroll",
                    Title = $"Bulk Payroll ({targetPeriod}): {staff.FullName}",
                    Description = $"Base ৳{baseSalary:N0} + Bonus ৳{bulkBonus:N0} - Ded ৳{bulkDeductions:N0}",
                    Amount = netAmount,
                    PaymentMethod = method,
                    DepartmentId = staff.DepartmentId,
                    ReferenceType = "SalaryPayment",
                    RecordedByUserId = caller.UserId,
                    TransactionDate = DateTime.UtcNow
                };
                _dbContext.FinanceTransactions.Add(tx);

                var payment = new SalaryPayment
                {
                    StaffMemberId = staff.Id,
                    UserId = staff.UserId,
                    PayPeriod = targetPeriod,
                    BaseSalary = baseSalary,
                    Bonus = bulkBonus,
                    Deductions = bulkDeductions,
                    NetAmount = netAmount,
                    PaymentMethod = method,
                    Status = "Paid",
                    Notes = string.IsNullOrWhiteSpace(dto.Notes) ? $"Bulk payroll run {targetPeriod}" : dto.Notes.Trim(),
                    PaidByUserId = caller.UserId,
                    FinanceTransactionId = tx.Id,
                    PaidAt = DateTime.UtcNow
                };
                tx.ReferenceId = payment.Id.ToString();

                _dbContext.SalaryPayments.Add(payment);
                staff.LastPaidAt = payment.PaidAt;
                paidCount++;
                totalDisbursed += netAmount;

                if (!string.IsNullOrWhiteSpace(staff.UserId))
                {
                    notifyUsers.Add((staff.UserId, netAmount, method));
                }
            }

            if (paidCount == 0)
            {
                return BadRequest(new { message = $"No eligible unpaid staff with configured salary found for {targetPeriod}." });
            }

            await _dbContext.SaveChangesAsync(cancellationToken);

            foreach (var (uid, net, method) in notifyUsers)
            {
                await _notificationDispatcher.DispatchToUserAsync(
                    uid,
                    new NotificationDispatchRequest(
                        Title: $"Salary Credited ({targetPeriod}): ৳{net:N0}",
                        Message: $"Your {targetPeriod} salary of ৳{net:N0} via {method} has been disbursed.",
                        Type: "finance",
                        Link: "/pms/my-profile"
                    ),
                    NotificationCategory.General,
                    saveToDatabase: true,
                    cancellationToken: cancellationToken);
            }

            await _auditService.LogAsync(
                action: "RunBulkPayroll",
                category: "Finance",
                entityName: "SalaryPayment",
                entityId: targetPeriod,
                details: $"Disbursed bulk payroll for {targetPeriod}: {paidCount} employee(s), Total ৳{totalDisbursed:N0}"
            );

            await _hubContext.Clients.Group(DashboardHub.GroupName).SendAsync("DashboardUpdated", new { type = "payroll" }, cancellationToken);

            return Ok(new
            {
                payPeriod = targetPeriod,
                paidCount,
                totalDisbursed,
                message = $"Disbursed salaries for {paidCount} employee(s) totaling ৳{totalDisbursed:N0}."
            });
        }
    }
}
