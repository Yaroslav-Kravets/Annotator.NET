// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Services;

public interface IUserInteractionService
{
    Task ShowValidationAsync(string title, ValidationResult result);

    Task<bool> ConfirmAsync(
        string title,
        string message,
        DialogIcon icon = DialogIcon.Question,
        bool isDefaultConfirm = false);

    Task<bool> ConfirmWithListAsync(
        string title,
        string message,
        IReadOnlyList<string> items,
        string confirmLabel,
        string cancelLabel,
        DialogIcon icon = DialogIcon.Question,
        bool isDefaultConfirm = false);

    Task<UnsavedChangesChoice> ConfirmUnsavedChangesAsync(string title, string message);

    Task<ClassImportChoice> ConfirmClassImportAsync(string title, string message);
}
