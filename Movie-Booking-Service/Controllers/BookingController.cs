using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using System.Security.Claims;
using BookingService.DTOs;
using BookingService.Services;

namespace BookingService.Controllers
{
    [ApiController]
    [Route("api/bookings")]
    [Authorize]
    [EnableRateLimiting("booking")]
    public class BookingController : ControllerBase
    {
        private readonly IBookingService _bookingService;

        public BookingController(IBookingService bookingService)
        {
            _bookingService = bookingService;
        }

        private int GetUserId() =>
            int.Parse(User.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? "0");

        // Create booking + lock seat for 10 mins
        [HttpPost]
        public async Task<IActionResult> CreateBooking(CreateBookingDto request)
        {
            var booking = await _bookingService.CreateBooking(request, GetUserId());
            return StatusCode(201, booking);
        }

        // Get my bookings
        [HttpGet("my")]
        public async Task<IActionResult> GetMyBookings()
        {
            var bookings = await _bookingService.GetMyBookings(GetUserId());
            return Ok(bookings);
        }

        // Get single booking
        [HttpGet("{id}")]
        public async Task<IActionResult> GetBooking(int id)
        {
            var booking = await _bookingService.GetBookingById(id, GetUserId());
            return Ok(booking);
        }

        // Cancel booking
        [HttpDelete("{id}")]
        public async Task<IActionResult> CancelBooking(int id)
        {
            await _bookingService.CancelBooking(id, GetUserId());
            return Ok(new { message = "Booking cancelled successfully" });
        }
    }
}