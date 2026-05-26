namespace BookingService.Models
{
    public enum BookingStatus
    {
        Pending,    // seat locked, payment not done
        Confirmed,  // payment done
        Cancelled,  // user cancelled
        Expired     // 10 min passed, no payment
    }

    public class Booking
    {
        public int Id { get; set; }
        public int UserId { get; set; }
        public int ShowId { get; set; }
        public int SeatId { get; set; }
        public string SeatNumber { get; set; } = string.Empty;
        public decimal Price { get; set; }
        public BookingStatus Status { get; set; } = BookingStatus.Pending;
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime ExpiresAt { get; set; }  // CreatedAt + 10 mins
        public DateTime? ConfirmedAt { get; set; }
    }
}