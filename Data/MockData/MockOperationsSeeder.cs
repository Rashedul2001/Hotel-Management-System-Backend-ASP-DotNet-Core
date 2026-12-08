using Hotel_Management_System_Backend_dotNet.Common.Constants;
using Hotel_Management_System_Backend_dotNet.Common.Time;
using Hotel_Management_System_Backend_dotNet.Entities;
using Hotel_Management_System_Backend_dotNet.Entities.Authorization;
using Microsoft.EntityFrameworkCore;

namespace Hotel_Management_System_Backend_dotNet.Data.MockData;

/// <summary>
/// Builds a realistic 180-day past + live today + 25-day future interconnected hotel dataset
/// where Bookings, Folios, Payments, RoomServiceOrders, LoyaltyTransactions, Reviews,
/// Housekeeping, Maintenance, StaffTasks, InventoryMovements, FundRequests, Payroll,
/// FinanceTransactions, ContactMessages, Notifications, and Logs all cross-reference one another.
/// </summary>
public static class MockOperationsSeeder
{
    public static async Task SeedOperationalGraphAsync(
        ApplicationDbContext context,
        SeededPeopleContext people,
        List<Room> rooms,
        List<FoodItem> foodItems,
        List<Offer> offers)
    {
        var nowUtc = DateTime.UtcNow;
        var todayBd = DateOnly.FromDateTime(BdTimeHelper.NowBd());

        var roomByNumber = rooms.ToDictionary(r => r.RoomNumber, r => r);
        Room GetRoom(int num) => roomByNumber.TryGetValue(num, out var r) ? r : rooms[0];

        ApplicationUser Actor(string email) =>
            people.UsersByEmail.TryGetValue(email, out var u) ? u : people.SuperAdmin;

        StaffMember Staff(string email) =>
            people.StaffByEmail.TryGetValue(email, out var s) ? s : people.StaffByCode.Values.First();

        var fm = Actor("frontdesk.manager@velora.com");
        var fd1 = Actor("frontdesk.staff1@velora.com");
        var fd2 = Actor("frontdesk.staff2@velora.com");
        var hkm = Actor("housekeeping.manager@velora.com");
        var hk1 = Actor("housekeeping.staff1@velora.com");
        var hk2 = Actor("housekeeping.staff2@velora.com");
        var mntMgr = Actor("maintenance.manager@velora.com");
        var mnt1 = Actor("maintenance.staff1@velora.com");
        var mnt2 = Actor("maintenance.staff2@velora.com");
        var fnbMgr = Actor("restaurant.manager@velora.com");
        var fnb1 = Actor("kitchen.staff1@velora.com");
        var fnb2 = Actor("dining.staff1@velora.com");
        var finMgr = Actor("finance.manager@velora.com");
        var fin1 = Actor("finance.staff1@velora.com");
        var adminUser = Actor("admin@velora.com");

        // Ensure historical salary payouts + utilities exist even if partial data was previously seeded
        await SeedInventoryAndMovementsAsync(context, people, finMgr, hkm, fnbMgr, fd1, nowUtc);
        await SeedFundRequestsAndPayrollAndUtilitiesAsync(context, people, finMgr, hkm, mntMgr, fnbMgr, fd1, fm, todayBd, nowUtc);

        if (await context.Bookings.AnyAsync())
        {
            return;
        }

        var suiteOffer = offers.FirstOrDefault(o => o.Code == "SUITE15" && o.IsActive);
        var deluxeOffer = offers.FirstOrDefault(o => o.Code == "DELUXE12" && o.IsActive);
        var familyOffer = offers.FirstOrDefault(o => o.Code == "FAMILY18" && o.IsActive);
        var execOffer = offers.FirstOrDefault(o => o.Code == "EXEC10" && o.IsActive);

        var occupiedWindows = new Dictionary<Guid, List<(DateOnly In, DateOnly Out)>>();
        bool CanSchedule(Guid roomId, DateOnly checkIn, DateOnly checkOut)
        {
            if (!occupiedWindows.TryGetValue(roomId, out var windows))
                return true;
            return !windows.Any(w => checkIn < w.Out && checkOut > w.In);
        }

        void MarkWindow(Guid roomId, DateOnly checkIn, DateOnly checkOut)
        {
            if (!occupiedWindows.TryGetValue(roomId, out var windows))
            {
                windows = [];
                occupiedWindows[roomId] = windows;
            }
            windows.Add((checkIn, checkOut));
        }

        DateTime BdNoonToUtc(DateOnly date) => date.ToDateTime(new TimeOnly(12, 0), DateTimeKind.Utc).AddHours(-6);
        DateTime BdAfternoonToUtc(DateOnly date) => date.ToDateTime(new TimeOnly(15, 0), DateTimeKind.Utc).AddHours(-6);

        var bookings = new List<Booking>();
        var folioCharges = new List<FolioCharge>();
        var folioPayments = new List<FolioPayment>();
        var financeTxns = new List<FinanceTransaction>();
        var loyaltyTxns = new List<LoyaltyTransaction>();
        var roomServiceOrders = new List<RoomServiceOrder>();
        var reviews = new List<Review>();

        // Track running loyalty metrics per guest
        var guestProfiles = await context.UserProfiles.ToDictionaryAsync(p => p.UserId, p => p);

        void ApplyLoyaltyTxn(string userId, Guid? bookingId, string type, int delta, string desc, string? actorId, DateTime atUtc)
        {
            if (!guestProfiles.TryGetValue(userId, out var profile))
                return;

            profile.LoyaltyPoints = Math.Max(0, profile.LoyaltyPoints + delta);
            if (delta > 0 && (type == "Earn" || type == "Bonus"))
            {
                profile.LifetimePoints += delta;
            }
            profile.UpdatedAt = atUtc;

            loyaltyTxns.Add(new LoyaltyTransaction
            {
                UserId = userId,
                BookingId = bookingId,
                TransactionType = type,
                PointsDelta = delta,
                BalanceAfter = profile.LoyaltyPoints,
                Description = desc,
                CreatedByUserId = actorId,
                CreatedAt = atUtc
            });
        }

        Booking CreateSeededBooking(
            Room room,
            ApplicationUser guest,
            DateOnly checkIn,
            DateOnly checkOut,
            BookingStatus status,
            string source,
            string paymentMethod,
            bool isPaid,
            string? createdByStaffId = null,
            Offer? offer = null,
            int guestsCount = 2,
            string? specialRequests = null,
            int pointsToRedeem = 0,
            string? arrivalTime = "2:00 PM")
        {
            var nights = Math.Max(1, checkOut.DayNumber - checkIn.DayNumber);
            var subtotal = room.Price * nights;
            var offerPct = offer?.DiscountPercentage ?? 0;
            var offerDisc = offerPct > 0 ? (int)Math.Round(subtotal * (offerPct / 100m)) : 0;
            var redeemedValue = pointsToRedeem;
            var finalTotal = Math.Max(1000, subtotal - offerDisc - redeemedValue);

            if (status != BookingStatus.Cancelled && status != BookingStatus.NoShow)
            {
                if (!CanSchedule(room.Id, checkIn, checkOut))
                {
                    throw new InvalidOperationException($"Seed schedule overlap on Room #{room.RoomNumber} for {checkIn}..{checkOut}");
                }
                MarkWindow(room.Id, checkIn, checkOut);
            }

            var bookingId = Guid.NewGuid();
            var createdAt = status == BookingStatus.Confirmed && checkIn >= todayBd
                ? nowUtc.AddDays(-Math.Max(1, Math.Min(21, checkIn.DayNumber - todayBd.DayNumber + 3)))
                : checkIn.ToDateTime(new TimeOnly(10, 0), DateTimeKind.Utc).AddDays(-6).AddHours(-6);

            DateTime? paidAt = isPaid
                ? (source == "Website" ? createdAt.AddMinutes(4) : BdAfternoonToUtc(checkIn))
                : null;

            DateTime? checkedOutAt = status == BookingStatus.Completed ? BdNoonToUtc(checkOut) : null;

            var booking = new Booking
            {
                Id = bookingId,
                RoomId = room.Id,
                UserId = guest.Id,
                CheckInDate = checkIn,
                CheckOutDate = checkOut,
                GuestsCount = Math.Clamp(guestsCount, 1, room.Capacity),
                TotalPrice = finalTotal,
                OfferId = offer?.Id,
                Status = status,
                PaymentExpiresAt = null,
                IsBookingForSomeoneElse = false,
                GuestName = guest.FullName,
                GuestNidNumber = guestProfiles.TryGetValue(guest.Id, out var gp) ? gp.NationalId : "1995269088100",
                GuestEmail = guest.Email ?? "guest@velora.com",
                GuestPhone = guest.PhoneNumber ?? "+880 1711-000999",
                SpecialRequests = specialRequests,
                ArrivalTime = arrivalTime,
                PaymentMethod = paymentMethod,
                TransactionId = source == "Website" ? Guid.NewGuid().ToString("N")[..16] : "FO-" + bookingId.ToString("N")[..8].ToUpperInvariant(),
                BankTransactionId = isPaid && paymentMethod.StartsWith("SSLCommerz", StringComparison.OrdinalIgnoreCase)
                    ? "SSL-" + bookingId.ToString("N")[..10].ToUpperInvariant()
                    : null,
                PaidAt = paidAt,
                CheckedOutAt = checkedOutAt,
                // Prevent ReviewReminderWorker from spamming synthetic addresses at startup
                ReviewReminderSentAt = checkedOutAt?.AddHours(24),
                BookingSource = source,
                CreatedByStaffId = createdByStaffId,
                LoyaltyDiscountAmount = redeemedValue,
                PointsRedeemed = pointsToRedeem,
                PointsEarned = 0,
                CreatedAt = createdAt,
                UpdatedAt = checkedOutAt ?? paidAt ?? createdAt
            };

            var confNo = $"VEL-{bookingId.ToString()[..8].ToUpperInvariant()}";

            if (pointsToRedeem > 0)
            {
                ApplyLoyaltyTxn(
                    guest.Id, bookingId, "Redeem", -pointsToRedeem,
                    $"Redeemed {pointsToRedeem:N0} pts at checkout for stay {confNo}",
                    guest.Id, createdAt.AddMinutes(1));
            }

            if (isPaid && paidAt.HasValue)
            {
                folioPayments.Add(new FolioPayment
                {
                    BookingId = bookingId,
                    TransactionType = "Payment",
                    PaymentMethod = paymentMethod,
                    Amount = finalTotal,
                    ReferenceNumber = booking.BankTransactionId ?? booking.TransactionId,
                    Notes = source == "Website" ? "Online checkout settlement via SSLCommerz" : $"Collected at Front Desk ({source})",
                    ProcessedByUserId = createdByStaffId ?? guest.Id,
                    PaidAt = paidAt.Value,
                    CreatedAt = paidAt.Value
                });

                financeTxns.Add(new FinanceTransaction
                {
                    Type = "Income",
                    Category = "RoomBooking",
                    Title = $"Room #{room.RoomNumber} Booking {confNo} — {guest.FullName}",
                    Description = $"{nights} night(s) {room.Category} ({checkIn:MMM d} – {checkOut:MMM d, yyyy})",
                    Amount = finalTotal,
                    PaymentMethod = paymentMethod,
                    DepartmentId = people.DepartmentsByCode.GetValueOrDefault("FDO")?.Id,
                    ReferenceType = "Booking",
                    ReferenceId = bookingId.ToString(),
                    RecordedByUserId = createdByStaffId ?? guest.Id,
                    TransactionDate = paidAt.Value,
                    CreatedAt = paidAt.Value
                });
            }

            bookings.Add(booking);
            return booking;
        }

        // =========================================================================
        // 1. HISTORICAL COMPLETED STAYS (Past 165 -> 3 days) WITH REVIEWS, FOLIOS & LOYALTY
        // =========================================================================
        var historySpecs = new[]
        {
            // Platinum guest: Sanzida Karim (needs high points/stays for Platinum)
            (Room: 401, Guest: "platinum.guest@velora.com", StartOff: -158, Nights: 4, Source: "Website", Method: "SSLCommerz (VISA)", Staff: (string?)null, Offer: execOffer, Redeem: 0, Rating: 5, Review: "Immaculate workspace setup, whisper-quiet acoustics, and extraordinarily thoughtful concierge service throughout my four-night design summit stay."),
            (Room: 504, Guest: "platinum.guest@velora.com", StartOff: -132, Nights: 3, Source: "Website", Method: "SSLCommerz (MasterCard)", Staff: (string?)null, Offer: (Offer?)null, Redeem: 0, Rating: 5, Review: "The sunset veranda view from Suite 504 is unforgettable. Room service delivered piping hot pasta within 20 minutes."),
            (Room: 402, Guest: "platinum.guest@velora.com", StartOff: -108, Nights: 3, Source: "Corporate", Method: "Card", Staff: fd1.Id, Offer: (Offer?)null, Redeem: 0, Rating: 5, Review: "Seamless corporate billing and the meeting alcove handled our client review effortlessly."),
            (Room: 502, Guest: "platinum.guest@velora.com", StartOff: -82, Nights: 3, Source: "Website", Method: "SSLCommerz (VISA)", Staff: (string?)null, Offer: suiteOffer, Redeem: 500, Rating: 5, Review: "Moonlit Suite Sanctuary lived up to every promise. Morning croissants and Ethiopian pour-over were exceptional."),
            (Room: 602, Guest: "platinum.guest@velora.com", StartOff: -55, Nights: 2, Source: "Website", Method: "SSLCommerz (VISA)", Staff: (string?)null, Offer: (Offer?)null, Redeem: 0, Rating: 5, Review: "Sky Villa terrace lounge felt completely private above Savar's skyline. Sparkling clean marble spa bath."),
            (Room: 404, Guest: "platinum.guest@velora.com", StartOff: -34, Nights: 3, Source: "Phone", Method: "BankTransfer", Staff: fm.Id, Offer: (Offer?)null, Redeem: 0, Rating: 4, Review: "Very comfortable diplomatic lounge access. Minor delay during airport pickup due to Dhaka traffic, though front desk handled it gracefully."),

            // Primary Guest: Ayaan Siddiqui (guest@velora.com) -> Gold tier, 2 reviewed + 1 unreviewed historical stay
            (Room: 501, Guest: "guest@velora.com", StartOff: -115, Nights: 3, Source: "Website", Method: "SSLCommerz (VISA)", Staff: (string?)null, Offer: (Offer?)null, Redeem: 0, Rating: 5, Review: "The Sovereign Suite lounge gave us generous space to relax, and Housekeeping kept fresh jasmine tea replenished daily."),
            (Room: 502, Guest: "guest@velora.com", StartOff: -68, Nights: 3, Source: "Website", Method: "SSLCommerz (bKash)", Staff: (string?)null, Offer: suiteOffer, Redeem: 0, Rating: 5, Review: "Used the seasonal Suite15 rate plan and redeemed every minute of calm. Zero street noise even on Friday night."),
            (Room: 201, Guest: "guest@velora.com", StartOff: -24, Nights: 3, Source: "Website", Method: "SSLCommerz (VISA)", Staff: (string?)null, Offer: deluxeOffer, Redeem: 400, Rating: 0, Review: ""), // Unreviewed stay -> testable in Write Review modal!

            // VIP Guest: Tariq Al-Mansoor (vip.guest@velora.com)
            (Room: 601, Guest: "vip.guest@velora.com", StartOff: -145, Nights: 4, Source: "Corporate", Method: "BankTransfer", Staff: fm.Id, Offer: (Offer?)null, Redeem: 0, Rating: 5, Review: "Exemplary presidential hospitality. Chauffeur pickup, chilled dates, and effortless executive privacy."),
            (Room: 603, Guest: "vip.guest@velora.com", StartOff: -76, Nights: 4, Source: "Website", Method: "SSLCommerz (AMEX)", Staff: (string?)null, Offer: (Offer?)null, Redeem: 1000, Rating: 5, Review: "Observatory Penthouse panoramic sunrise across the horizon makes Hotel Velora our permanent Dhaka residence."),
            (Room: 601, Guest: "vip.guest@velora.com", StartOff: -29, Nights: 3, Source: "Website", Method: "SSLCommerz (VISA)", Staff: (string?)null, Offer: (Offer?)null, Redeem: 0, Rating: 5, Review: "Consistent excellence from Front Desk through Chef Anton's salmon course."),

            // Corporate Guest: Kenji Takahashi (corporate.guest@velora.com)
            (Room: 401, Guest: "corporate.guest@velora.com", StartOff: -92, Nights: 4, Source: "Corporate", Method: "BankTransfer", Staff: fm.Id, Offer: execOffer, Redeem: 0, Rating: 5, Review: "Fast fiber broadband supported daily Tokyo video conferences without a single packet drop."),
            (Room: 403, Guest: "corporate.guest@velora.com", StartOff: -42, Nights: 4, Source: "Website", Method: "SSLCommerz (MasterCard)", Staff: (string?)null, Offer: (Offer?)null, Redeem: 0, Rating: 4, Review: "Very clean ergonomic chair and responsive electrical technicians when adapter was requested."),

            // Family Guest: Anika Kabir (family.guest@velora.com)
            (Room: 301, Guest: "family.guest@velora.com", StartOff: -48, Nights: 3, Source: "Website", Method: "SSLCommerz (Nagad)", Staff: (string?)null, Offer: familyOffer, Redeem: 0, Rating: 5, Review: "Kids adored the Belgian waffles and family terrace nook. Very safe balcony rails and spotlessly sanitized room."),

            // Silver Guest: Rohan Chowdhury (silver.guest@velora.com)
            (Room: 205, Guest: "silver.guest@velora.com", StartOff: -50, Nights: 3, Source: "Website", Method: "SSLCommerz (VISA)", Staff: (string?)null, Offer: (Offer?)null, Redeem: 0, Rating: 4, Review: "Relaxed weekend stay with super attentive housekeeping turnaround."),
            (Room: 201, Guest: "silver.guest@velora.com", StartOff: -14, Nights: 3, Source: "WalkIn", Method: "Card", Staff: fd1.Id, Offer: (Offer?)null, Redeem: 0, Rating: 5, Review: "Booked right at the lobby and checked in within four minutes. Outstanding Italian marble soaking tub."),

            // Other completed stays for broad room/category coverage (including 1 constructive 3-star review)
            (Room: 101, Guest: "departure.guest@velora.com", StartOff: -60, Nights: 3, Source: "Website", Method: "SSLCommerz (VISA)", Staff: (string?)null, Offer: (Offer?)null, Redeem: 0, Rating: 4, Review: "Compact and tranquil courtyard room — great value for short business visits."),
            (Room: 104, Guest: "arrival.guest@velora.com", StartOff: -19, Nights: 2, Source: "Phone", Method: "Cash", Staff: fd2.Id, Offer: (Offer?)null, Redeem: 0, Rating: 3, Review: "Pleasant room and kind reception staff; poolside construction noise during afternoon hours slightly disturbed nap time."),
            (Room: 303, Guest: "pending.guest@velora.com", StartOff: -37, Nights: 2, Source: "WalkIn", Method: "Cash", Staff: fd1.Id, Offer: (Offer?)null, Redeem: 0, Rating: 4, Review: "Spacious poolside corner layout for weekend family hangout.")
        };

        var orderSeq = 2001;
        foreach (var h in historySpecs)
        {
            var r = GetRoom(h.Room);
            var g = Actor(h.Guest);
            var ci = todayBd.AddDays(h.StartOff);
            var co = ci.AddDays(h.Nights);

            var bk = CreateSeededBooking(
                r, g, ci, co,
                BookingStatus.Completed,
                h.Source,
                h.Method,
                isPaid: true,
                createdByStaffId: h.Staff,
                offer: h.Offer,
                guestsCount: Math.Min(r.Capacity, 2),
                specialRequests: "Historical completed stay",
                pointsToRedeem: h.Redeem);

            // Add realistic settled incidentals / room service orders on select stays
            if (h.Room is 501 or 601 or 401 or 201)
            {
                var minibarFee = h.Room == 601 ? 3200m : 1450m;
                var chDate = BdAfternoonToUtc(ci).AddDays(1);
                folioCharges.Add(new FolioCharge
                {
                    BookingId = bk.Id,
                    Description = h.Room == 601 ? "Private Chauffeur Airport Transfer (DAC Roundtrip)" : "Gourmet Minibar & Espresso Selection",
                    Category = h.Room == 601 ? "Transport" : "Minibar",
                    Quantity = 1,
                    UnitPrice = minibarFee,
                    Amount = minibarFee,
                    PostedByUserId = fd1.Id,
                    ChargeDate = chDate,
                    CreatedAt = chDate
                });

                folioPayments.Add(new FolioPayment
                {
                    BookingId = bk.Id,
                    TransactionType = "Payment",
                    PaymentMethod = "Cash",
                    Amount = minibarFee,
                    ReferenceNumber = "INC-" + bk.Id.ToString("N")[..6].ToUpperInvariant(),
                    Notes = "Settled incidental charge at checkout",
                    ProcessedByUserId = fm.Id,
                    PaidAt = BdNoonToUtc(co),
                    CreatedAt = BdNoonToUtc(co)
                });

                financeTxns.Add(new FinanceTransaction
                {
                    Type = "Income",
                    Category = "FolioCharge",
                    Title = $"Incidental Settlement Room #{r.RoomNumber} ({g.FullName})",
                    Description = h.Room == 601 ? "Airport transfer folio charge" : "Minibar folio charge",
                    Amount = minibarFee,
                    PaymentMethod = "Cash",
                    DepartmentId = people.DepartmentsByCode.GetValueOrDefault("FDO")?.Id,
                    ReferenceType = "Booking",
                    ReferenceId = bk.Id.ToString(),
                    RecordedByUserId = fm.Id,
                    TransactionDate = BdNoonToUtc(co),
                    CreatedAt = BdNoonToUtc(co)
                });
            }

            if (h.Room is 502 or 504 or 301 or 603)
            {
                var ordAmt = h.Room == 603 ? 4050m : h.Room == 502 ? 2750m : 1950m;
                var ordTime = BdAfternoonToUtc(ci).AddHours(4);
                var ord = new RoomServiceOrder
                {
                    OrderNumber = $"ORD-{orderSeq++}",
                    BookingId = bk.Id,
                    Destination = $"Room {r.RoomNumber}",
                    ItemsSummary = h.Room == 603
                        ? "1x Pan-Seared Norwegian Salmon, 1x Prime Wagyu Beef Burger"
                        : "1x Truffle Tagliatelle Pasta, 1x Fresh Rajshahi Mango Smoothie",
                    TotalAmount = ordAmt,
                    Status = "Delivered",
                    PaymentStatus = "Paid",
                    PaymentMethod = "Card",
                    OrderCategory = "InRoomDining",
                    OrderTime = ordTime,
                    DeliveredAt = ordTime.AddMinutes(28)
                };
                roomServiceOrders.Add(ord);

                financeTxns.Add(new FinanceTransaction
                {
                    Type = "Income",
                    Category = "RoomService",
                    Title = $"Dining Order #{ord.OrderNumber} (Room #{r.RoomNumber})",
                    Description = ord.ItemsSummary,
                    Amount = ordAmt,
                    PaymentMethod = "Card",
                    DepartmentId = people.DepartmentsByCode.GetValueOrDefault("FNB")?.Id,
                    ReferenceType = "RoomServiceOrder",
                    ReferenceId = ord.Id.ToString(),
                    RecordedByUserId = fnb2.Id,
                    TransactionDate = ord.DeliveredAt.Value,
                    CreatedAt = ord.DeliveredAt.Value
                });
            }

            // Award stay points accurately matching tier multiplier & update running balance
            if (guestProfiles.TryGetValue(g.Id, out var gp))
            {
                var earnMult = gp.LoyaltyTier switch
                {
                    "VIP" => 1.75m,
                    "Platinum" => 1.5m,
                    "Gold" => 1.25m,
                    "Silver" => 1.1m,
                    _ => 1.0m
                };
                var earned = Math.Max(10, (int)Math.Round((bk.TotalPrice / 1000m) * 10m * earnMult));
                bk.PointsEarned = earned;

                ApplyLoyaltyTxn(
                    g.Id, bk.Id, "Earn", earned,
                    $"Earned {earned:N0} pts for completed stay VEL-{bk.Id.ToString()[..8].ToUpperInvariant()} ({gp.LoyaltyTier})",
                    fm.Id, bk.CheckedOutAt!.Value);

                if (!gp.IsVipOverride && gp.LoyaltyTier != "VIP")
                {
                    var pastCount = bookings.Count(x => x.UserId == g.Id && x.Status == BookingStatus.Completed);
                    var nextTier = (gp.LifetimePoints >= 7500 || pastCount >= 6) ? "Platinum"
                        : (gp.LifetimePoints >= 3000 || pastCount >= 3) ? "Gold"
                        : (gp.LifetimePoints >= 1000 || pastCount >= 2) ? "Silver"
                        : "Guest";

                    gp.LoyaltyTier = nextTier;
                    gp.TierUpdatedAt = bk.CheckedOutAt;
                }
            }

            if (h.Rating > 0 && Guid.TryParse(g.Id, out var gGuid))
            {
                reviews.Add(new Review
                {
                    RoomId = r.Id,
                    BookingId = bk.Id,
                    UserId = gGuid,
                    UserName = g.FullName,
                    UserAvatar = g.ProfilePictureUrl,
                    Rating = h.Rating,
                    Comment = h.Review,
                    CreatedAt = bk.CheckedOutAt!.Value.AddDays(1)
                });
            }
        }

        // Goodwill & Tier Recognition bonuses
        ApplyLoyaltyTxn(Actor("guest@velora.com").Id, null, "Bonus", 1200, "Complimentary anniversary loyalty recognition (FD Manager)", fm.Id, nowUtc.AddDays(-18));
        ApplyLoyaltyTxn(Actor("vip.guest@velora.com").Id, null, "Bonus", 2500, "Diplomatic corporate account annual welcome grant", fm.Id, nowUtc.AddDays(-25));
        ApplyLoyaltyTxn(Actor("platinum.guest@velora.com").Id, null, "Bonus", 1800, "Platinum summit group coordinator appreciation points", finMgr.Id, nowUtc.AddDays(-12));

        foreach (var email in new[] { "guest@velora.com", "platinum.guest@velora.com" })
        {
            var gUser = Actor(email);
            if (guestProfiles.TryGetValue(gUser.Id, out var gpSync) && !gpSync.IsVipOverride && gpSync.LoyaltyTier != "VIP")
            {
                var stayCount = bookings.Count(x => x.UserId == gUser.Id && x.Status == BookingStatus.Completed);
                gpSync.LoyaltyTier = (gpSync.LifetimePoints >= 7500 || stayCount >= 6) ? "Platinum"
                    : (gpSync.LifetimePoints >= 3000 || stayCount >= 3) ? "Gold"
                    : (gpSync.LifetimePoints >= 1000 || stayCount >= 2) ? "Silver"
                    : "Guest";
                gpSync.TierUpdatedAt = nowUtc.AddDays(-12);
            }
        }

        // =========================================================================
        // 2. HISTORICAL CANCELLED (WITH REFUND LEDGER) & NO-SHOW BOOKINGS
        // =========================================================================
        var cancelBk1 = CreateSeededBooking(
            GetRoom(203), Actor("silver.guest@velora.com"),
            todayBd.AddDays(-20), todayBd.AddDays(-18),
            BookingStatus.Cancelled, "Website", "SSLCommerz (VISA)", isPaid: true, pointsToRedeem: 200);
        folioPayments.Add(new FolioPayment
        {
            BookingId = cancelBk1.Id,
            TransactionType = "Refund",
            PaymentMethod = "SSLCommerz (VISA)",
            Amount = cancelBk1.TotalPrice,
            ReferenceNumber = "REF-" + cancelBk1.Id.ToString("N")[..8].ToUpperInvariant(),
            Notes = "100% refund (>7 days notice policy)",
            ProcessedByUserId = fm.Id,
            PaidAt = nowUtc.AddDays(-28),
            CreatedAt = nowUtc.AddDays(-28)
        });
        financeTxns.Add(new FinanceTransaction
        {
            Type = "Expense",
            Category = "Refund",
            Title = $"Cancellation Refund: Room #203 ({cancelBk1.GuestName})",
            Description = "100% refund processed per cancellation policy",
            Amount = cancelBk1.TotalPrice,
            PaymentMethod = "SSLCommerz (VISA)",
            DepartmentId = people.DepartmentsByCode.GetValueOrDefault("FDO")?.Id,
            ReferenceType = "Booking",
            ReferenceId = cancelBk1.Id.ToString(),
            RecordedByUserId = fm.Id,
            TransactionDate = nowUtc.AddDays(-28),
            CreatedAt = nowUtc.AddDays(-28)
        });
        ApplyLoyaltyTxn(Actor("silver.guest@velora.com").Id, cancelBk1.Id, "Refund", 200, "Refunded 200 redeemed pts upon full cancellation", fm.Id, nowUtc.AddDays(-28));

        CreateSeededBooking(
            GetRoom(105), Actor("pending.guest@velora.com"),
            todayBd.AddDays(-10), todayBd.AddDays(-8),
            BookingStatus.NoShow, "Phone", "Pay at Hotel", isPaid: false, createdByStaffId: fd2.Id,
            specialRequests: "Guest did not arrive by midnight Night Audit");

        // =========================================================================
        // 3. DEPARTURES DUE TODAY (CheckedIn, CheckOutDate == todayBd)
        // =========================================================================
        // Room 205 (David Miller): Website Paid room + unsettled Minibar & In-Room Dining = ready for Cashier!
        var depBk205 = CreateSeededBooking(
            GetRoom(205), Actor("departure.guest@velora.com"),
            todayBd.AddDays(-3), todayBd,
            BookingStatus.CheckedIn, "Website", "SSLCommerz (VISA)", isPaid: true,
            specialRequests: "Needs itemized invoice printed before noon taxi departure");

        var minibarDate205 = nowUtc.AddDays(-1).AddHours(-3);
        folioCharges.Add(new FolioCharge
        {
            BookingId = depBk205.Id,
            Description = "Executive Minibar & Craft Juice Consumption",
            Category = "Minibar",
            Quantity = 1,
            UnitPrice = 950m,
            Amount = 950m,
            PostedByUserId = fd1.Id,
            ChargeDate = minibarDate205,
            CreatedAt = minibarDate205
        });

        roomServiceOrders.Add(new RoomServiceOrder
        {
            OrderNumber = $"ORD-{orderSeq++}",
            BookingId = depBk205.Id,
            Destination = "Room 205",
            ItemsSummary = "1x Pan-Seared Norwegian Salmon, 1x Artisanal Chemex Pour-Over Coffee",
            TotalAmount = 2750m,
            Status = "Delivered",
            PaymentStatus = "RoomCharge",
            PaymentMethod = "RoomCharge",
            OrderCategory = "InRoomDining",
            OrderTime = nowUtc.AddHours(-16),
            DeliveredAt = nowUtc.AddHours(-15)
        });

        // Room 103 (Sanzida Karim): Fully settled Paid departure ready for immediate 1-click check-out
        CreateSeededBooking(
            GetRoom(103), Actor("platinum.guest@velora.com"),
            todayBd.AddDays(-2), todayBd,
            BookingStatus.CheckedIn, "Website", "SSLCommerz (VISA)", isPaid: true,
            specialRequests: "Standard twin backup studio during office renovation");

        // =========================================================================
        // 4. IN-HOUSE MULTI-DAY STAYS (CheckedIn, todayBd inside CheckIn..CheckOut)
        // =========================================================================
        // Room 501 (guest@velora.com - Ayaan Siddiqui): Unlocks In-Room Dining + Guest Room Requests!
        var active501 = CreateSeededBooking(
            GetRoom(501), Actor("guest@velora.com"),
            todayBd.AddDays(-1), todayBd.AddDays(2),
            BookingStatus.CheckedIn, "Website", "SSLCommerz (VISA)", isPaid: true,
            specialRequests: "High floor preference, complimentary lime juice delivered");

        roomServiceOrders.Add(new RoomServiceOrder
        {
            OrderNumber = $"ORD-{orderSeq++}",
            BookingId = active501.Id,
            Destination = "Room 501",
            ItemsSummary = "1x Continental Sunrise Breakfast, 1x Velora Bogura Heritage Mishti Doi",
            TotalAmount = 1620m,
            Status = "Delivered",
            PaymentStatus = "RoomCharge",
            PaymentMethod = "RoomCharge",
            OrderCategory = "InRoomDining",
            OrderTime = nowUtc.AddHours(-5),
            DeliveredAt = nowUtc.AddHours(-4)
        });

        roomServiceOrders.Add(new RoomServiceOrder
        {
            OrderNumber = $"ORD-{orderSeq++}",
            BookingId = active501.Id,
            Destination = "Room 501",
            ItemsSummary = "1x Truffle Tagliatelle Pasta, 1x Fresh Rajshahi Mango Smoothie",
            TotalAmount = 2250m,
            Status = "InPreparation",
            PaymentStatus = "RoomCharge",
            PaymentMethod = "RoomCharge",
            OrderCategory = "InRoomDining",
            OrderTime = nowUtc.AddMinutes(-22)
        });

        // Room 401 (Kenji Takahashi): Unpaid Corporate Pay-at-Hotel Folio
        CreateSeededBooking(
            GetRoom(401), Actor("corporate.guest@velora.com"),
            todayBd.AddDays(-2), todayBd.AddDays(3),
            BookingStatus.CheckedIn, "Corporate", "Pay at Hotel", isPaid: false, createdByStaffId: fm.Id,
            offer: execOffer, specialRequests: "Corporate invoice to Tokyo Horizon Ltd.");

        // Room 301 (Anika Kabir): Paid Family stay + Express Laundry fee + Pending order
        var active301 = CreateSeededBooking(
            GetRoom(301), Actor("family.guest@velora.com"),
            todayBd.AddDays(-1), todayBd.AddDays(3),
            BookingStatus.CheckedIn, "Website", "SSLCommerz (MasterCard)", isPaid: true,
            offer: familyOffer, guestsCount: 4, specialRequests: "Baby crib and children's bedtime warm milk requested");

        folioCharges.Add(new FolioCharge
        {
            BookingId = active301.Id,
            Description = "Same-Day Family Express Laundry Bag (4 garments)",
            Category = "Laundry",
            Quantity = 1,
            UnitPrice = 850m,
            Amount = 850m,
            PostedByUserId = fd2.Id,
            ChargeDate = nowUtc.AddHours(-6),
            CreatedAt = nowUtc.AddHours(-6)
        });

        roomServiceOrders.Add(new RoomServiceOrder
        {
            OrderNumber = $"ORD-{orderSeq++}",
            BookingId = active301.Id,
            Destination = "Room 301",
            ItemsSummary = "2x Belgian Waffles & Wild Berries, 2x Fresh Rajshahi Mango Smoothie",
            TotalAmount = 2600m,
            Status = "Pending",
            PaymentStatus = "RoomCharge",
            PaymentMethod = "RoomCharge",
            OrderCategory = "Snacks & Refreshment",
            OrderTime = nowUtc.AddMinutes(-12)
        });

        // Room 601 (VIP Tariq Al-Mansoor): Penthouse VIP stay + InPreparation VIP dinner
        var active601 = CreateSeededBooking(
            GetRoom(601), Actor("vip.guest@velora.com"),
            todayBd.AddDays(-2), todayBd.AddDays(2),
            BookingStatus.CheckedIn, "Website", "SSLCommerz (VISA)", isPaid: true,
            guestsCount: 2, specialRequests: "Diplomatic VIP protocol — extra sparkling water and fruit platter");

        roomServiceOrders.Add(new RoomServiceOrder
        {
            OrderNumber = $"ORD-{orderSeq++}",
            BookingId = active601.Id,
            Destination = "Room 601",
            ItemsSummary = "2x Pan-Seared Norwegian Salmon, 1x Greek Yogurt & Pistachio Honey Bowl",
            TotalAmount = 5480m,
            Status = "InPreparation",
            PaymentStatus = "Paid",
            PaymentMethod = "Card",
            OrderCategory = "VIP Amenities",
            OrderTime = nowUtc.AddMinutes(-18)
        });

        // Standalone Restaurant Table orders (gives F&B Restaurant Manager variety)
        roomServiceOrders.Add(new RoomServiceOrder
        {
            OrderNumber = $"ORD-{orderSeq++}",
            BookingId = null,
            Destination = "The Velora Bistro — Table 4",
            ItemsSummary = "2x Prime Wagyu Beef Burger, 2x Parmesan Truffle Fries, 2x Fresh Rajshahi Mango Smoothie",
            TotalAmount = 5500m,
            Status = "OutForDelivery",
            PaymentStatus = "PendingPayment",
            PaymentMethod = "Cash",
            OrderCategory = "Restaurant",
            OrderTime = nowUtc.AddMinutes(-9)
        });

        // Room 101 (Walk-in paid cash guest via Front Desk Staff)
        CreateSeededBooking(
            GetRoom(101), Actor("new.guest@velora.com"),
            todayBd.AddDays(-1), todayBd.AddDays(1),
            BookingStatus.CheckedIn, "WalkIn", "Cash", isPaid: true, createdByStaffId: fd1.Id,
            guestsCount: 1, specialRequests: "Walk-in direct check-in by Tariqul Islam");

        // =========================================================================
        // 5. ARRIVALS EXPECTED TODAY (Confirmed, CheckInDate == todayBd)
        // =========================================================================
        CreateSeededBooking(
            GetRoom(202), Actor("arrival.guest@velora.com"),
            todayBd, todayBd.AddDays(3),
            BookingStatus.Confirmed, "Website", "SSLCommerz (VISA)", isPaid: true,
            offer: deluxeOffer, guestsCount: 2, arrivalTime: "3:00 PM",
            specialRequests: "Anniversary setup with flower petals requested");

        CreateSeededBooking(
            GetRoom(102), Actor("pending.guest@velora.com"),
            todayBd, todayBd.AddDays(2),
            BookingStatus.Confirmed, "Phone", "Pay at Hotel", isPaid: false, createdByStaffId: fd2.Id,
            guestsCount: 1, arrivalTime: "4:30 PM",
            specialRequests: "Room 102 awaiting final Housekeeping Inspection pass");

        CreateSeededBooking(
            GetRoom(302), Actor("silver.guest@velora.com"),
            todayBd, todayBd.AddDays(4),
            BookingStatus.Confirmed, "Website", "SSLCommerz (MasterCard)", isPaid: true,
            offer: familyOffer, guestsCount: 3, arrivalTime: "6:00 PM",
            specialRequests: "Extra towels upon arrival");

        // =========================================================================
        // 6. UPCOMING FUTURE RESERVATIONS (Tape Chart Coverage Days +2 to +24)
        // =========================================================================
        // guest@velora.com future stays -> allows live testing of 100% refund & 50% refund cancellation quotes!
        CreateSeededBooking(
            GetRoom(403), Actor("guest@velora.com"),
            todayBd.AddDays(10), todayBd.AddDays(13),
            BookingStatus.Confirmed, "Website", "SSLCommerz (VISA)", isPaid: true,
            guestsCount: 2, arrivalTime: "2:00 PM",
            specialRequests: "Upcoming corporate strategy stay — 100% refundable window");

        CreateSeededBooking(
            GetRoom(204), Actor("guest@velora.com"),
            todayBd.AddDays(4), todayBd.AddDays(6),
            BookingStatus.Confirmed, "Website", "SSLCommerz (bKash)", isPaid: true,
            guestsCount: 2, arrivalTime: "3:00 PM",
            specialRequests: "Mid-week getaway stay — 50% refundable tier");

        CreateSeededBooking(
            GetRoom(502), Actor("vip.guest@velora.com"),
            todayBd.AddDays(6), todayBd.AddDays(10),
            BookingStatus.Confirmed, "Website", "SSLCommerz (VISA)", isPaid: true, offer: suiteOffer);

        CreateSeededBooking(
            GetRoom(303), Actor("family.guest@velora.com"),
            todayBd.AddDays(8), todayBd.AddDays(12),
            BookingStatus.Confirmed, "Website", "SSLCommerz (VISA)", isPaid: true, offer: familyOffer, guestsCount: 4);

        CreateSeededBooking(
            GetRoom(602), Actor("platinum.guest@velora.com"),
            todayBd.AddDays(5), todayBd.AddDays(9),
            BookingStatus.Confirmed, "Corporate", "BankTransfer", isPaid: true, createdByStaffId: fm.Id);

        CreateSeededBooking(
            GetRoom(201), Actor("new.guest@velora.com"),
            todayBd.AddDays(3), todayBd.AddDays(5),
            BookingStatus.Confirmed, "Website", "SSLCommerz (VISA)", isPaid: true, offer: deluxeOffer);

        await context.Bookings.AddRangeAsync(bookings);
        await context.FolioCharges.AddRangeAsync(folioCharges);
        await context.FolioPayments.AddRangeAsync(folioPayments);
        await context.FinanceTransactions.AddRangeAsync(financeTxns);
        await context.LoyaltyTransactions.AddRangeAsync(loyaltyTxns);
        await context.RoomServiceOrders.AddRangeAsync(roomServiceOrders);
        await context.Reviews.AddRangeAsync(reviews);

        // =========================================================================
        // 7. ROOM STATUSES + HOUSEKEEPING + MAINTENANCE + LOST&FOUND + STAFF TASKS
        // =========================================================================
        foreach (var room in rooms)
        {
            room.Status = Statuses.Available;
        }

        // Exact 7 Occupied rooms matching CheckedIn bookings
        foreach (var occNum in new[] { 101, 103, 205, 301, 401, 501, 601 })
        {
            GetRoom(occNum).Status = Statuses.Occupied;
        }
        // Exact 3 Cleaning rooms
        foreach (var clnNum in new[] { 102, 104, 204 })
        {
            GetRoom(clnNum).Status = Statuses.Cleaning;
        }
        // Exact 2 Maintenance rooms (zero today/future bookings scheduled!)
        foreach (var mntNum in new[] { 105, 305 })
        {
            GetRoom(mntNum).Status = Statuses.Maintenance;
        }
        // Exact 1 Blocked room (zero today/future bookings scheduled!)
        GetRoom(605).Status = Statuses.Blocked;

        // Recompute authentic room ratings & review counts
        var reviewLookup = reviews.GroupBy(r => r.RoomId).ToDictionary(g => g.Key, g => g.ToList());
        foreach (var room in rooms)
        {
            if (reviewLookup.TryGetValue(room.Id, out var rList) && rList.Count > 0)
            {
                room.TotalReviews = rList.Count;
                room.AverageRating = Math.Round(rList.Average(r => r.Rating), 2);
            }
            else
            {
                room.TotalReviews = 0;
                room.AverageRating = 0;
            }
        }

        var hkDept = people.DepartmentsByCode.GetValueOrDefault("HKP");
        var mntDept = people.DepartmentsByCode.GetValueOrDefault("MNT");
        var fdoDept = people.DepartmentsByCode.GetValueOrDefault("FDO");
        var fnbDept = people.DepartmentsByCode.GetValueOrDefault("FNB");
        var finDept = people.DepartmentsByCode.GetValueOrDefault("FIN");

        var staffTasks = new List<StaffTask>();
        var hkTasks = new List<HousekeepingTask>();
        var mntOrders = new List<MaintenanceWorkOrder>();

        void AddHousekeepingWithTask(int roomNum, string priority, string status, ApplicationUser attendant, ApplicationUser assigner, string dueTime, string notes, int hoursAgo, bool done = false)
        {
            var r = GetRoom(roomNum);
            var stId = Guid.NewGuid();
            var hkId = Guid.NewGuid();

            hkTasks.Add(new HousekeepingTask
            {
                Id = hkId,
                RoomId = r.Id,
                RoomNumber = r.RoomNumber,
                RoomCategory = r.Category,
                Priority = priority,
                Status = status,
                AssignedAttendant = attendant.FullName,
                AssignedUserId = attendant.Id,
                AssignedByUserId = assigner.Id,
                StaffTaskId = stId,
                Notes = notes,
                DueTime = dueTime,
                IsOverdue = false,
                CreatedAt = nowUtc.AddHours(-hoursAgo),
                CompletedAt = done ? nowUtc.AddHours(-1) : null
            });

            staffTasks.Add(new StaffTask
            {
                Id = stId,
                Title = $"Housekeeping Room #{r.RoomNumber} ({r.Category})",
                Description = notes,
                Category = "Housekeeping",
                Priority = priority,
                Status = done ? "Done" : (status == "Pending" ? "Pending" : "InProgress"),
                DepartmentId = hkDept?.Id,
                AssignedToUserId = attendant.Id,
                AssignedByUserId = assigner.Id,
                LinkedEntityType = "HousekeepingTask",
                LinkedEntityId = hkId.ToString(),
                DueAt = nowUtc.AddHours(2),
                CompletedAt = done ? nowUtc.AddHours(-1) : null,
                CreatedAt = nowUtc.AddHours(-hoursAgo)
            });
        }

        AddHousekeepingWithTask(102, "Urgent", "Inspection", hk1, hkm, "1:30 PM",
            "Turnover ready for Floor Supervisor final inspection prior to 4:30 PM Samiul Hoque check-in.", 3);
        AddHousekeepingWithTask(104, "High", "Pending", hk2, hkm, "2:30 PM",
            "Full strip-down, steam sanitization, and fresh percale linen reset.", 2);
        AddHousekeepingWithTask(204, "Normal", "InProgress", hk2, hkm, "3:30 PM",
            "Deep window & balcony glass detailing before weekend arrival.", 1);
        AddHousekeepingWithTask(501, "High", "Pending", hk1, fm, "4:00 PM",
            "[Guest Request - Housekeeping] Ayaan Siddiqui requested 2 extra feather-free pillows and crisp bathrobes.", 1);
        AddHousekeepingWithTask(202, "Normal", "Clean", hk1, hkm, "11:30 AM",
            "Cleared Clean for today's VIP anniversary arrival (Nabilah Rahman).", 6, done: true);

        void AddMaintenanceWithTask(int? roomNum, string location, string title, string severity, string status, ApplicationUser tech, ApplicationUser assigner, decimal estCost, string desc, int hoursAgo, bool resolved = false)
        {
            var r = roomNum.HasValue ? GetRoom(roomNum.Value) : null;
            var stId = Guid.NewGuid();
            var woId = Guid.NewGuid();

            mntOrders.Add(new MaintenanceWorkOrder
            {
                Id = woId,
                RoomId = r?.Id,
                Title = title,
                Location = r != null ? $"Room {r.RoomNumber}" : location,
                Severity = severity,
                Status = status,
                AssignedTechnician = tech.FullName,
                AssignedUserId = tech.Id,
                AssignedByUserId = assigner.Id,
                StaffTaskId = stId,
                EstimatedCost = estCost,
                Description = desc,
                ReportedAt = nowUtc.AddHours(-hoursAgo),
                ResolvedAt = resolved ? nowUtc.AddHours(-2) : null
            });

            staffTasks.Add(new StaffTask
            {
                Id = stId,
                Title = $"Maintenance: {title} ({(r != null ? $"Room #{r.RoomNumber}" : location)})",
                Description = desc,
                Category = "Maintenance",
                Priority = severity is "Critical" or "High" ? "Urgent" : "Normal",
                Status = resolved ? "Done" : (status == "Open" ? "Pending" : "InProgress"),
                DepartmentId = mntDept?.Id,
                AssignedToUserId = tech.Id,
                AssignedByUserId = assigner.Id,
                LinkedEntityType = "MaintenanceWorkOrder",
                LinkedEntityId = woId.ToString(),
                DueAt = nowUtc.AddHours(4),
                CompletedAt = resolved ? nowUtc.AddHours(-2) : null,
                CreatedAt = nowUtc.AddHours(-hoursAgo)
            });
        }

        AddMaintenanceWithTask(105, "Room 105", "HVAC Thermostat Sensor Not Cooling", "High", "InProgress",
            mnt1, mntMgr, 3800m, "Thermostat fixed at 26°C. Replacing thermistor board and recharging coolant pressure.", 5);
        AddMaintenanceWithTask(305, "Room 305", "Master Bath High-Pressure Supply Valve Leak", "Critical", "PendingParts",
            mnt2, mntMgr, 6200m, "Isolated bathroom riser. Heavy-duty brass mixing valve ordered from Savar supplier.", 9);
        AddMaintenanceWithTask(null, "2nd Floor Corridor East", "Replace Flickering Emergency Exit LED Lamp", "Low", "Open",
            mnt1, mntMgr, 1200m, "Periodic driver flicker noticed during evening floor inspection.", 14);
        AddMaintenanceWithTask(304, "Room 304", "Smart Door Lock RFID Coil Recalibration", "Medium", "Resolved",
            mnt2, fd1, 1500m, "Recalibrated reader coil and replaced lithium battery pack. [Resolved] Verified 10/10 reads.", 36, resolved: true);

        // Additional Departmental StaffTasks across FrontDesk, Restaurant, Finance
        staffTasks.AddRange([
            new StaffTask
            {
                Title = "Prepare VIP Welcome Keycards & Early Arrival Packets",
                Description = "Verify NID scans and encode pre-arrival keycards for today's scheduled Deluxe & Family check-ins.",
                Category = "FrontDesk",
                Priority = "High",
                Status = "Pending",
                DepartmentId = fdoDept?.Id,
                AssignedToUserId = fd1.Id,
                AssignedByUserId = fm.Id,
                DueAt = nowUtc.AddHours(2),
                CreatedAt = nowUtc.AddHours(-1)
            },
            new StaffTask
            {
                Title = "Confirm Airport Chauffeur Manifest for Evening Corporate Arrivals",
                Description = "Call concierge desk and log flight ETAs into the arrivals board before shift handover.",
                Category = "FrontDesk",
                Priority = "Normal",
                Status = "InProgress",
                DepartmentId = fdoDept?.Id,
                AssignedToUserId = fd1.Id,
                AssignedByUserId = fm.Id,
                DueAt = nowUtc.AddHours(4),
                CreatedAt = nowUtc.AddHours(-3)
            },
            new StaffTask
            {
                Title = "Prepare Anniversary Rose Petal & Welcome Amenities for Room #202",
                Description = "Coordinate with Housekeeping for Nabilah Rahman's 3:00 PM check-in.",
                Category = "FrontDesk",
                Priority = "High",
                Status = "InProgress",
                DepartmentId = fdoDept?.Id,
                AssignedToUserId = fd2.Id,
                AssignedByUserId = fm.Id,
                DueAt = nowUtc.AddHours(3),
                CreatedAt = nowUtc.AddHours(-2)
            },
            new StaffTask
            {
                Title = "Restock Lavazza Espresso Beans & Salmon Cold Chain Inventory",
                Description = "Place supplier PO once Finance disburses FRQ-2026-005.",
                Category = "Restaurant",
                Priority = "Urgent",
                Status = "Pending",
                DepartmentId = fnbDept?.Id,
                AssignedToUserId = fnb2.Id,
                AssignedByUserId = fnbMgr.Id,
                DueAt = nowUtc.AddHours(5),
                CreatedAt = nowUtc.AddHours(-1)
            },
            new StaffTask
            {
                Title = "Reconcile Monthly SSLCommerz Sandbox Gateway Settlements",
                Description = "Cross-verify BankTransactionId entries against FolioPayments prior to current payroll run.",
                Category = "Finance",
                Priority = "Normal",
                Status = "InProgress",
                DepartmentId = finDept?.Id,
                AssignedToUserId = fin1.Id,
                AssignedByUserId = finMgr.Id,
                DueAt = nowUtc.AddDays(1),
                CreatedAt = nowUtc.AddHours(-7)
            }
        ]);

        var lostAndFound = new[]
        {
            new LostAndFoundItem
            {
                ItemName = "Full-Grain Leather Passport Cover & Boarding Pass",
                Description = "Dark brown monogrammed leather wallet found inside nightstand drawer.",
                LocationFound = "Room 104",
                RoomId = GetRoom(104).Id,
                FoundByName = hk1.FullName,
                FoundByUserId = hk1.Id,
                DateFound = nowUtc.AddDays(-1),
                Status = "Stored",
                Notes = "Secured in Housekeeping Chief Vault shelf B-04."
            },
            new LostAndFoundItem
            {
                ItemName = "Apple AirPods Pro (2nd Gen) Charging Case",
                Description = "Silicone navy case left near velvet banquette.",
                LocationFound = "Lobby Lounge Seating",
                FoundByName = fd2.FullName,
                FoundByUserId = fd2.Id,
                DateFound = nowUtc.AddHours(-12),
                Status = "Stored",
                Notes = "28% charge remaining when logged."
            },
            new LostAndFoundItem
            {
                ItemName = "Ray-Ban Polarized Wayfarer Sunglasses",
                Description = "Black acetate frames left on veranda lounge table.",
                LocationFound = "Room 601",
                RoomId = GetRoom(601).Id,
                FoundByName = hk2.FullName,
                FoundByUserId = hk2.Id,
                DateFound = nowUtc.AddDays(-14),
                Status = "Claimed",
                ClaimedByGuestName = "Tariq Al-Mansoor",
                ClaimedByContact = "+971 50-884-2190",
                ClaimedAt = nowUtc.AddDays(-12)
            },
            new LostAndFoundItem
            {
                ItemName = "MacBook Pro 96W USB-C Power Adapter",
                Description = "White GaN brick with braided cable labeled 'Sanzida'.",
                LocationFound = "Room 502",
                RoomId = GetRoom(502).Id,
                FoundByName = hk1.FullName,
                FoundByUserId = hk1.Id,
                DateFound = nowUtc.AddDays(-20),
                Status = "Claimed",
                ClaimedByGuestName = "Sanzida Karim",
                ClaimedByContact = "+880 1819-440203",
                ClaimedAt = nowUtc.AddDays(-18)
            },
            new LostAndFoundItem
            {
                ItemName = "Compact Charcoal Windproof Umbrella",
                Description = "Unclaimed umbrella beyond 90-day custody window.",
                LocationFound = "Atrium Concierge Rack",
                FoundByName = fd1.FullName,
                FoundByUserId = fd1.Id,
                DateFound = nowUtc.AddDays(-95),
                Status = "Disposed",
                Notes = "Donated per 90-day policy."
            }
        };

        await context.HousekeepingTasks.AddRangeAsync(hkTasks);
        await context.MaintenanceWorkOrders.AddRangeAsync(mntOrders);
        await context.StaffTasks.AddRangeAsync(staffTasks);
        await context.LostAndFoundItems.AddRangeAsync(lostAndFound);

        // =========================================================================
        // 8. CONTACT INQUIRIES, TARGETED NOTIFICATIONS, AUDIT, SYSTEM & CLIENT LOGS
        // =========================================================================
        await SeedCommunicationsAndLogsAsync(context, people, bookings, rooms, adminUser, fm, finMgr, hkm, fnbMgr, nowUtc);
        await context.SaveChangesAsync();
    }

