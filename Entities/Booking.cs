namespace Hotel_Management_System_Backend_dotNet.Entities
{
    public enum BookingStatus
    {
        PendingPayment = 0, // Locked while user completes payment (15 minutes)
        Confirmed = 1,      // Payment successful
        Cancelled = 2,      // Cancelled by user or expired
        Completed = 3,      // Stay is over / Checked-out
        CheckedIn = 4,      // Currently checked in at the hotel
        NoShow = 5          // Guest did not arrive
    }

    public class Booking 
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public Guid RoomId { get; set; }
        public Room? Room { get; set; }

        public string? UserId { get; set; } // From IdentityUser (nullable to preserve ledger history if user deleted)
        public ApplicationUser? User { get; set; }

        public DateOnly CheckInDate { get; set; }  
        public DateOnly CheckOutDate { get; set; } 

        public int GuestsCount { get; set; } = 1;
        public int TotalPrice { get; set; }

        public int? OfferId { get; set; }
        public Offer? Offer { get; set; }

        public BookingStatus Status { get; set; } = BookingStatus.PendingPayment;

        // The exact time the temporary lock expires if payment isn't completed (15 mins)
        public DateTime? PaymentExpiresAt { get; set; } 

        // Guest details (booked for self or other person)
        public bool IsBookingForSomeoneElse { get; set; }
        public string GuestName { get; set; } = string.Empty;
        public string? GuestNidNumber { get; set; }
        public string GuestEmail { get; set; } = string.Empty;
        public string GuestPhone { get; set; } = string.Empty;
        public string? SpecialRequests { get; set; }
        public string? ArrivalTime { get; set; }

        // Payment details (SSLCommerz)
        public string? PaymentMethod { get; set; }
        public string? TransactionId { get; set; }
        public string? BankTransactionId { get; set; }
        public string? PaymentSessionKey { get; set; }
        public DateTime? PaidAt { get; set; }

        // Post-checkout & review reminder tracking
        public DateTime? CheckedOutAt { get; set; }
        public DateTime? ReviewReminderSentAt { get; set; }

        // Booking attribution & folio summary fields
        public string BookingSource { get; set; } = "Website"; // Website | WalkIn | Phone | Corporate
        public string? CreatedByStaffId { get; set; }
        public decimal DiscountAmount { get; set; } = 0m;
        public decimal LoyaltyDiscountAmount { get; set; } = 0m;
        public int PointsRedeemed { get; set; } = 0;
        public int PointsEarned { get; set; } = 0;
        public decimal TaxAmount { get; set; } = 0m;

        public ICollection<FolioCharge> FolioCharges { get; set; } = new List<FolioCharge>();
        public ICollection<FolioPayment> FolioPayments { get; set; } = new List<FolioPayment>();

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    }
}
