using EventManager.Bookings.Api.Controllers;
using EventManager.Bookings.Application.Models.Dtos;
using EventManager.Bookings.Application.Models.Results;
using EventManager.Bookings.Application.Services;
using EventManager.Bookings.Domain.Enums;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Xunit;
using System.Security.Claims;

namespace EventManager.Bookings.Api.Tests.Controllers;

public class ControllerResultTests
{
    [Theory]
    [InlineData(ServiceErrorType.Validation, StatusCodes.Status400BadRequest)]
    [InlineData(ServiceErrorType.NotFound, StatusCodes.Status404NotFound)]
    [InlineData(ServiceErrorType.Internal, StatusCodes.Status500InternalServerError)]
    [InlineData(ServiceErrorType.Unauthorized, StatusCodes.Status401Unauthorized)]
    [InlineData(ServiceErrorType.Conflict, StatusCodes.Status409Conflict)]
    public async Task Actions_MapServiceErrorsToProblemDetails(ServiceErrorType error, int status)
    {
        // Arrange
        const string MESSAGE = "Operation refused.";
        BookingServiceStub bookings = new BookingServiceStub
        {
            Result = ServiceResult<BookingInfo>.Fail(error, MESSAGE),
            CancelResult = ServiceResult.Fail(error, MESSAGE)
        };
        BookingsController bookingController = new BookingsController(bookings);
        SetCurrentUser(bookingController);
        Guid id = Guid.NewGuid();
        using CancellationTokenSource cancellation = new CancellationTokenSource();

        // Act
        IActionResult[] results =
        [
            await bookingController.CreateBooking(id, cancellation.Token),
            await bookingController.GetBooking(id, cancellation.Token),
            await bookingController.CancelBooking(id, cancellation.Token)
        ];

        // Assert
        Assert.All(results, result =>
        {
            ObjectResult response = Assert.IsType<ObjectResult>(result);
            Assert.Equal(status, response.StatusCode);
            ProblemDetails problem = Assert.IsType<ProblemDetails>(response.Value);
            Assert.Equal(status, problem.Status);
            Assert.Equal("Request processing failed", problem.Title);
            Assert.Equal(MESSAGE, problem.Detail);
        });
        Assert.Equal(3, bookings.Tokens.Count);
        Assert.All(bookings.Tokens, token => Assert.Equal(cancellation.Token, token));
    }

