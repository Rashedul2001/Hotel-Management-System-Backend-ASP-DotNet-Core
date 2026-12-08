using System.ComponentModel.DataAnnotations;
using Hotel_Management_System_Backend_dotNet.Common.Constants;
using Hotel_Management_System_Backend_dotNet.Data;
using Hotel_Management_System_Backend_dotNet.Entities;
using Hotel_Management_System_Backend_dotNet.Entities.Authorization;
using Hotel_Management_System_Backend_dotNet.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Hotel_Management_System_Backend_dotNet.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    public class InventoryController(
        ApplicationDbContext dbContext,
        IPmsAccessService pmsAccessService,
        IAuditService auditService) : ControllerBase
    {
        private readonly ApplicationDbContext _dbContext = dbContext;
        private readonly IPmsAccessService _pmsAccessService = pmsAccessService;
        private readonly IAuditService _auditService = auditService;

        public sealed class CreateUpdateInventoryDto
        {
            [MaxLength(50)]
            public string? Sku { get; set; }

            [Required, MaxLength(150)]
            public string ItemName { get; set; } = string.Empty;

            [Required, MaxLength(100)]
            public string Category { get; set; } = "Housekeeping Supplies";

            [MaxLength(60)]
            public string? DepartmentScope { get; set; }

            [MaxLength(100)]
            public string? DepartmentId { get; set; }

            public int CurrentStock { get; set; }
            public int ReorderThreshold { get; set; } = 10;

            [MaxLength(50)]
            public string UnitOfMeasure { get; set; } = "Units";

            public decimal UnitCost { get; set; } = 0m;

            [MaxLength(150)]
            public string? SupplierName { get; set; }

            [MaxLength(500)]
            public string? Notes { get; set; }
        }

        public sealed class RecordMovementDto
        {
            [Required, MaxLength(40)]
            public string Type { get; set; } = "Restock"; // Restock | Consume | Adjustment

            [Range(1, 100000)]
            public int Quantity { get; set; } = 1;

            public decimal? UnitCost { get; set; }

            [MaxLength(300)]
            public string? Reason { get; set; }

            public bool RecordAsExpense { get; set; } = false;
        }

        private string? ResolveCallerRequiredScope(PmsCallerContext caller)
        {
            if (caller.IsAdmin) return null; // Admins see all scopes
            if (caller.IsRestaurantManager) return "Restaurant";
            if (caller.IsHotelServiceManager) return "HotelService";
            if (caller.IsFrontDeskManager) return "FrontDesk";
            if (caller.IsFinanceManager) return "Finance";
            return _pmsAccessService.NormalizeInventoryScope(caller.DepartmentName);
        }

        private async Task<(bool Allowed, PmsCallerContext? Caller)> EnsureInventoryAccessAsync(string? targetScope, CancellationToken ct)
        {
            var caller = await _pmsAccessService.GetCallerContextAsync(User, ct);
            if (caller is null) return (false, null);
            if (caller.IsAdmin) return (true, caller);
            if (!caller.IsAnyManager && !caller.IsStaff) return (false, caller);

            var requiredScope = ResolveCallerRequiredScope(caller);
            if (string.IsNullOrWhiteSpace(targetScope))
            {
                return (requiredScope != null, caller);
            }

            var normalizedTarget = _pmsAccessService.NormalizeInventoryScope(targetScope);
            return (string.Equals(requiredScope, normalizedTarget, StringComparison.OrdinalIgnoreCase), caller);
        }

        [HttpGet]
        [Authorize(Roles = $"{Roles.SuperAdmin},{Roles.Admin},{Roles.HotelServiceManager},{Roles.RestaurantManager},{Roles.FrontDeskManager},{Roles.FinanceManager},{Roles.Staff}")]
        public async Task<IActionResult> GetInventory(
            [FromQuery] string? scope,
            [FromQuery] string? category,
            [FromQuery] string? search,
            [FromQuery] bool lowStockOnly = false,
            CancellationToken cancellationToken = default)
        {
            var caller = await _pmsAccessService.GetCallerContextAsync(User, cancellationToken);
            if (caller is null) return Unauthorized();

            var query = _dbContext.InventoryItems.AsNoTracking().Include(i => i.Department).AsQueryable();

            if (!caller.IsAdmin)
            {
                var callerScope = ResolveCallerRequiredScope(caller);
                if (string.IsNullOrWhiteSpace(callerScope)) return Forbid();
                query = query.Where(i => i.DepartmentScope == callerScope);
            }
            else if (!string.IsNullOrWhiteSpace(scope) && !scope.Equals("all", StringComparison.OrdinalIgnoreCase))
            {
                var normalizedScope = _pmsAccessService.NormalizeInventoryScope(scope);
                query = query.Where(i => i.DepartmentScope == normalizedScope);
            }

            if (!string.IsNullOrWhiteSpace(category) && !category.Equals("all", StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(i => i.Category.ToLower() == category.Trim().ToLower());
            }

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim().ToLower();
                query = query.Where(i =>
                    i.ItemName.ToLower().Contains(term) ||
                    i.Category.ToLower().Contains(term) ||
                    (i.Sku != null && i.Sku.ToLower().Contains(term)) ||
                    (i.SupplierName != null && i.SupplierName.ToLower().Contains(term)));
            }

            if (lowStockOnly)
            {
                query = query.Where(i => i.CurrentStock <= i.ReorderThreshold);
            }

            var items = await query
                .OrderBy(i => i.CurrentStock <= i.ReorderThreshold ? 0 : 1)
                .ThenBy(i => i.ItemName)
                .Select(i => new
                {
                    i.Id,
                    i.Sku,
                    i.ItemName,
                    i.Category,
                    i.DepartmentScope,
                    i.DepartmentId,
                    DepartmentName = i.Department != null ? i.Department.Name : i.DepartmentScope,
                    i.CurrentStock,
                    i.ReorderThreshold,
                    i.UnitOfMeasure,
                    i.UnitCost,
                    TotalValue = i.CurrentStock * i.UnitCost,
                    IsLowStock = i.CurrentStock <= i.ReorderThreshold,
                    i.SupplierName,
                    i.Notes,
                    i.UpdatedAt
                })
                .ToListAsync(cancellationToken);

            return Ok(items);
        }

        [HttpGet("summary")]
        [Authorize(Roles = $"{Roles.SuperAdmin},{Roles.Admin},{Roles.HotelServiceManager},{Roles.RestaurantManager},{Roles.FrontDeskManager},{Roles.FinanceManager},{Roles.Staff}")]
        public async Task<IActionResult> GetSummary(CancellationToken cancellationToken)
        {
            var caller = await _pmsAccessService.GetCallerContextAsync(User, cancellationToken);
            if (caller is null) return Unauthorized();

            var query = _dbContext.InventoryItems.AsNoTracking().AsQueryable();
            string? lockedScope = null;
            if (!caller.IsAdmin)
            {
                lockedScope = ResolveCallerRequiredScope(caller);
                if (string.IsNullOrWhiteSpace(lockedScope)) return Forbid();
                query = query.Where(i => i.DepartmentScope == lockedScope);
            }

            var items = await query.ToListAsync(cancellationToken);
            return Ok(new
            {
                lockedScope,
                totalItems = items.Count,
                lowStockCount = items.Count(i => i.CurrentStock <= i.ReorderThreshold),
                outOfStockCount = items.Count(i => i.CurrentStock <= 0),
                totalValuation = items.Sum(i => i.CurrentStock * i.UnitCost),
                scopes = items.GroupBy(i => i.DepartmentScope).Select(g => new
                {
                    scope = g.Key,
                    count = g.Count(),
                    lowStock = g.Count(x => x.CurrentStock <= x.ReorderThreshold),
                    valuation = g.Sum(x => x.CurrentStock * x.UnitCost)
                })
            });
        }

        [HttpPost]
        [Authorize(Roles = $"{Roles.SuperAdmin},{Roles.Admin},{Roles.HotelServiceManager},{Roles.RestaurantManager},{Roles.FrontDeskManager},{Roles.FinanceManager}")]
        public async Task<IActionResult> CreateItem([FromBody] CreateUpdateInventoryDto dto, CancellationToken cancellationToken)
        {
            var caller = await _pmsAccessService.GetCallerContextAsync(User, cancellationToken);
            if (caller is null) return Unauthorized();

            var targetScope = caller.IsAdmin && !string.IsNullOrWhiteSpace(dto.DepartmentScope)
                ? _pmsAccessService.NormalizeInventoryScope(dto.DepartmentScope)
                : ResolveCallerRequiredScope(caller) ?? "HotelService";

            var item = new InventoryItem
            {
                Sku = string.IsNullOrWhiteSpace(dto.Sku) ? $"SKU-{Random.Shared.Next(1000, 9999)}" : dto.Sku.Trim().ToUpperInvariant(),
                ItemName = dto.ItemName.Trim(),
                Category = dto.Category.Trim(),
                DepartmentScope = targetScope,
                DepartmentId = dto.DepartmentId ?? caller.DepartmentId,
                CurrentStock = Math.Max(0, dto.CurrentStock),
                ReorderThreshold = Math.Max(0, dto.ReorderThreshold),
                UnitOfMeasure = string.IsNullOrWhiteSpace(dto.UnitOfMeasure) ? "Units" : dto.UnitOfMeasure.Trim(),
                UnitCost = Math.Max(0m, dto.UnitCost),
                SupplierName = dto.SupplierName?.Trim(),
                Notes = dto.Notes?.Trim()
            };

            _dbContext.InventoryItems.Add(item);

            if (item.CurrentStock > 0)
            {
                _dbContext.InventoryMovements.Add(new InventoryMovement
                {
                    InventoryItemId = item.Id,
                    Type = "Restock",
                    QuantityDelta = item.CurrentStock,
                    StockBefore = 0,
                    StockAfter = item.CurrentStock,
                    UnitCost = item.UnitCost,
                    Reason = "Initial stock opening balance",
                    PerformedByUserId = caller.UserId
                });
            }

            await _dbContext.SaveChangesAsync(cancellationToken);

            await _auditService.LogAsync(
                action: "CreateInventoryItem",
                category: "Inventory",
                entityName: "InventoryItem",
                entityId: item.Id.ToString(),
                details: $"Created inventory item '{item.ItemName}' in scope '{item.DepartmentScope}' (Stock: {item.CurrentStock})"
            );

            return Ok(item);
        }

        [HttpPut("{id:guid}")]
        [Authorize(Roles = $"{Roles.SuperAdmin},{Roles.Admin},{Roles.HotelServiceManager},{Roles.RestaurantManager},{Roles.FrontDeskManager},{Roles.FinanceManager}")]
        public async Task<IActionResult> UpdateItem(Guid id, [FromBody] CreateUpdateInventoryDto dto, CancellationToken cancellationToken)
        {
            var item = await _dbContext.InventoryItems.FirstOrDefaultAsync(i => i.Id == id, cancellationToken);
            if (item is null) return NotFound(new { message = "Inventory item not found." });

            var (allowed, caller) = await EnsureInventoryAccessAsync(item.DepartmentScope, cancellationToken);
            if (!allowed || caller is null) return Forbid();

            item.Sku = string.IsNullOrWhiteSpace(dto.Sku) ? item.Sku : dto.Sku.Trim().ToUpperInvariant();
            item.ItemName = dto.ItemName.Trim();
            item.Category = dto.Category.Trim();
            item.ReorderThreshold = Math.Max(0, dto.ReorderThreshold);
            item.UnitOfMeasure = string.IsNullOrWhiteSpace(dto.UnitOfMeasure) ? item.UnitOfMeasure : dto.UnitOfMeasure.Trim();
            item.UnitCost = Math.Max(0m, dto.UnitCost);
            item.SupplierName = dto.SupplierName?.Trim();
            item.Notes = dto.Notes?.Trim();
            if (caller.IsAdmin && !string.IsNullOrWhiteSpace(dto.DepartmentScope))
            {
                item.DepartmentScope = _pmsAccessService.NormalizeInventoryScope(dto.DepartmentScope);
            }
            item.UpdatedAt = DateTime.UtcNow;

            await _dbContext.SaveChangesAsync(cancellationToken);

            await _auditService.LogAsync(
                action: "UpdateInventoryItem",
                category: "Inventory",
                entityName: "InventoryItem",
                entityId: item.Id.ToString(),
                details: $"Updated inventory item '{item.ItemName}' ({item.DepartmentScope})"
            );

            return Ok(item);
        }

        [HttpPost("{id:guid}/movement")]
        [Authorize(Roles = $"{Roles.SuperAdmin},{Roles.Admin},{Roles.HotelServiceManager},{Roles.RestaurantManager},{Roles.FrontDeskManager},{Roles.FinanceManager},{Roles.Staff}")]
        public async Task<IActionResult> RecordMovement(Guid id, [FromBody] RecordMovementDto dto, CancellationToken cancellationToken)
        {
            var item = await _dbContext.InventoryItems.FirstOrDefaultAsync(i => i.Id == id, cancellationToken);
            if (item is null) return NotFound(new { message = "Inventory item not found." });

            var (allowed, caller) = await EnsureInventoryAccessAsync(item.DepartmentScope, cancellationToken);
            if (!allowed || caller is null) return Forbid();

            var before = item.CurrentStock;
            var type = dto.Type.Trim();
            int delta;

            if (type.Equals("Restock", StringComparison.OrdinalIgnoreCase))
            {
                type = "Restock";
                delta = dto.Quantity;
                if (dto.UnitCost.HasValue && dto.UnitCost.Value > 0m) item.UnitCost = dto.UnitCost.Value;
            }
            else if (type.Equals("Consume", StringComparison.OrdinalIgnoreCase))
            {
                type = "Consume";
                delta = -dto.Quantity;
                if (before + delta < 0) return BadRequest(new { message = "Insufficient stock for consumption." });
            }
            else
            {
                type = "Adjustment";
                delta = dto.Quantity - before;
            }

            item.CurrentStock = Math.Max(0, before + delta);
            item.UpdatedAt = DateTime.UtcNow;

            var movement = new InventoryMovement
            {
                InventoryItemId = item.Id,
                Type = type,
                QuantityDelta = delta,
                StockBefore = before,
                StockAfter = item.CurrentStock,
                UnitCost = dto.UnitCost ?? item.UnitCost,
                Reason = dto.Reason?.Trim() ?? $"{type} recorded by {caller.FullName}",
                PerformedByUserId = caller.UserId
            };
            _dbContext.InventoryMovements.Add(movement);

            if (dto.RecordAsExpense && type == "Restock" && (dto.UnitCost ?? item.UnitCost) > 0m && caller.IsAnyManager)
            {
                var cost = (dto.UnitCost ?? item.UnitCost) * dto.Quantity;
                _dbContext.FinanceTransactions.Add(new FinanceTransaction
                {
                    Type = "Expense",
                    Category = "InventoryPurchase",
                    Title = $"Inventory Restock: {item.ItemName} (x{dto.Quantity})",
                    Description = movement.Reason,
                    Amount = cost,
                    PaymentMethod = "Cash",
                    DepartmentId = item.DepartmentId ?? caller.DepartmentId,
                    ReferenceType = "InventoryMovement",
                    ReferenceId = movement.Id.ToString(),
                    RecordedByUserId = caller.UserId
                });
            }

            await _dbContext.SaveChangesAsync(cancellationToken);

            await _auditService.LogAsync(
                action: "InventoryMovement",
                category: "Inventory",
                entityName: "InventoryItem",
                entityId: item.Id.ToString(),
                details: $"{type} on '{item.ItemName}': {before} -> {item.CurrentStock} ({movement.Reason})"
            );

            return Ok(new { item, movement });
        }

        [HttpGet("movements")]
        [Authorize(Roles = $"{Roles.SuperAdmin},{Roles.Admin},{Roles.HotelServiceManager},{Roles.RestaurantManager},{Roles.FrontDeskManager},{Roles.FinanceManager},{Roles.Staff}")]
        public async Task<IActionResult> GetMovements([FromQuery] int limit = 100, CancellationToken cancellationToken = default)
        {
            var caller = await _pmsAccessService.GetCallerContextAsync(User, cancellationToken);
            if (caller is null) return Unauthorized();

            var query = _dbContext.InventoryMovements
                .AsNoTracking()
                .Include(m => m.InventoryItem)
                .AsQueryable();

            if (!caller.IsAdmin)
            {
                var callerScope = ResolveCallerRequiredScope(caller);
                if (string.IsNullOrWhiteSpace(callerScope)) return Forbid();
                query = query.Where(m => m.InventoryItem != null && m.InventoryItem.DepartmentScope == callerScope);
            }

            var movements = await query
                .OrderByDescending(m => m.CreatedAt)
                .Take(limit)
                .Select(m => new
                {
                    m.Id,
                    m.InventoryItemId,
                    ItemName = m.InventoryItem != null ? m.InventoryItem.ItemName : "Item",
                    DepartmentScope = m.InventoryItem != null ? m.InventoryItem.DepartmentScope : "",
                    m.Type,
                    m.QuantityDelta,
                    m.StockBefore,
                    m.StockAfter,
                    m.UnitCost,
                    m.Reason,
                    m.CreatedAt
                })
                .ToListAsync(cancellationToken);

            return Ok(movements);
        }

        [HttpDelete("{id:guid}")]
        [Authorize(Roles = $"{Roles.SuperAdmin},{Roles.Admin},{Roles.HotelServiceManager},{Roles.RestaurantManager},{Roles.FrontDeskManager},{Roles.FinanceManager}")]
        public async Task<IActionResult> DeleteItem(Guid id, CancellationToken cancellationToken)
        {
            var item = await _dbContext.InventoryItems.FirstOrDefaultAsync(i => i.Id == id, cancellationToken);
            if (item is null) return NotFound(new { message = "Inventory item not found." });

            var (allowed, _) = await EnsureInventoryAccessAsync(item.DepartmentScope, cancellationToken);
            if (!allowed) return Forbid();

            _dbContext.InventoryItems.Remove(item);
            await _dbContext.SaveChangesAsync(cancellationToken);
            return NoContent();
        }
    }
}