    private static async Task SeedInventoryAndMovementsAsync(
        ApplicationDbContext context,
        SeededPeopleContext people,
        ApplicationUser finMgr,
        ApplicationUser hkm,
        ApplicationUser fnbMgr,
        ApplicationUser fd1,
        DateTime nowUtc)
    {
        if (await context.InventoryItems.AnyAsync())
            return;

        var hkDept = people.DepartmentsByCode.GetValueOrDefault("HKP")?.Id;
        var mntDept = people.DepartmentsByCode.GetValueOrDefault("MNT")?.Id;
        var fnbDept = people.DepartmentsByCode.GetValueOrDefault("FNB")?.Id;
        var fdoDept = people.DepartmentsByCode.GetValueOrDefault("FDO")?.Id;
        var finDept = people.DepartmentsByCode.GetValueOrDefault("FIN")?.Id;

        var items = new List<InventoryItem>
        {
            new() { Sku = "INV-HK-001", ItemName = "Luxury Egyptian Cotton Bath Towels", Category = "Linens", DepartmentId = hkDept, DepartmentScope = "HotelService", CurrentStock = 18, ReorderThreshold = 25, UnitOfMeasure = "Sets", UnitCost = 1450m, SupplierName = "Bengal Heritage Looms Ltd.", Notes = "Low stock — restock PR submitted." },
            new() { Sku = "INV-HK-002", ItemName = "Botanical Shampoo & Body Wash (300ml)", Category = "Housekeeping Supplies", DepartmentId = hkDept, DepartmentScope = "HotelService", CurrentStock = 12, ReorderThreshold = 40, UnitOfMeasure = "Bottles", UnitCost = 420m, SupplierName = "Sylhet Botanicals", Notes = "Reorder queued this week." },
            new() { Sku = "INV-HK-003", ItemName = "King Bed Fine Percale Sheet Sets", Category = "Linens", DepartmentId = hkDept, DepartmentScope = "HotelService", CurrentStock = 54, ReorderThreshold = 25, UnitOfMeasure = "Sets", UnitCost = 2200m, SupplierName = "Bengal Heritage Looms Ltd." },
            new() { Sku = "INV-HK-004", ItemName = "Hospital-Grade Room Sanitizer (5L)", Category = "Housekeeping Supplies", DepartmentId = hkDept, DepartmentScope = "HotelService", CurrentStock = 16, ReorderThreshold = 10, UnitOfMeasure = "Cans", UnitCost = 950m, SupplierName = "MedCare Hygiene BD" },
            new() { Sku = "INV-MT-001", ItemName = "Brass High-Pressure Mixing Valves & HVAC Relays", Category = "Engineering Spares", DepartmentId = mntDept, DepartmentScope = "HotelService", CurrentStock = 3, ReorderThreshold = 6, UnitOfMeasure = "Kits", UnitCost = 4800m, SupplierName = "Dhaka Industrial Fittings" },

            new() { Sku = "INV-FB-001", ItemName = "Lavazza Super Crema Espresso Beans (1kg)", Category = "Food & Beverage", DepartmentId = fnbDept, DepartmentScope = "Restaurant", CurrentStock = 0, ReorderThreshold = 8, UnitOfMeasure = "Bags", UnitCost = 2800m, SupplierName = "EuroGourmet Imports", Notes = "Out of stock — pending Finance fund disbursement." },
            new() { Sku = "INV-FB-002", ItemName = "Fresh Norwegian Atlantic Salmon Fillets", Category = "Food & Beverage", DepartmentId = fnbDept, DepartmentScope = "Restaurant", CurrentStock = 24, ReorderThreshold = 12, UnitOfMeasure = "Portions", UnitCost = 1150m, SupplierName = "Nordic Cold Chain BD" },
            new() { Sku = "INV-FB-003", ItemName = "Sparkling Spring Water Glass (750ml)", Category = "Beverages", DepartmentId = fnbDept, DepartmentScope = "Restaurant", CurrentStock = 110, ReorderThreshold = 40, UnitOfMeasure = "Bottles", UnitCost = 120m, SupplierName = "Velora Beverage Dist." },
            new() { Sku = "INV-FB-004", ItemName = "Australian Wagyu Burger Patties (200g)", Category = "Food & Beverage", DepartmentId = fnbDept, DepartmentScope = "Restaurant", CurrentStock = 7, ReorderThreshold = 15, UnitOfMeasure = "Packs", UnitCost = 920m, SupplierName = "Prime Cut Dhaka" },

            new() { Sku = "INV-FD-001", ItemName = "RFID Contactless Guest Keycards (Velora Gold Print)", Category = "Guest Stationery", DepartmentId = fdoDept, DepartmentScope = "FrontDesk", CurrentStock = 42, ReorderThreshold = 100, UnitOfMeasure = "Cards", UnitCost = 95m, SupplierName = "SmartAccess Solutions", Notes = "Below minimum 100 card buffer." },
            new() { Sku = "INV-FD-002", ItemName = "Velvet Keycard Sleeves & Arrival Pens", Category = "Guest Stationery", DepartmentId = fdoDept, DepartmentScope = "FrontDesk", CurrentStock = 180, ReorderThreshold = 75, UnitOfMeasure = "Sets", UnitCost = 45m, SupplierName = "Aranya Print Studio" },

            new() { Sku = "INV-FN-001", ItemName = "Thermal POS Cashier Rolls & Folio Watermark Paper", Category = "Office Supplies", DepartmentId = finDept, DepartmentScope = "Finance", CurrentStock = 36, ReorderThreshold = 15, UnitOfMeasure = "Packs", UnitCost = 340m, SupplierName = "Motijheel Paper Mart" }
        };

        await context.InventoryItems.AddRangeAsync(items);
        await context.SaveChangesAsync();

        var movements = new List<InventoryMovement>
        {
            new() { InventoryItemId = items[0].Id, Type = "Restock", QuantityDelta = 30, StockBefore = 8, StockAfter = 38, UnitCost = 1450m, Reason = "Monthly textile delivery GRN-441", PerformedByUserId = hkm.Id, CreatedAt = nowUtc.AddDays(-25) },
            new() { InventoryItemId = items[0].Id, Type = "Consume", QuantityDelta = -20, StockBefore = 38, StockAfter = 18, UnitCost = 1450m, Reason = "Damaged linen retirement & Suite refresh", PerformedByUserId = hkm.Id, CreatedAt = nowUtc.AddDays(-6) },
            new() { InventoryItemId = items[1].Id, Type = "Consume", QuantityDelta = -18, StockBefore = 30, StockAfter = 12, UnitCost = 420m, Reason = "Daily bathroom amenity replenishment across floors 1–6", PerformedByUserId = hkm.Id, CreatedAt = nowUtc.AddDays(-3) },
            new() { InventoryItemId = items[5].Id, Type = "Consume", QuantityDelta = -6, StockBefore = 6, StockAfter = 0, UnitCost = 2800m, Reason = "Consumed in Bistro espresso & weekend summit catering", PerformedByUserId = fnbMgr.Id, CreatedAt = nowUtc.AddDays(-2) },
            new() { InventoryItemId = items[6].Id, Type = "Restock", QuantityDelta = 36, StockBefore = 6, StockAfter = 42, UnitCost = 1150m, Reason = "Fresh Nordic cold-chain shipment received (PO-882)", PerformedByUserId = fnbMgr.Id, CreatedAt = nowUtc.AddDays(-8) },
            new() { InventoryItemId = items[6].Id, Type = "Consume", QuantityDelta = -18, StockBefore = 42, StockAfter = 24, UnitCost = 1150m, Reason = "In-room dining salmon orders & executive dinner service", PerformedByUserId = fnbMgr.Id, CreatedAt = nowUtc.AddDays(-1) },
            new() { InventoryItemId = items[9].Id, Type = "Consume", QuantityDelta = -58, StockBefore = 100, StockAfter = 42, UnitCost = 95m, Reason = "Monthly check-in card issuance", PerformedByUserId = fd1.Id, CreatedAt = nowUtc.AddDays(-4) },
            new() { InventoryItemId = items[11].Id, Type = "Restock", QuantityDelta = 24, StockBefore = 12, StockAfter = 36, UnitCost = 340m, Reason = "Quarterly cashier roll replenishment", PerformedByUserId = finMgr.Id, CreatedAt = nowUtc.AddDays(-15) }
        };

        await context.InventoryMovements.AddRangeAsync(movements);
        await context.SaveChangesAsync();
    }

