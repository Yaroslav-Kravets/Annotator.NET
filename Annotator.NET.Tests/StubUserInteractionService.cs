// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Tests;

using Annotator.NET.Services;

internal sealed class StubUserInteractionService : IUserInteractionService
{
    public Func<Task>? BeforeConfirmAsync { get; set; }

    public Func<Task>? BeforeConfirmClassImportAsync { get; set; }

    public bool ConfirmResult { get; set; }

    public UnsavedChangesChoice UnsavedChangesResult { get; set; } = UnsavedChangesChoice.Discard;

    public ClassImportChoice ClassImportResult { get; set; } = ClassImportChoice.Replace;

    public int ShowValidationCallCount { get; private set; }

    public int ConfirmWithListCallCount { get; private set; }

    public int ConfirmUnsavedChangesCallCount { get; private set; }

    public int ConfirmClassImportCallCount { get; private set; }

    public string? LastTitle { get; private set; }

    public ValidationResult? LastValidationResult { get; private set; }

    public string? LastConfirmTitle { get; private set; }

    public string? LastConfirmMessage { get; private set; }

    public IReadOnlyList<string>? LastConfirmItems { get; private set; }

    public string? LastConfirmLabel { get; private set; }

    public string? LastCancelLabel { get; private set; }

    public string? LastUnsavedChangesTitle { get; private set; }

    public Task ShowValidationAsync(string title, ValidationResult result)
    {
        this.ShowValidationCallCount++;
        this.LastTitle = title;
        this.LastValidationResult = result;
        return Task.CompletedTask;
    }

    public async Task<bool> ConfirmAsync(
        string title,
        string message,
        DialogIcon icon = DialogIcon.Question,
        bool isDefaultConfirm = false)
    {
        if (this.BeforeConfirmAsync is not null)
        {
            await this.BeforeConfirmAsync();
        }

        return this.ConfirmResult;
    }

    public Task<bool> ConfirmWithListAsync(
        string title,
        string message,
        IReadOnlyList<string> items,
        string confirmLabel,
        string cancelLabel,
        DialogIcon icon = DialogIcon.Question,
        bool isDefaultConfirm = false)
    {
        this.ConfirmWithListCallCount++;
        this.LastConfirmTitle = title;
        this.LastConfirmMessage = message;
        this.LastConfirmItems = items.ToList();
        this.LastConfirmLabel = confirmLabel;
        this.LastCancelLabel = cancelLabel;
        return Task.FromResult(this.ConfirmResult);
    }

    public Task<UnsavedChangesChoice> ConfirmUnsavedChangesAsync(string title, string message)
    {
        this.ConfirmUnsavedChangesCallCount++;
        this.LastUnsavedChangesTitle = title;
        return Task.FromResult(this.UnsavedChangesResult);
    }

    public async Task<ClassImportChoice> ConfirmClassImportAsync(string title, string message)
    {
        this.ConfirmClassImportCallCount++;
        if (this.BeforeConfirmClassImportAsync is not null)
        {
            await this.BeforeConfirmClassImportAsync();
        }

        return this.ClassImportResult;
    }
}
