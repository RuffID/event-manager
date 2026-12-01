using EventManager.Users.Api.Controllers;
using EventManager.Users.Api.Tests.Services;
using EventManager.Users.Application.Abstractions.Security;
using EventManager.Users.Application.Models.Dtos;
using EventManager.Users.Application.Services;
using EventManager.Users.Domain.Entities;
using EventManager.Users.Domain.Enums;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Xunit;
using BookingsAuthentication = EventManager.Bookings.Api.Extensions.AuthenticationServiceCollectionExtensions;
using EventsAuthentication = EventManager.Events.Api.Extensions.AuthenticationServiceCollectionExtensions;

namespace EventManager.Users.Api.Tests.Controllers;

public class AuthFlowTests
{
    [Theory]
    [InlineData(UserRole.User)]
    [InlineData(UserRole.Admin)]
    public async Task RegisterAndLogin_StorePasswordHashAndIssueTokenWithSavedIdentity(UserRole role)
    {
        // Arrange
        using ServiceTestContext database = new ServiceTestContext();
        using IServiceScope scope = database.ServiceProvider.CreateScope();
        AuthController controller = new AuthController(scope.ServiceProvider.GetRequiredService<IUserService>());
        RegisterUserDto input = new RegisterUserDto { Login = "student", Password = "private-password" };
        if (role == UserRole.Admin)
        {
            input.Role = UserRole.Admin;
        }

        CancellationToken cancellationToken = TestContext.Current.CancellationToken;

        // Act
        IActionResult registered = await controller.Register(input, cancellationToken);
        IActionResult loggedIn = await controller.Login(
            new LoginDto { Login = input.Login, Password = input.Password }, cancellationToken);

        // Assert
        Assert.IsType<NoContentResult>(registered);
        TokenDto response = Assert.IsType<TokenDto>(Assert.IsType<OkObjectResult>(loggedIn).Value);
        User stored = await database.Context.Users.AsNoTracking().SingleAsync(cancellationToken);
        Assert.Equal(role, stored.Role);
        Assert.NotEqual(input.Password, stored.PasswordHash);
        IPasswordHasher hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();
        Assert.True(hasher.Verify(input.Password, stored.PasswordHash));
        JsonWebToken token = new JsonWebTokenHandler().ReadJsonWebToken(response.Token);
        Assert.Equal(stored.Id.ToString("D"), token.Subject);
        Assert.Equal(stored.Login, token.GetClaim(JwtRegisteredClaimNames.UniqueName).Value);
        Assert.Equal(role.ToString(), token.GetClaim("role").Value);
        Assert.DoesNotContain(token.Claims, claim => claim.Value == stored.PasswordHash);
        Assert.DoesNotContain(token.Claims, claim => claim.Value == input.Password);

        ServiceCollection events = new ServiceCollection();
        EventsAuthentication.AddJwtAuthentication(events, database.JwtConfiguration);
        await AssertAcceptsLoginToken(events, response.Token, stored);

        ServiceCollection bookings = new ServiceCollection();
        BookingsAuthentication.AddJwtAuthentication(bookings, database.JwtConfiguration);
        await AssertAcceptsLoginToken(bookings, response.Token, stored);
    }

    private static async Task AssertAcceptsLoginToken(IServiceCollection services, string token, User user)
    {
        services.AddLogging();
        using ServiceProvider provider = services.BuildServiceProvider();
        using IServiceScope request = provider.CreateScope();
        DefaultHttpContext context = new DefaultHttpContext { RequestServices = request.ServiceProvider };
        context.Request.Headers.Authorization = $"Bearer {token}";

        AuthenticateResult result = await context.AuthenticateAsync();

        Assert.True(result.Succeeded, result.Failure?.Message);
        Assert.Equal(user.Id.ToString("D"), result.Principal.FindFirst("sub")?.Value);
        Assert.True(result.Principal.IsInRole(user.Role.ToString()));
        Assert.Equal(user.Role == UserRole.Admin, result.Principal.IsInRole("Admin"));
    }

    [Fact]
    public async Task Login_UnknownUserAndWrongPasswordReturnSameBadRequest()
    {
        // Arrange
        using ServiceTestContext database = new ServiceTestContext();
        using IServiceScope scope = database.ServiceProvider.CreateScope();
        AuthController controller = new AuthController(scope.ServiceProvider.GetRequiredService<IUserService>());
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        await controller.Register(new RegisterUserDto { Login = "student", Password = "private-password" }, cancellationToken);

        // Act
        IActionResult missing = await controller.Login(
            new LoginDto { Login = "unknown", Password = "wrong-password" }, cancellationToken);
        IActionResult wrong = await controller.Login(
            new LoginDto { Login = "student", Password = "wrong-password" }, cancellationToken);

        // Assert
        ObjectResult first = Assert.IsType<ObjectResult>(missing);
        ObjectResult second = Assert.IsType<ObjectResult>(wrong);
        Assert.Equal(StatusCodes.Status400BadRequest, first.StatusCode);
        Assert.Equal(first.StatusCode, second.StatusCode);
        ProblemDetails firstError = Assert.IsType<ProblemDetails>(first.Value);
        ProblemDetails secondError = Assert.IsType<ProblemDetails>(second.Value);
        Assert.Equal(firstError.Detail, secondError.Detail);
        Assert.DoesNotContain("student", firstError.Detail!);
        Assert.DoesNotContain("wrong-password", firstError.Detail!);
        Assert.Equal(1, await database.Context.Users.CountAsync(cancellationToken));
    }
}
