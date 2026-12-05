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
        ArgumentNullException.ThrowIfNull(file);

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

        ValidateClasses(file.Classes, result);
        return result;
    }

    internal static HashSet<int> ValidateClasses(IReadOnlyList<LabelClass> classes, ValidationResult result)
    {
        ArgumentNullException.ThrowIfNull(classes);
        ArgumentNullException.ThrowIfNull(result);

        var ids = new HashSet<int>();
        for (var i = 0; i < classes.Count; i++)
        {
            var c = classes[i];
            if (c is null)
            {
                result.AddError($"classes[{i}] is null.");
                continue;
            }

            if (c.Id < 0)
            {
                result.AddError($"Class id {c.Id} must be non-negative.");
            }

            if (string.IsNullOrWhiteSpace(c.Name))
            {
                result.AddError($"Class id {c.Id} has an empty name.");
            }

            if (!ids.Add(c.Id))
            {
                result.AddError($"Duplicate class id {c.Id}.");
            }

            if (!ClassColors.IsValidHex(c.ColorArgb))
            {
                result.AddError($"Class id {c.Id} has invalid colorArgb.");
            }
        }

        return ids;
    }
}