    [Fact]
    public async Task CreateBooking_ReturnsAcceptedAtBookingActionAndForwardsEventId()
    {
        // Arrange
        Guid eventId = Guid.NewGuid();
        BookingInfo data = new BookingInfo { Id = Guid.NewGuid(), EventId = eventId, Status = BookingStatus.Pending };
        BookingServiceStub bookings = new BookingServiceStub { Result = ServiceResult<BookingInfo>.Succeed(data) };
        BookingsController controller = new BookingsController(bookings);
        Guid userId = SetCurrentUser(controller);
        using CancellationTokenSource cancellation = new CancellationTokenSource();

        // Act
        IActionResult result = await controller.CreateBooking(eventId, cancellation.Token);

        // Assert
        AcceptedAtActionResult accepted = Assert.IsType<AcceptedAtActionResult>(result);
        Assert.Equal(StatusCodes.Status202Accepted, accepted.StatusCode);
        Assert.Equal(nameof(BookingsController.GetBooking), accepted.ActionName);
        Assert.Equal("Bookings", accepted.ControllerName);
        Assert.Equal(data.Id, accepted.RouteValues!["id"]);
        Assert.Same(data, accepted.Value);
        Assert.Equal(eventId, bookings.ReceivedId);
        Assert.Equal(userId, bookings.ReceivedUserId);
        Assert.Equal(cancellation.Token, Assert.Single(bookings.Tokens));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task BookingActions_WithoutTrustedUserDoNotCallService(bool authenticatedWithoutId)
    {
        // Arrange
        BookingServiceStub bookings = new BookingServiceStub();
        ClaimsIdentity identity = new ClaimsIdentity();
        if (authenticatedWithoutId)
        {
            identity = new ClaimsIdentity([], "test");
        }

        DefaultHttpContext context = new DefaultHttpContext { User = new ClaimsPrincipal(identity) };
        BookingsController controller = new BookingsController(bookings)
        {
            ControllerContext = new ControllerContext { HttpContext = context }
        };

        // Act
        IActionResult create = await controller.CreateBooking(Guid.NewGuid(), TestContext.Current.CancellationToken);
        IActionResult read = await controller.GetBooking(Guid.NewGuid(), TestContext.Current.CancellationToken);
        IActionResult cancel = await controller.CancelBooking(Guid.NewGuid(), TestContext.Current.CancellationToken);

        // Assert
        Assert.IsType<UnauthorizedResult>(create);
        Assert.IsType<UnauthorizedResult>(read);
        Assert.IsType<UnauthorizedResult>(cancel);
        Assert.Empty(bookings.Tokens);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task BookingActions_ForwardUserIdAndAdminRole(bool isAdmin)
    {
        // Arrange
        Guid bookingId = Guid.NewGuid();
        BookingServiceStub service = new BookingServiceStub
        {
            Result = ServiceResult<BookingInfo>.Succeed(new BookingInfo { Id = bookingId }),
            CancelResult = ServiceResult.Succeed()
        };
        BookingsController controller = new BookingsController(service);
        Guid userId = SetCurrentUser(controller, isAdmin);
        using CancellationTokenSource cancellation = new CancellationTokenSource();

        // Act
        IActionResult read = await controller.GetBooking(bookingId, cancellation.Token);
        Guid readUserId = service.ReceivedUserId;
        bool readIsAdmin = service.ReceivedIsAdmin;
        IActionResult cancel = await controller.CancelBooking(bookingId, cancellation.Token);

        // Assert
        Assert.IsType<OkObjectResult>(read);
        Assert.IsType<NoContentResult>(cancel);
        Assert.Equal(userId, readUserId);
        Assert.Equal(isAdmin, readIsAdmin);
        Assert.Equal(bookingId, service.ReceivedId);
        Assert.Equal(userId, service.ReceivedUserId);
        Assert.Equal(isAdmin, service.ReceivedIsAdmin);
        Assert.Equal(2, service.Tokens.Count);
        Assert.All(service.Tokens, token => Assert.Equal(cancellation.Token, token));
    }

    private static Guid SetCurrentUser(ControllerBase controller, bool isAdmin = false)
    {
        Guid userId = Guid.NewGuid();
        ClaimsIdentity identity = new ClaimsIdentity(
            [new Claim("sub", userId.ToString())], "test", "sub", "role");
        if (isAdmin)
        {
            identity.AddClaim(new Claim("role", "Admin"));
        }
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) }
        };

        return userId;
    }

    private class BookingServiceStub : IBookingService
    {
        public ServiceResult<BookingInfo> Result { get; set; } = ServiceResult<BookingInfo>.Fail(ServiceErrorType.NotFound, "Missing.");
        public ServiceResult CancelResult { get; set; } = ServiceResult.Fail(ServiceErrorType.NotFound, "Missing.");
        public List<CancellationToken> Tokens { get; } = [];
        public Guid ReceivedId { get; private set; }
        public Guid ReceivedUserId { get; private set; }
        public bool ReceivedIsAdmin { get; private set; }

        public Task<ServiceResult<BookingInfo>> CreateBookingAsync(Guid eventId, Guid userId, CancellationToken cancellationToken = default)
        {
            ReceivedId = eventId;
            ReceivedUserId = userId;
            Tokens.Add(cancellationToken);

            return Task.FromResult(Result);
        }

        public Task<ServiceResult<BookingInfo>> GetBookingByIdAsync(Guid bookingId, Guid userId, bool isAdmin, CancellationToken cancellationToken = default)
        {
            ReceivedId = bookingId;
            ReceivedUserId = userId;
            ReceivedIsAdmin = isAdmin;
            Tokens.Add(cancellationToken);

            return Task.FromResult(Result);
        }

        public Task<ServiceResult> CancelBookingAsync(Guid bookingId, Guid userId, bool isAdmin, CancellationToken cancellationToken = default)
        {
            ReceivedId = bookingId;
            ReceivedUserId = userId;
            ReceivedIsAdmin = isAdmin;
            Tokens.Add(cancellationToken);

            return Task.FromResult(CancelResult);
        }
    }
}
