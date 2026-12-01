using EventManager.Users.Api.Extensions;
using EventManager.Users.Application.Models.Dtos;
using EventManager.Users.Application.Models.Results;
using EventManager.Users.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EventManager.Users.Api.Controllers
{
    /// <summary>Обрабатывает регистрацию пользователей и вход по логину и паролю.</summary>
    /// <param name="userService">Сервис регистрации и входа.</param>
    [Route("[controller]")]
    [ApiController]
    [AllowAnonymous]
    [Produces("application/json")]
    public class AuthController(IUserService userService) : ControllerBase
    {
        /// <summary>Регистрирует пользователя с ролью User по умолчанию; учебное ТЗ также разрешает выбрать Admin.</summary>
        /// <param name="dto">Логин, пароль и необязательная роль.</param>
        /// <param name="cancellationToken">Токен отмены HTTP-запроса.</param>
        /// <response code="204">Пользователь зарегистрирован. Тело ответа отсутствует.</response>
        /// <response code="400">Переданы невалидные данные.</response>
        /// <response code="409">Логин уже занят.</response>
        [HttpPost("register")]
        [Consumes("application/json")]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
        public async Task<IActionResult> Register([FromBody] RegisterUserDto dto, CancellationToken cancellationToken = default)
        {
            ServiceResult<UserInfo> result = await userService.RegisterAsync(dto, cancellationToken);
            return this.ToActionResult(result, _ => NoContent());
        }

        /// <summary>Проверяет логин и пароль и возвращает JWT для доступа к защищённым операциям.</summary>
        /// <param name="dto">Учётные данные пользователя.</param>
        /// <param name="cancellationToken">Токен отмены HTTP-запроса.</param>
        /// <response code="200">Возвращает JWT в поле token.</response>
        /// <response code="400">Переданы невалидные данные или неверный логин и пароль.</response>
        [HttpPost("login")]
        [Consumes("application/json")]
        [ProducesResponseType(typeof(TokenDto), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
        public async Task<IActionResult> Login([FromBody] LoginDto dto, CancellationToken cancellationToken = default)
        {
            ServiceResult<TokenDto> result = await userService.LoginAsync(dto, cancellationToken);
            return this.ToActionResult(result, token => Ok(token));
        }
    }
}
