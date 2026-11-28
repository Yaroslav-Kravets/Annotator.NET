namespace Annotator.NET.Services;

public interface IUserInteractionService
{
    Task ShowValidationAsync(string title, ValidationResult result);
    Task<bool> ConfirmAsync(string title, string message);
}
