using EventManager.Events.Api.Middlewares;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace EventManager.Events.Api.Tests.Middlewares
{
    public class GlobalExceptionMiddlewareTests
    {
        [Fact]
        public async Task InvokeAsync_PropagatesCancellation_WhenRequestIsAborted()
        {
            // Arrange
            using CancellationTokenSource cancellation = new CancellationTokenSource();
            cancellation.Cancel();
            DefaultHttpContext context = new DefaultHttpContext { RequestAborted = cancellation.Token };
            RequestDelegate next = _ => Task.FromCanceled(cancellation.Token);
            GlobalExceptionMiddleware middleware = new GlobalExceptionMiddleware(
                next, NullLogger<GlobalExceptionMiddleware>.Instance);

            // Act
            Task action = middleware.InvokeAsync(context);

            // Assert
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => action);
            Assert.NotEqual(StatusCodes.Status500InternalServerError, context.Response.StatusCode);
        }

        [Fact]
        public async Task InvokeAsync_ReturnsSafeProblemDetails_WhenUnexpectedExceptionOccurs()
        {
            // Arrange
            const string SECRET = "Database password: private-value";
            RequestDelegate next = _ => throw new InvalidOperationException(SECRET);
            GlobalExceptionMiddleware middleware = new GlobalExceptionMiddleware(
                next, NullLogger<GlobalExceptionMiddleware>.Instance);
            DefaultHttpContext context = new DefaultHttpContext();
            using MemoryStream body = new MemoryStream();
            context.Response.Body = body;

            // Act
            await middleware.InvokeAsync(context);

            // Assert
            Assert.Equal(StatusCodes.Status500InternalServerError, context.Response.StatusCode);
            body.Position = 0;
            using JsonDocument json = await JsonDocument.ParseAsync(body,
                cancellationToken: TestContext.Current.CancellationToken);
            Assert.Equal(500, json.RootElement.GetProperty("status").GetInt32());
            Assert.Equal("Не удалось обработать запрос", json.RootElement.GetProperty("title").GetString());
            Assert.Equal("Внутренняя ошибка сервера.", json.RootElement.GetProperty("detail").GetString());
            Assert.DoesNotContain(SECRET, json.RootElement.GetRawText());
            Assert.False(json.RootElement.TryGetProperty("stackTrace", out _));
        }

        private class StartedResponseFeature : HttpResponseFeature
        {
            public override bool HasStarted => true;
        }
    }
}
