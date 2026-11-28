// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Services;

public sealed class ValidationResult
{
    public List<string> Errors { get; } = new();

    public List<string> Warnings { get; } = new();

    public bool IsValid => this.Errors.Count == 0;

    public void AddError(string message) => this.Errors.Add(message);

    public void AddWarning(string message) => this.Warnings.Add(message);
}
