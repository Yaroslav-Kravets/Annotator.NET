// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Tests;

using Annotator.NET.Services;

internal sealed class StubUserInteractionService : IUserInteractionService
{
    public bool ConfirmResult { get; set; }

    public int ShowValidationCallCount { get; private set; }

    public string? LastTitle { get; private set; }

    public ValidationResult? LastValidationResult { get; private set; }

    public Task ShowValidationAsync(string title, ValidationResult result)
    {
        this.ShowValidationCallCount++;
        this.LastTitle = title;
        this.LastValidationResult = result;
        return Task.CompletedTask;
    }

    public Task<bool> ConfirmAsync(string title, string message) => Task.FromResult(this.ConfirmResult);
}
