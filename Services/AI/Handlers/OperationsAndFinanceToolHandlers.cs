using System.Text.Json;
using Hotel_Management_System_Backend_dotNet.Common.Constants;
using Hotel_Management_System_Backend_dotNet.Common.Time;
using Hotel_Management_System_Backend_dotNet.Data;
using Hotel_Management_System_Backend_dotNet.DTOs.AI;
using Hotel_Management_System_Backend_dotNet.Entities;
using Hotel_Management_System_Backend_dotNet.Entities.Authorization;
using Hotel_Management_System_Backend_dotNet.Hubs;
using Hotel_Management_System_Backend_dotNet.Services.Interfaces;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace Hotel_Management_System_Backend_dotNet.Services.AI.Handlers;

public sealed class OperationsAndFinanceToolHandlers(
    ApplicationDbContext db,
    UserManager<ApplicationUser> userManager,
    IPmsAccessService pmsAccessService,
    IDashboardService dashboardService,
    IAuditService auditService,
    INotificationDispatcher notificationDispatcher,
    IHubContext<DashboardHub> hubContext)
{
    private readonly ApplicationDbContext _db = db;
    private readonly UserManager<ApplicationUser> _userManager = userManager;
    private readonly IPmsAccessService _pmsAccess = pmsAccessService;
    private readonly IDashboardService _dashboard = dashboardService;
    private readonly IAuditService _audit = auditService;
    private readonly INotificationDispatcher _notifications = notificationDispatcher;
    private readonly IHubContext<DashboardHub> _hub = hubContext;

    private static bool CanAccessHousekeeping(ChatCallerIdentity c) =>
        c.PmsContext is { } p && (p.IsAdmin || p.IsHotelServiceManager ||
            (p.IsStaff && string.Equals(p.DepartmentScope, DepartmentScopes.Housekeeping, StringComparison.OrdinalIgnoreCase)));

    private static bool CanAccessMaintenance(ChatCallerIdentity c) =>
        c.PmsContext is { } p && (p.IsAdmin || p.IsHotelServiceManager ||
            (p.IsStaff && string.Equals(p.DepartmentScope, DepartmentScopes.Maintenance, StringComparison.OrdinalIgnoreCase)));

    private static bool CanAccessRestaurant(ChatCallerIdentity c) =>
        c.PmsContext is { } p && (p.IsAdmin || p.IsRestaurantManager ||
            (p.IsStaff && string.Equals(p.DepartmentScope, DepartmentScopes.Restaurant, StringComparison.OrdinalIgnoreCase)));

    private static bool CanAccessFinance(ChatCallerIdentity c) =>
        c.PmsContext is { } p && (p.IsAdmin || p.IsFinanceManager);

    private string? ResolveAllowedInventoryBucket(ChatCallerIdentity c)
    {
        var p = c.PmsContext;
        if (p is null) return null;
        if (p.IsAdmin) return "ALL";
        if (p.IsFrontDeskManager) return "FrontDesk";
        if (p.IsHotelServiceManager) return "HotelService";
        if (p.IsRestaurantManager) return "Restaurant";
        if (p.IsFinanceManager) return "Finance";

        var bucket = _pmsAccess.NormalizeInventoryScope(p.DepartmentScope ?? p.DepartmentName);
        return bucket == "General" ? null : bucket;
    }

    public async Task<ToolRunResult> HandleReadAsync(
        string toolName,
        JsonElement args,
        ChatCallerIdentity caller,
        CancellationToken ct)
    {
        return toolName switch
        {
            ChatToolNames.GetHousekeepingOverview => await GetHousekeepingAsync(args, caller, ct),
            ChatToolNames.GetMaintenanceWorkOrders => await GetMaintenanceAsync(args, caller, ct),
            ChatToolNames.GetRestaurantOrdersAndMenu => await GetRestaurantAsync(args, caller, ct),
            ChatToolNames.GetDepartmentInventory => await GetInventoryAsync(args, caller, ct),
            ChatToolNames.GetFundRequests => await GetFundRequestsAsync(args, caller, ct),
            ChatToolNames.GetFinanceAndReportsSummary => await GetFinanceSummaryAsync(args, caller, ct),
            ChatToolNames.GetExecutiveDashboard => await GetExecutiveDashboardAsync(args, caller, ct),
            _ => ToolRunResult.Fail($"Unsupported operational read tool '{toolName}'.")
        };
    }

    public async Task<ToolRunResult> StageMutationAsync(
        string toolName,
        JsonElement args,
        ChatCallerIdentity caller,
        CancellationToken ct)
    {
        return toolName switch
        {
            ChatToolNames.ManageHousekeepingTask => await StageHousekeepingTaskAsync(args, caller, ct),
            ChatToolNames.LogOrUpdateLostAndFound => await StageLostAndFoundAsync(args, caller, ct),
            ChatToolNames.ManageMaintenanceWorkOrder => await StageMaintenanceAsync(args, caller, ct),
            ChatToolNames.ManageRestaurantOrder => await StageRestaurantAsync(args, caller, ct),
            ChatToolNames.RecordInventoryMovement => await StageInventoryMovementAsync(args, caller, ct),
            ChatToolNames.AssignStaffTask => await StageAssignTaskAsync(args, caller, ct),
            ChatToolNames.SubmitFundRequest => StageSubmitFundRequest(args, caller),
            ChatToolNames.ReviewFundRequest => await StageReviewFundRequestAsync(args, caller, ct),
            ChatToolNames.RecordFinanceTransaction => StageFinanceTransaction(args, caller),
            _ => ToolRunResult.Fail($"Unsupported operational mutating tool '{toolName}'.")
        };
    }

    public async Task<ToolRunResult> ExecuteMutationAsync(
        string toolName,
        JsonElement args,
        ChatCallerIdentity caller,
        CancellationToken ct)
    {
        return toolName switch
        {
            ChatToolNames.ManageHousekeepingTask => await ExecuteHousekeepingTaskAsync(args, caller, ct),
            ChatToolNames.LogOrUpdateLostAndFound => await ExecuteLostAndFoundAsync(args, caller, ct),
            ChatToolNames.ManageMaintenanceWorkOrder => await ExecuteMaintenanceAsync(args, caller, ct),
            ChatToolNames.ManageRestaurantOrder => await ExecuteRestaurantAsync(args, caller, ct),
            ChatToolNames.RecordInventoryMovement => await ExecuteInventoryMovementAsync(args, caller, ct),
            ChatToolNames.AssignStaffTask => await ExecuteAssignTaskAsync(args, caller, ct),
            ChatToolNames.SubmitFundRequest => await ExecuteSubmitFundRequestAsync(args, caller, ct),
            ChatToolNames.ReviewFundRequest => await ExecuteReviewFundRequestAsync(args, caller, ct),
            ChatToolNames.RecordFinanceTransaction => await ExecuteFinanceTransactionAsync(args, caller, ct),
            _ => ToolRunResult.Fail($"Unsupported operational mutating tool '{toolName}'.")
        };
    }

    // -------------------------------------------------------------------------
    // READS
    // -------------------------------------------------------------------------

    private async Task<ToolRunResult> GetHousekeepingAsync(JsonElement args, ChatCallerIdentity caller, CancellationToken ct)
    {
        if (!CanAccessHousekeeping(caller)) return ToolRunResult.Fail("Access denied for Housekeeping.");

        var roomFilter = ChatToolArgs.GetInt(args, "roomNumber");
        var statusFilter = ChatToolArgs.GetString(args, "status");

        var rooms = await _db.Rooms.AsNoTracking().OrderBy(r => r.RoomNumber).ToListAsync(ct);
        var tasksQuery = _db.HousekeepingTasks.AsNoTracking().AsQueryable();

        if (roomFilter.HasValue) tasksQuery = tasksQuery.Where(t => t.RoomNumber == roomFilter.Value);
        if (!string.IsNullOrWhiteSpace(statusFilter)) tasksQuery = tasksQuery.Where(t => t.Status.ToLower() == statusFilter.ToLower());

        var tasks = await tasksQuery.OrderByDescending(t => t.CreatedAt).Take(25).ToListAsync(ct);
        var lostAndFound = await _db.LostAndFoundItems.AsNoTracking()
            .Where(l => l.Status == "Stored")
            .OrderByDescending(l => l.DateFound)
            .Take(10)
            .Select(l => new { l.Id, l.ItemName, l.LocationFound, l.Status, l.DateFound })
            .ToListAsync(ct);

        return ToolRunResult.Success(new
        {
            roomStatusCounts = new
            {
                availableClean = rooms.Count(r => r.Status == Statuses.Available),
                dirtyCleaning = rooms.Count(r => r.Status == Statuses.Cleaning),
                occupied = rooms.Count(r => r.Status == Statuses.Occupied),
                maintenanceOrBlocked = rooms.Count(r => r.Status is Statuses.Maintenance or Statuses.Blocked)
            },
            dirtyRooms = rooms.Where(r => r.Status == Statuses.Cleaning)
                .Select(r => new { r.RoomNumber, r.Name, r.Floor, r.Category }),
            tasks = tasks.Select(t => new
            {
                t.Id,
                t.RoomNumber,
                t.Status,
                t.Priority,
                t.AssignedAttendant,
                t.DueTime,
                t.Notes
            }),
            storedLostAndFound = lostAndFound
        }, [
            new ChatLinkSuggestion { Label = "Housekeeping Matrix", Href = "/pms/housekeeping" },
            new ChatLinkSuggestion { Label = "Cleaning Queue", Href = "/pms/housekeeping/tasks" },
            new ChatLinkSuggestion { Label = "Lost & Found", Href = "/pms/housekeeping/lost-and-found" }
        ]);
    }

    private async Task<ToolRunResult> GetMaintenanceAsync(JsonElement args, ChatCallerIdentity caller, CancellationToken ct)
    {
        if (!CanAccessMaintenance(caller)) return ToolRunResult.Fail("Access denied for Maintenance.");

        var status = ChatToolArgs.GetString(args, "status");
        var roomNumber = ChatToolArgs.GetInt(args, "roomNumber");

        var query = _db.MaintenanceWorkOrders.AsNoTracking().Include(w => w.Room).AsQueryable();
        if (!string.IsNullOrWhiteSpace(status)) query = query.Where(w => w.Status.ToLower() == status.ToLower());
        if (roomNumber.HasValue) query = query.Where(w => w.Room != null && w.Room.RoomNumber == roomNumber.Value);

        var orders = await query.OrderByDescending(w => w.ReportedAt).Take(25).ToListAsync(ct);
        var allOpenCounts = await _db.MaintenanceWorkOrders.AsNoTracking()
            .GroupBy(w => w.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(ct);

        return ToolRunResult.Success(new
        {
            statusCounts = allOpenCounts,
            workOrders = orders.Select(w => new
            {
                w.Id,
                w.Title,
                w.Location,
                RoomNumber = w.Room?.RoomNumber,
                w.Severity,
                w.Status,
                w.AssignedTechnician,
                w.ReportedAt,
                w.Description
            })
        }, [
            new ChatLinkSuggestion { Label = "Maintenance Desk", Href = "/pms/maintenance" },
            new ChatLinkSuggestion { Label = "Work Orders", Href = "/pms/maintenance/work-orders" }
        ]);
    }

    private async Task<ToolRunResult> GetRestaurantAsync(JsonElement args, ChatCallerIdentity caller, CancellationToken ct)
    {
        if (!CanAccessRestaurant(caller)) return ToolRunResult.Fail("Access denied for Restaurant & F&B.");

        var status = ChatToolArgs.GetString(args, "status");
        var query = _db.RoomServiceOrders.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(status)) query = query.Where(o => o.Status.ToLower() == status.ToLower());

        var orders = await query.OrderByDescending(o => o.OrderTime).Take(25).ToListAsync(ct);
        var queueCounts = await _db.RoomServiceOrders.AsNoTracking()
            .GroupBy(o => o.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(ct);

        return ToolRunResult.Success(new
        {
            queueCounts,
            orders = orders.Select(o => new
            {
                o.Id,
                o.OrderNumber,
                o.Destination,
                o.ItemsSummary,
                TotalBdt = o.TotalAmount,
                o.Status,
                o.PaymentStatus,
                o.PaymentMethod,
                o.OrderTime
            })
        }, [
            new ChatLinkSuggestion { Label = "Restaurant Dashboard", Href = "/pms/room-service" },
            new ChatLinkSuggestion { Label = "Kitchen Orders Queue", Href = "/pms/room-service/orders" }
        ]);
    }

    private async Task<ToolRunResult> GetInventoryAsync(JsonElement args, ChatCallerIdentity caller, CancellationToken ct)
    {
        var bucket = ResolveAllowedInventoryBucket(caller);
        if (bucket is null) return ToolRunResult.Fail("Your role/department does not have access to Inventory.");

        var lowStockOnly = ChatToolArgs.GetBool(args, "lowStockOnly") ?? false;
        var search = ChatToolArgs.GetString(args, "search")?.ToLowerInvariant();

        var query = _db.InventoryItems.AsNoTracking().AsQueryable();
        if (bucket != "ALL")
        {
            query = query.Where(i => i.DepartmentScope == bucket);
        }
        if (lowStockOnly)
        {
            query = query.Where(i => i.CurrentStock <= i.ReorderThreshold);
        }
        if (!string.IsNullOrWhiteSpace(search))
        {
            query = query.Where(i =>
                i.ItemName.ToLower().Contains(search) ||
                i.Category.ToLower().Contains(search) ||
                (i.Sku != null && i.Sku.ToLower().Contains(search)));
        }

        var items = await query.OrderBy(i => i.CurrentStock <= i.ReorderThreshold ? 0 : 1).ThenBy(i => i.ItemName).Take(30).ToListAsync(ct);

        return ToolRunResult.Success(new
        {
            scopedBucket = bucket,
            count = items.Count,
            lowStockCount = items.Count(i => i.CurrentStock <= i.ReorderThreshold),
            items = items.Select(i => new
            {
                i.Id,
                i.Sku,
                i.ItemName,
                i.Category,
                i.DepartmentScope,
                i.CurrentStock,
                i.ReorderThreshold,
                IsLowStock = i.CurrentStock <= i.ReorderThreshold,
                i.UnitOfMeasure,
                i.UnitCost
            })
        }, [
            new ChatLinkSuggestion { Label = "Department Inventory", Href = "/pms/inventory" },
            new ChatLinkSuggestion { Label = "Stock Movements", Href = "/pms/inventory/movements" }
        ]);
    }

    private async Task<ToolRunResult> GetFundRequestsAsync(JsonElement args, ChatCallerIdentity caller, CancellationToken ct)
    {
        if (caller.PmsContext is not { IsAnyManager: true } p)
            return ToolRunResult.Fail("Only Managers or Admins can view fund requests.");

        var status = ChatToolArgs.GetString(args, "status");
        var query = _db.FundRequests.AsNoTracking().Include(f => f.Department).AsQueryable();

        if (!p.IsAdmin && !p.IsFinanceManager)
        {
            query = query.Where(f => f.RequestedByUserId == p.UserId || f.DepartmentId == p.DepartmentId);
        }
        if (!string.IsNullOrWhiteSpace(status))
        {
            query = query.Where(f => f.Status.ToLower() == status.ToLower());
        }

        var list = await query.OrderByDescending(f => f.CreatedAt).Take(25).ToListAsync(ct);

        return ToolRunResult.Success(new
        {
            count = list.Count,
            requests = list.Select(f => new
            {
                f.Id,
                f.RequestCode,
                f.Title,
                f.Category,
                AmountBdt = f.Amount,
                Department = f.Department?.Name ?? f.DepartmentName,
                f.Status,
                f.CreatedAt
            })
        }, [new ChatLinkSuggestion { Label = "Fund Requests", Href = "/pms/finance/fund-requests" }]);
    }

    private async Task<ToolRunResult> GetFinanceSummaryAsync(JsonElement args, ChatCallerIdentity caller, CancellationToken ct)
    {
        if (!CanAccessFinance(caller)) return ToolRunResult.Fail("Only FinanceManager or Admins can access Finance & Reports.");

        var payPeriod = ChatToolArgs.GetString(args, "payPeriod") ?? DateTime.UtcNow.ToString("yyyy-MM");
        var txs = await _db.FinanceTransactions.AsNoTracking().ToListAsync(ct);

        var income = txs.Where(t => t.Type == "Income").Sum(t => t.Amount);
        var expense = txs.Where(t => t.Type == "Expense").Sum(t => t.Amount);
        var pendingFundReqs = await _db.FundRequests.AsNoTracking().CountAsync(f => f.Status == "Pending" || f.Status == "Approved", ct);

        var activeStaffCount = await _db.StaffMembers.AsNoTracking().CountAsync(s => s.Status == "Active", ct);
        var paidStaffCount = await _db.SalaryPayments.AsNoTracking().CountAsync(sp => sp.PayPeriod == payPeriod, ct);

        return ToolRunResult.Success(new
        {
            totalIncomeBdt = income,
            totalExpenseBdt = expense,
            netCashFlowBdt = income - expense,
            pendingFundRequests = pendingFundReqs,
            payroll = new
            {
                payPeriod,
                activeEmployees = activeStaffCount,
                paidThisPeriod = paidStaffCount,
                unpaidThisPeriod = Math.Max(0, activeStaffCount - paidStaffCount)
            },
            recentTransactions = txs.OrderByDescending(t => t.TransactionDate).Take(8).Select(t => new
            {
                t.Type,
                t.Category,
                t.Title,
                AmountBdt = t.Amount,
                t.TransactionDate
            })
        }, [
            new ChatLinkSuggestion { Label = "Finance Dashboard", Href = "/pms/finance" },
            new ChatLinkSuggestion { Label = "Staff Payroll", Href = "/pms/finance/payroll" },
            new ChatLinkSuggestion { Label = "Revenue & Reports", Href = "/pms/revenue" }
        ]);
    }

    private async Task<ToolRunResult> GetExecutiveDashboardAsync(JsonElement args, ChatCallerIdentity caller, CancellationToken ct)
    {
        if (caller.PmsContext is not { IsAdmin: true })
            return ToolRunResult.Fail("Executive dashboard is restricted to Admin and SuperAdmin.");

        var period = ChatToolArgs.GetString(args, "period") ?? "today";
        var overview = await _dashboard.GetDashboardOverviewAsync(caller.Principal, period, ct);

        return ToolRunResult.Success(new
        {
            overview.Period,
            overview.UserContext.IsSuperAdmin,
            overview.Kpis,
            overview.RoomStatuses,
            overview.Financials,
            overview.Departments,
            overview.Executive,
            overview.PendingActions,
            Governance = caller.PmsContext.IsSuperAdmin ? overview.Governance : null
        }, [new ChatLinkSuggestion { Label = "Executive Dashboard", Href = "/pms/dashboard" }]);
    }

    // -------------------------------------------------------------------------
    // MUTATION STAGING & EXECUTION
    // -------------------------------------------------------------------------

    private async Task<ToolRunResult> StageHousekeepingTaskAsync(JsonElement args, ChatCallerIdentity caller, CancellationToken ct)
    {
        if (!CanAccessHousekeeping(caller)) return ToolRunResult.Fail("Access denied for Housekeeping.");

        var action = (ChatToolArgs.GetString(args, "action") ?? string.Empty).Trim();
        var roomNum = ChatToolArgs.GetInt(args, "roomNumber");

        if (action.Equals("CreateTask", StringComparison.OrdinalIgnoreCase))
        {
            if (!roomNum.HasValue) return ToolRunResult.Fail("roomNumber is required to create a cleaning task.");
            var room = await _db.Rooms.AsNoTracking().FirstOrDefaultAsync(r => r.RoomNumber == roomNum.Value, ct);
            if (room is null) return ToolRunResult.Fail($"Room #{roomNum.Value} not found.");
            var priority = ChatToolArgs.GetString(args, "priority") ?? "Normal";

            return ToolRunResult.Stage(new StagedActionDraft
            {
                ActionTitle = $"Create Cleaning Task (Room #{room.RoomNumber})",
                ImpactSummary = $"Creates a {priority} Housekeeping task for Room #{room.RoomNumber}.",
                IsDestructive = false,
                Details =
                [
                    new() { Label = "Room", Value = $"#{room.RoomNumber} · {room.Name}" },
                    new() { Label = "Priority", Value = priority },
                    new() { Label = "Notes", Value = ChatToolArgs.GetString(args, "notes") ?? "Standard cleaning" }
                ]
            });
        }

        var task = await ResolveHousekeepingTaskAsync(args, ct);
        if (task is null) return ToolRunResult.Fail("Housekeeping task not found.");

        if (action.Equals("UpdateStatus", StringComparison.OrdinalIgnoreCase))
        {
            var nextStatus = ChatToolArgs.GetString(args, "status") ?? "InProgress";
            return ToolRunResult.Stage(new StagedActionDraft
            {
                ActionTitle = $"Update Cleaning Task Room #{task.RoomNumber} → {nextStatus}",
                ImpactSummary = $"Updates cleaning task for Room #{task.RoomNumber} from {task.Status} to {nextStatus}.",
                IsDestructive = false,
                Details =
                [
                    new() { Label = "Room", Value = $"Room #{task.RoomNumber}" },
                    new() { Label = "Current Status", Value = task.Status },
                    new() { Label = "Next Status", Value = nextStatus }
                ]
            });
        }

        if (action.Equals("Inspect", StringComparison.OrdinalIgnoreCase))
        {
            var passed = ChatToolArgs.GetBool(args, "passed") ?? true;
            return ToolRunResult.Stage(new StagedActionDraft
            {
                ActionTitle = $"Inspect Room #{task.RoomNumber} ({(passed ? "Pass" : "Fail")})",
                ImpactSummary = passed
                    ? $"Marks Room #{task.RoomNumber} inspection PASSED (Clean) and releases the room to Available."
                    : $"Marks Room #{task.RoomNumber} inspection FAILED and returns it to Pending/InProgress.",
                IsDestructive = false,
                Details =
                [
                    new() { Label = "Room", Value = $"Room #{task.RoomNumber}" },
                    new() { Label = "Result", Value = passed ? "PASS (Clean → Available)" : "FAIL (Needs Re-clean)" }
                ]
            });
        }

        return ToolRunResult.Fail("action must be CreateTask, UpdateStatus, or Inspect.");
    }

    private async Task<ToolRunResult> ExecuteHousekeepingTaskAsync(JsonElement args, ChatCallerIdentity caller, CancellationToken ct)
    {
        if (!CanAccessHousekeeping(caller)) return ToolRunResult.Fail("Forbidden.");

        var action = (ChatToolArgs.GetString(args, "action") ?? string.Empty).Trim();
        var notes = ChatToolArgs.GetString(args, "notes");

        if (action.Equals("CreateTask", StringComparison.OrdinalIgnoreCase))
        {
            var roomNum = ChatToolArgs.GetInt(args, "roomNumber") ?? 0;
            var room = await _db.Rooms.FirstOrDefaultAsync(r => r.RoomNumber == roomNum, ct);
            if (room is null) return ToolRunResult.Fail("Room not found.");

            var task = new HousekeepingTask
            {
                RoomId = room.Id,
                RoomNumber = room.RoomNumber,
                RoomCategory = room.Category ?? "Standard",
                Priority = ChatToolArgs.GetString(args, "priority") ?? "Normal",
                Status = "Pending",
                AssignedAttendant = "Housekeeping Staff",
                Notes = notes,
                DueTime = BdTimeHelper.FormatFutureBdTime(TimeSpan.FromHours(2)),
                CreatedAt = DateTime.UtcNow
            };
            _db.HousekeepingTasks.Add(task);
            await _db.SaveChangesAsync(ct);

            await _audit.LogAsync("ChatbotCreateHousekeepingTask", "Housekeeping", "HousekeepingTask", task.Id.ToString(),
                $"Created cleaning task for Room #{room.RoomNumber}");

            return ToolRunResult.Success(new
            {
                task.Id,
                task.RoomNumber,
                task.Status,
                message = $"Cleaning task created for Room #{room.RoomNumber}."
            }, [new ChatLinkSuggestion { Label = "Cleaning Queue", Href = "/pms/housekeeping/tasks" }]);
        }

        var existing = await ResolveHousekeepingTaskAsync(args, ct);
        if (existing is null) return ToolRunResult.Fail("Housekeeping task not found.");

        if (action.Equals("Inspect", StringComparison.OrdinalIgnoreCase))
        {
            var passed = ChatToolArgs.GetBool(args, "passed") ?? true;
            existing.Status = passed ? "Clean" : "InProgress";
            existing.CompletedAt = passed ? DateTime.UtcNow : null;
            if (!string.IsNullOrWhiteSpace(notes)) existing.Notes = notes;

            if (passed && existing.Room != null &&
                string.Equals(existing.Room.Status, Statuses.Cleaning, StringComparison.OrdinalIgnoreCase))
            {
                existing.Room.Status = Statuses.Available;
                existing.Room.UpdatedAt = DateTime.UtcNow;
            }
            else if (!passed && existing.Room != null &&
                     string.Equals(existing.Room.Status, Statuses.Available, StringComparison.OrdinalIgnoreCase))
            {
                existing.Room.Status = Statuses.Cleaning;
                existing.Room.UpdatedAt = DateTime.UtcNow;
            }

            await _db.SaveChangesAsync(ct);
            await _audit.LogAsync("ChatbotInspectRoom", "Housekeeping", "HousekeepingTask", existing.Id.ToString(),
                $"Inspected Room #{existing.RoomNumber}: {(passed ? "PASS" : "FAIL")}");

            return ToolRunResult.Success(new
            {
                existing.Id,
                existing.RoomNumber,
                existing.Status,
                roomStatus = existing.Room?.Status,
                message = $"Room #{existing.RoomNumber} inspection {(passed ? "passed (Available)" : "failed (returned to cleaning)")}."
            }, [new ChatLinkSuggestion { Label = "Supervisor Inspections", Href = "/pms/housekeeping/inspections" }]);
        }

        var nextStatus = ChatToolArgs.GetString(args, "status") ?? "InProgress";
        existing.Status = nextStatus;
        if (!string.IsNullOrWhiteSpace(notes)) existing.Notes = notes;

        if (existing.Room != null &&
            !string.Equals(existing.Room.Status, Statuses.Occupied, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(existing.Room.Status, Statuses.Maintenance, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(existing.Room.Status, Statuses.Blocked, StringComparison.OrdinalIgnoreCase))
        {
            if (nextStatus.Equals("Clean", StringComparison.OrdinalIgnoreCase))
            {
                existing.CompletedAt = DateTime.UtcNow;
                if (existing.Room.Status == Statuses.Cleaning) existing.Room.Status = Statuses.Available;
            }
            else
            {
                existing.CompletedAt = null;
                if (existing.Room.Status == Statuses.Available) existing.Room.Status = Statuses.Cleaning;
            }
        }

        await _db.SaveChangesAsync(ct);
        await _audit.LogAsync("ChatbotUpdateHousekeepingTask", "Housekeeping", "HousekeepingTask", existing.Id.ToString(),
            $"Updated cleaning task for Room #{existing.RoomNumber} to {nextStatus}");

        return ToolRunResult.Success(new
        {
            existing.Id,
            existing.RoomNumber,
            existing.Status,
            message = $"Room #{existing.RoomNumber} cleaning task updated to {existing.Status}."
        }, [new ChatLinkSuggestion { Label = "Cleaning Queue", Href = "/pms/housekeeping/tasks" }]);
    }

    private async Task<HousekeepingTask?> ResolveHousekeepingTaskAsync(JsonElement args, CancellationToken ct)
    {
        if (Guid.TryParse(ChatToolArgs.GetString(args, "taskId"), out var tid))
        {
            return await _db.HousekeepingTasks.Include(t => t.Room).FirstOrDefaultAsync(t => t.Id == tid, ct);
        }
        var roomNum = ChatToolArgs.GetInt(args, "roomNumber");
        if (roomNum.HasValue)
        {
            return await _db.HousekeepingTasks.Include(t => t.Room)
                .Where(t => t.RoomNumber == roomNum.Value && t.Status != "Clean")
                .OrderByDescending(t => t.CreatedAt)
                .FirstOrDefaultAsync(ct);
        }
        return null;
    }

    private async Task<ToolRunResult> StageLostAndFoundAsync(JsonElement args, ChatCallerIdentity caller, CancellationToken ct)
    {
        if (!CanAccessHousekeeping(caller)) return ToolRunResult.Fail("Access denied for Lost & Found.");

        var action = ChatToolArgs.GetString(args, "action") ?? "Create";
        if (action.Equals("Create", StringComparison.OrdinalIgnoreCase))
        {
            var itemName = ChatToolArgs.GetString(args, "itemName");
            var loc = ChatToolArgs.GetString(args, "locationFound") ?? "Guest Room";
            if (string.IsNullOrWhiteSpace(itemName)) return ToolRunResult.Fail("itemName is required.");

            return ToolRunResult.Stage(new StagedActionDraft
            {
                ActionTitle = $"Log Lost & Found Item: {itemName}",
                ImpactSummary = $"Logs '{itemName}' found at '{loc}' into the Lost & Found vault.",
                IsDestructive = false,
                Details =
                [
                    new() { Label = "Item", Value = itemName },
                    new() { Label = "Location", Value = loc }
                ]
            });
        }

        if (!Guid.TryParse(ChatToolArgs.GetString(args, "itemId"), out var itemId))
            return ToolRunResult.Fail("itemId GUID is required to update status.");

        var item = await _db.LostAndFoundItems.AsNoTracking().FirstOrDefaultAsync(l => l.Id == itemId, ct);
        if (item is null) return ToolRunResult.Fail("Lost & Found item not found.");

        var nextStatus = ChatToolArgs.GetString(args, "status") ?? "Claimed";
        return ToolRunResult.Stage(new StagedActionDraft
        {
            ActionTitle = $"Update Lost & Found: {item.ItemName} → {nextStatus}",
            ImpactSummary = $"Updates Lost & Found item '{item.ItemName}' from {item.Status} to {nextStatus}.",
            IsDestructive = false,
            Details =
            [
                new() { Label = "Item", Value = item.ItemName },
                new() { Label = "New Status", Value = nextStatus }
            ]
        });
    }

    private async Task<ToolRunResult> ExecuteLostAndFoundAsync(JsonElement args, ChatCallerIdentity caller, CancellationToken ct)
    {
        if (!CanAccessHousekeeping(caller)) return ToolRunResult.Fail("Forbidden.");

        var action = ChatToolArgs.GetString(args, "action") ?? "Create";
        if (action.Equals("Create", StringComparison.OrdinalIgnoreCase))
        {
            var roomNum = ChatToolArgs.GetInt(args, "roomNumber");
            var room = roomNum.HasValue ? await _db.Rooms.AsNoTracking().FirstOrDefaultAsync(r => r.RoomNumber == roomNum.Value, ct) : null;
            var item = new LostAndFoundItem
            {
                ItemName = ChatToolArgs.GetString(args, "itemName") ?? "Found Item",
                LocationFound = ChatToolArgs.GetString(args, "locationFound") ?? (roomNum.HasValue ? $"Room {roomNum}" : "Hotel Grounds"),
                RoomId = room?.Id,
                FoundByName = caller.DisplayName,
                FoundByUserId = caller.UserId,
                Status = "Stored",
                Notes = ChatToolArgs.GetString(args, "notes"),
                DateFound = DateTime.UtcNow,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };
            _db.LostAndFoundItems.Add(item);
            await _db.SaveChangesAsync(ct);

            await _audit.LogAsync("ChatbotLogLostAndFound", "Housekeeping", "LostAndFoundItem", item.Id.ToString(),
                $"Logged lost item '{item.ItemName}' at {item.LocationFound}");

            return ToolRunResult.Success(new
            {
                item.Id,
                item.ItemName,
                item.LocationFound,
                item.Status,
                message = $"Logged '{item.ItemName}' in Lost & Found."
            }, [new ChatLinkSuggestion { Label = "Lost & Found Vault", Href = "/pms/housekeeping/lost-and-found" }]);
        }

        if (!Guid.TryParse(ChatToolArgs.GetString(args, "itemId"), out var itemId))
            return ToolRunResult.Fail("Invalid itemId.");
        var existing = await _db.LostAndFoundItems.FirstOrDefaultAsync(l => l.Id == itemId, ct);
        if (existing is null) return ToolRunResult.Fail("Item not found.");

        var nextStatus = ChatToolArgs.GetString(args, "status") ?? "Claimed";
        existing.Status = nextStatus;
        if (nextStatus.Equals("Claimed", StringComparison.OrdinalIgnoreCase)) existing.ClaimedAt = DateTime.UtcNow;
        var notes = ChatToolArgs.GetString(args, "notes");
        if (!string.IsNullOrWhiteSpace(notes)) existing.Notes = notes;
        existing.UpdatedAt = DateTime.UtcNow;

        await _db.SaveChangesAsync(ct);
        return ToolRunResult.Success(new { existing.Id, existing.ItemName, existing.Status, message = $"Item updated to {existing.Status}." });
    }

    private async Task<ToolRunResult> StageMaintenanceAsync(JsonElement args, ChatCallerIdentity caller, CancellationToken ct)
    {
        if (!CanAccessMaintenance(caller)) return ToolRunResult.Fail("Access denied for Maintenance.");

        var action = (ChatToolArgs.GetString(args, "action") ?? "Create").Trim();
        if (action.Equals("Create", StringComparison.OrdinalIgnoreCase))
        {
            var title = ChatToolArgs.GetString(args, "title");
            var location = ChatToolArgs.GetString(args, "location") ?? (ChatToolArgs.GetInt(args, "roomNumber") is int rn ? $"Room #{rn}" : null);
            var severity = ChatToolArgs.GetString(args, "severity") ?? "Medium";
            if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(location))
                return ToolRunResult.Fail("title and location (or roomNumber) are required.");

            var lockWarn = severity is "Critical" or "High"
                ? $" Because severity is {severity}, the linked room will automatically be locked from bookings."
                : string.Empty;

            return ToolRunResult.Stage(new StagedActionDraft
            {
                ActionTitle = $"Create Maintenance Work Order: {title}",
                ImpactSummary = $"Creates a {severity} work order at {location}.{lockWarn}",
                IsDestructive = severity is "Critical" or "High",
                Details =
                [
                    new() { Label = "Title", Value = title },
                    new() { Label = "Location", Value = location },
                    new() { Label = "Severity", Value = severity }
                ]
            });
        }

        if (!Guid.TryParse(ChatToolArgs.GetString(args, "workOrderId"), out var woId))
            return ToolRunResult.Fail("workOrderId GUID is required.");
        var order = await _db.MaintenanceWorkOrders.AsNoTracking().Include(w => w.Room).FirstOrDefaultAsync(w => w.Id == woId, ct);
        if (order is null) return ToolRunResult.Fail("Work order not found.");

        if (action.Equals("Resolve", StringComparison.OrdinalIgnoreCase))
        {
            var nextRoom = ChatToolArgs.GetString(args, "nextRoomStatus") ?? "Cleaning";
            return ToolRunResult.Stage(new StagedActionDraft
            {
                ActionTitle = $"Resolve Work Order: {order.Title}",
                ImpactSummary = $"Marks '{order.Title}' at {order.Location} as Resolved" +
                                (order.Room != null ? $" and updates Room #{order.Room.RoomNumber} to {nextRoom}." : "."),
                IsDestructive = false,
                Details =
                [
                    new() { Label = "Work Order", Value = order.Title },
                    new() { Label = "Location", Value = order.Location },
                    new() { Label = "Next Room Status", Value = order.Room != null ? nextRoom : "N/A" }
                ]
            });
        }

        var nextStatus = ChatToolArgs.GetString(args, "status") ?? "InProgress";
        return ToolRunResult.Stage(new StagedActionDraft
        {
            ActionTitle = $"Update Work Order → {nextStatus}",
            ImpactSummary = $"Updates '{order.Title}' status from {order.Status} to {nextStatus}.",
            IsDestructive = false,
            Details =
            [
                new() { Label = "Work Order", Value = order.Title },
                new() { Label = "New Status", Value = nextStatus }
            ]
        });
    }

    private async Task<ToolRunResult> ExecuteMaintenanceAsync(JsonElement args, ChatCallerIdentity caller, CancellationToken ct)
    {
        if (!CanAccessMaintenance(caller)) return ToolRunResult.Fail("Forbidden.");

        var action = (ChatToolArgs.GetString(args, "action") ?? "Create").Trim();
        var notes = ChatToolArgs.GetString(args, "notes");

        if (action.Equals("Create", StringComparison.OrdinalIgnoreCase))
        {
            var roomNum = ChatToolArgs.GetInt(args, "roomNumber");
            var room = roomNum.HasValue ? await _db.Rooms.FirstOrDefaultAsync(r => r.RoomNumber == roomNum.Value, ct) : null;
            var severity = ChatToolArgs.GetString(args, "severity") ?? "Medium";
            var location = ChatToolArgs.GetString(args, "location") ?? (room != null ? $"Room #{room.RoomNumber}" : "Hotel Property");

            if (room != null)
            {
                if (severity.Equals("Critical", StringComparison.OrdinalIgnoreCase)) room.Status = Statuses.Blocked;
                else if (severity.Equals("High", StringComparison.OrdinalIgnoreCase)) room.Status = Statuses.Maintenance;
                room.UpdatedAt = DateTime.UtcNow;
            }

            var wo = new MaintenanceWorkOrder
            {
                Title = ChatToolArgs.GetString(args, "title") ?? "Maintenance Issue",
                Location = location,
                RoomId = room?.Id,
                Severity = severity,
                Status = "Open",
                AssignedTechnician = "Maintenance Staff",
                AssignedByUserId = caller.UserId,
                Description = notes,
                ReportedAt = DateTime.UtcNow
            };
            _db.MaintenanceWorkOrders.Add(wo);
            await _db.SaveChangesAsync(ct);

            await _audit.LogAsync("ChatbotCreateWorkOrder", "Maintenance", "MaintenanceWorkOrder", wo.Id.ToString(),
                $"Created {severity} work order '{wo.Title}' at {wo.Location}");

            return ToolRunResult.Success(new { wo.Id, wo.Title, wo.Location, wo.Severity, wo.Status, message = $"Created work order '{wo.Title}'." },
                [new ChatLinkSuggestion { Label = "Maintenance Work Orders", Href = "/pms/maintenance/work-orders" }]);
        }

        if (!Guid.TryParse(ChatToolArgs.GetString(args, "workOrderId"), out var woId)) return ToolRunResult.Fail("Invalid workOrderId.");
        var order = await _db.MaintenanceWorkOrders.Include(w => w.Room).FirstOrDefaultAsync(w => w.Id == woId, ct);
        if (order is null) return ToolRunResult.Fail("Work order not found.");

        if (action.Equals("Resolve", StringComparison.OrdinalIgnoreCase))
        {
            order.Status = "Resolved";
            order.ResolvedAt = DateTime.UtcNow;
            if (!string.IsNullOrWhiteSpace(notes)) order.Description = $"{order.Description} [Resolved: {notes}]".Trim();

            if (order.Room != null)
            {
                var hasOther = await _db.MaintenanceWorkOrders.AnyAsync(w =>
                    w.Id != order.Id && w.RoomId == order.Room.Id && w.Status != "Resolved" &&
                    (w.Severity == "Critical" || w.Severity == "High"), ct);
                if (!hasOther)
                {
                    var nextRoom = ChatToolArgs.GetString(args, "nextRoomStatus");
                    order.Room.Status = string.Equals(nextRoom, "Available", StringComparison.OrdinalIgnoreCase)
                        ? Statuses.Available
                        : Statuses.Cleaning;
                    order.Room.UpdatedAt = DateTime.UtcNow;
                }
            }

            await _db.SaveChangesAsync(ct);
            await _audit.LogAsync("ChatbotResolveWorkOrder", "Maintenance", "MaintenanceWorkOrder", order.Id.ToString(),
                $"Resolved work order '{order.Title}'");

            return ToolRunResult.Success(new { order.Id, order.Title, order.Status, roomStatus = order.Room?.Status, message = $"Resolved '{order.Title}'." },
                [new ChatLinkSuggestion { Label = "Maintenance Work Orders", Href = "/pms/maintenance/work-orders" }]);
        }

        var nextStatus = ChatToolArgs.GetString(args, "status") ?? "InProgress";
        order.Status = nextStatus;
        await _db.SaveChangesAsync(ct);
        return ToolRunResult.Success(new { order.Id, order.Title, order.Status, message = $"Work order updated to {order.Status}." });
    }

    private async Task<ToolRunResult> StageRestaurantAsync(JsonElement args, ChatCallerIdentity caller, CancellationToken ct)
    {
        if (!CanAccessRestaurant(caller)) return ToolRunResult.Fail("Access denied for Restaurant.");

        var action = (ChatToolArgs.GetString(args, "action") ?? "UpdateStatus").Trim();
        if (action.Equals("CreateManual", StringComparison.OrdinalIgnoreCase))
        {
            var dest = ChatToolArgs.GetString(args, "destination");
            var items = ChatToolArgs.GetString(args, "itemsSummary");
            var amount = ChatToolArgs.GetDecimal(args, "totalAmount") ?? 0m;
            if (string.IsNullOrWhiteSpace(dest) || string.IsNullOrWhiteSpace(items) || amount <= 0m)
                return ToolRunResult.Fail("destination, itemsSummary, and positive totalAmount are required.");

            return ToolRunResult.Stage(new StagedActionDraft
            {
                ActionTitle = $"Create Dining Order for {dest} (৳{amount:N0})",
                ImpactSummary = $"Creates a kitchen order for {dest}: {items} (৳{amount:N0}).",
                IsDestructive = false,
                Details =
                [
                    new() { Label = "Destination", Value = dest },
                    new() { Label = "Items", Value = items },
                    new() { Label = "Total", Value = $"৳{amount:N0} BDT" }
                ]
            });
        }

        var order = await ResolveOrderAsync(ChatToolArgs.GetString(args, "orderIdOrNumber"), ct);
        if (order is null) return ToolRunResult.Fail("Room service order not found.");

        var nextStatus = ChatToolArgs.GetString(args, "status") ?? "InPreparation";
        return ToolRunResult.Stage(new StagedActionDraft
        {
            ActionTitle = $"Update Order {order.OrderNumber} → {nextStatus}",
            ImpactSummary = $"Advances order #{order.OrderNumber} ({order.Destination}) from {order.Status} to {nextStatus}.",
            IsDestructive = nextStatus.Equals("Cancelled", StringComparison.OrdinalIgnoreCase),
            Details =
            [
                new() { Label = "Order", Value = $"{order.OrderNumber} ({order.Destination})" },
                new() { Label = "Items", Value = order.ItemsSummary },
                new() { Label = "New Status", Value = nextStatus }
            ]
        });
    }

    private async Task<ToolRunResult> ExecuteRestaurantAsync(JsonElement args, ChatCallerIdentity caller, CancellationToken ct)
    {
        if (!CanAccessRestaurant(caller)) return ToolRunResult.Fail("Forbidden.");

        var action = (ChatToolArgs.GetString(args, "action") ?? "UpdateStatus").Trim();
        if (action.Equals("CreateManual", StringComparison.OrdinalIgnoreCase))
        {
            var payMethod = ChatToolArgs.GetString(args, "paymentMethod") ?? "Cash";
            var order = new RoomServiceOrder
            {
                OrderNumber = $"ORD-{Random.Shared.Next(1000, 9999)}",
                Destination = ChatToolArgs.GetString(args, "destination") ?? "Table 1",
                ItemsSummary = ChatToolArgs.GetString(args, "itemsSummary") ?? "Custom Order",
                TotalAmount = ChatToolArgs.GetDecimal(args, "totalAmount") ?? 0m,
                Status = "Pending",
                PaymentMethod = payMethod,
                PaymentStatus = payMethod == "RoomCharge" ? "RoomCharge" : "PendingPayment",
                OrderCategory = "Restaurant",
                OrderTime = DateTime.UtcNow
            };
            _db.RoomServiceOrders.Add(order);
            await _db.SaveChangesAsync(ct);

            await _audit.LogAsync("ChatbotCreateManualOrder", "RoomService", "RoomServiceOrder", order.Id.ToString(),
                $"Created manual order {order.OrderNumber} for {order.Destination}");

            return ToolRunResult.Success(new { order.OrderNumber, order.Destination, order.TotalAmount, order.Status, message = $"Created order #{order.OrderNumber}." },
                [new ChatLinkSuggestion { Label = "Orders Queue", Href = "/pms/room-service/orders" }]);
        }

        var existing = await ResolveOrderAsync(ChatToolArgs.GetString(args, "orderIdOrNumber"), ct);
        if (existing is null) return ToolRunResult.Fail("Order not found.");

        var nextStatus = ChatToolArgs.GetString(args, "status") ?? "InPreparation";
        existing.Status = nextStatus;
        if (nextStatus.Equals("Delivered", StringComparison.OrdinalIgnoreCase))
        {
            existing.DeliveredAt = DateTime.UtcNow;
            if (existing.PaymentMethod is "Cash" or "Card" && existing.PaymentStatus != "Paid")
            {
                existing.PaymentStatus = "Paid";
                _db.FinanceTransactions.Add(new FinanceTransaction
                {
                    Type = "Income",
                    Category = "RoomService",
                    Title = $"Room Service Order #{existing.OrderNumber} ({existing.Destination})",
                    Amount = existing.TotalAmount,
                    PaymentMethod = existing.PaymentMethod,
                    ReferenceType = "RoomServiceOrder",
                    ReferenceId = existing.Id.ToString(),
                    RecordedByUserId = caller.UserId,
                    TransactionDate = DateTime.UtcNow
                });
            }
        }

        await _db.SaveChangesAsync(ct);
        await _audit.LogAsync("ChatbotUpdateOrderStatus", "RoomService", "RoomServiceOrder", existing.Id.ToString(),
            $"Order {existing.OrderNumber} updated to {existing.Status}");

        return ToolRunResult.Success(new { existing.OrderNumber, existing.Status, existing.PaymentStatus, message = $"Order #{existing.OrderNumber} is now {existing.Status}." },
            [new ChatLinkSuggestion { Label = "Orders Queue", Href = "/pms/room-service/orders" }]);
    }

    private async Task<RoomServiceOrder?> ResolveOrderAsync(string? key, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(key)) return null;
        if (Guid.TryParse(key.Trim(), out var oid)) return await _db.RoomServiceOrders.FirstOrDefaultAsync(o => o.Id == oid, ct);
        return await _db.RoomServiceOrders.FirstOrDefaultAsync(o => o.OrderNumber.ToLower() == key.Trim().ToLower(), ct);
    }

    private async Task<ToolRunResult> StageInventoryMovementAsync(JsonElement args, ChatCallerIdentity caller, CancellationToken ct)
    {
        var bucket = ResolveAllowedInventoryBucket(caller);
        if (bucket is null) return ToolRunResult.Fail("Access denied for Inventory.");

        var item = await ResolveInventoryItemAsync(ChatToolArgs.GetString(args, "itemNameOrId"), bucket, ct);
        if (item is null) return ToolRunResult.Fail("Inventory item not found in your allowed department scope.");

        var type = ChatToolArgs.GetString(args, "movementType") ?? "Consume";
        var qty = ChatToolArgs.GetInt(args, "quantity") ?? 0;
        if (qty <= 0 && !type.Equals("Adjustment", StringComparison.OrdinalIgnoreCase))
            return ToolRunResult.Fail("Quantity must be positive.");
        if (type.Equals("Consume", StringComparison.OrdinalIgnoreCase) && item.CurrentStock < qty)
            return ToolRunResult.Fail($"Insufficient stock ({item.CurrentStock} {item.UnitOfMeasure} available).");

        return ToolRunResult.Stage(new StagedActionDraft
        {
            ActionTitle = $"Inventory {type}: {item.ItemName}",
            ImpactSummary = $"Records a {type} of {qty} {item.UnitOfMeasure} on '{item.ItemName}' (current stock: {item.CurrentStock}).",
            IsDestructive = false,
            Details =
            [
                new() { Label = "Item", Value = $"{item.ItemName} ({item.DepartmentScope})" },
                new() { Label = "Movement", Value = type },
                new() { Label = "Quantity", Value = $"{qty} {item.UnitOfMeasure}" },
                new() { Label = "Current Stock", Value = $"{item.CurrentStock} {item.UnitOfMeasure}" }
            ]
        });
    }

    private async Task<ToolRunResult> ExecuteInventoryMovementAsync(JsonElement args, ChatCallerIdentity caller, CancellationToken ct)
    {
        var bucket = ResolveAllowedInventoryBucket(caller);
        if (bucket is null) return ToolRunResult.Fail("Forbidden.");

        var item = await ResolveInventoryItemAsync(ChatToolArgs.GetString(args, "itemNameOrId"), bucket, ct);
        if (item is null) return ToolRunResult.Fail("Item not found in your scope.");

        var rawType = ChatToolArgs.GetString(args, "movementType") ?? "Consume";
        var qty = ChatToolArgs.GetInt(args, "quantity") ?? 0;
        var before = item.CurrentStock;
        int delta;
        string canonicalType;

        if (rawType.Equals("Restock", StringComparison.OrdinalIgnoreCase))
        {
            canonicalType = "Restock";
            delta = qty;
        }
        else if (rawType.Equals("Consume", StringComparison.OrdinalIgnoreCase))
        {
            canonicalType = "Consume";
            if (before < qty) return ToolRunResult.Fail("Insufficient stock.");
            delta = -qty;
        }
        else
        {
            canonicalType = "Adjustment";
            delta = qty - before;
        }

        item.CurrentStock = Math.Max(0, before + delta);
        item.UpdatedAt = DateTime.UtcNow;

        var movement = new InventoryMovement
        {
            InventoryItemId = item.Id,
            Type = canonicalType,
            QuantityDelta = delta,
            StockBefore = before,
            StockAfter = item.CurrentStock,
            UnitCost = item.UnitCost,
            Reason = ChatToolArgs.GetString(args, "reason") ?? $"{canonicalType} via AI Assistant",
            PerformedByUserId = caller.UserId
        };
        _db.InventoryMovements.Add(movement);

        if ((ChatToolArgs.GetBool(args, "recordAsExpense") ?? false) &&
            canonicalType == "Restock" &&
            item.UnitCost > 0m &&
            caller.PmsContext?.IsAnyManager == true)
        {
            _db.FinanceTransactions.Add(new FinanceTransaction
            {
                Type = "Expense",
                Category = "InventoryPurchase",
                Title = $"Inventory Restock: {item.ItemName} (x{qty})",
                Amount = item.UnitCost * qty,
                PaymentMethod = "Cash",
                DepartmentId = item.DepartmentId ?? caller.PmsContext.DepartmentId,
                ReferenceType = "InventoryMovement",
                ReferenceId = movement.Id.ToString(),
                RecordedByUserId = caller.UserId
            });
        }

        await _db.SaveChangesAsync(ct);
        await _audit.LogAsync("ChatbotInventoryMovement", "Inventory", "InventoryItem", item.Id.ToString(),
            $"{canonicalType} '{item.ItemName}': {before} -> {item.CurrentStock}");

        return ToolRunResult.Success(new
        {
            item.ItemName,
            type = canonicalType,
            stockBefore = before,
            stockAfter = item.CurrentStock,
            message = $"{item.ItemName} stock updated: {before} → {item.CurrentStock} {item.UnitOfMeasure}."
        }, [new ChatLinkSuggestion { Label = "Inventory", Href = "/pms/inventory" }]);
    }

    private async Task<InventoryItem?> ResolveInventoryItemAsync(string? key, string bucket, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(key)) return null;
        var q = _db.InventoryItems.AsQueryable();
        if (bucket != "ALL") q = q.Where(i => i.DepartmentScope == bucket);
        if (Guid.TryParse(key.Trim(), out var id)) return await q.FirstOrDefaultAsync(i => i.Id == id, ct);
        return await q.FirstOrDefaultAsync(i => i.ItemName.ToLower().Contains(key.Trim().ToLower()), ct);
    }

    private async Task<ToolRunResult> StageAssignTaskAsync(JsonElement args, ChatCallerIdentity caller, CancellationToken ct)
    {
        if (caller.PmsContext is not { IsAnyManager: true } p)
            return ToolRunResult.Fail("Only Managers or Admins can assign staff tasks.");

        var title = ChatToolArgs.GetString(args, "title");
        var assigneeKey = ChatToolArgs.GetString(args, "assigneeEmailOrName");
        if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(assigneeKey))
            return ToolRunResult.Fail("assigneeEmailOrName and title are required.");

        var assignee = await ResolveStaffUserAsync(assigneeKey, ct);
        if (assignee is null) return ToolRunResult.Fail($"Staff user '{assigneeKey}' not found.");

        if (!p.IsAdmin)
        {
            var deptName = assignee.Department?.Name;
            var sameDept = p.DepartmentId != null && assignee.DepartmentId == p.DepartmentId;
            if (!sameDept && !p.CanAccessDepartmentScope(assignee.Department?.ScopeKey ?? deptName))
                return ToolRunResult.Fail("Department Managers can only assign tasks to employees within their own department scope.");
        }

        var priority = ChatToolArgs.GetString(args, "priority") ?? "Normal";
        return ToolRunResult.Stage(new StagedActionDraft
        {
            ActionTitle = $"Assign Task to {assignee.FullName}",
            ImpactSummary = $"Creates {priority} task '{title}' assigned to {assignee.FullName} and sends an instant notification.",
            IsDestructive = false,
            Details =
            [
                new() { Label = "Assignee", Value = $"{assignee.FullName} ({assignee.Email})" },
                new() { Label = "Title", Value = title },
                new() { Label = "Priority", Value = priority }
            ]
        });
    }

    private async Task<ToolRunResult> ExecuteAssignTaskAsync(JsonElement args, ChatCallerIdentity caller, CancellationToken ct)
    {
        if (caller.PmsContext is not { IsAnyManager: true } p) return ToolRunResult.Fail("Forbidden.");

        var assignee = await ResolveStaffUserAsync(ChatToolArgs.GetString(args, "assigneeEmailOrName"), ct);
        if (assignee is null) return ToolRunResult.Fail("Assignee not found.");
        if (!p.IsAdmin && p.DepartmentId != assignee.DepartmentId && !p.CanAccessDepartmentScope(assignee.Department?.ScopeKey ?? assignee.Department?.Name))
            return ToolRunResult.Fail("Cross-department task assignment is forbidden.");

        var title = ChatToolArgs.GetString(args, "title") ?? "Assigned Task";
        var priority = ChatToolArgs.GetString(args, "priority") ?? "Normal";
        var category = p.IsFrontDeskManager ? "FrontDesk"
            : p.IsHotelServiceManager ? "Housekeeping"
            : p.IsRestaurantManager ? "Restaurant"
            : p.IsFinanceManager ? "Finance"
            : "General";

        var task = new StaffTask
        {
            Title = title,
            Description = ChatToolArgs.GetString(args, "description"),
            Category = category,
            Priority = priority,
            Status = "Pending",
            DepartmentId = assignee.DepartmentId ?? p.DepartmentId,
            AssignedToUserId = assignee.Id,
            AssignedByUserId = p.UserId,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
        _db.StaffTasks.Add(task);
        await _db.SaveChangesAsync(ct);

        await _notifications.DispatchToUserAsync(
            assignee.Id,
            new NotificationDispatchRequest(
                Title: $"New Task Assigned: {task.Title}",
                Message: $"{p.FullName} assigned you a {priority} task.",
                Type: "task",
                Link: "/pms/tasks/assigned"
            ),
            NotificationCategory.General,
            saveToDatabase: true,
            cancellationToken: ct);

        await _audit.LogAsync("ChatbotAssignTask", category, "StaffTask", task.Id.ToString(),
            $"Assigned task '{task.Title}' to {assignee.FullName}");

        return ToolRunResult.Success(new { task.Id, task.Title, assignedTo = assignee.FullName, message = $"Task assigned to {assignee.FullName}." },
            [new ChatLinkSuggestion { Label = "Tasks Workspace", Href = "/pms/tasks/assigned" }]);
    }

    private async Task<ApplicationUser?> ResolveStaffUserAsync(string? key, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(key)) return null;
        var q = key.Trim().ToLower();
        var user = await _db.Users.Include(u => u.Department)
            .FirstOrDefaultAsync(u =>
                (u.Email != null && u.Email.ToLower() == q) ||
                u.FullName.ToLower().Contains(q), ct);

        if (user is not null) return user;

        var staff = await _db.StaffMembers.AsNoTracking()
            .FirstOrDefaultAsync(s => s.StaffCode.ToLower() == q && s.UserId != null, ct);
        return staff?.UserId is not null
            ? await _db.Users.Include(u => u.Department).FirstOrDefaultAsync(u => u.Id == staff.UserId, ct)
            : null;
    }

    private static ToolRunResult StageSubmitFundRequest(JsonElement args, ChatCallerIdentity caller)
    {
        if (caller.PmsContext is not { IsAnyManager: true } p)
            return ToolRunResult.Fail("Only Managers or Admins can submit fund requests.");

        var title = ChatToolArgs.GetString(args, "title");
        var amount = ChatToolArgs.GetDecimal(args, "amount") ?? 0m;
        var category = ChatToolArgs.GetString(args, "category") ?? "Operations";
        if (string.IsNullOrWhiteSpace(title) || amount <= 0m)
            return ToolRunResult.Fail("Valid title and positive BDT amount are required.");

        return ToolRunResult.Stage(new StagedActionDraft
        {
            ActionTitle = $"Submit Fund Request (৳{amount:N0})",
            ImpactSummary = $"Submits a Pending fund request for {p.DepartmentName ?? "your department"} totaling ৳{amount:N0} BDT and notifies Finance.",
            IsDestructive = false,
            Details =
            [
                new() { Label = "Title", Value = title },
                new() { Label = "Category", Value = category },
                new() { Label = "Amount", Value = $"৳{amount:N0} BDT" },
                new() { Label = "Department", Value = p.DepartmentName ?? "Operations" }
            ]
        });
    }

    private async Task<ToolRunResult> ExecuteSubmitFundRequestAsync(JsonElement args, ChatCallerIdentity caller, CancellationToken ct)
    {
        if (caller.PmsContext is not { IsAnyManager: true } p) return ToolRunResult.Fail("Forbidden.");

        var req = new FundRequest
        {
            RequestCode = $"FR-{DateTime.UtcNow:yyMM}-{Random.Shared.Next(1000, 9999)}",
            Title = ChatToolArgs.GetString(args, "title") ?? "Department Fund Request",
            Description = ChatToolArgs.GetString(args, "description"),
            Category = ChatToolArgs.GetString(args, "category") ?? "Operations",
            Amount = ChatToolArgs.GetDecimal(args, "amount") ?? 0m,
            DepartmentId = p.DepartmentId,
            DepartmentName = p.DepartmentName ?? "Operations",
            RequestedByUserId = p.UserId,
            Status = "Pending"
        };
        _db.FundRequests.Add(req);
        await _db.SaveChangesAsync(ct);

        await _notifications.DispatchToStaffAsync(
            new NotificationDispatchRequest(
                Title: $"New Fund Request ({req.RequestCode}): ৳{req.Amount:N0}",
                Message: $"{p.FullName} requested ৳{req.Amount:N0} for '{req.Title}'.",
                Type: "finance",
                Link: "/pms/finance/fund-requests"
            ),
            targetRole: $"{Roles.FinanceManager},{Roles.Admin}",
            saveToDatabase: true,
            cancellationToken: ct);

        await _audit.LogAsync("ChatbotCreateFundRequest", "Finance", "FundRequest", req.Id.ToString(),
            $"Submitted fund request {req.RequestCode} for ৳{req.Amount:N0}");

        return ToolRunResult.Success(new { req.RequestCode, req.Title, req.Amount, req.Status, message = $"Fund request {req.RequestCode} submitted." },
            [new ChatLinkSuggestion { Label = "Fund Requests", Href = "/pms/finance/fund-requests" }]);
    }

    private async Task<ToolRunResult> StageReviewFundRequestAsync(JsonElement args, ChatCallerIdentity caller, CancellationToken ct)
    {
        if (!CanAccessFinance(caller)) return ToolRunResult.Fail("Only FinanceManager or Admins can review/disburse fund requests.");

        var key = ChatToolArgs.GetString(args, "requestCodeOrId");
        var decision = ChatToolArgs.GetString(args, "decision");
        if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(decision))
            return ToolRunResult.Fail("requestCodeOrId and decision (Approve, Disburse, or Reject) are required.");

        var req = await ResolveFundRequestAsync(key, ct);
        if (req is null) return ToolRunResult.Fail("Fund request not found.");
        if (req.Status is "Disbursed" or "Rejected") return ToolRunResult.Fail($"Fund request {req.RequestCode} is already {req.Status}.");

        return ToolRunResult.Stage(new StagedActionDraft
        {
            ActionTitle = $"{decision} Fund Request {req.RequestCode} (৳{req.Amount:N0})",
            ImpactSummary = decision.Equals("Disburse", StringComparison.OrdinalIgnoreCase)
                ? $"Marks {req.RequestCode} Disbursed and automatically posts a ৳{req.Amount:N0} Expense into Finance Ledger."
                : $"Updates fund request {req.RequestCode} status to {decision}.",
            IsDestructive = decision.Equals("Reject", StringComparison.OrdinalIgnoreCase),
            Details =
            [
                new() { Label = "Code", Value = req.RequestCode },
                new() { Label = "Title", Value = req.Title },
                new() { Label = "Department", Value = req.Department?.Name ?? req.DepartmentName ?? "Operations" },
                new() { Label = "Amount", Value = $"৳{req.Amount:N0} BDT" }
            ]
        });
    }

    private async Task<ToolRunResult> ExecuteReviewFundRequestAsync(JsonElement args, ChatCallerIdentity caller, CancellationToken ct)
    {
        if (!CanAccessFinance(caller)) return ToolRunResult.Fail("Forbidden.");

        var req = await ResolveFundRequestAsync(ChatToolArgs.GetString(args, "requestCodeOrId"), ct);
        if (req is null) return ToolRunResult.Fail("Fund request not found.");
        if (req.Status is "Disbursed" or "Rejected") return ToolRunResult.Fail("Already finalized.");

        var decision = ChatToolArgs.GetString(args, "decision") ?? "Approve";
        var notes = ChatToolArgs.GetString(args, "notes");
        var payMethod = ChatToolArgs.GetString(args, "paymentMethod") ?? "BankTransfer";

        req.ReviewedByUserId = caller.UserId;
        req.ReviewedAt = DateTime.UtcNow;
        req.UpdatedAt = DateTime.UtcNow;

        if (decision.Equals("Reject", StringComparison.OrdinalIgnoreCase))
        {
            req.Status = "Rejected";
            req.RejectionReason = notes ?? "Rejected by Finance.";
        }
        else if (decision.Equals("Disburse", StringComparison.OrdinalIgnoreCase))
        {
            req.Status = "Disbursed";
            req.DisbursementNotes = notes ?? $"Disbursed via {payMethod}";
            var tx = new FinanceTransaction
            {
                Type = "Expense",
                Category = "FundRequest",
                Title = $"Fund Disbursed ({req.RequestCode}): {req.Title}",
                Description = req.DisbursementNotes,
                Amount = req.Amount,
                PaymentMethod = payMethod,
                DepartmentId = req.DepartmentId,
                ReferenceType = "FundRequest",
                ReferenceId = req.Id.ToString(),
                RecordedByUserId = caller.UserId,
                TransactionDate = DateTime.UtcNow
            };
            _db.FinanceTransactions.Add(tx);
            req.FinanceTransactionId = tx.Id;
        }
        else
        {
            req.Status = "Approved";
            req.DisbursementNotes = notes;
        }

        await _db.SaveChangesAsync(ct);

        if (!string.IsNullOrWhiteSpace(req.RequestedByUserId))
        {
            await _notifications.DispatchToUserAsync(
                req.RequestedByUserId,
                new NotificationDispatchRequest(
                    Title: $"Fund Request {req.Status}: {req.RequestCode}",
                    Message: $"Your request '{req.Title}' (৳{req.Amount:N0}) is now {req.Status}.",
                    Type: "finance",
                    Link: "/pms/finance/fund-requests"
                ),
                NotificationCategory.General,
                saveToDatabase: true,
                cancellationToken: ct);
        }

        await _audit.LogAsync($"ChatbotFundRequest{req.Status}", "Finance", "FundRequest", req.Id.ToString(),
            $"{req.Status} fund request {req.RequestCode} (৳{req.Amount:N0})");

        return ToolRunResult.Success(new { req.RequestCode, req.Status, req.Amount, message = $"Fund request {req.RequestCode} marked {req.Status}." },
            [new ChatLinkSuggestion { Label = "Fund Requests", Href = "/pms/finance/fund-requests" }]);
    }

    private async Task<FundRequest?> ResolveFundRequestAsync(string? key, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(key)) return null;
        if (Guid.TryParse(key.Trim(), out var id))
            return await _db.FundRequests.Include(f => f.Department).FirstOrDefaultAsync(f => f.Id == id, ct);
        return await _db.FundRequests.Include(f => f.Department)
            .FirstOrDefaultAsync(f => f.RequestCode.ToLower() == key.Trim().ToLower(), ct);
    }

    private static ToolRunResult StageFinanceTransaction(JsonElement args, ChatCallerIdentity caller)
    {
        if (!CanAccessFinance(caller)) return ToolRunResult.Fail("Only FinanceManager or Admins can record ledger transactions.");

        var type = ChatToolArgs.GetString(args, "type") ?? "Expense";
        var category = ChatToolArgs.GetString(args, "category") ?? "Other";
        var title = ChatToolArgs.GetString(args, "title");
        var amount = ChatToolArgs.GetDecimal(args, "amount") ?? 0m;
        if (string.IsNullOrWhiteSpace(title) || amount <= 0m)
            return ToolRunResult.Fail("title and positive BDT amount are required.");

        return ToolRunResult.Stage(new StagedActionDraft
        {
            ActionTitle = $"Record {type} Ledger Entry (৳{amount:N0})",
            ImpactSummary = $"Posts a ৳{amount:N0} {type} under '{category}' ({title}) into the Finance Ledger.",
            IsDestructive = false,
            Details =
            [
                new() { Label = "Type", Value = type },
                new() { Label = "Category", Value = category },
                new() { Label = "Title", Value = title },
                new() { Label = "Amount", Value = $"৳{amount:N0} BDT" }
            ]
        });
    }

    private async Task<ToolRunResult> ExecuteFinanceTransactionAsync(JsonElement args, ChatCallerIdentity caller, CancellationToken ct)
    {
        if (!CanAccessFinance(caller)) return ToolRunResult.Fail("Forbidden.");

        var type = ChatToolArgs.GetString(args, "type") ?? "Expense";
        var canonicalType = type.Equals("Income", StringComparison.OrdinalIgnoreCase) ? "Income" : "Expense";
        var tx = new FinanceTransaction
        {
            Type = canonicalType,
            Category = ChatToolArgs.GetString(args, "category") ?? "Other",
            Title = ChatToolArgs.GetString(args, "title") ?? "Manual Entry",
            Description = ChatToolArgs.GetString(args, "description"),
            Amount = ChatToolArgs.GetDecimal(args, "amount") ?? 0m,
            PaymentMethod = ChatToolArgs.GetString(args, "paymentMethod") ?? "Cash",
            RecordedByUserId = caller.UserId,
            TransactionDate = DateTime.UtcNow
        };
        _db.FinanceTransactions.Add(tx);
        await _db.SaveChangesAsync(ct);

        await _audit.LogAsync("ChatbotRecordFinanceTransaction", "Finance", "FinanceTransaction", tx.Id.ToString(),
            $"Recorded {tx.Type} '{tx.Title}' (৳{tx.Amount:N0})");

        return ToolRunResult.Success(new { tx.Id, tx.Type, tx.Category, tx.Title, tx.Amount, message = $"Recorded {tx.Type} of ৳{tx.Amount:N0}." },
            [new ChatLinkSuggestion { Label = "Income & Expenses", Href = "/pms/finance/transactions" }]);
    }
}
