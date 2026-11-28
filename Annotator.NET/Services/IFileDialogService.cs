namespace Annotator.NET.Services;

public interface IFileDialogService
{
    Task<IReadOnlyList<string>> PickImageFilesAsync();
    Task<string?> PickFolderAsync();
    Task<string?> SaveProjectPathAsync(string? suggestedBaseName);
    Task<string?> LoadProjectPathAsync();
    Task<string?> SaveClassesPathAsync(string? suggestedBaseName);
    Task<string?> LoadClassesPathAsync();
    Task<string?> PickExportFolderAsync();
    Task<string?> PickDataYamlAsync();
}
