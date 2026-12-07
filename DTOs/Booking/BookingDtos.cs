namespace Hotel_Management_System_Backend_dotNet.DTOs.Booking
{
    public class CreateBookingRequestDto
    {
        public Guid RoomId { get; set; }
        public DateOnly CheckInDate { get; set; }
        public DateOnly CheckOutDate { get; set; }
        public int GuestsCount { get; set; } = 1;

        public bool BookingForSomeoneElse { get; set; }
        public string? GuestFullName { get; set; }
        public string? GuestNidNumber { get; set; }
        public string? GuestEmail { get; set; }
        public string? GuestPhone { get; set; }

        public string? SpecialRequests { get; set; }
        public string? ArrivalTime { get; set; }
        public int? OfferId { get; set; }
        public int? RedeemPoints { get; set; }
    }

    public class BookingResponseDto
    {
        public Guid Id { get; set; }
        public string ConfirmationNumber { get; set; } = string.Empty;
        public Guid RoomId { get; set; }
        public string RoomName { get; set; } = string.Empty;
        public string RoomCategory { get; set; } = string.Empty;
        public int? RoomNumber { get; set; }
        public int? Floor { get; set; }
        public string? RoomStatus { get; set; }
        public int? RoomPrice { get; set; }
        public int? RoomSize { get; set; }
        public int? RoomBedCount { get; set; }
        public string? RoomBedType { get; set; }
        public List<string>? RoomAmenities { get; set; }
        public string? RoomImage { get; set; }
        public DateOnly CheckInDate { get; set; }
        public DateOnly CheckOutDate { get; set; }
        public int Nights { get; set; }
        public int GuestsCount { get; set; }
        public int TotalPrice { get; set; }
        public string Status { get; set; } = string.Empty;
        public DateTime? PaymentExpiresAt { get; set; }

        public bool IsBookingForSomeoneElse { get; set; }
        public string GuestName { get; set; } = string.Empty;
        public string? GuestNidNumber { get; set; }
        public string GuestEmail { get; set; } = string.Empty;
        public string GuestPhone { get; set; } = string.Empty;
        public string? SpecialRequests { get; set; }
        public string? ArrivalTime { get; set; }
        public int? OfferId { get; set; }

        public string? PaymentMethod { get; set; }
        public string? PaymentStatus { get; set; }
        public string? TransactionId { get; set; }
        public DateTime? PaidAt { get; set; }
        public string BookingSource { get; set; } = "Website";
        public decimal AmountPaid { get; set; }
        public decimal BalanceDue { get; set; }
        public string? GuestLoyaltyTier { get; set; }
        public string? GuestMembershipNumber { get; set; }
        public bool IsVipGuest { get; set; }
        public string? GuestVipNotes { get; set; }
        public decimal LoyaltyDiscountAmount { get; set; }
        public int PointsRedeemed { get; set; }
        public int PointsEarned { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime UpdatedAt { get; set; }
    }

    public class StaffCreateBookingRequestDto
    {
        public Guid RoomId { get; set; }
        public DateOnly CheckInDate { get; set; }
        public DateOnly CheckOutDate { get; set; }
        public int GuestsCount { get; set; } = 1;
        public string GuestName { get; set; } = string.Empty;
        public string? GuestNidNumber { get; set; }
        public string GuestEmail { get; set; } = string.Empty;
        public string GuestPhone { get; set; } = string.Empty;
        public string? SpecialRequests { get; set; }
        public string? ArrivalTime { get; set; }
        public int? TotalPrice { get; set; }
        public string? PaymentMethod { get; set; } = "Cash"; // Cash, Credit Card, Debit Card, Pay at Hotel, Bank Transfer
        public string? PaymentStatus { get; set; } = "Paid"; // Paid, Pending
        public string? Status { get; set; } = "Confirmed"; // Confirmed, CheckedIn
        public string? BookingSource { get; set; } = "WalkIn"; // WalkIn, Phone, Corporate
        public bool CreateGuestAccount { get; set; } = true;
    }

    public class ReassignRoomRequestDto
    {
        public Guid NewRoomId { get; set; }
        public string? Reason { get; set; }
    }

    public class UpdateBookingStatusRequestDto
    {
        public string Status { get; set; } = string.Empty; // "Confirmed", "CheckedIn", "Completed", "Cancelled", "NoShow"
        public string? Note { get; set; }
    }

    public class UpdateBookingDetailsRequestDto
    {
        public string? GuestName { get; set; }
        public string? GuestNidNumber { get; set; }
        public string? GuestEmail { get; set; }
        public string? GuestPhone { get; set; }
        public string? SpecialRequests { get; set; }
        public string? ArrivalTime { get; set; }
        public DateOnly? CheckInDate { get; set; }
        public DateOnly? CheckOutDate { get; set; }
        public int? GuestsCount { get; set; }
        public int? TotalPrice { get; set; }
        public string? PaymentMethod { get; set; }
    }

    public class SettlePaymentRequestDto
    {
        public string PaymentMethod { get; set; } = "Cash"; // Cash, Credit Card, Debit Card, Bank Wire
        public int? Amount { get; set; }
        public string? Note { get; set; }
    }

    public class BookingInitiateResponseDto
    {
        public Guid BookingId { get; set; }
        public string ConfirmationNumber { get; set; } = string.Empty;
        public int TotalPrice { get; set; }
        public DateTime? PaymentExpiresAt { get; set; }
        public string GatewayPageUrl { get; set; } = string.Empty;
    }
}
