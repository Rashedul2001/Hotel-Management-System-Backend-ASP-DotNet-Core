using Hotel_Management_System_Backend_dotNet.Common.Time;
using Hotel_Management_System_Backend_dotNet.Entities;

namespace Hotel_Management_System_Backend_dotNet.Common.Bookings;

public readonly record struct CancellationPolicyResult(
    bool IsPaid,
    int DaysBeforeCheckIn,
    decimal RefundPercentage,
    decimal RefundAmount,
    decimal CancellationFee,
    string PolicyNote
);

public static class BookingPolicyHelper
{
    public static CancellationPolicyResult CalculateCancellationPolicy(Booking booking)
    {
        var today = DateOnly.FromDateTime(BdTimeHelper.NowBd());
        var daysBeforeCheckIn = booking.CheckInDate.DayNumber - today.DayNumber;
        var isPaid = booking.PaidAt.HasValue ||
                     booking.Status == BookingStatus.Confirmed ||
                     booking.Status == BookingStatus.CheckedIn;

        decimal refundPercentage;
        decimal refundAmount;
        string policyNote;

        if (!isPaid)
        {
            refundPercentage = 0m;
            refundAmount = 0m;
            policyNote = "Reservation was unpaid. Booking cancelled with zero cancellation fees.";
        }
        else if (daysBeforeCheckIn >= 7)
        {
            refundPercentage = 100m;
            refundAmount = booking.TotalPrice;
            policyNote = "100% full refund approved per Hotel Velora cancellation policy (cancelled 7 or more days prior to check-in).";
        }
        else if (daysBeforeCheckIn >= 3)
        {
            refundPercentage = 50m;
            refundAmount = Math.Round(booking.TotalPrice * 0.50m, 2);
            policyNote = "50% partial refund approved per Hotel Velora cancellation policy (cancelled between 3 and 6 days prior to check-in; 50% retained).";
        }
        else
        {
            refundPercentage = 0m;
            refundAmount = 0m;
            policyNote = "No refund (0%) applicable per Hotel Velora cancellation policy (cancelled less than 3 days prior to check-in; 100% retained).";
        }

        var cancellationFee = isPaid ? booking.TotalPrice - refundAmount : 0m;
        return new CancellationPolicyResult(
            isPaid,
            daysBeforeCheckIn,
            refundPercentage,
            refundAmount,
            cancellationFee,
            policyNote
        );
    }
}
