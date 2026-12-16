using EventManager.Events.Api.Controllers;
using EventManager.Events.Application.Models.Dtos;
using EventManager.Events.Application.Models.Results;
using EventManager.Events.Application.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Xunit;
using System.Reflection;

namespace EventManager.Events.Api.Tests.Controllers;

/// <summary>Проверяет ответы контроллера и передачу параметров сервису.</summary>
public class ControllerResultTests
{
    /// <summary>У рейтинга фиксированный путь, у карточки сохраняется параметр идентификатора.</summary>
    [Theory]
    [InlineData(nameof(EventsController.GetTopEvents), "top")]
    [InlineData(nameof(EventsController.GetEvent), "{id}")]
    public void ReadActions_DeclareExpectedGetRoutes(string action, string template)
    {
        // Arrange
        MethodInfo? method = typeof(EventsController).GetMethod(action);
        Assert.NotNull(method);

        // Act
        HttpGetAttribute? route = method.GetCustomAttribute<HttpGetAttribute>();

        // Assert
        Assert.NotNull(route);
        Assert.Equal(template, route.Template);
    }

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
        EventServiceStub events = new EventServiceStub
        {
            Result = ServiceResult<EventDto>.Fail(error, MESSAGE),
            DeleteResult = ServiceResult.Fail(error, MESSAGE)
        };
        EventsController eventController = new EventsController(events);
        Guid id = Guid.NewGuid();
        using CancellationTokenSource cancellation = new CancellationTokenSource();

        // Act
        IActionResult[] results =
        [
            await eventController.GetEvent(id, cancellation.Token),
            await eventController.CreateEvent(new CreateEventDto(), cancellation.Token),
            await eventController.UpdateEvent(id, new UpdateEventDto(), cancellation.Token),
            await eventController.DeleteEvent(id, cancellation.Token),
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
        Assert.Equal(4, events.Tokens.Count);
        Assert.All(events.Tokens, token => Assert.Equal(cancellation.Token, token));
    }

    [Fact]
    public async Task CreateEvent_ReturnsCreatedAtActionWithServiceDataAndForwardsInput()
    {
        // Arrange
        EventDto data = new EventDto { Id = Guid.NewGuid(), Title = "Created" };
        EventServiceStub events = new EventServiceStub { Result = ServiceResult<EventDto>.Succeed(data) };
        EventsController controller = new EventsController(events);
        CreateEventDto input = new CreateEventDto { Title = "Input" };
        using CancellationTokenSource cancellation = new CancellationTokenSource();

        // Act
        IActionResult result = await controller.CreateEvent(input, cancellation.Token);

        // Assert
        CreatedAtActionResult created = Assert.IsType<CreatedAtActionResult>(result);
        Assert.Equal(StatusCodes.Status201Created, created.StatusCode);
        Assert.Equal(nameof(EventsController.GetEvent), created.ActionName);
        Assert.Equal(data.Id, created.RouteValues!["id"]);
        Assert.Same(data, created.Value);
        Assert.Same(input, events.CreatedInput);
        Assert.Equal(cancellation.Token, Assert.Single(events.Tokens));
    }

