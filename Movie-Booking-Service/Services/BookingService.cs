using Microsoft.EntityFrameworkCore;
using System.Text.Json;
using BookingService.Data;
using BookingService.DTOs;
using BookingService.Exceptions;
using BookingService.Models;

namespace BookingService.Services
{
    public class BookingService : IBookingService
    {
        private readonly BookingDbContext _context;
        private readonly ISeatLockService _seatLockService;
        private readonly IHttpClientFactory _httpClientFactory;
        private readonly ILogger<BookingService> _logger;

        private readonly IServiceScopeFactory _scopeFactory;

        public BookingService(
            BookingDbContext context,
            ISeatLockService seatLockService,
            IHttpClientFactory httpClientFactory,
            ILogger<BookingService> logger,
            IServiceScopeFactory scopeFactory)
        {
            _context = context;
            _seatLockService = seatLockService;
            _httpClientFactory = httpClientFactory;
            _logger = logger;
            _scopeFactory = scopeFactory;
        }

        public async Task<BookingResponseDto> CreateBooking(
            CreateBookingDto request, int userId)
        {
            if (request.ShowId <= 0)
                throw new ValidationException("ShowId is required");

            if (request.SeatId <= 0)
                throw new ValidationException("SeatId is required");

            // 1. Check if seat is CONFIRMED (permanently booked)
            var confirmedBooking = await _context.Bookings
                .FirstOrDefaultAsync(b =>
                    b.SeatId == request.SeatId &&
                    b.Status == BookingStatus.Confirmed);

            if (confirmedBooking != null)
                throw new ConflictException(
                    "Seat is already booked. Please select another seat."
                );

            // 2. Check if seat is locked by someone else
            if (_seatLockService.IsSeatLocked(request.SeatId) &&
                !_seatLockService.IsSeatLockedByUser(request.SeatId, userId))
                throw new ConflictException(
                    "Seat is temporarily reserved by another user. Please try another seat."
                );

            // 3. Get show and seat details from Movie Service
            var (price, seatNumber) = await GetShowAndSeatDetails(
                request.ShowId, request.SeatId
            );

            // 4. Lock the seat for 10 minutes
            var locked = _seatLockService.LockSeat(
                request.SeatId, userId, request.ShowId
            );

            if (!locked)
                throw new ConflictException(
                    "Seat is temporarily reserved. Please try another seat."
                );

            // 5. Create booking
            var booking = new Booking
            {
                UserId = userId,
                ShowId = request.ShowId,
                SeatId = request.SeatId,
                SeatNumber = seatNumber,
                Price = price,
                Status = BookingStatus.Pending,
                CreatedAt = DateTime.UtcNow,
                ExpiresAt = DateTime.UtcNow.AddMinutes(10)
            };

            _context.Bookings.Add(booking);
            await _context.SaveChangesAsync();

            // 6. Schedule auto-expiry after 10 minutes
            _seatLockService.ScheduleUnlock(
                request.SeatId,
                booking.Id,
                TimeSpan.FromMinutes(10),
                ExpireBooking
            );

            _logger.LogInformation(
                "Booking {BookingId} created for user {UserId}, seat {SeatId}",
                booking.Id, userId, request.SeatId
            );

            return MapToDto(booking);
        }

        public async Task<List<BookingResponseDto>> GetMyBookings(int userId)
        {
            return await _context.Bookings
                .Where(b => b.UserId == userId)
                .OrderByDescending(b => b.CreatedAt)
                .Select(b => MapToDto(b))
                .ToListAsync();
        }

        public async Task<BookingResponseDto> GetBookingById(int id, int userId)
        {
            var booking = await _context.Bookings
                .FirstOrDefaultAsync(b => b.Id == id && b.UserId == userId);

            if (booking == null)
                throw new NotFoundException($"Booking with id {id} not found");

            return MapToDto(booking);
        }

        public async Task CancelBooking(int id, int userId)
        {
            var booking = await _context.Bookings
                .FirstOrDefaultAsync(b => b.Id == id && b.UserId == userId);

            if (booking == null)
                throw new NotFoundException($"Booking with id {id} not found");

            if (booking.Status == BookingStatus.Confirmed)
                throw new ValidationException(
                    "Cannot cancel a confirmed booking"
                );

            if (booking.Status == BookingStatus.Expired)
                throw new ValidationException(
                    "Cannot cancel an expired booking"
                );

            booking.Status = BookingStatus.Cancelled;
            await _context.SaveChangesAsync();

            // Release the seat lock
            _seatLockService.UnlockSeat(booking.SeatId);

            _logger.LogInformation(
                "Booking {BookingId} cancelled by user {UserId}",
                id, userId
            );
        }

        public async Task ExpireBooking(int bookingId)
        {
            // Create new scope for background thread
            using var scope = _scopeFactory.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<BookingDbContext>();

            var booking = await context.Bookings.FindAsync(bookingId);

            if (booking == null || booking.Status != BookingStatus.Pending)
                return;

            booking.Status = BookingStatus.Expired;
            await context.SaveChangesAsync();

            _logger.LogInformation(
                "Booking {BookingId} expired - seat released", bookingId
            );
        }

        private async Task<(decimal price, string seatNumber)> GetShowAndSeatDetails(
            int showId, int seatId)
        {
            try
            {
                var client = _httpClientFactory.CreateClient("MovieService");

                // Get show details
                var showResponse = await client.GetAsync($"/api/shows/{showId}");
                if (!showResponse.IsSuccessStatusCode)
                    throw new NotFoundException($"Show with id {showId} not found");

                var showJson = await showResponse.Content.ReadAsStringAsync();
                var show = JsonSerializer.Deserialize<JsonElement>(showJson);
                var price = show.GetProperty("price").GetDecimal();

                // Get seat details
                var seatResponse = await client.GetAsync($"/api/seats/{showId}");
                if (!seatResponse.IsSuccessStatusCode)
                    throw new NotFoundException($"Seats not found for show {showId}");

                var seatsJson = await seatResponse.Content.ReadAsStringAsync();
                var seats = JsonSerializer.Deserialize<JsonElement[]>(seatsJson);

                var seat = seats?.FirstOrDefault(s =>
                    s.GetProperty("id").GetInt32() == seatId);

                if (seat == null)
                    throw new NotFoundException(
                        $"Seat {seatId} not found or not available"
                    );

                var seatNumber = seat.Value.GetProperty("seatNumber").GetString()
                    ?? string.Empty;

                return (price, seatNumber);
            }
            catch (Exception ex) when (ex is not NotFoundException)
            {
                _logger.LogError(ex, "Error calling Movie Service");
                throw new Exception(
                    "Unable to connect to Movie Service. Please try again."
                );
            }
        }

        private static BookingResponseDto MapToDto(Booking booking)
        {
            var minutesRemaining = booking.Status == BookingStatus.Pending
                ? Math.Max(0, (int)(booking.ExpiresAt - DateTime.UtcNow).TotalMinutes)
                : 0;

            return new BookingResponseDto
            {
                Id = booking.Id,
                UserId = booking.UserId,
                ShowId = booking.ShowId,
                SeatId = booking.SeatId,
                SeatNumber = booking.SeatNumber,
                Price = booking.Price,
                Status = booking.Status.ToString(),
                CreatedAt = booking.CreatedAt,
                ExpiresAt = booking.ExpiresAt,
                MinutesRemaining = minutesRemaining
            };
        }
    }
}