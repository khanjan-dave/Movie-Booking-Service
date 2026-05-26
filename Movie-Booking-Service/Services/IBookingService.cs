using BookingService.DTOs;

namespace BookingService.Services
{
    public interface IBookingService
    {
        Task<BookingResponseDto> CreateBooking(CreateBookingDto request, int userId);
        Task<List<BookingResponseDto>> GetMyBookings(int userId);
        Task<BookingResponseDto> GetBookingById(int id, int userId);
        Task CancelBooking(int id, int userId);
        Task ExpireBooking(int bookingId);
    }
}