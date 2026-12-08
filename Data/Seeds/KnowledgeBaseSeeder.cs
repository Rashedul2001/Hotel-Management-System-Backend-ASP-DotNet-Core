using Hotel_Management_System_Backend_dotNet.Entities;
using Microsoft.EntityFrameworkCore;

namespace Hotel_Management_System_Backend_dotNet.Data.Seeds;

public static class KnowledgeBaseSeeder
{
    public static async Task SeedAsync(ApplicationDbContext context)
    {
        if (await context.HotelKnowledgeEntries.AnyAsync())
        {
            return;
        }

        var now = DateTime.UtcNow;

        HotelKnowledgeEntry[] entries =
        [
            // =====================================================================
            // PUBLIC FAQS
            // =====================================================================
            new()
            {
                EntryType = "Faq",
                Category = "Check-In & Policies",
                Title = "What are the official check-in and check-out times at Hotel Velora?",
                Content = "Standard check-in begins at 2:00 PM Bangladesh Standard Time (BST), and check-out is until 12:00 PM (noon). Early check-in or late check-out requests may be accommodated subject to room readiness and Front Desk approval.",
                Audience = "Public",
                DisplayOrder = 1,
                IsPublished = true,
                CreatedAt = now,
                UpdatedAt = now
            },
            new()
            {
                EntryType = "Faq",
                Category = "Check-In & Policies",
                Title = "What identification is required when checking in?",
                Content = "Every adult guest must present a valid government-issued photo ID (National ID Card, Passport, or Driving License) at the Front Desk upon arrival.",
                Audience = "Public",
                DisplayOrder = 2,
                IsPublished = true,
                CreatedAt = now,
                UpdatedAt = now
            },
            new()
            {
                EntryType = "Faq",
                Category = "Check-In & Policies",
                Title = "What is your booking cancellation and refund policy?",
                Content = "Hotel Velora follows a transparent tiered refund policy: cancel 7 or more days (168+ hours) before check-in for a 100% refund; cancel between 3 and 6 days (72–167 hours) before check-in for a 50% refund; cancellations within 72 hours or no-shows are non-refundable (0%).",
                Audience = "Public",
                DisplayOrder = 3,
                IsPublished = true,
                CreatedAt = now,
                UpdatedAt = now
            },
            new()
            {
                EntryType = "Faq",
                Category = "Reservations & Payments",
                Title = "Which payment methods are accepted?",
                Content = "All room bookings and services are billed in BDT. Online payments are processed securely via SSLCommerz supporting Visa/Mastercard, bKash, Nagad, and Internet Banking. Pay-at-Hotel options are also supported on eligible reservations and settled upon arrival or check-out.",
                Audience = "Public",
                DisplayOrder = 4,
                IsPublished = true,
                CreatedAt = now,
                UpdatedAt = now
            },
            new()
            {
                EntryType = "Faq",
                Category = "Reservations & Payments",
                Title = "How do seasonal offers and room discounts work?",
                Content = "Active seasonal offers on our Offers page automatically apply verified promotional discounts during reservation checkout when selecting an eligible room or category—no manual code hunting required.",
                Audience = "Public",
                DisplayOrder = 5,
                IsPublished = true,
                CreatedAt = now,
                UpdatedAt = now
            },
            new()
            {
                EntryType = "Faq",
                Category = "Reservations & Payments",
                Title = "How does the Velora Loyalty Program work?",
                Content = "Registered guests automatically earn loyalty points on completed, settled stays and climb tiers (Silver, Gold, Platinum) for bonus perks and point redemptions toward room bookings at checkout.",
                Audience = "Public",
                DisplayOrder = 6,
                IsPublished = true,
                CreatedAt = now,
                UpdatedAt = now
            },
            new()
            {
                EntryType = "Faq",
                Category = "Dining & Services",
                Title = "How does In-Room Dining work during my stay?",
                Content = "Checked-in guests can browse live menu items under In-Room Dining, place an order to their room number, and choose either Charge to Room Folio (settled at check-out) or Pay Upon Delivery.",
                Audience = "Public",
                DisplayOrder = 7,
                IsPublished = true,
                CreatedAt = now,
                UpdatedAt = now
            },
            new()
            {
                EntryType = "Faq",
                Category = "Dining & Services",
                Title = "Can I organize corporate meetings, banquets, or events?",
                Content = "Yes. Our Events & Catering team handles corporate conferences, weddings, and private gatherings. Submit an inquiry under \"Events\" on our Contact page or reach our Events & Catering desk directly.",
                Audience = "Public",
                DisplayOrder = 8,
                IsPublished = true,
                CreatedAt = now,
                UpdatedAt = now
            },
            new()
            {
                EntryType = "Faq",
                Category = "Location & Amenities",
                Title = "Where is Hotel Velora located?",
                Content = "We are located at Sobujbag, Savar Bus Stand, Savar, Dhaka, Bangladesh. You can view directions on the Contact page or ask our concierge for airport transfer arrangements.",
                Audience = "Public",
                DisplayOrder = 9,
                IsPublished = true,
                CreatedAt = now,
                UpdatedAt = now
            },

            // =====================================================================
            // TERMS OF SERVICE & CANCELLATION TIERS
            // =====================================================================
            new()
            {
                EntryType = "Terms",
                Category = "Cancellation Tiers",
                Title = "100% Full Refund (7+ Days Before Check-In)",
                Content = "If you cancel 7 or more days (168+ hours) prior to your scheduled check-in date (2:00 PM local time), you are entitled to a full 100% refund of all prepaid accommodation charges.",
                Summary = "100% Full Refund",
                Audience = "Public",
                DisplayOrder = 10,
                IsPublished = true,
                CreatedAt = now,
                UpdatedAt = now
            },
            new()
            {
                EntryType = "Terms",
                Category = "Cancellation Tiers",
                Title = "50% Partial Refund (3–6 Days Before Check-In)",
                Content = "If you cancel between 3 and 6 days (72 to 167 hours) prior to your scheduled check-in date, 50% of the total reservation cost is refunded and 50% is retained as a late room holding fee.",
                Summary = "50% Partial Refund",
                Audience = "Public",
                DisplayOrder = 11,
                IsPublished = true,
                CreatedAt = now,
                UpdatedAt = now
            },
            new()
            {
                EntryType = "Terms",
                Category = "Cancellation Tiers",
                Title = "No Refund (0%) — Under 72 Hours or No-Show",
                Content = "If you cancel less than 3 days (< 72 hours) prior to check-in, fail to arrive (No-Show), or have already checked in, no refund is issued (0%). Approved SSLCommerz refunds are credited within 5–7 business days.",
                Summary = "No Refund (0%)",
                Audience = "Public",
                DisplayOrder = 12,
                IsPublished = true,
                CreatedAt = now,
                UpdatedAt = now
            },
            new()
            {
                EntryType = "Terms",
                Category = "Agreement & Booking Confirmation",
                Title = "1. Agreement to Terms & Booking Confirmation",
                Content = "By booking a room or suite, accessing our website, or using any services offered by Velora Hotels & Suites (\"Hotel Velora\"), you agree to comply with these Terms of Service. Reservations made online hold a 15-minute payment window and are secured immediately upon payment authorization through SSLCommerz or confirmation by the Front Desk.",
                Audience = "Public",
                DisplayOrder = 13,
                IsPublished = true,
                CreatedAt = now,
                UpdatedAt = now
            },
            new()
            {
                EntryType = "Terms",
                Category = "Check-In & Check-Out",
                Title = "2. Check-In & Check-Out Regulations",
                Content = "Standard Check-In Time is 2:00 PM Bangladesh Standard Time (BST) and Standard Check-Out Time is 12:00 PM (noon). Early check-in and late check-out are subject to room readiness and Front Desk coordination. Every adult guest must present valid government-issued photo identification at arrival.",
                Audience = "Public",
                DisplayOrder = 14,
                IsPublished = true,
                CreatedAt = now,
                UpdatedAt = now
            },
            new()
            {
                EntryType = "Terms",
                Category = "In-Room Dining & Folios",
                Title = "3. In-Room Dining, Room Service & Folio Settlement",
                Content = "Checked-in guests may order in-room dining and incidental services using Charge to Room Folio (settled at check-out), Pay Upon Delivery, or online SSLCommerz settlement. All outstanding room service balances and incidental charges must be settled in full prior to departure.",
                Audience = "Public",
                DisplayOrder = 15,
                IsPublished = true,
                CreatedAt = now,
                UpdatedAt = now
            },
            new()
            {
                EntryType = "Terms",
                Category = "Payments & Security",
                Title = "4. Payments & Financial Transactions",
                Content = "All online transactions are processed securely via SSLCommerz, a PCI-DSS Level 1 compliant payment gateway. Hotel Velora never stores raw debit/credit card numbers or CVV codes. All rates are quoted in Bangladeshi Taka (BDT).",
                Audience = "Public",
                DisplayOrder = 16,
                IsPublished = true,
                CreatedAt = now,
                UpdatedAt = now
            },
            new()
            {
                EntryType = "Terms",
                Category = "Guest Conduct & Safety",
                Title = "5. Guest Conduct, Safety & Property Protection",
                Content = "Hotel Velora maintains a strictly non-smoking policy inside non-designated guest rooms. Guests are financially liable for physical damage caused to hotel fixtures, appliances, linens, or property during occupancy.",
                Audience = "Public",
                DisplayOrder = 17,
                IsPublished = true,
                CreatedAt = now,
                UpdatedAt = now
            },

            // =====================================================================
            // PRIVACY POLICY
            // =====================================================================
            new()
            {
                EntryType = "Privacy",
                Category = "Privacy Commitment",
                Title = "Our Privacy Commitment to Our Guests",
                Content = "At Velora Hotels & Suites (\"Hotel Velora\"), we treat your personal privacy with meticulous care and discretion. We never sell, lease, or monetize your personal data.",
                Summary = "Zero Data Monetization",
                Audience = "Public",
                DisplayOrder = 20,
                IsPublished = true,
                CreatedAt = now,
                UpdatedAt = now
            },
            new()
            {
                EntryType = "Privacy",
                Category = "Data Collection",
                Title = "1. Information We Collect",
                Content = "We collect information you provide directly: profile & identification data (name, email, phone, NID/passport, address), reservation details (stay dates, room selection, occupancy, special requests), stay preferences (room & dietary preferences), dining/folio billing records, and account security metadata (encrypted password hashes, 2FA status, linked OAuth providers).",
                Audience = "Public",
                DisplayOrder = 21,
                IsPublished = true,
                CreatedAt = now,
                UpdatedAt = now
            },
            new()
            {
                EntryType = "Privacy",
                Category = "Data Usage",
                Title = "2. How We Use Your Information",
                Content = "We process personal information solely for hospitality operations: managing room reservations and check-in/out logistics, delivering in-room dining orders, sending transactional confirmations/2FA codes/receipts, processing policy-compliant refunds, and fulfilling legal hospitality reporting obligations.",
                Audience = "Public",
                DisplayOrder = 22,
                IsPublished = true,
                CreatedAt = now,
                UpdatedAt = now
            },
            new()
            {
                EntryType = "Privacy",
                Category = "Payment Security",
                Title = "3. Payment Security & SSLCommerz Processing",
                Content = "All card payments, mobile wallets (bKash, Nagad, Rocket), and bank transactions are tokenized and processed through SSLCommerz (PCI-DSS Level 1 compliant). Hotel Velora servers never store full card numbers, PINs, or CVV codes—only anonymized transaction references for verification and refunds.",
                Audience = "Public",
                DisplayOrder = 23,
                IsPublished = true,
                CreatedAt = now,
                UpdatedAt = now
            },
            new()
            {
                EntryType = "Privacy",
                Category = "Guest Rights",
                Title = "4. Data Retention & Guest Rights",
                Content = "Guests can update profile details and stay preferences anytime via their Profile page, toggle email two-factor authentication (2FA), manage connected OAuth providers, or request permanent account deletion (when no active Confirmed or CheckedIn stays exist), subject to statutory tax retention laws.",
                Audience = "Public",
                DisplayOrder = 24,
                IsPublished = true,
                CreatedAt = now,
                UpdatedAt = now
            },

            // =====================================================================
            // INTERNAL STAFF STANDARD OPERATING PROCEDURES (Staff Audience)
            // =====================================================================
            new()
            {
                EntryType = "Policy",
                Category = "Front Desk SOP",
                Title = "Check-In, Room Turnover & Check-Out Standard Procedure",
                Content = "Verify guest photo ID and reservation payment status before clicking Check-In. When transferring an in-house guest, ensure the target room is Available; the previous room automatically transitions to Cleaning. Upon Check-Out, verify all folio charges (including RoomCharge dining orders) are settled before releasing the guest; checkout automatically triggers a high-priority Housekeeping cleaning task.",
                Summary = "FDO Operational SOP",
                Audience = "Staff",
                DisplayOrder = 30,
                IsPublished = true,
                CreatedAt = now,
                UpdatedAt = now
            },
            new()
            {
                EntryType = "Policy",
                Category = "Housekeeping & Maintenance SOP",
                Title = "Room Inspection & Maintenance Lock Protocol",
                Content = "Housekeeping staff advance cleaning tasks through Pending -> InProgress -> Inspection, and HotelServiceManager completes final Pass/Fail inspection to return the room to Available. Critical or blocking maintenance defects lock the physical room in Maintenance status (removing it from public booking availability) until the work order is formally resolved.",
                Summary = "HKP & MNT SOP",
                Audience = "Staff",
                DisplayOrder = 31,
                IsPublished = true,
                CreatedAt = now,
                UpdatedAt = now
            },
            new()
            {
                EntryType = "Policy",
                Category = "Finance & Goodwill SOP",
                Title = "Department Fund Requests & Front Desk Goodwill Guardrails",
                Content = "Department Managers submit operational Fund Requests under Finance -> Fund Requests; FinanceManager or Admin reviews and disburses them, automatically posting an Expense transaction to the ledger. FrontDeskManager goodwill point adjustments are capped at the configured FrontDeskGoodwillCap (+500 points default) without deductions.",
                Summary = "FIN & FDO Guardrails",
                Audience = "Staff",
                DisplayOrder = 32,
                IsPublished = true,
                CreatedAt = now,
                UpdatedAt = now
            }
        ];

        await context.HotelKnowledgeEntries.AddRangeAsync(entries);
        await context.SaveChangesAsync();
    }
}
