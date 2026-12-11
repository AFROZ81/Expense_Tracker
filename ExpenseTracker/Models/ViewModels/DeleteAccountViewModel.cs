using System.ComponentModel.DataAnnotations;

namespace ExpenseTracker.Models.ViewModels;

public class DeleteAccountViewModel
{
    [Required, EmailAddress]
    public string EmailConfirmation { get; set; } = string.Empty;

    [Required, DataType(DataType.Password)]
    public string Password { get; set; } = string.Empty;
}