    private static async Task SeedFundRequestsAndPayrollAndUtilitiesAsync(
        ApplicationDbContext context,
        SeededPeopleContext people,
        ApplicationUser finMgr,
        ApplicationUser hkm,
        ApplicationUser mntMgr,
        ApplicationUser fnbMgr,
        ApplicationUser fd1,
        ApplicationUser fm,
        DateOnly todayBd,
        DateTime nowUtc)
    {
        var hkDept = people.DepartmentsByCode.GetValueOrDefault("HKP");
        var mntDept = people.DepartmentsByCode.GetValueOrDefault("MNT");
        var fnbDept = people.DepartmentsByCode.GetValueOrDefault("FNB");
        var fdoDept = people.DepartmentsByCode.GetValueOrDefault("FDO");

        // 1. Fund Requests & matching FinanceTransactions for Disbursed entries
        if (!await context.FundRequests.AnyAsync())
        {
            var disbursedTx1 = new FinanceTransaction
            {
                Id = Guid.NewGuid(),
                Type = "Expense",
                Category = "FundRequest",
                Title = "Disbursed FRQ-2026-001: Nordic Salmon & Cold-Chain Refill",
                Description = "Approved executive kitchen seafood restock (FNB).",
                Amount = 41400m,
                PaymentMethod = "BankTransfer",
                DepartmentId = fnbDept?.Id,
                ReferenceType = "FundRequest",
                ReferenceId = "FRQ-2026-001",
                RecordedByUserId = finMgr.Id,
                TransactionDate = nowUtc.AddDays(-10),
                CreatedAt = nowUtc.AddDays(-10)
            };

            var disbursedTx2 = new FinanceTransaction
            {
                Id = Guid.NewGuid(),
                Type = "Expense",
                Category = "FundRequest",
                Title = "Disbursed FRQ-2026-002: HVAC Chiller Compressor & Sensor Kit",
                Description = "Urgent engineering spare parts procurement (MNT).",
                Amount = 28500m,
                PaymentMethod = "BankTransfer",
                DepartmentId = mntDept?.Id,
                ReferenceType = "FundRequest",
                ReferenceId = "FRQ-2026-002",
                RecordedByUserId = finMgr.Id,
                TransactionDate = nowUtc.AddDays(-22),
                CreatedAt = nowUtc.AddDays(-22)
            };

            await context.FinanceTransactions.AddRangeAsync(disbursedTx1, disbursedTx2);

            FundRequest[] requests =
            [
                new()
                {
                    RequestCode = "FRQ-2026-001",
                    Title = "Atlantic Salmon & Premium Kitchen Cold-Chain Procurement",
                    Description = "Weekly restock for Norwegian salmon fillets, Wagyu beef trim, and truffle butter.",
                    Category = "KitchenSupplies",
                    Amount = 41400m,
                    DepartmentId = fnbDept?.Id,
                    DepartmentName = fnbDept?.Name ?? "Restaurant & F&B",
                    RequestedByUserId = fnbMgr.Id,
                    Status = "Disbursed",
                    ReviewedByUserId = finMgr.Id,
                    ReviewedAt = nowUtc.AddDays(-10),
                    DisbursementNotes = "Settled directly to Nordic Cold Chain BD via BEFTN.",
                    FinanceTransactionId = disbursedTx1.Id,
                    CreatedAt = nowUtc.AddDays(-12),
                    UpdatedAt = nowUtc.AddDays(-10)
                },
                new()
                {
                    RequestCode = "FRQ-2026-002",
                    Title = "HVAC Thermostat Controllers & R-410A Refrigerant Cylinders",
                    Description = "Preventive maintenance components for Floor 1–3 suites.",
                    Category = "Maintenance",
                    Amount = 28500m,
                    DepartmentId = mntDept?.Id,
                    DepartmentName = mntDept?.Name ?? "Maintenance & Engineering",
                    RequestedByUserId = mntMgr.Id,
                    Status = "Disbursed",
                    ReviewedByUserId = finMgr.Id,
                    ReviewedAt = nowUtc.AddDays(-22),
                    DisbursementNotes = "Disbursed against invoice #DH-9021.",
                    FinanceTransactionId = disbursedTx2.Id,
                    CreatedAt = nowUtc.AddDays(-24),
                    UpdatedAt = nowUtc.AddDays(-22)
                },
                new()
                {
                    RequestCode = "FRQ-2026-003",
                    Title = "Egyptian Cotton Bath Towels & Botanical Amenity Restock",
                    Description = "Urgent replenishment for low-stock INV-HK-001 (18 sets left) and INV-HK-002 (12 bottles left).",
                    Category = "HousekeepingSupplies",
                    Amount = 52400m,
                    DepartmentId = hkDept?.Id,
                    DepartmentName = hkDept?.Name ?? "Housekeeping",
                    RequestedByUserId = hkm.Id,
                    Status = "Approved",
                    ReviewedByUserId = finMgr.Id,
                    ReviewedAt = nowUtc.AddDays(-1),
                    DisbursementNotes = "Approved by Financial Controller — awaiting bank disbursement transfer.",
                    CreatedAt = nowUtc.AddDays(-2),
                    UpdatedAt = nowUtc.AddDays(-1)
                },
                new()
                {
                    RequestCode = "FRQ-2026-004",
                    Title = "Lavazza Super Crema Espresso Beans & Wagyu Patties Restock",
                    Description = "Critical out-of-stock espresso replenishment (0 bags remaining) plus Wagyu burger stock.",
                    Category = "InventoryPurchase",
                    Amount = 46800m,
                    DepartmentId = fnbDept?.Id,
                    DepartmentName = fnbDept?.Name ?? "Restaurant & F&B",
                    RequestedByUserId = fnbMgr.Id,
                    Status = "Pending",
                    CreatedAt = nowUtc.AddHours(-16),
                    UpdatedAt = nowUtc.AddHours(-16)
                },
                new()
                {
                    RequestCode = "FRQ-2026-005",
                    Title = "Gold-Embossed Contactless RFID Guest Keycards (500 pcs)",
                    Description = "Front desk RFID stock dipped to 42 cards; batch order required this week.",
                    Category = "Operations",
                    Amount = 47500m,
                    DepartmentId = fdoDept?.Id,
                    DepartmentName = fdoDept?.Name ?? "Front Desk",
                    RequestedByUserId = fm.Id,
                    Status = "Pending",
                    CreatedAt = nowUtc.AddHours(-6),
                    UpdatedAt = nowUtc.AddHours(-6)
                },
                new()
                {
                    RequestCode = "FRQ-2026-006",
                    Title = "Atrium Decorative Fountain Lighting Upgrade",
                    Description = "Non-essential aesthetic LED waterfall frame replacement.",
                    Category = "Other",
                    Amount = 95000m,
                    DepartmentId = mntDept?.Id,
                    DepartmentName = mntDept?.Name ?? "Maintenance & Engineering",
                    RequestedByUserId = mntMgr.Id,
                    Status = "Rejected",
                    ReviewedByUserId = finMgr.Id,
                    ReviewedAt = nowUtc.AddDays(-7),
                    RejectionReason = "Deferred to next quarter CAPEX cycle; focus current budget on HVAC spares and Room 305 valve.",
                    CreatedAt = nowUtc.AddDays(-9),
                    UpdatedAt = nowUtc.AddDays(-7)
                }
            ];

            await context.FundRequests.AddRangeAsync(requests);
        }

        // 2. Historical Payroll (Past 2 full months + 2 executive payouts in current month)
        if (!await context.SalaryPayments.AnyAsync())
        {
            var nowBd = BdTimeHelper.NowBd();
            string[] pastPeriods =
            [
                nowBd.AddMonths(-2).ToString("yyyy-MM"),
                nowBd.AddMonths(-1).ToString("yyyy-MM")
            ];
            var currentPeriod = nowBd.ToString("yyyy-MM");

            var salaries = new List<SalaryPayment>();
            var payrollTxns = new List<FinanceTransaction>();

            void AddSalaryPayout(StaffMember stf, string period, DateTime paidAtUtc, string note)
            {
                var baseSal = stf.Salary ?? 35000m;
                var net = Math.Max(0m, baseSal + stf.BonusAllowance - stf.Deductions);
                var ftId = Guid.NewGuid();
                var spId = Guid.NewGuid();

                payrollTxns.Add(new FinanceTransaction
                {
                    Id = ftId,
                    Type = "Expense",
                    Category = "Payroll",
                    Title = $"Salary {period}: {stf.FullName} ({stf.StaffCode})",
                    Description = $"{stf.PaymentMethod} payroll disbursement ({note})",
                    Amount = net,
                    PaymentMethod = stf.PaymentMethod,
                    DepartmentId = stf.DepartmentId,
                    ReferenceType = "SalaryPayment",
                    ReferenceId = spId.ToString(),
                    RecordedByUserId = finMgr.Id,
                    TransactionDate = paidAtUtc,
                    CreatedAt = paidAtUtc
                });

                salaries.Add(new SalaryPayment
                {
                    Id = spId,
                    StaffMemberId = stf.Id,
                    UserId = stf.UserId,
                    PayPeriod = period,
                    BaseSalary = baseSal,
                    Bonus = stf.BonusAllowance,
                    Deductions = stf.Deductions,
                    NetAmount = net,
                    PaymentMethod = stf.PaymentMethod,
                    Status = "Paid",
                    Notes = note,
                    PaidByUserId = finMgr.Id,
                    FinanceTransactionId = ftId,
                    PaidAt = paidAtUtc,
                    CreatedAt = paidAtUtc
                });

                if (stf.LastPaidAt is null || stf.LastPaidAt < paidAtUtc)
                {
                    stf.LastPaidAt = paidAtUtc;
                }
            }

            foreach (var stf in people.StaffByCode.Values)
            {
                // Concierge STF-1008 hired 1 month ago so only paid last month
                for (int m = 0; m < pastPeriods.Length; m++)
                {
                    if (stf.StaffCode == "STF-1008" && m == 0)
                        continue;

                    var monthDate = nowBd.AddMonths(-(2 - m));
                    var payday = new DateTime(monthDate.Year, monthDate.Month, 27, 10, 0, 0, DateTimeKind.Utc);
                    if (payday > nowUtc) payday = nowUtc.AddDays(-2);
                    AddSalaryPayout(stf, pastPeriods[m], payday, $"Regular monthly payroll cycle {pastPeriods[m]}");
                }
            }

            // Early-cycle current month payroll settled for 2 admins (leaves 20 operational staff pending for live Pay/Bulk testing!)
            foreach (var earlyCode in new[] { "STF-1002", "STF-1003" })
            {
                if (people.StaffByCode.TryGetValue(earlyCode, out var earlyStaff))
                {
                    AddSalaryPayout(earlyStaff, currentPeriod, nowUtc.AddDays(-1), $"Early executive cycle disbursement {currentPeriod}");
                }
            }

            await context.FinanceTransactions.AddRangeAsync(payrollTxns);
            await context.SalaryPayments.AddRangeAsync(salaries);
        }

        // 3. Monthly Utilities & Facility Operations Expenses + Banquet Income
        if (!await context.FinanceTransactions.AnyAsync(f => f.Category == "Utility"))
        {
            FinanceTransaction[] generalLedger =
            [
                new() { Type = "Expense", Category = "Utility", Title = "DESCO Commercial Power Supply — Last Month", Description = "Main building chiller, elevators, and lighting.", Amount = 98500m, PaymentMethod = "BankTransfer", ReferenceType = "Manual", RecordedByUserId = finMgr.Id, TransactionDate = nowUtc.AddDays(-35), CreatedAt = nowUtc.AddDays(-35) },
                new() { Type = "Expense", Category = "Utility", Title = "WASA Water & Gigabit Dual-Fiber Internet", Description = "Monthly municipal water + redundant ISP links.", Amount = 32000m, PaymentMethod = "BankTransfer", ReferenceType = "Manual", RecordedByUserId = finMgr.Id, TransactionDate = nowUtc.AddDays(-29), CreatedAt = nowUtc.AddDays(-29) },
                new() { Type = "Expense", Category = "Utility", Title = "DESCO Commercial Electricity — Current Billing", Description = "Current period utility invoice settled via corporate portal.", Amount = 104200m, PaymentMethod = "BankTransfer", ReferenceType = "Manual", RecordedByUserId = finMgr.Id, TransactionDate = nowUtc.AddDays(-4), CreatedAt = nowUtc.AddDays(-4) },
                new() { Type = "Expense", Category = "Maintenance", Title = "Standby 250kVA Generator Diesel & Preventive Service", Description = "Quarterly load-bank check and 400L fuel top-up.", Amount = 44500m, PaymentMethod = "BankTransfer", DepartmentId = mntDept?.Id, ReferenceType = "Manual", RecordedByUserId = mntMgr.Id, TransactionDate = nowUtc.AddDays(-15), CreatedAt = nowUtc.AddDays(-15) },
                new() { Type = "Income", Category = "ManualIncome", Title = "Corporate Executive Gala & Conference Hall Booking", Description = "30-guest private executive boardroom luncheon & AV package.", Amount = 135000m, PaymentMethod = "BankTransfer", DepartmentId = fnbDept?.Id, ReferenceType = "Manual", RecordedByUserId = finMgr.Id, TransactionDate = nowUtc.AddDays(-18), CreatedAt = nowUtc.AddDays(-18) },
                new() { Type = "Income", Category = "ManualIncome", Title = "Savar Textile Summit Half-Day Banquet Event", Description = "Venue rental and afternoon tea service.", Amount = 88000m, PaymentMethod = "Card", DepartmentId = fnbDept?.Id, ReferenceType = "Manual", RecordedByUserId = fd1.Id, TransactionDate = nowUtc.AddDays(-5), CreatedAt = nowUtc.AddDays(-5) }
            ];

            await context.FinanceTransactions.AddRangeAsync(generalLedger);
        }

        await context.SaveChangesAsync();
    }

