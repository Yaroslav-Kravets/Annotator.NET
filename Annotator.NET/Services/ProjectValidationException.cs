// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Services;

public sealed class ProjectValidationException : Exception
{
    public ProjectValidationException(ValidationResult result)
        : base(string.Join(Environment.NewLine, result.Errors)) => this.Result = result;

    public ValidationResult Result { get; }
}
