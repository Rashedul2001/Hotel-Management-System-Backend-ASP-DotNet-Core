using System.Security.Claims;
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
[Authorize]
public class ContactController(
    ApplicationDbContext context,
    IEmailService emailService,
    UserManager<ApplicationUser> userManager,
    IPmsAccessService pmsAccess,
    IAuditService auditService,
    INotificationDispatcher notificationDispatcher) : ControllerBase
{
    private readonly ApplicationDbContext _context = context;
    private readonly IEmailService _emailService = emailService;
    private readonly UserManager<ApplicationUser> _userManager = userManager;
    private readonly IPmsAccessService _pmsAccess = pmsAccess;
    private readonly IAuditService _auditService = auditService;
    private readonly INotificationDispatcher _notificationDispatcher = notificationDispatcher;

    private static string NormalizeInquiryType(string? raw)
    {
        var t = (raw ?? "general").Trim().ToLowerInvariant();
        if (t.Contains("reserv") || t.Contains("book")) return "reservation";
        if (t.Contains("event") || t.Contains("wedd")) return "events";
        return "general";
    }

    private static string ResolveTargetRoleForInquiry(string inquiryType)
    {
        return NormalizeInquiryType(inquiryType) switch
        {
            "reservation" => Roles.FrontDeskManager,
            "events" => Roles.Admin,
            _ => $"{Roles.Admin},{Roles.FrontDeskManager}"
        };
    }

    private static bool CanCallerAccessInquiry(PmsCallerContext caller, string inquiryType, bool showAll = false)
    {
        if (caller.IsSuperAdmin) return true;
        var normalized = NormalizeInquiryType(inquiryType);
        if (caller.IsAdmin) return showAll || normalized is "general" or "events";
        if (caller.IsFrontDeskManager) return normalized is "general" or "reservation";
        return false;
    }

    public class CreateContactRequest
    {
        public string FullName { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string? Phone { get; set; }
        public string Subject { get; set; } = string.Empty;
        public string Message { get; set; } = string.Empty;
        public string InquiryType { get; set; } = "general";
    }

    public class ReplyContactRequest
    {
        public string ReplyMessage { get; set; } = string.Empty;
    }

    [HttpPost]
    [AllowAnonymous]
    public async Task<IActionResult> SubmitContact(
        [FromBody] CreateContactRequest request,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.FullName))
        {
            return BadRequest(new { message = "Full name is required." });
        }

        if (string.IsNullOrWhiteSpace(request.Email) || !request.Email.Contains('@'))
        {
            return BadRequest(new { message = "A valid email address is required." });
        }

        if (string.IsNullOrWhiteSpace(request.Subject))
        {
            return BadRequest(new { message = "Subject is required." });
        }

        if (string.IsNullOrWhiteSpace(request.Message))
        {
            return BadRequest(new { message = "Message content is required." });
        }

        var normalizedInquiryType = NormalizeInquiryType(request.InquiryType);

        var contact = new ContactMessage
        {
            FullName = request.FullName.Trim(),
            Email = request.Email.Trim().ToLowerInvariant(),
            Phone = request.Phone?.Trim(),
            Subject = request.Subject.Trim(),
            Message = request.Message.Trim(),
            InquiryType = normalizedInquiryType,
            Status = ContactStatus.Pending,
            CreatedAt = DateTime.UtcNow
        };

        _context.ContactMessages.Add(contact);
        await _context.SaveChangesAsync(cancellationToken);

        var targetStaffRole = ResolveTargetRoleForInquiry(normalizedInquiryType);

        // 1. Create & push PMS Notification routed by inquiry type (general -> Admin+FrontDesk, reservation -> FrontDesk, events -> Admin)
        await _notificationDispatcher.DispatchToStaffAsync(
            new NotificationDispatchRequest(
                Title: $"Guest Inquiry ({normalizedInquiryType}): {contact.Subject}",
                Message: $"{contact.FullName} ({contact.Email}) wrote: \"{(contact.Message.Length > 100 ? contact.Message[..100] + "..." : contact.Message)}\"",
                Type: "contact",
                Link: "/pms/contact-messages"
            ),
            targetRole: targetStaffRole,
            saveToDatabase: true,
            cancellationToken: cancellationToken);

        // 2. If user is authenticated or matches an account by email, create & push a guest notification
        string? guestUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(guestUserId))
        {
            var matchedUser = await _userManager.FindByEmailAsync(contact.Email);
            guestUserId = matchedUser?.Id;
        }

        if (!string.IsNullOrEmpty(guestUserId))
        {
            await _notificationDispatcher.DispatchToUserAsync(
                guestUserId,
                new NotificationDispatchRequest(
                    Title: "Inquiry Received by Concierge",
                    Message: $"Thank you {contact.FullName}, we received your message regarding '{contact.Subject}'. Our concierge team is on it.",
                    Type: "contact",
                    Link: "/contact"
                ),
                NotificationCategory.General,
                saveToDatabase: true,
                cancellationToken: cancellationToken);
        }

        // 3. Send email confirmation to guest via free email service
        try
        {
            await _emailService.SendContactConfirmationAsync(
                contact.Email,
                contact.FullName,
                contact.Subject,
                cancellationToken);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[ContactController] Email confirmation warning: {ex.Message}");
        }

        return CreatedAtAction(nameof(GetById), new { id = contact.Id }, new
        {
            id = contact.Id,
            fullName = contact.FullName,
            email = contact.Email,
            subject = contact.Subject,
            status = contact.Status.ToString(),
            createdAt = contact.CreatedAt,
            message = "Your inquiry has been successfully received. Our concierge team will be in touch shortly."
        });
    }

    [HttpGet]
    [Authorize(Roles = $"{Roles.SuperAdmin},{Roles.Admin},{Roles.FrontDeskManager}")]
    public async Task<IActionResult> GetAll(
        [FromQuery] string? status,
        [FromQuery] string? search,
        [FromQuery] string? inquiryType,
        [FromQuery] bool showAll = false,
        CancellationToken cancellationToken = default)
    {
        var caller = await _pmsAccess.GetCallerContextAsync(User, cancellationToken);
        if (caller is null) return Unauthorized();

        var query = _context.ContactMessages.AsNoTracking();

        // Enforce role-based inquiry routing (general -> Admin & FrontDesk, reservation -> FrontDesk, events -> Admin)
        if (!caller.IsSuperAdmin)
        {
            if (caller.IsAdmin && !caller.IsFrontDeskManager)
            {
                if (!showAll)
                {
                    query = query.Where(c => c.InquiryType == "general" || c.InquiryType == "events");
                }
            }
            else if (caller.IsFrontDeskManager)
            {
                query = query.Where(c => c.InquiryType == "general" || c.InquiryType == "reservation");
            }
        }

        if (!string.IsNullOrWhiteSpace(inquiryType) && !string.Equals(inquiryType, "all", StringComparison.OrdinalIgnoreCase))
        {
            var normalizedFilter = NormalizeInquiryType(inquiryType);
            query = query.Where(c => c.InquiryType == normalizedFilter);
        }

        if (!string.IsNullOrWhiteSpace(status) && !string.Equals(status, "all", StringComparison.OrdinalIgnoreCase))
        {
            if (Enum.TryParse<ContactStatus>(status, true, out var parsedStatus))
            {
                query = query.Where(c => c.Status == parsedStatus);
            }
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim().ToLower();
            query = query.Where(c =>
                c.FullName.ToLower().Contains(s) ||
                c.Email.ToLower().Contains(s) ||
                c.Subject.ToLower().Contains(s) ||
                c.Message.ToLower().Contains(s));
        }

        var messages = await query
            .OrderByDescending(c => c.CreatedAt)
            .Select(c => new
            {
                id = c.Id,
                fullName = c.FullName,
                email = c.Email,
                phone = c.Phone,
                subject = c.Subject,
                message = c.Message,
                inquiryType = c.InquiryType,
                status = c.Status.ToString(),
                replyMessage = c.ReplyMessage,
                repliedAt = c.RepliedAt,
                repliedBy = c.RepliedBy,
                createdAt = c.CreatedAt
            })
            .ToListAsync(cancellationToken);

        return Ok(messages);
    }

    [HttpGet("{id:int}")]
    [Authorize(Roles = $"{Roles.SuperAdmin},{Roles.Admin},{Roles.FrontDeskManager}")]
    public async Task<IActionResult> GetById(int id, CancellationToken cancellationToken)
    {
        var caller = await _pmsAccess.GetCallerContextAsync(User, cancellationToken);
        if (caller is null) return Unauthorized();

        var contact = await _context.ContactMessages
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

        if (contact is null)
        {
            return NotFound(new { message = $"Inquiry #{id} not found." });
        }

        if (!CanCallerAccessInquiry(caller, contact.InquiryType, showAll: true))
        {
            return Forbid();
        }

        return Ok(new
        {
            id = contact.Id,
            fullName = contact.FullName,
            email = contact.Email,
            phone = contact.Phone,
            subject = contact.Subject,
            message = contact.Message,
            inquiryType = contact.InquiryType,
            status = contact.Status.ToString(),
            replyMessage = contact.ReplyMessage,
            repliedAt = contact.RepliedAt,
            repliedBy = contact.RepliedBy,
            createdAt = contact.CreatedAt
        });
    }

    [HttpPost("{id:int}/reply")]
    [Authorize(Roles = $"{Roles.SuperAdmin},{Roles.Admin},{Roles.FrontDeskManager}")]
    public async Task<IActionResult> Reply(
        int id,
        [FromBody] ReplyContactRequest request,
        CancellationToken cancellationToken)
    {
        var caller = await _pmsAccess.GetCallerContextAsync(User, cancellationToken);
        if (caller is null) return Unauthorized();

        if (string.IsNullOrWhiteSpace(request.ReplyMessage))
        {
            return BadRequest(new { message = "Reply message cannot be empty." });
        }

        var contact = await _context.ContactMessages.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);
        if (contact is null)
        {
            return NotFound(new { message = $"Inquiry #{id} not found." });
        }

        if (!CanCallerAccessInquiry(caller, contact.InquiryType, showAll: true))
        {
            return Forbid();
        }

        var staffName = caller.FullName ?? User.FindFirstValue(ClaimTypes.Email) ?? "Velora Concierge";

        contact.Status = ContactStatus.Replied;
        contact.ReplyMessage = request.ReplyMessage.Trim();
        contact.RepliedAt = DateTime.UtcNow;
        contact.RepliedBy = staffName;

        // 1. Send free email service reply to guest
        try
        {
            await _emailService.SendContactReplyAsync(
                contact.Email,
                contact.FullName,
                contact.Subject,
                contact.ReplyMessage,
                cancellationToken);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[ContactController] Email reply delivery notice: {ex.Message}");
        }

        // 2. Create & push guest notification
        var guestUser = await _userManager.FindByEmailAsync(contact.Email);
        if (guestUser is not null)
        {
            await _notificationDispatcher.DispatchToUserAsync(
                guestUser.Id,
                new NotificationDispatchRequest(
                    Title: $"Response: {contact.Subject}",
                    Message: contact.ReplyMessage,
                    Type: "contact",
                    Link: "/contact"
                ),
                NotificationCategory.General,
                saveToDatabase: true,
                cancellationToken: cancellationToken);
        }
        else
        {
            _context.Notifications.Add(new Notification
            {
                TargetRole = "Guest",
                Title = $"Response: {contact.Subject}",
                Message = contact.ReplyMessage,
                Type = "contact",
                Link = "/contact",
                IsRead = false,
                CreatedAt = DateTime.UtcNow
            });
            await _context.SaveChangesAsync(cancellationToken);
        }

        // 3. Create & push confirmation notification only to relevant role(s)
        await _notificationDispatcher.DispatchToStaffAsync(
            new NotificationDispatchRequest(
                Title: $"Replied to {contact.FullName}",
                Message: $"Inquiry '{contact.Subject}' was answered by {staffName}.",
                Type: "contact",
                Link: "/pms/contact-messages"
            ),
            targetRole: ResolveTargetRoleForInquiry(contact.InquiryType),
            saveToDatabase: true,
            cancellationToken: cancellationToken);

        await _auditService.LogAsync(
            action: "ReplyContactMessage",
            category: "Communications",
            entityName: "ContactMessage",
            entityId: contact.Id.ToString(),
            details: $"Replied to guest inquiry #{contact.Id} from '{contact.FullName}' ({contact.Email}): '{contact.Subject}'",
            newValues: new { contact.Subject, contact.ReplyMessage, contact.RepliedBy }
        );

        return Ok(new
        {
            id = contact.Id,
            fullName = contact.FullName,
            email = contact.Email,
            subject = contact.Subject,
            status = contact.Status.ToString(),
            replyMessage = contact.ReplyMessage,
            repliedAt = contact.RepliedAt,
            repliedBy = contact.RepliedBy,
            message = "Reply transmitted to guest via email and in-app notification successfully."
        });
    }

    [HttpDelete("{id:int}")]
    [Authorize(Roles = $"{Roles.SuperAdmin},{Roles.Admin},{Roles.FrontDeskManager}")]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken)
    {
        var caller = await _pmsAccess.GetCallerContextAsync(User, cancellationToken);
        if (caller is null) return Unauthorized();

        var contact = await _context.ContactMessages.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);
        if (contact is null)
        {
            return NotFound(new { message = $"Inquiry #{id} not found." });
        }

        if (!CanCallerAccessInquiry(caller, contact.InquiryType, showAll: true))
        {
            return Forbid();
        }

        _context.ContactMessages.Remove(contact);
        await _context.SaveChangesAsync(cancellationToken);

        await _auditService.LogAsync(
            action: "DeleteContactMessage",
            category: "Communications",
            entityName: "ContactMessage",
            entityId: id.ToString(),
            details: $"Deleted guest inquiry #{id} from '{contact.FullName}' ({contact.Email})",
            oldValues: new { contact.FullName, contact.Email, contact.Subject }
        );

        return Ok(new { id, message = "Inquiry deleted successfully." });
    }
}
