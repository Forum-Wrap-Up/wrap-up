using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace ForumWrapUp.Web.Models;

public sealed class RegistrationViewModel
{
    [Required(ErrorMessage = "Inserisci il tuo MID.")]
    public string Mid { get; set; } = string.Empty;

    [DataType(DataType.Password)]
    public string? Password { get; set; }

    [DataType(DataType.Password)]
    public string? ConfirmPassword { get; set; }

    [BindNever]
    public string? VerificationCode { get; set; }

    [BindNever]
    public DateTime? ExpiresAtUtc { get; set; }

    [BindNever]
    public bool Verified { get; set; }
}
