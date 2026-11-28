// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Services;

using Annotator.NET.Models;

public static class ClassListValidator
{
    public static ValidationResult Validate(ClassListFile file)
    {
        var result = new ValidationResult();
        if (file.Version != FileFormat.SupportedVersion)
        {
            result.AddError($"Unsupported class file version {file.Version}.");
        }

        if (file.Classes is null || file.Classes.Count == 0)
        {
            result.AddError("Class file must contain at least one class.");
            return result;
        }

        var ids = new HashSet<int>();
        foreach (var c in file.Classes)
        {
            if (string.IsNullOrWhiteSpace(c.Name))
            {
                result.AddError($"Class id {c.Id} has an empty name.");
            }

            if (!ids.Add(c.Id))
            {
                result.AddError($"Duplicate class id {c.Id}.");
            }

            if (string.IsNullOrWhiteSpace(c.ColorArgb) || !c.ColorArgb.StartsWith('#'))
            {
                result.AddError($"Class id {c.Id} has invalid colorArgb.");
            }
        }

        return result;
    }
}
