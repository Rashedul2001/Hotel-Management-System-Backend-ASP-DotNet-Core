using Bogus;
using Hotel_Management_System_Backend_dotNet.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Hotel_Management_System_Backend_dotNet.Data.MockData
{
	public static class MockDataSeeder
	{
		public static async Task SeedAllAsync(ApplicationDbContext context, UserManager<ApplicationUser>? userManager = null)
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

			if (currentRooms.Count >= 12)
			{
				return;
			}

			// Generate additional rooms if fewer than 12
			var bedTypes = new[] { "Single", "Double", "Queen", "King" };
			var statuses = new[] { "Available", "Occupied", "Available", "Available", "Cleaning", "Maintenance" };
			int counter = (currentRooms.Max(r => (int?)r.RoomNumber) ?? 100) + 1;
			int toGenerate = 15 - currentRooms.Count;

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
	}
}
