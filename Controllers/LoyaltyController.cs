using Hotel_Management_System_Backend_dotNet.Common.Constants;
using Hotel_Management_System_Backend_dotNet.Data;
using Hotel_Management_System_Backend_dotNet.DTOs.Loyalty;
using Hotel_Management_System_Backend_dotNet.Entities;
using Hotel_Management_System_Backend_dotNet.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Hotel_Management_System_Backend_dotNet.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class LoyaltyController(
        ApplicationDbContext dbContext,
        UserManager<ApplicationUser> userManager,
        ILoyaltyService loyaltyService) : ControllerBase
    {
        private readonly ApplicationDbContext _dbContext = dbContext;
        private readonly UserManager<ApplicationUser> _userManager = userManager;
        private readonly ILoyaltyService _loyaltyService = loyaltyService;

        [HttpGet("program")]
        [AllowAnonymous]
        public async Task<ActionResult<LoyaltyProgramSettingsDto>> GetProgram(CancellationToken cancellationToken)
        {
            var settings = await _loyaltyService.GetProgramSettingsAsync(cancellationToken);
            return Ok(settings);
        }

        [HttpPut("program")]
        [Authorize(Policy = "AdminOnly")]
        public async Task<ActionResult<LoyaltyProgramSettingsDto>> UpdateProgram(
            [FromBody] LoyaltyProgramSettingsDto dto,
            CancellationToken cancellationToken)
        {
            if (dto is null)
            {
                return BadRequest(new { message = "Invalid loyalty program settings." });
            }

            var actorId = _userManager.GetUserId(User);
            var updated = await _loyaltyService.UpdateProgramSettingsAsync(dto, actorId, cancellationToken);
            return Ok(updated);
        }

        [HttpGet("me")]
        [Authorize]
        public async Task<ActionResult<LoyaltyMemberSummaryDto>> GetMyLoyalty(CancellationToken cancellationToken)
        {
            var userId = _userManager.GetUserId(User);
            if (string.IsNullOrEmpty(userId))
            {
                return Unauthorized();
            }

            var summary = await _loyaltyService.GetMemberSummaryAsync(userId, cancellationToken);
            return Ok(summary);
        }

        [HttpGet("quote")]
        [Authorize]
        public async Task<ActionResult<LoyaltyCheckoutQuoteDto>> GetCheckoutQuote(
            [FromQuery] Guid roomId,
            [FromQuery] DateOnly checkInDate,
            [FromQuery] DateOnly checkOutDate,
            [FromQuery] int? offerId,
            [FromQuery] int pointsToRedeem = 0,
            CancellationToken cancellationToken = default)
        {
            var userId = _userManager.GetUserId(User);
            if (string.IsNullOrEmpty(userId))
            {
                return Unauthorized();
            }

            if (checkOutDate <= checkInDate)
            {
                return BadRequest(new { message = "Check-out date must be after check-in date." });
            }

            var room = await _dbContext.Rooms
                .AsNoTracking()
                .FirstOrDefaultAsync(r => r.Id == roomId, cancellationToken);

            if (room is null)
            {
                return NotFound(new { message = "Room not found." });
            }

            var nights = Math.Max(1, checkOutDate.DayNumber - checkInDate.DayNumber);
            var roomSubtotal = room.Price * nights;
            var offerPct = 0;

            if (offerId.HasValue)
            {
                var offer = await _dbContext.Offers
                    .AsNoTracking()
                    .FirstOrDefaultAsync(o => o.Id == offerId.Value && o.IsActive, cancellationToken);

                if (offer is not null && (!offer.ValidUntil.HasValue || offer.ValidUntil.Value >= DateTime.UtcNow))
                {
                    bool applies = (offer.RoomId.HasValue && offer.RoomId.Value == room.Id) ||
                                   (!string.IsNullOrWhiteSpace(offer.Category) &&
                                    string.Equals(offer.Category, room.Category, StringComparison.OrdinalIgnoreCase));
                    if (applies)
                    {
                        offerPct = offer.DiscountPercentage ?? 0;
                    }
                }
            }

            var quote = await _loyaltyService.CalculateCheckoutQuoteAsync(
                userId,
                roomSubtotal,
                offerPct,
                pointsToRedeem,
                cancellationToken);

            return Ok(quote);
        }
    }
}
