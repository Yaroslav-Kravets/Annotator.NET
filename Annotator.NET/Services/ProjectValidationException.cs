namespace Annotator.NET.Services;

public sealed class ProjectValidationException : Exception
{
    public ValidationResult Result { get; }
    public ProjectValidationException(ValidationResult result)
        : base(string.Join(Environment.NewLine, result.Errors)) => Result = result;
}