    private static async Task SeedCommunicationsAndLogsAsync(
        ApplicationDbContext context,
        SeededPeopleContext people,
        List<Booking> bookings,
        List<Room> rooms,
        ApplicationUser adminUser,
        ApplicationUser fm,
        ApplicationUser finMgr,
        ApplicationUser hkm,
        ApplicationUser fnbMgr,
        DateTime nowUtc)
    {
        if (!await context.ContactMessages.AnyAsync())
        {
            ContactMessage[] inquiries =
            [
                new() { FullName = "Dr. Nafis Chowdhury", Email = "nafis.corporate@example.com", Phone = "+880 1711-500111", Subject = "Corporate Group Block (12 Executive Rooms — Next Month)", Message = "We are hosting 12 regional directors near Savar EPZ and would like corporate breakfast-included group rates.", InquiryType = "reservation", Status = ContactStatus.Pending, CreatedAt = nowUtc.AddHours(-5) },
                new() { FullName = "Nabilah Rahman", Email = "arrival.guest@velora.com", Phone = "+880 1611-330208", Subject = "Anniversary Rose Setup Confirmation for Today", Message = "Could Front Desk please ensure the anniversary petals are arranged in Room #202 before 3:00 PM check-in?", InquiryType = "general", Status = ContactStatus.Pending, CreatedAt = nowUtc.AddHours(-3) },
                new() { FullName = "Tariq Al-Mansoor", Email = "vip.guest@velora.com", Phone = "+971 50-884-2190", Subject = "Late Check-Out Extension Request", Message = "My return flight departs midnight on departure day. Please advise availability for late checkout.", InquiryType = "reservation", Status = ContactStatus.Replied, ReplyMessage = "Dear Tariq, as an Executive VIP member we have noted complimentary late check-out until 4:00 PM on your Penthouse #601 folio.", RepliedBy = fm.FullName, RepliedAt = nowUtc.AddHours(-10), CreatedAt = nowUtc.AddHours(-14) },
                new() { FullName = "Sumona Akhter", Email = "sumona.events@example.com", Phone = "+880 1812-300400", Subject = "Private Family Dinner Setup Inquiry", Message = "Interested in a 15-person private family anniversary dinner menu at The Velora Bistro next Friday.", InquiryType = "events", Status = ContactStatus.Replied, ReplyMessage = "Chef Anton Rossi has shared our seasonal 4-course tasting menu options via email. We look forward to hosting your family!", RepliedBy = fnbMgr.FullName, RepliedAt = nowUtc.AddDays(-2), CreatedAt = nowUtc.AddDays(-3) },
                new() { FullName = "Rohan Chowdhury", Email = "silver.guest@velora.com", Phone = "+880 1911-720206", Subject = "Receipt Request for Previous Stay", Message = "Thank you for issuing the printed folio summary for my finance reimbursement team.", InquiryType = "feedback", Status = ContactStatus.Archived, ReplyMessage = "Archived following receipt dispatch.", RepliedBy = adminUser.FullName, RepliedAt = nowUtc.AddDays(-6), CreatedAt = nowUtc.AddDays(-8) }
            ];

            await context.ContactMessages.AddRangeAsync(inquiries);
        }

        if (!await context.Notifications.AnyAsync())
        {
            var gPrimary = people.UsersByEmail.GetValueOrDefault("guest@velora.com");
            var gVip = people.UsersByEmail.GetValueOrDefault("vip.guest@velora.com");

            var notifs = new List<Notification>
            {
                new() { UserId = gPrimary?.Id, TargetRole = Roles.Guest, Title = "Welcome In-House — Sovereign Suite #501", Message = "In-Room Dining & Housekeeping concierge requests are now active on your guest profile.", Type = "booking", Link = "/dining/in-room", IsRead = false, CreatedAt = nowUtc.AddHours(-8) },
                new() { UserId = gPrimary?.Id, TargetRole = Roles.Guest, Title = "Gold Tier Benefits Active (+10% Stay Savings)", Message = "Your Gold membership earns 1.25x points on every completed stay.", Type = "loyalty", Link = "/profile", IsRead = true, CreatedAt = nowUtc.AddDays(-5) },
                new() { UserId = gVip?.Id, TargetRole = Roles.Guest, Title = "VIP Butler Service Confirmed — Room #601", Message = "Airport transfer & late 4:00 PM check-out privilege noted for your Penthouse stay.", Type = "booking", Link = "/profile", IsRead = false, CreatedAt = nowUtc.AddHours(-9) },
                new() { UserId = fm.Id, TargetRole = Roles.FrontDeskManager, Title = "3 Arrivals & 2 Departures Scheduled Today", Message = "Room #205 has an unsettled dining & minibar balance (৳3,700) due before checkout.", Type = "booking", Link = "/pms/front-desk/cashier", IsRead = false, CreatedAt = nowUtc.AddHours(-2) },
                new() { UserId = hkm.Id, TargetRole = Roles.HotelServiceManager, Title = "Room #102 Awaiting Final Inspection", Message = "Floor Supervisor Fatema Begum marked Room #102 ready for supervisor verification before 4:30 PM arrival.", Type = "system", Link = "/pms/housekeeping", IsRead = false, CreatedAt = nowUtc.AddHours(-1) },
                new() { UserId = fnbMgr.Id, TargetRole = Roles.RestaurantManager, Title = "Critical Out-of-Stock Alert: Lavazza Espresso", Message = "INV-FB-001 hit 0 bags; FRQ-2026-004 submitted to Finance.", Type = "warning", Link = "/pms/inventory", IsRead = false, CreatedAt = nowUtc.AddHours(-4) },
                new() { UserId = finMgr.Id, TargetRole = Roles.FinanceManager, Title = "2 Pending Fund Requests Require Review", Message = "Kitchen Restock (৳46,800) and Front Desk Keycards (৳47,500) awaiting decision.", Type = "payment", Link = "/pms/finance/fund-requests", IsRead = false, CreatedAt = nowUtc.AddHours(-3) },
                new() { TargetRole = Roles.Admin, Title = "Current Month Payroll Ready for Processing", Message = "20 active staff salaries for this cycle await Finance settlement.", Type = "system", Link = "/pms/finance/payroll", IsRead = false, CreatedAt = nowUtc.AddHours(-6) }
            };

            await context.Notifications.AddRangeAsync(notifs);
        }

        if (await context.AuditLogs.CountAsync() < 8)
        {
            var firstBooking = bookings.FirstOrDefault();
            var r205 = rooms.FirstOrDefault(r => r.RoomNumber == 205);
            AuditLog[] audits =
            [
                new() { UserId = fm.Id, UserName = fm.FullName, UserEmail = fm.Email, Action = "CheckIn", Category = "FrontDesk", EntityName = "Booking", EntityId = firstBooking?.Id.ToString(), Details = "Checked in Ayaan Siddiqui into Room #501 (Velora Royal Sovereign Suite).", Timestamp = nowUtc.AddHours(-20) },
                new() { UserId = hkm.Id, UserName = hkm.FullName, UserEmail = hkm.Email, Action = "InspectHousekeepingTask", Category = "Housekeeping", EntityName = "Room", EntityId = rooms.FirstOrDefault(r => r.RoomNumber == 202)?.Id.ToString(), Details = "Supervisor inspection PASSED for Room #202 ahead of VIP anniversary check-in.", Timestamp = nowUtc.AddHours(-5) },
                new() { UserId = finMgr.Id, UserName = finMgr.FullName, UserEmail = finMgr.Email, Action = "ReviewFundRequest", Category = "Finance", EntityName = "FundRequest", EntityId = "FRQ-2026-003", Details = "Approved Housekeeping Linen & Amenity restock fund request (৳52,400).", Timestamp = nowUtc.AddDays(-1) },
                new() { UserId = finMgr.Id, UserName = finMgr.FullName, UserEmail = finMgr.Email, Action = "PayIndividualSalary", Category = "Payroll", EntityName = "SalaryPayment", EntityId = "STF-1002", Details = "Disbursed current-month executive salary cycle for Nadia Rahman (STF-1002).", Timestamp = nowUtc.AddDays(-1) },
                new() { UserId = fnbMgr.Id, UserName = fnbMgr.FullName, UserEmail = fnbMgr.Email, Action = "UpdateRoomServiceOrder", Category = "RoomService", EntityName = "RoomServiceOrder", EntityId = "ORD-2001", Details = "Started kitchen preparation for Room #501 Truffle Tagliatelle dinner order.", Timestamp = nowUtc.AddMinutes(-20) },
                new() { UserId = adminUser.Id, UserName = adminUser.FullName, UserEmail = adminUser.Email, Action = "UpdateRoom", Category = "Rooms", EntityName = "Room", EntityId = r205?.Id.ToString(), Details = "Verified inventory pricing and photography updates for Deluxe wing.", Timestamp = nowUtc.AddDays(-3) }
            ];

            await context.AuditLogs.AddRangeAsync(audits);
        }

        if (!await context.SystemLogs.AnyAsync())
        {
            SystemLog[] sysLogs =
            [
                new() { LogLevel = "Information", SourceContext = "HotelVelora.Startup", Message = "Application bootstrap completed: Roles, Canonical Departments, Settings, and Connected Seeders synchronized.", Timestamp = nowUtc.AddHours(-12) },
                new() { LogLevel = "Information", SourceContext = "BookingExpirationWorker", Message = "Hourly sweep inspected PendingPayment holds; zero expired holds pending cleanup.", Timestamp = nowUtc.AddHours(-4) },
                new() { LogLevel = "Information", SourceContext = "ReviewReminderWorker", Message = "Daily completed-stay review sweep evaluated eligible checkouts; all historical reminders recorded.", Timestamp = nowUtc.AddHours(-3) },
                new() { LogLevel = "Information", SourceContext = "SSLCommerzService", Message = "SSLCommerz sandbox session handshake healthy (Store: velora-sandbox).", Timestamp = nowUtc.AddHours(-2) },
                new() { LogLevel = "Warning", SourceContext = "InventoryMonitor", Message = "Inventory alert triggered for SKU INV-FB-001 (Lavazza Espresso Beans: 0 bags remaining).", Timestamp = nowUtc.AddHours(-1) }
            ];

            await context.SystemLogs.AddRangeAsync(sysLogs);
        }

        if (!await context.ClientErrorLogs.AnyAsync())
        {
            await context.ClientErrorLogs.AddRangeAsync(
                new ClientErrorLog
                {
                    Message = "Historical sample: Transient network timeout fetching weather widget (resolved by retry).",
                    Severity = "Warning",
                    Url = "/pms/dashboard",
                    Component = "WeatherBadge",
                    Handled = true,
                    UserId = adminUser.Id,
                    UserEmail = adminUser.Email,
                    Timestamp = nowUtc.AddDays(-2)
                }
            );
        }
    }
}
