using System.ComponentModel.DataAnnotations;

namespace FarmManagement.Models;

public sealed class LoginForm
{
    [Required(ErrorMessage = "Введіть ім’я користувача.")]
    [StringLength(80)]
    [Display(Name = "Ім’я користувача")]
    public string Username { get; set; } = string.Empty;

    [Required(ErrorMessage = "Введіть пароль.")]
    [StringLength(128)]
    [DataType(DataType.Password)]
    [Display(Name = "Пароль")]
    public string Password { get; set; } = string.Empty;

    public string? ReturnUrl { get; set; }
}

public record FarmNotification(string Message, DateTime CreatedAt, bool IsRead);
