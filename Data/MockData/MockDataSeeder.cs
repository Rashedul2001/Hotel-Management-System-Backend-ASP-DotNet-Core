using Bogus;
using Hotel_Management_System_Backend_dotNet.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Hotel_Management_System_Backend_dotNet.Data.MockData
{
	public static class MockDataSeeder
	{
		public static async Task SeedAllAsync(ApplicationDbContext context, UserManager<ApplicationUser>? userManager = null, RoleManager<IdentityRole>? roleManager = null)
		{
			// 1. Seed Amenities (at least 6, we seed 10)
			var amenities = await SeedAmenitiesAsync(context);

			// 2. Seed Room Types (at least 4, we seed 6)
			var roomTypes = await SeedRoomTypesAsync(context);

			// 3. Seed Rooms if less than 15 exist, ensuring they use room types and amenities
			await EnsureRoomsExistAsync(context, roomTypes, amenities);

			// 4. Seed Reviews (2 to 3 per room) if none exist, and recalculate ratings
			await SeedReviewsAsync(context);

			// 5. Seed Bookings (past, current, future per room) if none exist
			await SeedBookingsAsync(context, userManager);

			// 6. Seed Offers (linked to room or category with duration) if none exist
			await SeedOffersAsync(context);

			// 7. Seed Gallery Images if none exist
			await SeedGalleryImagesAsync(context);

			// 8. Ensure Hotel Address is configured
			await EnsureHotelAddressAsync(context);

			// 9. Seed Contact Inquiries if none exist
			await SeedContactMessagesAsync(context);

			// 10. Seed Notifications if none exist
			await SeedNotificationsAsync(context, userManager);

			// 11. Seed Departments, Designations & Staff Members if none exist
			await SeedStaffAndDepartmentsAsync(context, userManager);

			// 12. Seed Roles and Role Permissions if none exist
			await SeedRolePermissionsAsync(context, roleManager);

			// 13. Seed Housekeeping Tasks, Maintenance Orders, Room Service & Inventory
			await SeedDepartmentOperationalDataAsync(context);
		}

		public static async Task SeedRoomsAsync(ApplicationDbContext context)
		{
			await SeedAllAsync(context);
		}

		private static async Task<List<Amenity>> SeedAmenitiesAsync(ApplicationDbContext context)
		{
			var existing = await context.Amenities.ToListAsync();
			if (existing.Count >= 6)
			{
				return existing;
			}

			var defaultAmenities = new List<string>
			{
				"Free High-Speed WiFi",
				"Air Conditioning",
				"Flat-Screen Smart TV",
				"Mini Bar & Wine Cooler",
				"24/7 In-Room Dining",
				"Private Panoramic Balcony",
				"Digital In-Room Safe",
				"Fitness Center & Spa Access",
				"Artisanal Coffee & Tea Bar",
				"Unobstructed Ocean View"
			};

			foreach (var name in defaultAmenities)
			{
				if (!existing.Any(a => string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase)))
				{
					var amenity = new Amenity { Name = name };
					context.Amenities.Add(amenity);
					existing.Add(amenity);
				}
			}

			await context.SaveChangesAsync();
			return existing;
		}

		private static async Task<List<RoomType>> SeedRoomTypesAsync(ApplicationDbContext context)
		{
			var existing = await context.RoomTypes.ToListAsync();
			if (existing.Count >= 4)
			{
				return existing;
			}

			var defaultTypes = new List<RoomType>
			{
				new()
				{
					Name = "Standard",
					BasePrice = 8500,
					DefaultCapacity = 2,
					Description = "Elegantly appointed coastal room with artisanal furnishings, plush king or twin bedding, and serene courtyard views.",
					ImageUrl = "https://images.unsplash.com/photo-1590490360182-c33d57733427?auto=format&fit=crop&w=1200&q=85",
					CreatedAt = DateTime.UtcNow
				},
				new()
				{
					Name = "Deluxe",
					BasePrice = 15000,
					DefaultCapacity = 2,
					Description = "Generous floor plan featuring floor-to-ceiling sea breeze glass doors, custom Italian marble bathroom, and deep soaking tub.",
					ImageUrl = "https://images.unsplash.com/photo-1582719478250-c89cae4dc85b?auto=format&fit=crop&w=1200&q=85",
					CreatedAt = DateTime.UtcNow
				},
				new()
				{
					Name = "Suite",
					BasePrice = 28000,
					DefaultCapacity = 3,
					Description = "Opulent one-bedroom sanctuary with dedicated parlor lounge, marble wet bar, master terrace, and personal concierge service.",
					ImageUrl = "https://images.unsplash.com/photo-1566073771259-6a8506099945?auto=format&fit=crop&w=1200&q=85",
					CreatedAt = DateTime.UtcNow
				},
				new()
				{
					Name = "Family",
					BasePrice = 22000,
					DefaultCapacity = 4,
					Description = "Thoughtfully curated family residence offering multiple connected bedrooms, entertainment hub, and child safety features.",
					ImageUrl = "https://images.unsplash.com/photo-1578683010236-d716f9a3f461?auto=format&fit=crop&w=1200&q=85",
					CreatedAt = DateTime.UtcNow
				},
				new()
				{
					Name = "Executive",
					BasePrice = 32000,
					DefaultCapacity = 2,
					Description = "Designed for modern leaders: ergonomic workstation, high-speed encrypted fiber connectivity, and VIP Executive Lounge access.",
					ImageUrl = "https://images.unsplash.com/photo-1618773928121-c32242e63f39?auto=format&fit=crop&w=1200&q=85",
					CreatedAt = DateTime.UtcNow
				},
				new()
				{
					Name = "Penthouse",
					BasePrice = 48000,
					DefaultCapacity = 4,
					Description = "The crown jewel of Hotel Velora: private top-floor panoramas, wrap-around sunset deck, private plunge pool, and butler service.",
					ImageUrl = "https://images.unsplash.com/photo-1600607687920-4e2a09cf159d?auto=format&fit=crop&w=2200&q=90",
					CreatedAt = DateTime.UtcNow
				}
			};

			foreach (var type in defaultTypes)
			{
				if (!existing.Any(t => string.Equals(t.Name, type.Name, StringComparison.OrdinalIgnoreCase)))
				{
					context.RoomTypes.Add(type);
					existing.Add(type);
				}
			}

			await context.SaveChangesAsync();
			return existing;
		}

		private static async Task EnsureRoomsExistAsync(
			ApplicationDbContext context,
			List<RoomType> roomTypes,
			List<Amenity> amenities)
		{
			var currentRooms = await context.Rooms.Include(r => r.Amenities).ToListAsync();
			var categoryNames = roomTypes.Select(rt => rt.Name).ToList();

			// Ensure existing rooms have valid category from roomTypes
			bool updatedExisting = false;
			foreach (var room in currentRooms)
			{
				if (string.IsNullOrWhiteSpace(room.Category) || !categoryNames.Contains(room.Category, StringComparer.OrdinalIgnoreCase))
				{
					room.Category = categoryNames[Math.Abs(room.RoomNumber) % categoryNames.Count];
					updatedExisting = true;
				}

				if (room.Amenities.Count < 3 && amenities.Count >= 3)
				{
					var toAdd = amenities.Take(4).Where(a => !room.Amenities.Any(ra => ra.Id == a.Id));
					foreach (var a in toAdd)
					{
						room.Amenities.Add(a);
					}
					updatedExisting = true;
				}
			}

			if (updatedExisting)
			{
				await context.SaveChangesAsync();
			}

			if (currentRooms.Count >= 30)
			{
				return;
			}

			// Generate additional rooms if fewer than 30
			var bedTypes = new[] { "Single", "Double", "Queen", "King" };
			var statuses = new[] { "Available", "Occupied", "Available", "Available", "Cleaning", "Maintenance" };
			int counter = (currentRooms.Max(r => (int?)r.RoomNumber) ?? 100) + 1;
			int toGenerate = 30 - currentRooms.Count;

			var faker = new Faker<Room>()
				.RuleFor(r => r.Id, _ => Guid.NewGuid())
				.RuleFor(r => r.RoomNumber, _ => counter++)
				.RuleFor(r => r.Name, f => $"{f.Address.City()} {f.PickRandom("Suite", "Sanctuary", "Villa", "Haven")}")
				.RuleFor(r => r.Category, f => f.PickRandom(categoryNames))
				.RuleFor(r => r.Floor, f => f.Random.Int(1, 10))
				.RuleFor(r => r.Status, f => f.PickRandom(statuses))
				.RuleFor(r => r.Price, (f, r) =>
				{
					var type = roomTypes.FirstOrDefault(t => t.Name == r.Category);
					return type != null ? type.BasePrice + f.Random.Int(-1000, 3000) : f.Random.Int(8000, 35000);
				})
				.RuleFor(r => r.Capacity, (f, r) =>
				{
					var type = roomTypes.FirstOrDefault(t => t.Name == r.Category);
					return type?.DefaultCapacity ?? f.Random.Int(2, 4);
				})
				.RuleFor(r => r.BedCount, f => f.Random.Int(1, 2))
				.RuleFor(r => r.BedType, f => f.PickRandom(bedTypes))
				.RuleFor(r => r.Size, f => f.Random.Int(35, 110))
				.RuleFor(r => r.Description, f => f.Lorem.Paragraph(2))
				.RuleFor(r => r.CreatedAt, f => f.Date.Past(1).ToUniversalTime())
				.RuleFor(r => r.UpdatedAt, DateTime.UtcNow)
				.RuleFor(r => r.IsFeatured, (f, _) => f.Random.Bool(0.25f))
				.RuleFor(r => r.Images, (f, r) =>
				{
					var images = new List<RoomImage>();
					for (int i = 0; i < 3; i++)
					{
						images.Add(new RoomImage
						{
							ImageUrl = "https://images.unsplash.com/photo-1590490360182-c33d57733427?auto=format&fit=crop&w=1200&q=85",
							PublicId = $"mock_seed_{f.Random.AlphaNumeric(8)}",
							RoomId = r.Id
						});
					}
					return images;
				})
				.RuleFor(r => r.Amenities, f => f.PickRandom(amenities, f.Random.Int(4, 7)).ToList());

			var newRooms = faker.Generate(toGenerate);
			await context.Rooms.AddRangeAsync(newRooms);
			await context.SaveChangesAsync();
		}

		private static async Task SeedReviewsAsync(ApplicationDbContext context)
		{
			var rooms = await context.Rooms.Include(r => r.Reviews).ToListAsync();
			if (!rooms.Any()) return;

			var guestNames = new[]
			{
				"Sophia Vance", "Marcus Reynolds", "Elena Rostova", "Liam Henderson",
				"Clara Beauchamp", "David Sterling", "Amara Chen", "Julian Montgomery",
				"Nadia Al-Fassi", "Alexander Wright", "Chloe Dupuis", "Harrison Brooks"
			};

			var positiveComments = new[]
			{
				"An extraordinary experience from check-in to departure. The views are serene, the linen exquisite, and the tranquility unmatched.",
				"Hotel Velora exceeded every expectation. The room design is breathtaking and the in-room amenities are truly top tier.",
				"Remarkable stay. The ocean breeze from our private balcony was the highlight of our vacation. We cannot wait to return.",
				"Impeccably clean, beautifully appointed room with wonderful high ceilings. Highly recommend for romantic getaways.",
				"Quiet luxury at its finest. Room service arrived promptly and the bed felt like sleeping on a cloud."
			};

			var random = new Random();
			bool changed = false;

			foreach (var room in rooms)
			{
				if (room.Reviews.Count < 2)
				{
					int toAdd = 3 - room.Reviews.Count;
					for (int i = 0; i < toAdd; i++)
					{
						var guestName = guestNames[random.Next(guestNames.Length)];
						var rating = random.Next(4, 6);
						var comment = positiveComments[random.Next(positiveComments.Length)];
						var createdAt = DateTime.UtcNow.AddDays(-random.Next(2, 45));

						var review = new Review
						{
							RoomId = room.Id,
							UserId = Guid.NewGuid(),
							UserName = guestName,
							UserAvatar = null,
							Rating = rating,
							Comment = comment,
							CreatedAt = createdAt
						};

						room.Reviews.Add(review);
						context.Reviews.Add(review);
						changed = true;
					}
				}

				room.TotalReviews = room.Reviews.Count;
				room.AverageRating = room.Reviews.Any()
					? Math.Round(room.Reviews.Average(r => r.Rating), 1)
					: 5.0;
			}

			if (changed)
			{
				await context.SaveChangesAsync();
			}
		}

		private static async Task SeedBookingsAsync(
			ApplicationDbContext context,
			UserManager<ApplicationUser>? userManager)
		{
			var existingCount = await context.Bookings.CountAsync();
			if (existingCount >= 10)
			{
				return;
			}

			var rooms = await context.Rooms.Take(12).ToListAsync();
			if (!rooms.Any()) return;

			// Find default user (super admin or first user in AspNetUsers)
			var user = await context.Users.FirstOrDefaultAsync(u => u.Email == "rashedul@rk.com")
				?? await context.Users.FirstOrDefaultAsync();

			var userId = user?.Id ?? Guid.NewGuid().ToString();
			var guestName = user?.FullName ?? "Rashedul Karim";
			var guestEmail = user?.Email ?? "rashedul@rk.com";

			var today = DateOnly.FromDateTime(DateTime.UtcNow);
			var random = new Random();
			var bookingsToAdd = new List<Booking>();

			foreach (var room in rooms)
			{
				// 1. Past completed booking (15 to 25 days ago) - can be reviewed!
				var pastCheckIn = today.AddDays(-random.Next(18, 28));
				var pastCheckOut = pastCheckIn.AddDays(random.Next(2, 5));
				var pastNights = pastCheckOut.DayNumber - pastCheckIn.DayNumber;

				bookingsToAdd.Add(new Booking
				{
					Id = Guid.NewGuid(),
					RoomId = room.Id,
					UserId = userId,
					CheckInDate = pastCheckIn,
					CheckOutDate = pastCheckOut,
					GuestsCount = Math.Min(2, room.Capacity),
					TotalPrice = room.Price * pastNights,
					Status = BookingStatus.Completed,
					IsBookingForSomeoneElse = false,
					GuestName = guestName,
					GuestEmail = guestEmail,
					GuestPhone = "+880 1700-112233",
					SpecialRequests = "High floor preference, late arrival",
					PaymentMethod = "SSLCommerz",
					TransactionId = Guid.NewGuid().ToString("N")[..12].ToUpperInvariant(),
					PaidAt = DateTime.UtcNow.AddDays(-(today.DayNumber - pastCheckIn.DayNumber)),
					CreatedAt = DateTime.UtcNow.AddDays(-(today.DayNumber - pastCheckIn.DayNumber) - 3),
					UpdatedAt = DateTime.UtcNow.AddDays(-(today.DayNumber - pastCheckOut.DayNumber))
				});

				// 2. Current / Active stay
				var currentCheckIn = today.AddDays(-1);
				var currentCheckOut = today.AddDays(2);
				var currentNights = currentCheckOut.DayNumber - currentCheckIn.DayNumber;

				bookingsToAdd.Add(new Booking
				{
					Id = Guid.NewGuid(),
					RoomId = room.Id,
					UserId = userId,
					CheckInDate = currentCheckIn,
					CheckOutDate = currentCheckOut,
					GuestsCount = Math.Min(2, room.Capacity),
					TotalPrice = room.Price * currentNights,
					Status = BookingStatus.Confirmed,
					IsBookingForSomeoneElse = false,
					GuestName = guestName,
					GuestEmail = guestEmail,
					GuestPhone = "+880 1700-112233",
					SpecialRequests = "Quiet room, extra down pillows",
					PaymentMethod = "SSLCommerz",
					TransactionId = Guid.NewGuid().ToString("N")[..12].ToUpperInvariant(),
					PaidAt = DateTime.UtcNow.AddDays(-1),
					CreatedAt = DateTime.UtcNow.AddDays(-4),
					UpdatedAt = DateTime.UtcNow.AddDays(-1)
				});

				// 3. Future upcoming booking (in 10 to 20 days)
				var futureCheckIn = today.AddDays(random.Next(8, 20));
				var futureCheckOut = futureCheckIn.AddDays(random.Next(2, 4));
				var futureNights = futureCheckOut.DayNumber - futureCheckIn.DayNumber;

				bookingsToAdd.Add(new Booking
				{
					Id = Guid.NewGuid(),
					RoomId = room.Id,
					UserId = userId,
					CheckInDate = futureCheckIn,
					CheckOutDate = futureCheckOut,
					GuestsCount = Math.Min(2, room.Capacity),
					TotalPrice = room.Price * futureNights,
					Status = BookingStatus.Confirmed,
					IsBookingForSomeoneElse = false,
					GuestName = guestName,
					GuestEmail = guestEmail,
					GuestPhone = "+880 1700-112233",
					SpecialRequests = "Airport shuttle pickup requested",
					PaymentMethod = "SSLCommerz",
					TransactionId = Guid.NewGuid().ToString("N")[..12].ToUpperInvariant(),
					PaidAt = DateTime.UtcNow.AddDays(-1),
					CreatedAt = DateTime.UtcNow.AddDays(-1),
					UpdatedAt = DateTime.UtcNow.AddDays(-1)
				});
			}

			await context.Bookings.AddRangeAsync(bookingsToAdd);
			await context.SaveChangesAsync();
		}

		private static async Task SeedOffersAsync(ApplicationDbContext context)
		{
			var existingCount = await context.Offers.CountAsync();
			if (existingCount >= 3)
			{
				return;
			}

			var featuredRoom = await context.Rooms.FirstOrDefaultAsync(r => r.IsFeatured)
				?? await context.Rooms.FirstOrDefaultAsync();

			var now = DateTime.UtcNow;
			var defaultOffers = new List<Offer>
			{
				new()
				{
					Title = "Romantic Getaway Escape",
					Description = "Complimentary vintage champagne, candlelight beach dinner, and artisanal breakfast for Deluxe room reservations.",
					Discount = "20% OFF",
					DiscountPercentage = 20,
					Category = "Deluxe",
					RoomId = null,
					ImageUrl = "https://images.unsplash.com/photo-1582719478250-c89cae4dc85b?auto=format&fit=crop&w=1200&q=80",
					IsActive = true,
					StartDate = now,
					ValidUntil = now.AddDays(45),
					CreatedAt = now
				},
				new()
				{
					Title = "Featured Sanctuary Experience",
					Description = $"Exclusive promotional rate for {featuredRoom?.Name ?? "our premier room"}. Enjoy private butler service and late checkout.",
					Discount = "25% OFF",
					DiscountPercentage = 25,
					Category = null,
					RoomId = featuredRoom?.Id,
					ImageUrl = "https://images.unsplash.com/photo-1566073771259-6a8506099945?auto=format&fit=crop&w=1200&q=80",
					IsActive = true,
					StartDate = now,
					ValidUntil = now.AddDays(30),
					CreatedAt = now
				},
				new()
				{
					Title = "Weekend Suite Indulgence",
					Description = "Elevate your weekend in our luxury Suites with full executive lounge access and rejuvenating spa credits.",
					Discount = "15% OFF",
					DiscountPercentage = 15,
					Category = "Suite",
					RoomId = null,
					ImageUrl = "https://images.unsplash.com/photo-1578683010236-d716f9a3f461?auto=format&fit=crop&w=1200&q=80",
					IsActive = true,
					StartDate = now,
					ValidUntil = now.AddDays(60),
					CreatedAt = now
				}
			};

			await context.Offers.AddRangeAsync(defaultOffers);
			await context.SaveChangesAsync();
		}

		private static async Task SeedGalleryImagesAsync(ApplicationDbContext context)
		{
			var existingCount = await context.GalleryImages.CountAsync();
			if (existingCount >= 10)
			{
				return;
			}

			var now = DateTime.UtcNow;
			var defaultImages = new List<GalleryImage>
			{
				new()
				{
					Title = "The Presidential Suite",
					Category = "Rooms",
					Description = "A spacious retreat designed with refined details, natural textures, and panoramic views.",
					ImageUrl = "https://images.unsplash.com/photo-1611892440504-42a792e24d32?auto=format&fit=crop&w=1800&q=85",
					Featured = true,
					DisplayOrder = 1,
					CreatedAt = now.AddMinutes(-12)
				},
				new()
				{
					Title = "Velora Grand Lobby",
					Category = "Exterior",
					Description = "An elegant arrival experience surrounded by warm lighting and contemporary architecture.",
					ImageUrl = "https://images.unsplash.com/photo-1566073771259-6a8506099945?auto=format&fit=crop&w=1400&q=85",
					Featured = false,
					DisplayOrder = 2,
					CreatedAt = now.AddMinutes(-11)
				},
				new()
				{
					Title = "Deluxe King Room",
					Category = "Rooms",
					Description = "Thoughtfully designed accommodation for peaceful nights and relaxed mornings.",
					ImageUrl = "https://images.unsplash.com/photo-1631049307264-da0ec9d70304?auto=format&fit=crop&w=1400&q=85",
					Featured = false,
					DisplayOrder = 3,
					CreatedAt = now.AddMinutes(-10)
				},
				new()
				{
					Title = "Signature Dining",
					Category = "Dining",
					Description = "Seasonal cuisine and memorable evenings in an intimate dining setting.",
					ImageUrl = "https://images.unsplash.com/photo-1414235077428-338989a2e8c0?auto=format&fit=crop&w=1400&q=85",
					Featured = false,
					DisplayOrder = 4,
					CreatedAt = now.AddMinutes(-9)
				},
				new()
				{
					Title = "Infinity Pool",
					Category = "Wellness",
					Description = "A tranquil space to unwind while enjoying the atmosphere of Velora.",
					ImageUrl = "https://images.unsplash.com/photo-1572331165267-854da2b10ccc?auto=format&fit=crop&w=1400&q=85",
					Featured = false,
					DisplayOrder = 5,
					CreatedAt = now.AddMinutes(-8)
				},
				new()
				{
					Title = "Executive Suite",
					Category = "Rooms",
					Description = "A sophisticated suite combining comfort, privacy, and modern luxury.",
					ImageUrl = "https://images.unsplash.com/photo-1590490360182-c33d57733427?auto=format&fit=crop&w=1400&q=85",
					Featured = false,
					DisplayOrder = 6,
					CreatedAt = now.AddMinutes(-7)
				},
				new()
				{
					Title = "Rooftop Evening",
					Category = "Experiences",
					Description = "Golden-hour views and unforgettable moments above the city.",
					ImageUrl = "https://images.unsplash.com/photo-1518509562904-e7ef99cdcc86?auto=format&fit=crop&w=1400&q=85",
					Featured = false,
					DisplayOrder = 7,
					CreatedAt = now.AddMinutes(-6)
				},
				new()
				{
					Title = "Velora Breakfast",
					Category = "Dining",
					Description = "Start the day with fresh ingredients, crafted dishes, and exceptional coffee.",
					ImageUrl = "https://images.unsplash.com/photo-1533089860892-a7c6f0a88666?auto=format&fit=crop&w=1400&q=85",
					Featured = false,
					DisplayOrder = 8,
					CreatedAt = now.AddMinutes(-5)
				},
				new()
				{
					Title = "Spa Sanctuary",
					Category = "Wellness",
					Description = "A calm sanctuary dedicated to relaxation and restoration.",
					ImageUrl = "https://images.unsplash.com/photo-1540555700478-4be289fbecef?auto=format&fit=crop&w=1400&q=85",
					Featured = false,
					DisplayOrder = 9,
					CreatedAt = now.AddMinutes(-4)
				},
				new()
				{
					Title = "Poolside Retreat",
					Category = "Experiences",
					Description = "Slow afternoons, refreshing water, and comfortable spaces made for unwinding.",
					ImageUrl = "https://images.unsplash.com/photo-1564501049412-61c2a3083791?auto=format&fit=crop&w=1400&q=85",
					Featured = false,
					DisplayOrder = 10,
					CreatedAt = now.AddMinutes(-3)
				},
				new()
				{
					Title = "Velora Exterior",
					Category = "Exterior",
					Description = "Contemporary architecture meets timeless hospitality.",
					ImageUrl = "https://images.unsplash.com/photo-1601918774946-25832a4be0d6?auto=format&fit=crop&w=1400&q=85",
					Featured = false,
					DisplayOrder = 11,
					CreatedAt = now.AddMinutes(-2)
				},
				new()
				{
					Title = "Evening Lounge",
					Category = "Experiences",
					Description = "An inviting setting for conversations, cocktails, and relaxed evenings.",
					ImageUrl = "https://images.unsplash.com/photo-1596394516093-501ba68a0ba6?auto=format&fit=crop&w=1400&q=85",
					Featured = false,
					DisplayOrder = 12,
					CreatedAt = now.AddMinutes(-1)
				}
			};

			foreach (var item in defaultImages)
			{
				if (!await context.GalleryImages.AnyAsync(g => g.Title == item.Title))
				{
					context.GalleryImages.Add(item);
				}
			}

			await context.SaveChangesAsync();
		}

		private static async Task EnsureHotelAddressAsync(ApplicationDbContext context)
		{
			const string desiredAddress = "Sobujbag, Savar Bus Stand, Savar, Dhaka, Bangladesh";
			var addressSetting = await context.SystemSettings.FirstOrDefaultAsync(s => s.Key == "Hotel_Address");
			if (addressSetting is null)
			{
				context.SystemSettings.Add(new SystemSetting
				{
					Key = "Hotel_Address",
					Value = desiredAddress,
					UpdatedAt = DateTime.UtcNow
				});
				await context.SaveChangesAsync();
			}
			else if (string.IsNullOrWhiteSpace(addressSetting.Value) || addressSetting.Value.Contains("Marine Drive") || addressSetting.Value.Contains("Coastal"))
			{
				addressSetting.Value = desiredAddress;
				addressSetting.UpdatedAt = DateTime.UtcNow;
				await context.SaveChangesAsync();
			}
		}

		private static async Task SeedContactMessagesAsync(ApplicationDbContext context)
		{
			if (await context.ContactMessages.AnyAsync())
			{
				return;
			}

			var now = DateTime.UtcNow;
			var sampleContacts = new List<ContactMessage>
			{
				new()
				{
					FullName = "Tahmid Rahman",
					Email = "tahmid@example.com",
					Phone = "+880 1711-223344",
					Subject = "Airport Shuttle & Early Check-In Inquiry",
					Message = "Hello, my flight arrives at Hazrat Shahjalal International at 8:00 AM. Can we arrange an airport pickup to Hotel Velora and early check-in for room 204?",
					InquiryType = "reservation",
					Status = ContactStatus.Pending,
					CreatedAt = now.AddMinutes(-35)
				},
				new()
				{
					FullName = "Eleanor Vance",
					Email = "eleanor.vance@example.com",
					Phone = "+880 1822-334455",
					Subject = "Private Rooftop Gala Booking",
					Message = "We are planning an intimate corporate celebration for 25 executives next month. Please share menu options and audio-visual capabilities.",
					InquiryType = "events",
					Status = ContactStatus.Replied,
					ReplyMessage = "Dear Eleanor, thank you for considering Hotel Velora. Our rooftop terrace can comfortably accommodate up to 40 guests. Our banquet coordinator has emailed you our premium tasting menus.",
					RepliedBy = "Velora Concierge",
					RepliedAt = now.AddHours(-2),
					CreatedAt = now.AddHours(-5)
				}
			};

			await context.ContactMessages.AddRangeAsync(sampleContacts);
			await context.SaveChangesAsync();
		}

		private static async Task SeedNotificationsAsync(ApplicationDbContext context, UserManager<ApplicationUser>? userManager)
		{
			if (await context.Notifications.AnyAsync())
			{
				return;
			}

			var now = DateTime.UtcNow;
			string? guestUserId = null;
			if (userManager != null)
			{
				var rashedul = await userManager.FindByEmailAsync("rashedul@rk.com");
				guestUserId = rashedul?.Id;
			}

			var sampleNotifications = new List<Notification>
			{
				new()
				{
					TargetRole = "Staff",
					Title = "New Guest Inquiry: Airport Shuttle & Early Check-In",
					Message = "Tahmid Rahman (tahmid@example.com) submitted a reservation inquiry.",
					Type = "contact",
					Link = "/pms/contact-messages",
					IsRead = false,
					CreatedAt = now.AddMinutes(-35)
				},
				new()
				{
					TargetRole = "Staff",
					Title = "New Booking Confirmed",
					Message = "Room 304 booked by Sarah Jenkins for 3 nights. Paid via SSLCommerz.",
					Type = "booking",
					Link = "/pms/reservations",
					IsRead = false,
					CreatedAt = now.AddHours(-1)
				},
				new()
				{
					TargetRole = "Staff",
					Title = "AC Maintenance Scheduled",
					Message = "Scheduled inspection for 4th Floor suites this Friday at 10:00 AM.",
					Type = "warning",
					Link = "/pms/housekeeping",
					IsRead = true,
					CreatedAt = now.AddHours(-4)
				},
				new()
				{
					TargetRole = "Staff",
					Title = "System Health Check Passed",
					Message = "Database backup and Cloudinary media synchronization completed with 0 errors.",
					Type = "system",
					Link = "/pms/settings",
					IsRead = true,
					CreatedAt = now.AddHours(-12)
				},
				new()
				{
					UserId = guestUserId,
					TargetRole = "Guest",
					Title = "Welcome to Hotel Velora",
					Message = "Thank you for choosing Hotel Velora. Browse our curated room suites and exclusive offers for your stay in Savar, Dhaka.",
					Type = "system",
					Link = "/rooms",
					IsRead = false,
					CreatedAt = now.AddHours(-16)
				}
			};

			await context.Notifications.AddRangeAsync(sampleNotifications);
			await context.SaveChangesAsync();
		}

		private static async Task SeedStaffAndDepartmentsAsync(ApplicationDbContext context, UserManager<ApplicationUser>? userManager)
		{
			if (await context.Departments.AnyAsync())
			{
				return;
			}

			// 1. Departments
			var departments = new List<Department>
			{
				new()
				{
					Name = "Front Desk",
					Code = "FD",
					Description = "Guest reception, check-in/out, concierge, and room allocations.",
					HeadOfDepartment = "Eleanor Vance",
					Email = "frontdesk@velora.com",
					Phone = "+880 1711-000101",
					Location = "Ground Floor, Lobby West",
					Budget = 850000m,
					IsActive = true
				},
				new()
				{
					Name = "Housekeeping",
					Code = "HK",
					Description = "Guest room turnover, deep cleaning, laundry, and linen inventory.",
					HeadOfDepartment = "Martha Stewart",
					Email = "housekeeping@velora.com",
					Phone = "+880 1711-000102",
					Location = "Ground Floor Service Wing",
					Budget = 1200000m,
					IsActive = true
				},
				new()
				{
					Name = "Maintenance & Engineering",
					Code = "MNT",
					Description = "HVAC, plumbing, electrical, and physical facility repairs.",
					HeadOfDepartment = "Tariqul Islam",
					Email = "maintenance@velora.com",
					Phone = "+880 1711-000103",
					Location = "Basement B1 Technical Suite",
					Budget = 950000m,
					IsActive = true
				},
				new()
				{
					Name = "Food & Beverage",
					Code = "FB",
					Description = "The Velora Bistro, room service dining, and artisanal cafe.",
					HeadOfDepartment = "Anton Rossi",
					Email = "dining@velora.com",
					Phone = "+880 1711-000104",
					Location = "Level 1 Restaurant & Kitchen",
					Budget = 1500000m,
					IsActive = true
				},
				new()
				{
					Name = "Finance & Accounting",
					Code = "FIN",
					Description = "Hotel financial ledger, cashier auditing, payroll, and invoices.",
					HeadOfDepartment = "Farhana Yasmin",
					Email = "finance@velora.com",
					Phone = "+880 1711-000105",
					Location = "Level 3 Admin Wing, Suite 302",
					Budget = 600000m,
					IsActive = true
				},
				new()
				{
					Name = "Human Resources",
					Code = "HR",
					Description = "Staff recruitment, onboarding, training, and employee relations.",
					HeadOfDepartment = "Kamal Uddin",
					Email = "hr@velora.com",
					Phone = "+880 1711-000106",
					Location = "Level 3 Admin Wing, Suite 305",
					Budget = 450000m,
					IsActive = true
				},
				new()
				{
					Name = "Administration & IT",
					Code = "ADM",
					Description = "PMS systems, network infrastructure, cybersecurity, and hardware.",
					HeadOfDepartment = "Sabbir Ahmed",
					Email = "it@velora.com",
					Phone = "+880 1711-000107",
					Location = "Level 3 Server Room & IT Office",
					Budget = 750000m,
					IsActive = true
				},
				new()
				{
					Name = "Executive Management",
					Code = "MGT",
					Description = "General hotel operations leadership, strategy, and guest satisfaction.",
					HeadOfDepartment = "MD Rashedul Hasan",
					Email = "gm@velora.com",
					Phone = "+880 1711-000108",
					Location = "Level 4 Penthouse Executive Suite",
					Budget = 2500000m,
					IsActive = true
				}
			};

			await context.Departments.AddRangeAsync(departments);
			await context.SaveChangesAsync();

			var deptFd = departments.First(d => d.Code == "FD");
			var deptHk = departments.First(d => d.Code == "HK");
			var deptMnt = departments.First(d => d.Code == "MNT");
			var deptFb = departments.First(d => d.Code == "FB");
			var deptFin = departments.First(d => d.Code == "FIN");
			var deptHr = departments.First(d => d.Code == "HR");
			var deptAdm = departments.First(d => d.Code == "ADM");
			var deptMgt = departments.First(d => d.Code == "MGT");

			// 2. Designations
			var designations = new List<Designation>
			{
				new() { Title = "Front Desk Manager", DepartmentId = deptFd.Id, Level = "Executive", BaseSalary = 65000m, Description = "Oversees daily check-in operations and guest service." },
				new() { Title = "Senior Receptionist", DepartmentId = deptFd.Id, Level = "Senior", BaseSalary = 42000m, Description = "Handles arrivals, reservations, and billing." },
				new() { Title = "Night Auditor", DepartmentId = deptFd.Id, Level = "Mid-Level", BaseSalary = 40000m, Description = "Balances daily accounts and manages overnight desk." },
				new() { Title = "Executive Housekeeper", DepartmentId = deptHk.Id, Level = "Management", BaseSalary = 58000m, Description = "Manages housekeeping supervisors, linens, and room readiness." },
				new() { Title = "Floor Supervisor", DepartmentId = deptHk.Id, Level = "Senior", BaseSalary = 38000m, Description = "Inspects cleaned suites and manages floor assignments." },
				new() { Title = "Room Attendant", DepartmentId = deptHk.Id, Level = "Entry", BaseSalary = 28000m, Description = "Executes room cleaning, turns, and amenity restocking." },
				new() { Title = "Chief Maintenance Engineer", DepartmentId = deptMnt.Id, Level = "Management", BaseSalary = 70000m, Description = "Maintains all hotel facilities, generators, and HVAC systems." },
				new() { Title = "HVAC & Electrical Technician", DepartmentId = deptMnt.Id, Level = "Senior", BaseSalary = 45000m, Description = "Servicing air conditioners, power, and lighting." },
				new() { Title = "Executive Chef", DepartmentId = deptFb.Id, Level = "Management", BaseSalary = 80000m, Description = "Leads culinary team and creates banquet & dining menus." },
				new() { Title = "F&B Operations Supervisor", DepartmentId = deptFb.Id, Level = "Senior", BaseSalary = 42000m, Description = "Supervises restaurant seating, buffet, and room dining orders." },
				new() { Title = "Financial Controller", DepartmentId = deptFin.Id, Level = "Executive", BaseSalary = 85000m, Description = "Manages hotel cash flows, vendor disbursements, and P&L." },
				new() { Title = "Staff Accountant", DepartmentId = deptFin.Id, Level = "Mid-Level", BaseSalary = 48000m, Description = "Daily cashier reconciliation, folios, and banking." },
				new() { Title = "HR Manager", DepartmentId = deptHr.Id, Level = "Management", BaseSalary = 62000m, Description = "Employee hiring, payroll verification, and disputes." },
				new() { Title = "IT Systems Specialist", DepartmentId = deptAdm.Id, Level = "Senior", BaseSalary = 58000m, Description = "Maintains PMS software, guest WiFi, and server uptime." },
				new() { Title = "General Manager", DepartmentId = deptMgt.Id, Level = "Executive", BaseSalary = 140000m, Description = "Directs hotel business strategy and guest experience." }
			};

			await context.Designations.AddRangeAsync(designations);
			await context.SaveChangesAsync();

			// 3. Staff Members
			var adminUser = await context.Users.FirstOrDefaultAsync(u => u.Email == "admin@velora.com" || u.Email == "rashedul.cse@gmail.com");

			var staffMembers = new List<StaffMember>
			{
				new()
				{
					StaffCode = "STF-1001",
					FirstName = "Eleanor",
					LastName = "Vance",
					Email = "eleanor.vance@velora.com",
					Phone = "+880 1711-200101",
					DepartmentId = deptFd.Id,
					DesignationId = designations.First(d => d.Title == "Front Desk Manager").Id,
					EmploymentType = "Full-time",
					Status = "Active",
					Shift = "Morning (07:00 - 15:30)",
					Salary = 65000m,
					HireDate = DateTime.UtcNow.AddMonths(-18),
					EmergencyContact = "Arthur Vance (Brother)",
					EmergencyPhone = "+880 1711-200102",
					Address = "House 14, Road 5, Block B, Savar, Dhaka"
				},
				new()
				{
					StaffCode = "STF-1002",
					FirstName = "Liam",
					LastName = "Chowdhury",
					Email = "liam.c@velora.com",
					Phone = "+880 1822-300102",
					DepartmentId = deptFd.Id,
					DesignationId = designations.First(d => d.Title == "Senior Receptionist").Id,
					EmploymentType = "Full-time",
					Status = "Active",
					Shift = "Evening (15:00 - 23:30)",
					Salary = 42000m,
					HireDate = DateTime.UtcNow.AddMonths(-10),
					EmergencyContact = "Nasrin Chowdhury (Spouse)",
					EmergencyPhone = "+880 1822-300103",
					Address = "Flat 4A, Bank Colony, Savar, Dhaka"
				},
				new()
				{
					StaffCode = "STF-1003",
					FirstName = "Tanvir",
					LastName = "Ahmed",
					Email = "tanvir.night@velora.com",
					Phone = "+880 1933-400103",
					DepartmentId = deptFd.Id,
					DesignationId = designations.First(d => d.Title == "Night Auditor").Id,
					EmploymentType = "Full-time",
					Status = "Active",
					Shift = "Night (23:00 - 07:30)",
					Salary = 40000m,
					HireDate = DateTime.UtcNow.AddMonths(-6),
					EmergencyContact = "Rafiq Ahmed (Father)",
					EmergencyPhone = "+880 1933-400104",
					Address = "Sobujbag, Near Bus Stand, Savar, Dhaka"
				},
				new()
				{
					StaffCode = "STF-1004",
					FirstName = "Martha",
					LastName = "Stewart",
					Email = "martha.s@velora.com",
					Phone = "+880 1744-500104",
					DepartmentId = deptHk.Id,
					DesignationId = designations.First(d => d.Title == "Executive Housekeeper").Id,
					EmploymentType = "Full-time",
					Status = "Active",
					Shift = "Morning (07:00 - 15:30)",
					Salary = 58000m,
					HireDate = DateTime.UtcNow.AddMonths(-24),
					EmergencyContact = "George Stewart (Husband)",
					EmergencyPhone = "+880 1744-500105",
					Address = "Plot 8, Jahangirnagar University Road, Savar"
				},
				new()
				{
					StaffCode = "STF-1005",
					FirstName = "Rina",
					LastName = "Akter",
					Email = "rina.akter@velora.com",
					Phone = "+880 1755-600105",
					DepartmentId = deptHk.Id,
					DesignationId = designations.First(d => d.Title == "Floor Supervisor").Id,
					EmploymentType = "Full-time",
					Status = "Active",
					Shift = "Morning (07:00 - 15:30)",
					Salary = 38000m,
					HireDate = DateTime.UtcNow.AddMonths(-14),
					EmergencyContact = "Kabir Hossain (Brother)",
					EmergencyPhone = "+880 1755-600106",
					Address = "Genda, Savar, Dhaka"
				},
				new()
				{
					StaffCode = "STF-1006",
					FirstName = "Fatema",
					LastName = "Begum",
					Email = "fatema.hk@velora.com",
					Phone = "+880 1666-700106",
					DepartmentId = deptHk.Id,
					DesignationId = designations.First(d => d.Title == "Room Attendant").Id,
					EmploymentType = "Full-time",
					Status = "On Leave",
					Shift = "Morning (07:00 - 15:30)",
					Salary = 28000m,
					HireDate = DateTime.UtcNow.AddMonths(-8),
					EmergencyContact = "Abdul Jalil (Father)",
					EmergencyPhone = "+880 1666-700107",
					Address = "Thana Road, Savar, Dhaka"
				},
				new()
				{
					StaffCode = "STF-1007",
					FirstName = "Tariqul",
					LastName = "Islam",
					Email = "tariqul.mnt@velora.com",
					Phone = "+880 1777-800107",
					DepartmentId = deptMnt.Id,
					DesignationId = designations.First(d => d.Title == "Chief Maintenance Engineer").Id,
					EmploymentType = "Full-time",
					Status = "Active",
					Shift = "General (09:00 - 18:00)",
					Salary = 70000m,
					HireDate = DateTime.UtcNow.AddMonths(-20),
					EmergencyContact = "Sabina Islam (Wife)",
					EmergencyPhone = "+880 1777-800108",
					Address = "Savar Bazar, Savar, Dhaka"
				},
				new()
				{
					StaffCode = "STF-1008",
					FirstName = "Zubair",
					LastName = "Hasan",
					Email = "zubair.tech@velora.com",
					Phone = "+880 1888-900108",
					DepartmentId = deptMnt.Id,
					DesignationId = designations.First(d => d.Title == "HVAC & Electrical Technician").Id,
					EmploymentType = "Full-time",
					Status = "Active",
					Shift = "Evening (15:00 - 23:30)",
					Salary = 45000m,
					HireDate = DateTime.UtcNow.AddMonths(-11),
					EmergencyContact = "Hasan Ali (Father)",
					EmergencyPhone = "+880 1888-900109",
					Address = "Radio Colony, Savar, Dhaka"
				},
				new()
				{
					StaffCode = "STF-1009",
					FirstName = "Chef Anton",
					LastName = "Rossi",
					Email = "chef.anton@velora.com",
					Phone = "+880 1799-000109",
					DepartmentId = deptFb.Id,
					DesignationId = designations.First(d => d.Title == "Executive Chef").Id,
					EmploymentType = "Full-time",
					Status = "Active",
					Shift = "General (09:00 - 18:00)",
					Salary = 80000m,
					HireDate = DateTime.UtcNow.AddMonths(-16),
					EmergencyContact = "Elena Rossi (Sister)",
					EmergencyPhone = "+880 1799-000110",
					Address = "Apartment 6B, Central Tower, Savar, Dhaka"
				},
				new()
				{
					StaffCode = "STF-1010",
					FirstName = "Farhana",
					LastName = "Yasmin",
					Email = "farhana.fin@velora.com",
					Phone = "+880 1711-999201",
					DepartmentId = deptFin.Id,
					DesignationId = designations.First(d => d.Title == "Financial Controller").Id,
					EmploymentType = "Full-time",
					Status = "Active",
					Shift = "General (09:00 - 18:00)",
					Salary = 85000m,
					HireDate = DateTime.UtcNow.AddMonths(-22),
					EmergencyContact = "Mahmudur Rahman (Spouse)",
					EmergencyPhone = "+880 1711-999202",
					Address = "House 22, Sector 3, Uttara, Dhaka"
				},
				new()
				{
					StaffCode = "STF-1011",
					FirstName = "Kamal",
					LastName = "Uddin",
					Email = "kamal.hr@velora.com",
					Phone = "+880 1811-888301",
					DepartmentId = deptHr.Id,
					DesignationId = designations.First(d => d.Title == "HR Manager").Id,
					EmploymentType = "Full-time",
					Status = "Active",
					Shift = "General (09:00 - 18:00)",
					Salary = 62000m,
					HireDate = DateTime.UtcNow.AddMonths(-15),
					EmergencyContact = "Shahnaz Kamal (Wife)",
					EmergencyPhone = "+880 1811-888302",
					Address = "Mirpur DOHS, Dhaka"
				},
				new()
				{
					StaffCode = "STF-1012",
					FirstName = "Sabbir",
					LastName = "Ahmed",
					Email = "sabbir.it@velora.com",
					Phone = "+880 1911-777401",
					DepartmentId = deptAdm.Id,
					DesignationId = designations.First(d => d.Title == "IT Systems Specialist").Id,
					EmploymentType = "Full-time",
					Status = "Probation",
					Shift = "General (09:00 - 18:00)",
					Salary = 58000m,
					HireDate = DateTime.UtcNow.AddMonths(-2),
					EmergencyContact = "Nazmul Ahmed (Brother)",
					EmergencyPhone = "+880 1911-777402",
					Address = "Kallyanpur, Dhaka"
				},
				new()
				{
					StaffCode = "STF-1013",
					FirstName = "Rashedul",
					LastName = "Hasan",
					Email = "rashedul.cse@gmail.com",
					Phone = "+880 1700-111222",
					DepartmentId = deptMgt.Id,
					DesignationId = designations.First(d => d.Title == "General Manager").Id,
					EmploymentType = "Full-time",
					Status = "Active",
					Shift = "General (09:00 - 18:00)",
					Salary = 140000m,
					HireDate = DateTime.UtcNow.AddMonths(-30),
					UserId = adminUser?.Id,
					EmergencyContact = "Family Contact",
					EmergencyPhone = "+880 1700-111333",
					Address = "Savar, Dhaka, Bangladesh"
				}
			};

			await context.StaffMembers.AddRangeAsync(staffMembers);

			// Link admin user to MGT department
			if (adminUser != null)
			{
				adminUser.DepartmentId = deptMgt.Id;
			}

			await context.SaveChangesAsync();
		}

		private static async Task SeedRolePermissionsAsync(ApplicationDbContext context, RoleManager<IdentityRole>? roleManager)
		{
			// 1. Ensure custom hotel roles exist
			if (roleManager != null)
			{
				string[] additionalRoles = ["FrontDeskManager", "HousekeepingLead", "Accountant"];
				foreach (var r in additionalRoles)
				{
					if (!await roleManager.RoleExistsAsync(r))
					{
						await roleManager.CreateAsync(new IdentityRole(r));
					}
				}
			}

			if (await context.RolePermissions.AnyAsync())
			{
				return;
			}

			// 2. Default permissions for Admin
			var adminPermissions = new List<string>
			{
				"dashboard.view", "calendar.view", "notifications.view",
				"reservations.view", "reservations.create", "reservations.update", "reservations.cancel", "reservations.checkin", "reservations.checkout",
				"frontdesk.view", "frontdesk.arrivals", "frontdesk.departures", "frontdesk.cashier",
				"guests.view", "guests.create", "guests.update", "guests.feedback",
				"rooms.view", "rooms.create", "rooms.update", "rooms.delete", "rooms.assign",
				"billing.view", "billing.folio", "billing.payment", "billing.refund",
				"nightaudit.view", "nightaudit.run",
				"housekeeping.view", "housekeeping.task.create", "housekeeping.task.assign", "housekeeping.task.complete",
				"maintenance.view", "maintenance.request.create", "maintenance.workorder.manage",
				"roomservice.view", "roomservice.order.create", "roomservice.order.update",
				"inventory.view", "inventory.stock.manage", "inventory.purchase.create",
				"facilities.view", "facilities.service.request",
				"finance.view", "finance.transaction.create", "finance.transaction.approve", "finance.expense.manage", "finance.report.view",
				"revenue.view", "revenue.analytics",
				"reports.view", "reports.custom",
				"staff.view", "staff.manage",
				"users.view", "users.create", "users.update", "roles.view", "permissions.assign",
				"settings.view", "settings.update", "auditlogs.view"
			};

			var staffPermissions = new List<string>
			{
				"dashboard.view", "calendar.view", "notifications.view",
				"reservations.view", "reservations.create", "reservations.checkin", "reservations.checkout",
				"frontdesk.view", "frontdesk.arrivals", "frontdesk.departures",
				"guests.view", "rooms.view",
				"housekeeping.view", "housekeeping.task.complete",
				"maintenance.view", "maintenance.request.create",
				"roomservice.view", "facilities.view"
			};

			var frontDeskPermissions = new List<string>
			{
				"dashboard.view", "calendar.view", "notifications.view",
				"reservations.view", "reservations.create", "reservations.update", "reservations.cancel", "reservations.checkin", "reservations.checkout",
				"frontdesk.view", "frontdesk.arrivals", "frontdesk.departures", "frontdesk.cashier",
				"guests.view", "guests.create", "guests.update",
				"rooms.view", "rooms.assign",
				"billing.view", "billing.folio", "billing.payment",
				"nightaudit.view"
			};

			var housekeepingPermissions = new List<string>
			{
				"dashboard.view", "calendar.view", "notifications.view",
				"rooms.view",
				"housekeeping.view", "housekeeping.task.create", "housekeeping.task.assign", "housekeeping.task.complete",
				"maintenance.request.create"
			};

			var accountantPermissions = new List<string>
			{
				"dashboard.view", "notifications.view",
				"frontdesk.cashier",
				"billing.view", "billing.folio", "billing.payment", "billing.refund",
				"nightaudit.view", "nightaudit.run",
				"finance.view", "finance.transaction.create", "finance.transaction.approve", "finance.expense.manage", "finance.report.view",
				"revenue.view", "revenue.analytics",
				"reports.view", "reports.custom"
			};

			var rolePermissionsToSeed = new List<RolePermission>();

			void AddPerms(string roleName, List<string> perms)
			{
				foreach (var p in perms)
				{
					rolePermissionsToSeed.Add(new RolePermission
					{
						RoleName = roleName,
						RoleId = roleName,
						PermissionKey = p,
						CreatedAt = DateTime.UtcNow
					});
				}
			}

			AddPerms("Admin", adminPermissions);
			AddPerms("Staff", staffPermissions);
			AddPerms("FrontDeskManager", frontDeskPermissions);
			AddPerms("HousekeepingLead", housekeepingPermissions);
			AddPerms("Accountant", accountantPermissions);

			await context.RolePermissions.AddRangeAsync(rolePermissionsToSeed);
			await context.SaveChangesAsync();
		}

		private static async Task SeedDepartmentOperationalDataAsync(ApplicationDbContext context)
		{
			var rooms = await context.Rooms.ToListAsync();
			if (rooms.Count == 0) return;

			// 1. Housekeeping Tasks
			if (!await context.HousekeepingTasks.AnyAsync())
			{
				var room104 = rooms.FirstOrDefault(r => r.RoomNumber == 104) ?? rooms[0];
				var room114 = rooms.FirstOrDefault(r => r.RoomNumber == 114) ?? rooms[Math.Min(1, rooms.Count - 1)];
				var room102 = rooms.FirstOrDefault(r => r.RoomNumber == 102) ?? rooms[0];
				var room106 = rooms.FirstOrDefault(r => r.RoomNumber == 106) ?? rooms[0];

				var tasks = new List<HousekeepingTask>
				{
					new()
					{
						RoomId = room104.Id,
						RoomNumber = room104.RoomNumber,
						RoomCategory = room104.Category,
						Priority = "Urgent",
						Status = "Pending",
						AssignedAttendant = "Fatema Begum",
						DueTime = "14:30 (Today)",
						IsOverdue = false,
						CreatedAt = DateTime.UtcNow.AddHours(-2)
					},
					new()
					{
						RoomId = room114.Id,
						RoomNumber = room114.RoomNumber,
						RoomCategory = room114.Category,
						Priority = "Normal",
						Status = "InProgress",
						AssignedAttendant = "Rina Akter",
						DueTime = "15:00 (Today)",
						IsOverdue = false,
						CreatedAt = DateTime.UtcNow.AddHours(-1)
					},
					new()
					{
						RoomId = room102.Id,
						RoomNumber = room102.RoomNumber,
						RoomCategory = room102.Category,
						Priority = "High",
						Status = "Inspection",
						AssignedAttendant = "Martha Stewart",
						DueTime = "13:45 (Today)",
						IsOverdue = false,
						CreatedAt = DateTime.UtcNow.AddHours(-3)
					},
					new()
					{
						RoomId = room106.Id,
						RoomNumber = room106.RoomNumber,
						RoomCategory = room106.Category,
						Priority = "Normal",
						Status = "Clean",
						AssignedAttendant = "Fatema Begum",
						DueTime = "12:00",
						IsOverdue = false,
						CreatedAt = DateTime.UtcNow.AddHours(-6),
						CompletedAt = DateTime.UtcNow.AddHours(-2)
					}
				};

				await context.HousekeepingTasks.AddRangeAsync(tasks);
			}

			// 2. Maintenance Work Orders
			if (!await context.MaintenanceWorkOrders.AnyAsync())
			{
				var room107 = rooms.FirstOrDefault(r => r.RoomNumber == 107);
				var room115 = rooms.FirstOrDefault(r => r.RoomNumber == 115);

				var workOrders = new List<MaintenanceWorkOrder>
				{
					new()
					{
						Title = "HVAC Thermostat Not Cooling",
						Location = room107 != null ? $"Room {room107.RoomNumber}" : "Room 107",
						RoomId = room107?.Id,
						Severity = "High",
						Status = "InProgress",
						AssignedTechnician = "Zubair Hasan",
						Description = "Guest reported temperature stuck at 26C. Sensor replacement in progress.",
						ReportedAt = DateTime.UtcNow.AddHours(-4)
					},
					new()
					{
						Title = "Master Bath Pressure Valve Leaking",
						Location = room115 != null ? $"Room {room115.RoomNumber}" : "Room 115",
						RoomId = room115?.Id,
						Severity = "Critical",
						Status = "PendingParts",
						AssignedTechnician = "Kamal Uddin",
						Description = "Main supply shut off. High pressure brass valve ordered from central inventory.",
						ReportedAt = DateTime.UtcNow.AddHours(-8)
					},
					new()
					{
						Title = "Replace Emergency Exit Corridor Lamp",
						Location = "2nd Floor Corridor East",
						Severity = "Low",
						Status = "Open",
						AssignedTechnician = "Zubair Hasan",
						Description = "LED emergency lamp flickering periodically.",
						ReportedAt = DateTime.UtcNow.AddDays(-1)
					},
					new()
					{
						Title = "Automatic Faucet Sensor Recalibration",
						Location = "Main Lobby Restroom",
						Severity = "Medium",
						Status = "Resolved",
						AssignedTechnician = "Kamal Uddin",
						Description = "Recalibrated proximity threshold. Operational verified.",
						ReportedAt = DateTime.UtcNow.AddDays(-1),
						ResolvedAt = DateTime.UtcNow.AddHours(-5)
					}
				};

				await context.MaintenanceWorkOrders.AddRangeAsync(workOrders);
			}

			// 3. Room Service & Dining Orders
			if (!await context.FoodItems.AnyAsync())
			{
				var foodItems = new List<FoodItem>
				{
					new()
					{
						Name = "Continental Sunrise Breakfast",
						Description = "Freshly baked croissants, seasonal fruits, organic eggs your way, artisan butter, preserves, and freshly squeezed orange juice.",
						Category = "Breakfast",
						Price = 1200m,
						ImageUrl = "https://images.unsplash.com/photo-1533089860892-a7c6f0a88666?auto=format&fit=crop&w=800&q=80",
						IsAvailable = true,
						IsVegetarian = false,
						IsSpicy = false,
						PreparationTimeMinutes = 20
					},
					new()
					{
						Name = "Belgian Waffles & Wild Berries",
						Description = "Fluffy golden Belgian waffles served with organic maple syrup, whipped Madagascar vanilla cream, and handpicked wild forest berries.",
						Category = "Breakfast",
						Price = 850m,
						ImageUrl = "https://images.unsplash.com/photo-1562376552-0d160a2f238d?auto=format&fit=crop&w=800&q=80",
						IsAvailable = true,
						IsVegetarian = true,
						IsSpicy = false,
						PreparationTimeMinutes = 15
					},
					new()
					{
						Name = "Prime Wagyu Beef Burger",
						Description = "Chargrilled 200g Australian Wagyu patty, aged cheddar, caramelised onions, brioche bun, and house secret truffle aioli. Served with crispy french fries.",
						Category = "Main Courses",
						Price = 1650m,
						ImageUrl = "https://images.unsplash.com/photo-1568901346375-23c9450c58cd?auto=format&fit=crop&w=800&q=80",
						IsAvailable = true,
						IsVegetarian = false,
						IsSpicy = false,
						PreparationTimeMinutes = 25
					},
					new()
					{
						Name = "Pan-Seared Norwegian Salmon",
						Description = "Crispy skin salmon fillet glazed with lemon-dill butter, served over creamy saffron risotto and grilled young asparagus.",
						Category = "Main Courses",
						Price = 2400m,
						ImageUrl = "https://images.unsplash.com/photo-1467003909585-2f8a72700288?auto=format&fit=crop&w=800&q=80",
						IsAvailable = true,
						IsVegetarian = false,
						IsSpicy = false,
						PreparationTimeMinutes = 30
					},
					new()
					{
						Name = "Truffle Tagliatelle Pasta",
						Description = "Fresh handmade ribbons of egg tagliatelle tossed in black winter truffle butter, wild forest mushrooms, and 24-month Parmigiano-Reggiano.",
						Category = "Main Courses",
						Price = 1800m,
						ImageUrl = "https://images.unsplash.com/photo-1551183053-bf91a1d81141?auto=format&fit=crop&w=800&q=80",
						IsAvailable = true,
						IsVegetarian = true,
						IsSpicy = false,
						PreparationTimeMinutes = 20
					},
					new()
					{
						Name = "Spicy Thai Basil Chicken with Jasmine Rice",
						Description = "Minced chicken wok-fried with fiery bird's eye chilies, holy basil, garlic, and savory oyster sauce, topped with a crispy fried egg.",
						Category = "Main Courses",
						Price = 1400m,
						ImageUrl = "https://images.unsplash.com/photo-1562967914-608f82629710?auto=format&fit=crop&w=800&q=80",
						IsAvailable = true,
						IsVegetarian = false,
						IsSpicy = true,
						PreparationTimeMinutes = 20
					},
					new()
					{
						Name = "Parmesan Truffle Fries",
						Description = "Twice-cooked hand-cut Idaho potatoes tossed in white truffle oil, rosemary sea salt, and aged grated parmesan. Served with garlic herb dip.",
						Category = "Snacks",
						Price = 650m,
						ImageUrl = "https://images.unsplash.com/photo-1573080496219-bb080dd4f877?auto=format&fit=crop&w=800&q=80",
						IsAvailable = true,
						IsVegetarian = true,
						IsSpicy = false,
						PreparationTimeMinutes = 15
					},
					new()
					{
						Name = "Crispy Buffalo Wings & Ranch",
						Description = "Crispy jumbo chicken wings glazed in spicy tangy cayenne buffalo sauce, paired with cooling house-made herb ranch and celery sticks.",
						Category = "Snacks",
						Price = 950m,
						ImageUrl = "https://images.unsplash.com/photo-1567620832903-9fc6debc209f?auto=format&fit=crop&w=800&q=80",
						IsAvailable = true,
						IsVegetarian = false,
						IsSpicy = true,
						PreparationTimeMinutes = 20
					},
					new()
					{
						Name = "Belgian Molten Chocolate Lava Cake",
						Description = "Decadent dark chocolate molten soufflé with a liquid chocolate core, paired with Madagascan vanilla bean gelato and raspberry coulis.",
						Category = "Desserts",
						Price = 750m,
						ImageUrl = "https://images.unsplash.com/photo-1606313564200-e75d5e30476c?auto=format&fit=crop&w=800&q=80",
						IsAvailable = true,
						IsVegetarian = true,
						IsSpicy = false,
						PreparationTimeMinutes = 15
					},
					new()
					{
						Name = "Fresh Mango & Mint Smoothie",
						Description = "Blended fresh ripe Rajshahi mangoes, organic Greek yogurt, touch of clover honey, and chilled garden spearmint.",
						Category = "Beverages",
						Price = 450m,
						ImageUrl = "https://images.unsplash.com/photo-1546173159-315724a31696?auto=format&fit=crop&w=800&q=80",
						IsAvailable = true,
						IsVegetarian = true,
						IsSpicy = false,
						PreparationTimeMinutes = 10
					},
					new()
					{
						Name = "Artisanal Pour-Over Coffee",
						Description = "Single-origin Ethiopian Yirgacheffe freshly ground and hand-poured through Chemex. Vibrant floral notes with citrus undertones.",
						Category = "Beverages",
						Price = 350m,
						ImageUrl = "https://images.unsplash.com/photo-1514432324607-a09d9b4aefdd?auto=format&fit=crop&w=800&q=80",
						IsAvailable = true,
						IsVegetarian = true,
						IsSpicy = false,
						PreparationTimeMinutes = 10
					}
				};

				await context.FoodItems.AddRangeAsync(foodItems);
			}

			if (!await context.RoomServiceOrders.AnyAsync())
			{
				var orders = new List<RoomServiceOrder>
				{
					new()
					{
						OrderNumber = "ORD-1041",
						Destination = "Room 101",
						ItemsSummary = "Club Sandwich, Fresh Mango Juice, French Fries",
						TotalAmount = 1850m,
						Status = "Delivered",
						PaymentStatus = "RoomCharge",
						OrderTime = DateTime.UtcNow.AddHours(-2),
						DeliveredAt = DateTime.UtcNow.AddHours(-1)
					},
					new()
					{
						OrderNumber = "ORD-1042",
						Destination = "Room 109",
						ItemsSummary = "Grilled Norwegian Salmon, Asparagus, Sparkling Water",
						TotalAmount = 4200m,
						Status = "InPreparation",
						PaymentStatus = "RoomCharge",
						OrderTime = DateTime.UtcNow.AddMinutes(-30)
					},
					new()
					{
						OrderNumber = "ORD-1043",
						Destination = "Room 101",
						ItemsSummary = "Artisanal Coffee & Belgian Chocolate Lava Cake",
						TotalAmount = 950m,
						Status = "Pending",
						PaymentStatus = "RoomCharge",
						OrderTime = DateTime.UtcNow.AddMinutes(-10)
					}
				};

				await context.RoomServiceOrders.AddRangeAsync(orders);
			}

			// 4. Inventory Items
			if (!await context.InventoryItems.AnyAsync())
			{
				var inventory = new List<InventoryItem>
				{
					new()
					{
						ItemName = "Luxury Egyptian Cotton Bath Towels",
						Category = "Linens",
						CurrentStock = 18,
						ReorderThreshold = 25,
						UnitOfMeasure = "Sets"
					},
					new()
					{
						ItemName = "Botanical Shampoo & Body Wash (300ml)",
						Category = "Housekeeping Supplies",
						CurrentStock = 8,
						ReorderThreshold = 40,
						UnitOfMeasure = "Bottles"
					},
					new()
					{
						ItemName = "Lavazza Espresso Blend (1kg)",
						Category = "Food & Beverage",
						CurrentStock = 0,
						ReorderThreshold = 10,
						UnitOfMeasure = "Bags"
					},
					new()
					{
						ItemName = "King Bed Fine Percale Sheets",
						Category = "Linens",
						CurrentStock = 45,
						ReorderThreshold = 30,
						UnitOfMeasure = "Sets"
					},
					new()
					{
						ItemName = "Sparkling Spring Water Glass (750ml)",
						Category = "Food & Beverage",
						CurrentStock = 120,
						ReorderThreshold = 50,
						UnitOfMeasure = "Bottles"
					},
					new()
					{
						ItemName = "Hospital Grade Sanitizer (5L)",
						Category = "Housekeeping Supplies",
						CurrentStock = 15,
						ReorderThreshold = 10,
						UnitOfMeasure = "Cans"
					}
				};

				await context.InventoryItems.AddRangeAsync(inventory);
			}

			// 5. Initial Audit Logs if few exist
			if (await context.AuditLogs.CountAsync() < 6)
			{
				var initialLogs = new List<AuditLog>
				{
					new()
					{
						Action = "Check-In Completed",
						Category = "FrontDesk",
						EntityName = "Booking",
						EntityId = "VEL-101",
						UserName = "Eleanor Vance",
						UserEmail = "eleanor.vance@velora.com",
						Details = "Guest MD Rashedul Hasan completed check-in for Executive Sanctuary Room 101.",
						Timestamp = DateTime.UtcNow.AddHours(-2)
					},
					new()
					{
						Action = "Room Status Changed",
						Category = "Rooms",
						EntityName = "Room",
						EntityId = "104",
						UserName = "Fatema Begum",
						UserEmail = "fatema.begum@velora.com",
						Details = "Room 104 moved to Cleaning priority queue following guest departure.",
						Timestamp = DateTime.UtcNow.AddHours(-3)
					},
					new()
					{
						Action = "Maintenance Work Order Logged",
						Category = "Maintenance",
						EntityName = "MaintenanceWorkOrder",
						EntityId = "115",
						UserName = "Zubair Hasan",
						UserEmail = "zubair.hasan@velora.com",
						Details = "Critical leak reported on Room 115 master bathroom high-pressure line.",
						Timestamp = DateTime.UtcNow.AddHours(-4)
					},
					new()
					{
						Action = "Dining Order Created",
						Category = "RoomService",
						EntityName = "RoomServiceOrder",
						EntityId = "ORD-1042",
						UserName = "Chef Anton Rossi",
						UserEmail = "anton.rossi@velora.com",
						Details = "Room service kitchen started preparation for Grilled Salmon destination Room 109.",
						Timestamp = DateTime.UtcNow.AddMinutes(-30)
					},
					new()
					{
						Action = "Payment Captured",
						Category = "Payments",
						EntityName = "Booking",
						EntityId = "SSL-98421",
						UserName = "System Gateway",
						UserEmail = "gateway@sslcommerz.com",
						Details = "Automated SSLCommerz verification successful for Booking ref 1167eed4.",
						Timestamp = DateTime.UtcNow.AddHours(-5)
					}
				};

				await context.AuditLogs.AddRangeAsync(initialLogs);
			}

			await context.SaveChangesAsync();
		}
	}
}
