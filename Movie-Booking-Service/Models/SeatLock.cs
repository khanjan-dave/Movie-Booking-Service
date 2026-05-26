namespace BookingService.Models
{
    public class SeatLock
    {
        public int SeatId { get; set; }
        public int UserId { get; set; }
        public int ShowId { get; set; }
        public DateTime LockedAt { get; set; }
        public DateTime ExpiresAt { get; set; }
        public CancellationTokenSource CancellationToken { get; set; } = new();
    }
}