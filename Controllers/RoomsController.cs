using System.ComponentModel.DataAnnotations;
using Hotel_Management_System_Backend_dotNet.Common.Constants;
using Hotel_Management_System_Backend_dotNet.Common.Time;
using Hotel_Management_System_Backend_dotNet.Data;
using Hotel_Management_System_Backend_dotNet.DTOs.Room;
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
	public class RoomsController(
		ApplicationDbContext context,
		ICloudinaryService cloudinaryService,
		IAuditService auditService,
		IHubContext<DashboardHub> hubContext) : ControllerBase
	{
		private readonly ApplicationDbContext _context = context;
		private readonly ICloudinaryService _cloudinaryService = cloudinaryService;
		private readonly IAuditService _auditService = auditService;
		private readonly IHubContext<DashboardHub> _hubContext = hubContext;

		private const long MaxRoomImageSize = 10 * 1024 * 1024;
		private const int MaxRoomImages = 3;

		private static readonly HashSet<string> AllowedImageTypes =
		[
			"image/jpeg",
			"image/png",
			"image/webp"
		];

		[HttpGet("amenities")]
		[AllowAnonymous]
		public async Task<ActionResult<List<AmenityDto>>> GetAmenities()
		{
			var amenities = await _context.Amenities
				.AsNoTracking()
				.Select(a => new AmenityDto
				{
					Id = a.Id,
					Name = a.Name
				})
				.ToListAsync();
			return Ok(amenities);
		}

		[HttpGet("categories")]
		[AllowAnonymous]
		public async Task<ActionResult<List<string>>> GetCategories(CancellationToken cancellationToken)
		{
			var roomTypeNames = await _context.RoomTypes
				.AsNoTracking()
				.OrderBy(rt => rt.BasePrice)
				.Select(rt => rt.Name)
				.ToListAsync(cancellationToken);

			if (roomTypeNames.Count == 0)
			{
				roomTypeNames = await _context.Rooms
					.AsNoTracking()
					.Select(r => r.Category)
					.Distinct()
					.ToListAsync(cancellationToken);
			}

			return Ok(roomTypeNames);
		}

		[HttpPost("amenities")]
		[Authorize(Policy = "AdminOnly")]
		public async Task<ActionResult<AmenityDto>> CreateAmenity(
			[FromBody] CreateOrUpdateAmenityDto dto,
			CancellationToken cancellationToken)
		{
			var amenityName = dto.Name.Trim();

			var alreadyExists = await _context.Amenities
				.AnyAsync(a => a.Name.ToLower() == amenityName.ToLower(), cancellationToken);

			if (alreadyExists)
			{
				return Conflict(new { message = "Amenity already exists." });
			}

			var amenity = new Amenity
			{
				Name = amenityName
			};

			_context.Amenities.Add(amenity);
			await _context.SaveChangesAsync(cancellationToken);

			return StatusCode(StatusCodes.Status201Created, new AmenityDto
			{
				Id = amenity.Id,
				Name = amenity.Name
			});
		}


		[HttpGet]
		[AllowAnonymous]
		public async Task<ActionResult<object>> GetRooms(
			[FromQuery] RoomQueryParameters parameters,
			CancellationToken cancellationToken = default)
		{
			var isPmsCaller = User.Identity?.IsAuthenticated == true &&
			                  Roles.PmsRoles.Any(r => User.IsInRole(r));
			var isAdmin = (User.Identity?.IsAuthenticated == true && (User.IsInRole(Roles.Admin) || User.IsInRole(Roles.SuperAdmin))) ||
			              (isPmsCaller && parameters.IncludeAll == true);

			var query = _context.Rooms
				.AsNoTracking()
				.Include(room => room.Images)
				.Include(room => room.Amenities)
				.AsQueryable();

			if (!string.IsNullOrWhiteSpace(parameters.SearchTerm))
			{
				var searchTerm = parameters.SearchTerm.Trim().ToLower();
				var hasRoomNumber = int.TryParse(searchTerm, out var roomNumber);

				query = query.Where(room =>
					room.Name.ToLower().Contains(searchTerm) ||
					room.Description.ToLower().Contains(searchTerm) ||
					(isAdmin && hasRoomNumber && room.RoomNumber == roomNumber));
			}


			if (!string.IsNullOrWhiteSpace(parameters.Category) &&
				parameters.Category != "All")
			{
				query = query.Where(room =>
					room.Category == parameters.Category);
			}

			if (isAdmin && !string.IsNullOrWhiteSpace(parameters.Status) && !string.Equals(parameters.Status, "All", StringComparison.OrdinalIgnoreCase))
			{
				query = query.Where(room =>
					room.Status == parameters.Status);
			}
			else			{
				// Public requests exclude rooms that have Maintenance or Blocked status
				query = query.Where(room =>
					room.Status != Statuses.Maintenance && room.Status != Statuses.Blocked);
			}

			// Format validation when date strings were provided
			if (!string.IsNullOrWhiteSpace(parameters.CheckInDate) && !parameters.ParsedCheckInDate.HasValue)
			{
				return BadRequest(new { message = "Invalid Check-in date format. Expected dd/MM/yyyy." });
			}

			if (!string.IsNullOrWhiteSpace(parameters.CheckOutDate) && !parameters.ParsedCheckOutDate.HasValue)
			{
				return BadRequest(new { message = "Invalid Check-out date format. Expected dd/MM/yyyy." });
			}

			// Date validation & filtering (Bangladesh Time BST)
			var today = DateOnly.FromDateTime(BdTimeHelper.NowBd());
			if (parameters.ParsedCheckInDate.HasValue)
			{
				if (parameters.ParsedCheckInDate.Value < today)
				{
					return BadRequest(new { message = "Check-in date cannot be in the past." });
				}

				if (parameters.ParsedCheckOutDate.HasValue && parameters.ParsedCheckOutDate.Value <= parameters.ParsedCheckInDate.Value)
				{
					return BadRequest(new { message = "Check-out date must be after check-in date." });
				}
			}
			else if (parameters.ParsedCheckOutDate.HasValue)
			{
				if (parameters.ParsedCheckOutDate.Value <= today)
				{
					return BadRequest(new { message = "Check-out date must be in the future." });
				}
			}

			// Only show rooms available for the requested dates.
			// Rooms with no bookings or non-overlapping bookings will be included.
			if (parameters.ParsedCheckInDate.HasValue || parameters.ParsedCheckOutDate.HasValue)
			{
				var checkIn = parameters.ParsedCheckInDate ?? today;
				var checkOut = parameters.ParsedCheckOutDate ?? checkIn.AddDays(1);
				if (checkOut <= checkIn)
				{
					checkOut = checkIn.AddDays(1);
				}
				var now = DateTime.UtcNow;

				query = query.Where(room =>
					!room.Bookings.Any(booking =>
						checkIn < booking.CheckOutDate &&
						checkOut > booking.CheckInDate &&
						(
							booking.Status == BookingStatus.Confirmed ||
							booking.Status == BookingStatus.CheckedIn ||
							(
								booking.Status == BookingStatus.PendingPayment &&
								booking.PaymentExpiresAt > now
							)
						)
					));
			}

			if (parameters.MinPrice.HasValue)
			{
				query = query.Where(room =>
					room.Price >= parameters.MinPrice.Value);
			}

			if (parameters.MaxPrice.HasValue)
			{
				query = query.Where(room =>
					room.Price <= parameters.MaxPrice.Value);
			}

			if (parameters.MinCapacity.HasValue)
			{
				query = query.Where(room =>
					room.Capacity >= parameters.MinCapacity.Value);
			}

			if (parameters.IsFeatured.HasValue)
			{
				query = query.Where(room =>
					room.IsFeatured == parameters.IsFeatured.Value);
			}

			var amenityIds = ParseAmenityIds(parameters.AmenityIds);

			if (amenityIds.Count > 0)
			{
				query = query.Where(room =>
					room.Amenities.Any(amenity =>
						amenityIds.Contains(amenity.Id)));
			}

			// ==========================================
			// SORTING
			// ==========================================

			var sortBy = parameters.SortBy?.Trim().ToLowerInvariant()
				?? string.Empty;

			query = sortBy switch
			{
				"price" => parameters.IsAscending
					? query.OrderBy(room => room.Price).ThenBy(room => room.Id)
					: query.OrderByDescending(room => room.Price).ThenBy(room => room.Id),

				"capacity" => parameters.IsAscending
					? query.OrderBy(room => room.Capacity).ThenBy(room => room.Id)
					: query.OrderByDescending(room => room.Capacity).ThenBy(room => room.Id),

				"rating" => parameters.IsAscending
					? query.OrderBy(room => room.AverageRating).ThenBy(room => room.Id)
					: query.OrderByDescending(room => room.AverageRating).ThenBy(room => room.Id),

				"name" => parameters.IsAscending
					? query.OrderBy(room => room.Name).ThenBy(room => room.Id)
					: query.OrderByDescending(room => room.Name).ThenBy(room => room.Id),

				_ => query.OrderBy(room => room.Id)
			};

			// ==========================================
			// PAGINATION
			// ==========================================

			var totalRecords = await query.CountAsync();

			var pageNumber = Math.Max(1, parameters.PageNumber);
			var pageSize = Math.Clamp(parameters.PageSize, 1, 100);

			// ==========================================
			// RESPONSE PROJECTION
			// ==========================================

			var rooms = isAdmin
				? await query
					.Skip((pageNumber - 1) * pageSize)
					.Take(pageSize)
					.Select(room => new RoomResponseDto
					{
						Id = room.Id,
						RoomNumber = room.RoomNumber,
						Name = room.Name,
						Category = room.Category,
						Floor = room.Floor,
						Status = room.Status,
						IsFeatured = room.IsFeatured,
						Price = (int)room.Price,
						Capacity = room.Capacity,
						BedCount = room.BedCount,
						BedType = room.BedType,
						Size = room.Size,
						Description = room.Description,
						CreatedAt = room.CreatedAt,
						UpdatedAt = room.UpdatedAt,
						AverageRating = room.AverageRating,
						TotalReviews = room.TotalReviews,

						Images = room.Images
							.Select(image => new RoomImageDto
							{
								Id = image.Id,
								ImageUrl = image.ImageUrl,
								PublicId = image.PublicId
							})
							.ToList(),

						Amenities = room.Amenities
							.Select(amenity => new AmenityDto
							{
								Id = amenity.Id,
								Name = amenity.Name
							})
							.ToList()
					})
					.ToListAsync()
				: await query
					.Skip((pageNumber - 1) * pageSize)
					.Take(pageSize)
					.Select(room => new RoomResponseDto
					{
						Id = room.Id,
						Name = room.Name,
						Category = room.Category,
						Status = room.Status,
						IsFeatured = room.IsFeatured,
						Price = (int)room.Price,
						Capacity = room.Capacity,
						BedCount = room.BedCount,
						BedType = room.BedType,
						Size = room.Size,
						Description = room.Description,
						AverageRating = room.AverageRating,
						TotalReviews = room.TotalReviews,
						Images = room.Images
							.Select(image => new RoomImageDto
							{
								Id = image.Id,
								ImageUrl = image.ImageUrl,
								PublicId = image.PublicId
							})
							.ToList(),
						Amenities = room.Amenities
							.Select(amenity => new AmenityDto
							{
								Id = amenity.Id,
								Name = amenity.Name
							})
							.ToList()
					})
					.ToListAsync();

			var summaryCounts = await GetGlobalSummaryCountsAsync(cancellationToken);

			return Ok(new
			{
				totalRooms = totalRecords,
				pageNumber,
				pageSize,
				totalPages = (int)Math.Ceiling(
					totalRecords / (double)pageSize),
				rooms,
				summaryCounts
			});
		}

		[HttpGet("{id:guid}")]
		[AllowAnonymous]
		public async Task<ActionResult<RoomResponseDto>> GetRoomById(Guid id)
		{
			var room = await _context.Rooms
				.AsNoTracking()
				.Include(r => r.Images)
				.Include(r => r.Amenities)
				.FirstOrDefaultAsync(r => r.Id == id);

			if (room is null)
			{
				return NotFound(new { message = "Room not found." });
			}
			var roomResponse = new RoomResponseDto
			{
				Id = room.Id,
				RoomNumber = room.RoomNumber,
				Name = room.Name,
				Category = room.Category,
				Floor = room.Floor,
				Status = room.Status,
				IsFeatured = room.IsFeatured,
				Price = (int)room.Price,
				Capacity = room.Capacity,
				BedCount = room.BedCount,
				BedType = room.BedType,
				Size = room.Size,
				Description = room.Description,
				CreatedAt = room.CreatedAt,
				UpdatedAt = room.UpdatedAt,
				AverageRating = room.AverageRating,
				TotalReviews = room.TotalReviews,
				Images = room.Images
					.Select(image => new RoomImageDto
					{
						Id = image.Id,
						ImageUrl = image.ImageUrl,
						PublicId = image.PublicId
					})
					.ToList(),
				Amenities = room.Amenities
					.Select(amenity => new AmenityDto
					{
						Id = amenity.Id,
						Name = amenity.Name
					})
					.ToList()
			};

			return Ok(roomResponse);
		}

		[HttpGet("{id:guid}/availability")]
		[AllowAnonymous]
		public async Task<IActionResult> CheckRoomAvailability(
			Guid id,
			[FromQuery] DateTime? checkInDate,
			[FromQuery] DateTime? checkOutDate,
			CancellationToken cancellationToken)
		{
			var room = await _context.Rooms
				.Include(r => r.Images)
				.FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

			if (room == null)
			{
				return NotFound(new { message = "Room not found." });
			}

			if (!checkInDate.HasValue || !checkOutDate.HasValue)
			{
				return BadRequest(new { message = "Both check-in and check-out dates are required." });
			}

			var checkIn = DateOnly.FromDateTime(checkInDate.Value);
			var checkOut = DateOnly.FromDateTime(checkOutDate.Value);

			if (checkOut <= checkIn)
			{
				return BadRequest(new { message = "Check-out date must be after check-in date." });
			}

			var now = DateTime.UtcNow;

			var isAvailableStatus = room.Status == Statuses.Available || (room.Status != Statuses.Maintenance && room.Status != Statuses.Blocked);

			var hasConflict = await _context.Bookings.AnyAsync(b =>
				b.RoomId == id &&
				checkIn < b.CheckOutDate &&
				checkOut > b.CheckInDate &&
				(
					b.Status == BookingStatus.Confirmed ||
					b.Status == BookingStatus.CheckedIn ||
					(b.Status == BookingStatus.PendingPayment && b.PaymentExpiresAt > now)
				), cancellationToken);

			if (isAvailableStatus && !hasConflict)
			{
				return Ok(new
				{
					isAvailable = true,
					message = "Room is available for the selected dates."
				});
			}

			// Room is not available - find 3 or 4 alternative available rooms of same category or room type
			var conflictingRoomIds = await _context.Bookings
				.Where(b =>
					checkIn < b.CheckOutDate &&
					checkOut > b.CheckInDate &&
					(
						b.Status == BookingStatus.Confirmed ||
						b.Status == BookingStatus.CheckedIn ||
						(b.Status == BookingStatus.PendingPayment && b.PaymentExpiresAt > now)
					))
				.Select(b => b.RoomId)
				.Distinct()
				.ToListAsync(cancellationToken);

			var alternativesQuery = _context.Rooms
				.Include(r => r.Images)
				.Include(r => r.Amenities)
				.Where(r => r.Id != id &&
							r.Status != Statuses.Maintenance &&
							r.Status != Statuses.Blocked &&
							!conflictingRoomIds.Contains(r.Id));

			var alternatives = await alternativesQuery
				.Where(r => r.Category == room.Category)
				.OrderByDescending(r => r.AverageRating)
				.Take(4)
				.Select(r => new RoomResponseDto
				{
					Id = r.Id,
					Name = r.Name,
					Category = r.Category,
					Status = r.Status,
					IsFeatured = r.IsFeatured,
					Price = (int)r.Price,
					Capacity = r.Capacity,
					BedCount = r.BedCount,
					BedType = r.BedType,
					Size = r.Size,
					Description = r.Description,
					AverageRating = r.AverageRating,
					TotalReviews = r.TotalReviews,
					Images = r.Images.Select(i => new RoomImageDto { Id = i.Id, ImageUrl = i.ImageUrl, PublicId = i.PublicId }).ToList(),
					Amenities = r.Amenities.Select(a => new AmenityDto { Id = a.Id, Name = a.Name }).ToList()
				})
				.ToListAsync(cancellationToken);

			if (alternatives.Count < 3)
			{
				var existingAltIds = alternatives.Select(a => a.Id).ToList();
				var more = await alternativesQuery
					.Where(r => !existingAltIds.Contains(r.Id))
					.OrderByDescending(r => r.AverageRating)
					.Take(4 - alternatives.Count)
					.Select(r => new RoomResponseDto
					{
						Id = r.Id,
						Name = r.Name,
						Category = r.Category,
						Status = r.Status,
						IsFeatured = r.IsFeatured,
						Price = (int)r.Price,
						Capacity = r.Capacity,
						BedCount = r.BedCount,
						BedType = r.BedType,
						Size = r.Size,
						Description = r.Description,
						AverageRating = r.AverageRating,
						TotalReviews = r.TotalReviews,
						Images = r.Images.Select(i => new RoomImageDto { Id = i.Id, ImageUrl = i.ImageUrl, PublicId = i.PublicId }).ToList(),
						Amenities = r.Amenities.Select(a => new AmenityDto { Id = a.Id, Name = a.Name }).ToList()
					})
					.ToListAsync(cancellationToken);

				alternatives.AddRange(more);
			}

			return Ok(new
			{
				isAvailable = false,
				message = $"'{room.Name}' is not available between {checkIn:dd MMM yyyy} and {checkOut:dd MMM yyyy}. We recommend adjusting your dates or reserving one of these delightful rooms in the same category:",
				alternativeRooms = alternatives
			});
		}

		[HttpGet("summary-counts")]
		[Authorize(Policy = "StaffAccess")]
		public async Task<ActionResult<RoomSummaryCountsDto>> GetSummaryCounts(CancellationToken cancellationToken)
		{
			var counts = await GetGlobalSummaryCountsAsync(cancellationToken);
			return Ok(counts);
		}

		[HttpPost]
		[Authorize(Policy = "AdminOnly")]
		[Consumes("multipart/form-data")]
		public async Task<ActionResult<RoomResponseDto>> CreateRoom(
			[FromForm] CreateOrUpdateRoomDto dto,
			CancellationToken cancellationToken)
		{
			if (dto.Price <= 0)
			{
				return BadRequest(new { message = "Price must be a positive whole number in BDT." });
			}

			var canonicalStatus = Statuses.AllStatuses.FirstOrDefault(s =>
				string.Equals(s, dto.Status?.Trim(), StringComparison.OrdinalIgnoreCase));
			if (canonicalStatus is null)
			{
				return BadRequest(new { message = $"Invalid room status '{dto.Status}'. Allowed: {string.Join(", ", Statuses.AllStatuses)}." });
			}

			if (await _context.Rooms.AnyAsync(r => r.RoomNumber == dto.RoomNumber, cancellationToken))
			{
				return Conflict(new { message = "Room number already exists." });
			}

			var amenityIds = dto.AmenityIds.Distinct().ToList();
			var amenities = await _context.Amenities
				.Where(a => amenityIds.Contains(a.Id))
				.ToListAsync(cancellationToken);

			if (amenities.Count != amenityIds.Count)
			{
				var foundIds = amenities.Select(a => a.Id).ToHashSet();
				var missingIds = amenityIds.Where(id => !foundIds.Contains(id)).ToList();
				return BadRequest(new { message = "Some amenities were not found.", missingAmenityIds = missingIds });
			}

			if (dto.Images.Count > MaxRoomImages)
			{
				return BadRequest(new { message = $"You can upload up to {MaxRoomImages} photos per room." });
			}

			var uploadedImages = new List<CloudinaryUploadResult>();

			try
			{
				foreach (var file in dto.Images)
				{
					if (file is null || file.Length == 0)
					{
						return BadRequest(new { message = "Please select valid image files." });
					}

					if (file.Length > MaxRoomImageSize)
					{
						return BadRequest(new { message = "Each room image must be 10 MB or smaller." });
					}

					if (!AllowedImageTypes.Contains(file.ContentType.ToLowerInvariant()))
					{
						return BadRequest(new { message = "Only JPEG, PNG, and WebP images are allowed." });
					}

					await using var stream = file.OpenReadStream();
					var uploadResult = await _cloudinaryService.UploadRoomImageAsync(
						stream,
						file.FileName,
						cancellationToken);

					uploadedImages.Add(uploadResult);
				}

				var now = DateTime.UtcNow;
				var room = new Room
				{
					Id = Guid.NewGuid(),
					RoomNumber = dto.RoomNumber,
					Name = dto.Name.Trim(),
					Category = dto.Category.Trim(),
					Floor = dto.Floor,
					Status = canonicalStatus,
					IsFeatured = dto.IsFeatured,
					Price = dto.Price,
					Capacity = dto.Capacity,
					BedCount = dto.BedCount,
					BedType = dto.BedType.Trim(),
					Size = dto.Size,
					Description = dto.Description.Trim(),
					CreatedAt = now,
					UpdatedAt = now,
					Amenities = amenities,
					Images = uploadedImages
						.Select(uploaded => new RoomImage
						{
							ImageUrl = uploaded.SecureUrl,
							PublicId = uploaded.PublicId
						})
						.ToList()
				};

				_context.Rooms.Add(room);
				await _context.SaveChangesAsync(cancellationToken);

				var response = await _context.Rooms
					.AsNoTracking()
					.Include(r => r.Images)
					.Include(r => r.Amenities)
					.Where(r => r.Id == room.Id)
					.Select(r => new RoomResponseDto
					{
						Id = r.Id,
						RoomNumber = r.RoomNumber,
						Name = r.Name,
						Category = r.Category,
						Floor = r.Floor,
						Status = r.Status,
						IsFeatured = r.IsFeatured,
						Price = (int)r.Price,
						Capacity = r.Capacity,
						BedCount = r.BedCount,
						BedType = r.BedType,
						Size = r.Size,
						Description = r.Description,
						CreatedAt = r.CreatedAt,
						UpdatedAt = r.UpdatedAt,
						AverageRating = r.AverageRating,
						TotalReviews = r.TotalReviews,
						Images = r.Images
							.Select(image => new RoomImageDto
							{
								Id = image.Id,
								ImageUrl = image.ImageUrl,
								PublicId = image.PublicId
							})
							.ToList(),
						Amenities = r.Amenities
							.Select(amenity => new AmenityDto
							{
								Id = amenity.Id,
								Name = amenity.Name
							})
							.ToList()
					})
					.FirstAsync(cancellationToken);

				await _auditService.LogAsync(
					action: "CreateRoom",
					category: "Rooms",
					entityName: "Room",
					entityId: room.Id.ToString(),
					details: $"Created room #{room.RoomNumber} ({room.Name}) in category '{room.Category}' at ৳{room.Price:N0}/night",
					newValues: new { room.RoomNumber, room.Name, room.Category, room.Price, room.Status }
				);

				return CreatedAtAction(nameof(GetRoomById), new { id = room.Id }, response);
			}
			catch
			{
				await CleanupUploadedImagesAsync(uploadedImages, cancellationToken);
				throw;
			}
		}

		private async Task CleanupUploadedImagesAsync(
			IEnumerable<CloudinaryUploadResult> uploadedImages,
			CancellationToken cancellationToken)
		{
			foreach (var uploadedImage in uploadedImages)
			{
				if (string.IsNullOrWhiteSpace(uploadedImage.PublicId))
				{
					continue;
				}

				try
				{
					await _cloudinaryService.DeleteImageAsync(uploadedImage.PublicId, cancellationToken);
				}
				catch
				{
					// Intentionally ignored to avoid masking the original failure.
				}
			}
		}

		[HttpPut("{id:guid}")]
		[Authorize(Policy = "AdminOnly")]
		[Consumes("multipart/form-data")]
		public async Task<ActionResult<RoomResponseDto>> UpdateRoom(
			Guid id,
			[FromForm] CreateOrUpdateRoomDto dto,
			CancellationToken cancellationToken)
		{
			var room = await _context.Rooms
				.Include(r => r.Amenities)
				.Include(r => r.Images)
				.FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

			if (room is null)
			{
				return NotFound(new { message = "Room not found." });
			}

			if (dto.Price <= 0)
			{
				return BadRequest(new { message = "Price must be a positive whole number in BDT." });
			}

			var canonicalStatus = Statuses.AllStatuses.FirstOrDefault(s =>
				string.Equals(s, dto.Status?.Trim(), StringComparison.OrdinalIgnoreCase));
			if (canonicalStatus is null)
			{
				return BadRequest(new { message = $"Invalid room status '{dto.Status}'. Allowed: {string.Join(", ", Statuses.AllStatuses)}." });
			}

			if (await _context.Rooms.AnyAsync(r => r.Id != id && r.RoomNumber == dto.RoomNumber, cancellationToken))
			{
				return Conflict(new { message = "Room number already exists." });
			}

			var canonicalUpdateStatus = Statuses.AllStatuses.FirstOrDefault(s =>
				string.Equals(s, dto.Status?.Trim(), StringComparison.OrdinalIgnoreCase));
			if (canonicalUpdateStatus is null)
			{
				return BadRequest(new { message = $"Invalid room status '{dto.Status}'. Allowed: {string.Join(", ", Statuses.AllStatuses)}." });
			}

			var amenityIds = dto.AmenityIds.Distinct().ToList();
			var amenities = await _context.Amenities
				.Where(a => amenityIds.Contains(a.Id))
				.ToListAsync(cancellationToken);

			if (amenities.Count != amenityIds.Count)
			{
				var foundIds = amenities.Select(a => a.Id).ToHashSet();
				var missingIds = amenityIds.Where(amenityId => !foundIds.Contains(amenityId)).ToList();
				return BadRequest(new { message = "Some amenities were not found.", missingAmenityIds = missingIds });
			}

			var retainedImageIds = dto.ExistingImageIds.Distinct().ToHashSet();
			var currentImageIds = room.Images.Select(image => image.Id).ToHashSet();
			var invalidImageIds = retainedImageIds.Where(imageId => !currentImageIds.Contains(imageId)).ToList();

			if (invalidImageIds.Count > 0)
			{
				return BadRequest(new { message = "Some room images were not found.", missingImageIds = invalidImageIds });
			}

			if (retainedImageIds.Count + dto.Images.Count > MaxRoomImages)
			{
				return BadRequest(new { message = $"A room can have at most {MaxRoomImages} photos." });
			}

			foreach (var file in dto.Images)
			{
				if (file is null || file.Length == 0)
				{
					return BadRequest(new { message = "Please select valid image files." });
				}

				if (file.Length > MaxRoomImageSize)
				{
					return BadRequest(new { message = "Each room image must be 10 MB or smaller." });
				}

				if (!AllowedImageTypes.Contains(file.ContentType.ToLowerInvariant()))
				{
					return BadRequest(new { message = "Only JPEG, PNG, and WebP images are allowed." });
				}
			}

			if (retainedImageIds.Count + dto.Images.Count > MaxRoomImages)
			{
				return BadRequest(new { message = $"A room can have at most {MaxRoomImages} photos." });
			}

			var uploadedImages = new List<CloudinaryUploadResult>();

			try
			{
				foreach (var file in dto.Images)
				{
					await using var stream = file.OpenReadStream();
					var uploadResult = await _cloudinaryService.UploadRoomImageAsync(
						stream,
						file.FileName,
						cancellationToken);

					uploadedImages.Add(uploadResult);
				}

				var imagesToRemove = room.Images
					.Where(image => !retainedImageIds.Contains(image.Id))
					.ToList();
				var removedPublicIds = imagesToRemove
					.Where(img => !string.IsNullOrWhiteSpace(img.PublicId))
					.Select(img => img.PublicId!)
					.ToList();

				foreach (var image in imagesToRemove)
				{
					_context.RoomImages.Remove(image);
				}

				foreach (var uploadedImage in uploadedImages)
				{
					room.Images.Add(new RoomImage
					{
						ImageUrl = uploadedImage.SecureUrl,
						PublicId = uploadedImage.PublicId
					});
				}

				room.RoomNumber = dto.RoomNumber;
				room.Name = dto.Name.Trim();
				room.Category = dto.Category.Trim();
				room.Floor = dto.Floor;
				room.Status = canonicalUpdateStatus;
				room.IsFeatured = dto.IsFeatured;
				room.Price = dto.Price;
				room.Capacity = dto.Capacity;
				room.BedCount = dto.BedCount;
				room.BedType = dto.BedType.Trim();
				room.Size = dto.Size;
				room.Description = dto.Description.Trim();
				room.UpdatedAt = DateTime.UtcNow;

				room.Amenities.Clear();
				foreach (var amenity in amenities)
				{
					room.Amenities.Add(amenity);
				}

				await _context.SaveChangesAsync(cancellationToken);

				// Delete replaced Cloudinary assets only AFTER DB save succeeds
				foreach (var pid in removedPublicIds)
				{
					try
					{
						await _cloudinaryService.DeleteImageAsync(pid, cancellationToken);
					}
					catch { }
				}

				var response = await _context.Rooms
					.AsNoTracking()
					.Include(r => r.Images)
					.Include(r => r.Amenities)
					.Where(r => r.Id == room.Id)
					.Select(r => new RoomResponseDto
					{
						Id = r.Id,
						RoomNumber = r.RoomNumber,
						Name = r.Name,
						Category = r.Category,
						Floor = r.Floor,
						Status = r.Status,
						IsFeatured = r.IsFeatured,
						Price = (int)r.Price,
						Capacity = r.Capacity,
						BedCount = r.BedCount,
						BedType = r.BedType,
						Size = r.Size,
						Description = r.Description,
						CreatedAt = r.CreatedAt,
						UpdatedAt = r.UpdatedAt,
						AverageRating = r.AverageRating,
						TotalReviews = r.TotalReviews,
						Images = r.Images
							.Select(image => new RoomImageDto
							{
								Id = image.Id,
								ImageUrl = image.ImageUrl,
								PublicId = image.PublicId
							})
							.ToList(),
						Amenities = r.Amenities
							.Select(amenity => new AmenityDto
							{
								Id = amenity.Id,
								Name = amenity.Name
							})
							.ToList()
					})
					.FirstAsync(cancellationToken);

				await _auditService.LogAsync(
					action: "UpdateRoom",
					category: "Rooms",
					entityName: "Room",
					entityId: room.Id.ToString(),
					details: $"Updated room #{room.RoomNumber} ({room.Name})",
					newValues: new { room.RoomNumber, room.Name, room.Category, room.Price, room.Status }
				);

				return Ok(response);
			}
			catch
			{
				await CleanupUploadedImagesAsync(uploadedImages, cancellationToken);
				throw;
			}
		}

		public class UpdateRoomStatusRequest
		{
			[Required]
			public string Status { get; set; } = string.Empty;
		}

		[HttpPatch("{id:guid}/status")]
		[HttpPut("{id:guid}/status")]
		[Authorize(Policy = "AdminOnly")]
		public async Task<ActionResult<RoomResponseDto>> UpdateRoomStatus(
			Guid id,
			[FromBody] UpdateRoomStatusRequest dto,
			CancellationToken cancellationToken)
		{
			if (string.IsNullOrWhiteSpace(dto.Status) || !Statuses.AllStatuses.Contains(dto.Status.Trim(), StringComparer.OrdinalIgnoreCase))
			{
				return BadRequest(new { message = $"Invalid room status. Allowed values are: {string.Join(", ", Statuses.AllStatuses)}" });
			}

			var room = await _context.Rooms
				.Include(r => r.Amenities)
				.Include(r => r.Images)
				.FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

			if (room is null)
			{
				return NotFound(new { message = "Room not found." });
			}

			var oldStatus = room.Status;
			room.Status = dto.Status.Trim();
			room.UpdatedAt = DateTime.UtcNow;

			await _context.SaveChangesAsync(cancellationToken);

			await _auditService.LogAsync(
				action: "UpdateRoomStatus",
				category: "Rooms",
				entityName: "Room",
				entityId: room.Id.ToString(),
				details: $"Updated room #{room.RoomNumber} status from '{oldStatus}' to '{room.Status}'",
				oldValues: new { Status = oldStatus },
				newValues: new { Status = room.Status }
			);

			await _hubContext.Clients.Group(DashboardHub.GroupName).SendAsync(
				"DashboardUpdated",
				new { type = "room_status", roomId = room.Id, roomNumber = room.RoomNumber, newStatus = room.Status },
				cancellationToken);

			return Ok(new RoomResponseDto
			{
				Id = room.Id,
				RoomNumber = room.RoomNumber,
				Name = room.Name,
				Category = room.Category,
				Floor = room.Floor,
				Status = room.Status,
				IsFeatured = room.IsFeatured,
				Price = room.Price,
				Capacity = room.Capacity,
				BedCount = room.BedCount,
				BedType = room.BedType,
				Size = room.Size,
				Description = room.Description,
				CreatedAt = room.CreatedAt,
				UpdatedAt = room.UpdatedAt,
				AverageRating = room.AverageRating,
				TotalReviews = room.TotalReviews,
				Images = room.Images
					.Select(image => new RoomImageDto
					{
						Id = image.Id,
						ImageUrl = image.ImageUrl,
						PublicId = image.PublicId
					})
					.ToList(),
				Amenities = room.Amenities
					.Select(amenity => new AmenityDto
					{
						Id = amenity.Id,
						Name = amenity.Name
					})
					.ToList()
			});
		}

		public class UpdateRoomFeaturedRequest
		{
			public bool? IsFeatured { get; set; }
		}

		[HttpPatch("{id:guid}/featured")]
		[HttpPut("{id:guid}/featured")]
		[Authorize(Policy = "AdminOnly")]
		public async Task<ActionResult<RoomResponseDto>> UpdateRoomFeatured(
			Guid id,
			[FromBody] UpdateRoomFeaturedRequest? dto,
			CancellationToken cancellationToken)
		{
			var room = await _context.Rooms
				.Include(r => r.Amenities)
				.Include(r => r.Images)
				.FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

			if (room is null)
			{
				return NotFound(new { message = "Room not found." });
			}

			var wasFeatured = room.IsFeatured;
			room.IsFeatured = dto?.IsFeatured ?? !room.IsFeatured;
			room.UpdatedAt = DateTime.UtcNow;

			await _context.SaveChangesAsync(cancellationToken);

			await _auditService.LogAsync(
				action: "UpdateRoomFeatured",
				category: "Rooms",
				entityName: "Room",
				entityId: room.Id.ToString(),
				details: $"{(room.IsFeatured ? "Added" : "Removed")} room #{room.RoomNumber} to/from featured rooms",
				oldValues: new { IsFeatured = wasFeatured },
				newValues: new { IsFeatured = room.IsFeatured }
			);

			return Ok(new RoomResponseDto
			{
				Id = room.Id,
				RoomNumber = room.RoomNumber,
				Name = room.Name,
				Category = room.Category,
				Floor = room.Floor,
				Status = room.Status,
				IsFeatured = room.IsFeatured,
				Price = room.Price,
				Capacity = room.Capacity,
				BedCount = room.BedCount,
				BedType = room.BedType,
				Size = room.Size,
				Description = room.Description,
				CreatedAt = room.CreatedAt,
				UpdatedAt = room.UpdatedAt,
				AverageRating = room.AverageRating,
				TotalReviews = room.TotalReviews,
				Images = room.Images
					.Select(image => new RoomImageDto
					{
						Id = image.Id,
						ImageUrl = image.ImageUrl,
						PublicId = image.PublicId
					})
					.ToList(),
				Amenities = room.Amenities
					.Select(amenity => new AmenityDto
					{
						Id = amenity.Id,
						Name = amenity.Name
					})
					.ToList()
			});
		}

		public class UpdateRoomPriceRequest
		{
			[Range(100, 50000)]
			public int Price { get; set; }
		}

		[HttpPatch("{id:guid}/price")]
		[HttpPut("{id:guid}/price")]
		[Authorize(Policy = "AdminOnly")]
		public async Task<ActionResult<RoomResponseDto>> UpdateRoomPrice(
			Guid id,
			[FromBody] UpdateRoomPriceRequest dto,
			CancellationToken cancellationToken)
		{
			var room = await _context.Rooms
				.Include(r => r.Amenities)
				.Include(r => r.Images)
				.FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

			if (room is null)
			{
				return NotFound(new { message = "Room not found." });
			}

			var oldPrice = room.Price;
			room.Price = dto.Price;
			room.UpdatedAt = DateTime.UtcNow;

			await _context.SaveChangesAsync(cancellationToken);

			await _auditService.LogAsync(
				action: "UpdateRoomPrice",
				category: "Rooms",
				entityName: "Room",
				entityId: room.Id.ToString(),
				details: $"Updated room #{room.RoomNumber} price from ৳{oldPrice:N0} to ৳{room.Price:N0}",
				oldValues: new { Price = oldPrice },
				newValues: new { Price = room.Price }
			);

			return Ok(new RoomResponseDto
			{
				Id = room.Id,
				RoomNumber = room.RoomNumber,
				Name = room.Name,
				Category = room.Category,
				Floor = room.Floor,
				Status = room.Status,
				IsFeatured = room.IsFeatured,
				Price = room.Price,
				Capacity = room.Capacity,
				BedCount = room.BedCount,
				BedType = room.BedType,
				Size = room.Size,
				Description = room.Description,
				CreatedAt = room.CreatedAt,
				UpdatedAt = room.UpdatedAt,
				AverageRating = room.AverageRating,
				TotalReviews = room.TotalReviews,
				Images = room.Images
					.Select(image => new RoomImageDto
					{
						Id = image.Id,
						ImageUrl = image.ImageUrl,
						PublicId = image.PublicId
					})
					.ToList(),
				Amenities = room.Amenities
					.Select(amenity => new AmenityDto
					{
						Id = amenity.Id,
						Name = amenity.Name
					})
					.ToList()
			});
		}

		[HttpDelete("{id:guid}")]
		[Authorize(Policy = "AdminOnly")]
		public async Task<IActionResult> DeleteRoom(Guid id, CancellationToken cancellationToken)
		{
			var room = await _context.Rooms
				.Include(r => r.Bookings)
				.Include(r => r.Images)
				.FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

			if (room is null)
			{
				return NotFound(new { message = "Room not found." });
			}

			if (room.Bookings.Count > 0)
			{
				return Conflict(new { message = "Room cannot be deleted because it has booking history." });
			}

			var publicIdsToDelete = room.Images
				.Where(i => !string.IsNullOrWhiteSpace(i.PublicId))
				.Select(i => i.PublicId!)
				.ToList();

			_context.Rooms.Remove(room);
			await _context.SaveChangesAsync(cancellationToken);

			foreach (var publicId in publicIdsToDelete)
			{
				try
				{
					await _cloudinaryService.DeleteImageAsync(publicId, cancellationToken);
				}
				catch { }
			}

			await _auditService.LogAsync(
				action: "DeleteRoom",
				category: "Rooms",
				entityName: "Room",
				entityId: room.Id.ToString(),
				details: $"Deleted room #{room.RoomNumber} ({room.Name})",
				oldValues: new { room.RoomNumber, room.Name, room.Category, room.Price }
			);

			return NoContent();
		}

		[HttpGet("{roomId:guid}/images")]
		[AllowAnonymous]
		public async Task<ActionResult<List<RoomImageDto>>> GetRoomImages(Guid roomId)
		{
			var roomExists = await _context.Rooms.AsNoTracking().AnyAsync(r => r.Id == roomId);
			if (!roomExists)
			{
				return NotFound(new { message = "Room not found." });
			}

			var images = await _context.RoomImages
				.AsNoTracking()
				.Where(i => i.RoomId == roomId)
				.OrderBy(i => i.Id)
				.Select(i => new RoomImageDto
				{
					Id = i.Id,
					ImageUrl = i.ImageUrl
				})
				.ToListAsync();

			return Ok(images);
		}

		[HttpPost("{roomId:guid}/images")]
		[Authorize(Policy = "AdminOnly")]
		[RequestSizeLimit(MaxRoomImageSize)]
		public async Task<ActionResult<RoomImageDto>> AddRoomImage(
			Guid roomId,
			IFormFile file,
			CancellationToken cancellationToken)
		{
			if (file is null || file.Length == 0)
			{
				return BadRequest(new { message = "Please select an image." });
			}

			if (file.Length > MaxRoomImageSize)
			{
				return BadRequest(new { message = "Room image must be 10 MB or smaller." });
			}

			if (!AllowedImageTypes.Contains(file.ContentType.ToLowerInvariant()))
			{
				return BadRequest(new { message = "Only JPEG, PNG, and WebP images are allowed." });
			}

			var room = await _context.Rooms.FirstOrDefaultAsync(r => r.Id == roomId, cancellationToken);
			if (room is null)
			{
				return NotFound(new { message = "Room not found." });
			}

			var currentImageCount = await _context.RoomImages.CountAsync(i => i.RoomId == roomId, cancellationToken);
			if (currentImageCount >= MaxRoomImages)
			{
				return BadRequest(new { message = $"A room can have at most {MaxRoomImages} photos." });
			}

			await using var stream = file.OpenReadStream();
			var uploadResult = await _cloudinaryService.UploadRoomImageAsync(stream, file.FileName, cancellationToken);

			var image = new RoomImage
			{
				ImageUrl = uploadResult.SecureUrl,
				PublicId = uploadResult.PublicId,
				RoomId = roomId
			};

			_context.RoomImages.Add(image);
			await _context.SaveChangesAsync(cancellationToken);

			await _auditService.LogAsync(
				action: "AddRoomImage",
				category: "Rooms",
				entityName: "RoomImage",
				entityId: image.Id.ToString(),
				details: $"Added image for room #{room.RoomNumber}"
			);

			return CreatedAtAction(nameof(GetRoomImages), new { roomId }, new RoomImageDto
			{
				Id = image.Id,
				ImageUrl = image.ImageUrl
			});
		}

		[HttpDelete("{roomId:guid}/images/{imageId:int}")]
		[Authorize(Policy = "AdminOnly")]
		public async Task<IActionResult> DeleteRoomImage(Guid roomId, int imageId, CancellationToken cancellationToken)
		{
			var image = await _context.RoomImages
				.FirstOrDefaultAsync(i => i.Id == imageId && i.RoomId == roomId, cancellationToken);

			if (image is null)
			{
				return NotFound(new { message = "Room image not found." });
			}

			if (!string.IsNullOrWhiteSpace(image.PublicId))
			{
				await _cloudinaryService.DeleteImageAsync(image.PublicId, cancellationToken);
			}

			_context.RoomImages.Remove(image);
			await _context.SaveChangesAsync(cancellationToken);

			await _auditService.LogAsync(
				action: "DeleteRoomImage",
				category: "Rooms",
				entityName: "RoomImage",
				entityId: image.Id.ToString(),
				details: $"Deleted image #{imageId} for room {roomId}"
			);

			return NoContent();
		}

		private List<int> ParseAmenityIds(List<int>? amenityIdsFromModel)
		{
			if (amenityIdsFromModel is { Count: > 0 })
			{
				return amenityIdsFromModel.Distinct().ToList();
			}

			if (!Request.Query.TryGetValue("amenityIds", out var rawAmenityIds))
			{
				return [];
			}

			return [.. rawAmenityIds
				.SelectMany(v => v.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
				.Select(v => (isValid: int.TryParse(v, out var parsedId), parsedId))
				.Where(x => x.isValid)
				.Select(x => x.parsedId)
				.Distinct()];
		}

		private async Task<RoomSummaryCountsDto> GetGlobalSummaryCountsAsync(CancellationToken cancellationToken)
		{
			var statusCounts = await _context.Rooms
				.GroupBy(r => r.Status)
				.Select(g => new { Status = g.Key, Count = g.Count() })
				.ToListAsync(cancellationToken);

			var countsDict = statusCounts.ToDictionary(
				x => x.Status ?? "",
				x => x.Count,
				StringComparer.OrdinalIgnoreCase);

			var total = await _context.Rooms.CountAsync(cancellationToken);
			var available = countsDict.GetValueOrDefault(Statuses.Available, 0);
			var occupied = countsDict.GetValueOrDefault(Statuses.Occupied, 0);
			var cleaning = countsDict.GetValueOrDefault(Statuses.Cleaning, 0);
			var maintenance = countsDict.GetValueOrDefault(Statuses.Maintenance, 0);
			var blocked = countsDict.GetValueOrDefault(Statuses.Blocked, 0);

			return new RoomSummaryCountsDto
			{
				Total = total,
				Available = available,
				Occupied = occupied,
				Cleaning = cleaning,
				Maintenance = maintenance,
				Blocked = blocked
			};
		}

	}
}