    /// <summary>Контроллер возвращает данные сервиса и передаёт аргументы запроса.</summary>
    [Fact]
    public async Task ReadUpdateAndDelete_ReturnExpectedDataAndForwardArguments()
    {
        // Arrange
        EventDto data = new EventDto { Id = Guid.NewGuid(), Title = "Event" };
        PaginatedResult page = new PaginatedResult { Items = [data], TotalCount = 1, Page = 2, PageSize = 3 };
        EventServiceStub events = new EventServiceStub
        {
            Result = ServiceResult<EventDto>.Succeed(data),
            Page = page,
            Ranking = [data],
            DeleteResult = ServiceResult.Succeed()
        };
        EventsController controller = new EventsController(events);
        UpdateEventDto input = new UpdateEventDto { Title = "Updated" };
        DateTime from = DateTime.UtcNow.AddDays(1);
        DateTime to = from.AddDays(1);
        using CancellationTokenSource cancellation = new CancellationTokenSource();

        // Act
        IActionResult list = await controller.GetEvents("Filter", from, to, 2, 3, cancellation.Token);
        IActionResult top = await controller.GetTopEvents(cancellation.Token);
        IActionResult single = await controller.GetEvent(data.Id, cancellation.Token);
        IActionResult updated = await controller.UpdateEvent(data.Id, input, cancellation.Token);
        IActionResult deleted = await controller.DeleteEvent(data.Id, cancellation.Token);

        // Assert
        Assert.Same(page, Assert.IsType<OkObjectResult>(list).Value);
        Assert.Same(events.Ranking, Assert.IsType<OkObjectResult>(top).Value);
        Assert.Same(data, Assert.IsType<OkObjectResult>(single).Value);
        Assert.Same(data, Assert.IsType<OkObjectResult>(updated).Value);
        Assert.IsType<NoContentResult>(deleted);
        Assert.Equal(("Filter", from, to, 2, 3), events.Filters);
        Assert.Equal(new[] { data.Id, data.Id, data.Id }, events.Ids);
        Assert.Same(input, events.UpdatedInput);
        Assert.Equal(5, events.Tokens.Count);
        Assert.All(events.Tokens, token => Assert.Equal(cancellation.Token, token));
    }

    /// <summary>Возвращает заданные результаты и запоминает аргументы вызовов.</summary>
    private class EventServiceStub : IEventService
    {
        public IReadOnlyList<EventDto> Ranking { get; set; } = [];
        public ServiceResult<EventDto> Result { get; set; } = ServiceResult<EventDto>.Fail(ServiceErrorType.NotFound, "Missing.");
        public ServiceResult DeleteResult { get; set; } = ServiceResult.Fail(ServiceErrorType.NotFound, "Missing.");
        public PaginatedResult Page { get; set; } = new PaginatedResult();
        public List<CancellationToken> Tokens { get; } = [];
        public List<Guid> Ids { get; } = [];
        public CreateEventDto? CreatedInput { get; private set; }
        public UpdateEventDto? UpdatedInput { get; private set; }
        public (string? Title, DateTime? From, DateTime? To, int Page, int PageSize)? Filters { get; private set; }

        /// <inheritdoc />
        public Task<IReadOnlyList<EventDto>> GetTopEventsAsync(CancellationToken cancellationToken = default)
        {
            Tokens.Add(cancellationToken);

            return Task.FromResult(Ranking);
        }

        public Task<ServiceResult<EventDto>> GetEventByIdAsync(Guid id, CancellationToken cancellationToken = default)
        {
            Ids.Add(id);
            Tokens.Add(cancellationToken);

            return Task.FromResult(Result);
        }

        public Task<PaginatedResult> GetEventsAsync(string? title = null, DateTime? from = null, DateTime? to = null,
            int page = 1, int pageSize = 10, CancellationToken cancellationToken = default)
        {
            Filters = (title, from, to, page, pageSize);
            Tokens.Add(cancellationToken);

            return Task.FromResult(Page);
        }

        public Task<ServiceResult<EventDto>> CreateEventAsync(CreateEventDto input, CancellationToken cancellationToken = default)
        {
            CreatedInput = input;
            Tokens.Add(cancellationToken);

            return Task.FromResult(Result);
        }

        public Task<ServiceResult<EventDto>> UpdateEventAsync(Guid id, UpdateEventDto input, CancellationToken cancellationToken = default)
        {
            Ids.Add(id);
            UpdatedInput = input;
            Tokens.Add(cancellationToken);

            return Task.FromResult(Result);
        }

        public Task<ServiceResult> DeleteEventAsync(Guid id, CancellationToken cancellationToken = default)
        {
            Ids.Add(id);
            Tokens.Add(cancellationToken);

            return Task.FromResult(DeleteResult);
        }
    }

}
