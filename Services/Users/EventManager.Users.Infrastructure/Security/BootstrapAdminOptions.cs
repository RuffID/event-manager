namespace EventManager.Users.Infrastructure.Security;

/// <summary>Задаёт реквизиты для начального создания администратора.</summary>
public class BootstrapAdminOptions
{
    public const string SECTION_NAME = "BootstrapAdmin";

    public string Login { get; set; } = string.Empty;

    public string Password { get; set; } = string.Empty;
}
