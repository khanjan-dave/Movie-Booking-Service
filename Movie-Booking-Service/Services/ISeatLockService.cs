namespace BookingService.Services
{
    public interface ISeatLockService
    {
        bool LockSeat(int seatId, int userId, int showId);
        void UnlockSeat(int seatId);
        bool IsSeatLocked(int seatId);
        bool IsSeatLockedByUser(int seatId, int userId);
        void ScheduleUnlock(int seatId, int bookingId, TimeSpan delay,
            Func<int, Task> onExpired);
    }
}