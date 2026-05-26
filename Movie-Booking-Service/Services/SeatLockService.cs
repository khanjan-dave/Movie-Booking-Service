using BookingService.Models;
using System.Collections.Concurrent;

namespace BookingService.Services
{
    // Singleton - lives for entire app lifetime
    public class SeatLockService : ISeatLockService
    {
        // Thread-safe dictionary to store locks
        private readonly ConcurrentDictionary<int, SeatLock> _locks = new();
        private readonly ILogger<SeatLockService> _logger;

        public SeatLockService(ILogger<SeatLockService> logger)
        {
            _logger = logger;
        }

        public bool LockSeat(int seatId, int userId, int showId)
        {
            // If already locked by someone else return false
            if (_locks.TryGetValue(seatId, out var existingLock))
            {
                if (existingLock.ExpiresAt > DateTime.UtcNow)
                {
                    _logger.LogWarning(
                        "Seat {SeatId} already locked by user {UserId}",
                        seatId, existingLock.UserId
                    );
                    return false;
                }

                // Lock expired, remove it
                UnlockSeat(seatId);
            }

            var seatLock = new SeatLock
            {
                SeatId = seatId,
                UserId = userId,
                ShowId = showId,
                LockedAt = DateTime.UtcNow,
                ExpiresAt = DateTime.UtcNow.AddMinutes(10)
            };

            _locks[seatId] = seatLock;
            _logger.LogInformation(
                "Seat {SeatId} locked by user {UserId} until {ExpiresAt}",
                seatId, userId, seatLock.ExpiresAt
            );

            return true;
        }

        public void UnlockSeat(int seatId)
        {
            if (_locks.TryRemove(seatId, out var seatLock))
            {
                seatLock.CancellationToken.Cancel();
                _logger.LogInformation("Seat {SeatId} unlocked", seatId);
            }
        }

        public bool IsSeatLocked(int seatId)
        {
            if (_locks.TryGetValue(seatId, out var seatLock))
            {
                // Check if lock is still valid
                if (seatLock.ExpiresAt > DateTime.UtcNow)
                    return true;

                // Expired, clean up
                UnlockSeat(seatId);
            }
            return false;
        }

        public bool IsSeatLockedByUser(int seatId, int userId)
        {
            if (_locks.TryGetValue(seatId, out var seatLock))
            {
                return seatLock.UserId == userId &&
                       seatLock.ExpiresAt > DateTime.UtcNow;
            }
            return false;
        }

        public void ScheduleUnlock(int seatId, int bookingId, TimeSpan delay,
            Func<int, Task> onExpired)
        {
            if (!_locks.TryGetValue(seatId, out var seatLock))
                return;

            var cts = seatLock.CancellationToken;

            // Run background task to expire booking after 10 mins
            _ = Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(delay, cts.Token);

                    // Time is up! Expire the booking
                    _logger.LogInformation(
                        "Seat {SeatId} lock expired for booking {BookingId}",
                        seatId, bookingId
                    );

                    await onExpired(bookingId);
                    UnlockSeat(seatId);
                }
                catch (TaskCanceledException)
                {
                    // Payment was done, task was cancelled - this is fine!
                    _logger.LogInformation(
                        "Seat {SeatId} lock cancelled (payment completed)",
                        seatId
                    );
                }
            });
        }
    }
}