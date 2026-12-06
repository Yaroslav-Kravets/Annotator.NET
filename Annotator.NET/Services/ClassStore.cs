// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Services;

using System.IO.Abstractions;
using System.Text.Json;
using System.Text.Json.Serialization;
using Annotator.NET.Models;

public static class ClassStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static void Save(
        IFileSystem fileSystem,
        IReadOnlyList<LabelClass> classes,
        string path,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(fileSystem);
        ArgumentNullException.ThrowIfNull(classes);
        ArgumentNullException.ThrowIfNull(path);

        cancellationToken.ThrowIfCancellationRequested();
        FileFormat.EnsureExtension(path, FileFormat.ClassesExtension);
        var file = new ClassListFile { Classes = classes.ToList() };
        var json = JsonSerializer.Serialize(file, Options);
        cancellationToken.ThrowIfCancellationRequested();
        AtomicFileWriter.WriteAllTextAtomic(fileSystem, path, json, cancellationToken);
    }

    public static (ClassListFile File, ValidationResult Validation) Load(
        IFileSystem fileSystem,
        string path,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(fileSystem);
        ArgumentNullException.ThrowIfNull(path);

        cancellationToken.ThrowIfCancellationRequested();
        FileFormat.EnsureExtension(path, FileFormat.ClassesExtension);
        ClassListFile file;
        try
        {
            var text = fileSystem.File.ReadAllText(path);
            cancellationToken.ThrowIfCancellationRequested();
            var deserialized = JsonSerializer.Deserialize<ClassListFile>(text, Options);
            if (deserialized is null)
            {
                var vr = new ValidationResult();
                vr.AddError("Class file is null or empty.");
                throw new ProjectValidationException(vr);
            }

            file = deserialized;
        }
        catch (JsonException ex)
        {
            var vr = new ValidationResult();
            vr.AddError($"Invalid JSON: {ex.Message}");
            throw new ProjectValidationException(vr);
        }

        var validation = ClassListValidator.Validate(file);
        if (!validation.IsValid)
        {
            throw new ProjectValidationException(validation);
        }

        return (file, validation);
    }
}
