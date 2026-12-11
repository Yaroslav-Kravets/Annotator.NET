// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Services;

using System.IO.Abstractions;
using Annotator.NET.Models;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

public static class YoloExporter
{
    public static IReadOnlyList<ImageItem> FindMissingImages(
        IFileSystem fileSystem,
        AnnotationProject project,
        IProgress<OperationProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(fileSystem);
        ArgumentNullException.ThrowIfNull(project);

        cancellationToken.ThrowIfCancellationRequested();
        if (project.Images is null)
        {
            var validation = new ValidationResult();
            validation.AddError("Missing images array.");
            throw new ProjectValidationException(validation);
        }

        var fs = fileSystem;
        var missing = new List<ImageItem>();
        for (var i = 0; i < project.Images.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            progress?.Report(new OperationProgress(
                i + 1,
                project.Images.Count,
                $"Checking images ({i + 1} / {project.Images.Count})..."));

            var image = project.Images[i];
            if (image is null)
            {
                var validation = new ValidationResult();
                validation.AddError($"image[{i}] is null.");
                throw new ProjectValidationException(validation);
            }

            if (IsMissingImage(fs, image))
            {
                missing.Add(image);
            }
        }

        return missing;
    }

    public static void Export(
        IFileSystem fileSystem,
        AnnotationProject project,
        string rootFolder,
        bool skipMissingImages = false,
        IProgress<OperationProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(fileSystem);
        ArgumentNullException.ThrowIfNull(project);
        ArgumentException.ThrowIfNullOrWhiteSpace(rootFolder);

        cancellationToken.ThrowIfCancellationRequested();
        var fs = fileSystem;
        var detectRoot = fs.Path.Combine(rootFolder, "detect");
        var segmentRoot = fs.Path.Combine(rootFolder, "segment");
        var entries = BuildExportPlan(fs, project.Images, detectRoot, segmentRoot, skipMissingImages, cancellationToken);
        var classMap = BuildClassExportMap(project.Classes, entries);
        EnsureTargetDirectoriesDoNotExist(fs, detectRoot, segmentRoot);

        fs.Directory.CreateDirectory(rootFolder);
        var totalSteps = entries.Count * 2;
        var completed = 0;
        var createdDetect = false;
        var createdSegment = false;
        try
        {
            createdDetect = true;
            ExportDataset(fs, entries, classMap, detectRoot, detect: true, totalSteps, ref completed, progress, cancellationToken);
            createdSegment = true;
            ExportDataset(fs, entries, classMap, segmentRoot, detect: false, totalSteps, ref completed, progress, cancellationToken);
        }
        catch
        {
            if (createdDetect)
            {
                TryDeleteDirectory(fs, detectRoot);
            }

            if (createdSegment)
            {
                TryDeleteDirectory(fs, segmentRoot);
            }

            throw;
        }
    }

    private static void EnsureTargetDirectoriesDoNotExist(IFileSystem fs, string detectRoot, string segmentRoot)
    {
        if (fs.Directory.Exists(detectRoot)
            || fs.File.Exists(detectRoot)
            || fs.Directory.Exists(segmentRoot)
            || fs.File.Exists(segmentRoot))
        {
            var validation = new ValidationResult();
            validation.AddError("Export folder already contains 'detect' or 'segment'. Choose a new or empty folder.");
            throw new ProjectValidationException(validation);
        }
    }

    private static bool IsMissingImage(IFileSystem fs, ImageItem image)
        => string.IsNullOrWhiteSpace(image.AbsolutePath) || !fs.File.Exists(image.AbsolutePath);

    private static List<ExportEntry> BuildExportPlan(
        IFileSystem fs,
        IReadOnlyList<ImageItem>? images,
        string detectRoot,
        string segmentRoot,
        bool skipMissingImages,
        CancellationToken cancellationToken)
    {
        if (images is null)
        {
            var validation = new ValidationResult();
            validation.AddError("Missing images array.");
            throw new ProjectValidationException(validation);
        }

        var entries = new List<ExportEntry>();
        var missing = new List<ImageItem>();
        var usedStems = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var detectImagesDir = fs.Path.GetFullPath(fs.Path.Combine(detectRoot, "images", "train"));
        var segmentImagesDir = fs.Path.GetFullPath(fs.Path.Combine(segmentRoot, "images", "train"));
        var pathComparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

        for (var i = 0; i < images.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var image = images[i];
            if (image is null)
            {
                var validation = new ValidationResult();
                validation.AddError($"image[{i}] is null.");
                throw new ProjectValidationException(validation);
            }

            if (IsMissingImage(fs, image))
            {
                if (!skipMissingImages)
                {
                    missing.Add(image);
                }

                continue;
            }

            var fullSrc = fs.Path.GetFullPath(image.AbsolutePath);
            var srcDir = fs.Path.GetDirectoryName(fullSrc);
            if (string.Equals(srcDir, detectImagesDir, pathComparison)
                || string.Equals(srcDir, segmentImagesDir, pathComparison))
            {
                throw new InvalidOperationException("Export destination cannot be the same folder as source images.");
            }

            var ext = fs.Path.GetExtension(fullSrc);
            var rawStem = fs.Path.GetFileNameWithoutExtension(fullSrc);
            var stem = AllocateUniqueStem(rawStem, usedStems);
            entries.Add(new ExportEntry(image, stem + ext, stem));
        }

        if (missing.Count > 0)
        {
            var validation = new ValidationResult();
            foreach (var image in missing)
            {
                var label = string.IsNullOrWhiteSpace(image.AbsolutePath) ? "(empty path)" : image.AbsolutePath;
                validation.AddError($"Missing image file: {label}");
            }

            throw new ProjectValidationException(validation);
        }

        return entries;
    }

    private static string AllocateUniqueStem(string rawStem, HashSet<string> usedStems)
    {
        var baseStem = string.IsNullOrWhiteSpace(rawStem) ? "image" : rawStem;
        if (usedStems.Add(baseStem))
        {
            return baseStem;
        }

        var suffix = 2;
        while (true)
        {
            var candidate = $"{baseStem}_{suffix}";
            if (usedStems.Add(candidate))
            {
                return candidate;
            }

            suffix++;
        }
    }

    private static ClassExportMap BuildClassExportMap(
        IReadOnlyList<LabelClass>? classes,
        IReadOnlyList<ExportEntry> entries)
    {
        var validation = new ValidationResult();
        if (classes is null || classes.Count == 0)
        {
            validation.AddError("Project must contain at least one class.");
            throw new ProjectValidationException(validation);
        }

        var validClasses = new List<LabelClass>(classes.Count);
        var seenIds = new HashSet<int>();
        for (var i = 0; i < classes.Count; i++)
        {
            var cls = classes[i];
            if (cls is null)
            {
                validation.AddError($"classes[{i}] is null.");
                continue;
            }

            if (cls.Id < 0)
            {
                validation.AddError($"Class id {cls.Id} must be non-negative.");
            }

            if (string.IsNullOrWhiteSpace(cls.Name))
            {
                validation.AddError($"Class id {cls.Id} has an empty name.");
            }

            if (!seenIds.Add(cls.Id))
            {
                validation.AddError($"Duplicate class id {cls.Id}.");
            }

            validClasses.Add(cls);
        }

        foreach (var entry in entries)
        {
            var imageLabel = string.IsNullOrWhiteSpace(entry.Image.FileName)
                ? entry.Image.AbsolutePath
                : entry.Image.FileName;
            if (entry.Image.Annotations is null)
            {
                validation.AddError($"{imageLabel}: missing annotations array.");
                continue;
            }

            for (var a = 0; a < entry.Image.Annotations.Count; a++)
            {
                var ann = entry.Image.Annotations[a];
                if (ann is null)
                {
                    validation.AddError($"{imageLabel}, annotation {a}: entry is null.");
                    continue;
                }

                if (!seenIds.Contains(ann.ClassId))
                {
                    validation.AddError($"{imageLabel}: annotation references unknown class id {ann.ClassId}.");
                }

                if (ann.Kind == AnnotationKind.Box)
                {
                    if (ann.Box is null)
                    {
                        validation.AddError($"{imageLabel}, annotation {a}: box is missing.");
                    }
                }
                else if (ann.Kind == AnnotationKind.Polygon)
                {
                    if (ann.PolygonPoints is null)
                    {
                        validation.AddError($"{imageLabel}, annotation {a}: missing polygonPoints array.");
                    }
                }
                else
                {
                    validation.AddError($"{imageLabel}, annotation {a}: unknown kind.");
                }
            }
        }

        if (!validation.IsValid)
        {
            throw new ProjectValidationException(validation);
        }

        var ordered = validClasses.OrderBy(c => c.Id).ToList();
        var idMap = new Dictionary<int, int>(ordered.Count);
        var names = new Dictionary<int, string>(ordered.Count);
        for (var i = 0; i < ordered.Count; i++)
        {
            var cls = ordered[i];
            idMap[cls.Id] = i;
            names[i] = cls.Name;
        }

        return new ClassExportMap(idMap, names);
    }

    private static void ExportDataset(
        IFileSystem fs,
        IReadOnlyList<ExportEntry> entries,
        ClassExportMap classMap,
        string datasetRoot,
        bool detect,
        int totalSteps,
        ref int completed,
        IProgress<OperationProgress>? progress,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(fs);
        var destImageDir = fs.Path.Combine(datasetRoot, "images", "train");
        var labelDir = fs.Path.Combine(datasetRoot, "labels", "train");
        fs.Directory.CreateDirectory(destImageDir);
        fs.Directory.CreateDirectory(labelDir);

        var datasetLabel = detect ? "detect" : "segment";
        foreach (var entry in entries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var destImage = fs.Path.Combine(destImageDir, entry.DestImageFileName);
            CopyImage(fs, entry.Image.AbsolutePath, destImage);

            var labelPath = fs.Path.Combine(labelDir, entry.LabelStem + ".txt");
            var lines = BuildLabelLines(entry.Image, classMap.ClassIdToExportIndex, detect);
            fs.File.WriteAllLines(labelPath, lines);

            completed++;
            progress?.Report(new OperationProgress(
                completed,
                totalSteps,
                $"Exporting YOLO ({datasetLabel}: {completed} / {totalSteps})..."));
        }

        cancellationToken.ThrowIfCancellationRequested();
        WriteDataYaml(fs, datasetRoot, classMap.ExportNames);
    }

    private static void TryDeleteDirectory(IFileSystem fs, string path)
    {
        try
        {
            if (fs.Directory.Exists(path))
            {
                fs.Directory.Delete(path, recursive: true);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Best-effort cleanup of a newly created partial export directory.
        }
    }

    private static List<string> BuildLabelLines(
        ImageItem image,
        IReadOnlyDictionary<int, int> classIdToExportIndex,
        bool detect)
    {
        var lines = new List<string>();
        if (image.Annotations is null)
        {
            return lines;
        }

        foreach (var ann in image.Annotations)
        {
            if (ann is null)
            {
                continue;
            }

            var exportClassId = classIdToExportIndex[ann.ClassId];
            if (detect)
            {
                if (ann.Kind == AnnotationKind.Box)
                {
                    if (YoloFormat.TryFormatDetectLine(exportClassId, ann.Box, out var line))
                    {
                        lines.Add(line);
                    }
                }
                else if (ann.Kind == AnnotationKind.Polygon && YoloFormat.IsValidPolygon(ann.PolygonPoints))
                {
                    var box = YoloFormat.PolygonToBoundingBox(ann.PolygonPoints);
                    if (YoloFormat.TryFormatDetectLine(exportClassId, box, out var line))
                    {
                        lines.Add(line);
                    }
                }
            }
            else
            {
                if (ann.Kind == AnnotationKind.Polygon)
                {
                    if (YoloFormat.TryFormatSegmentLine(exportClassId, ann.PolygonPoints, out var line))
                    {
                        lines.Add(line);
                    }
                }
                else if (ann.Kind == AnnotationKind.Box && YoloFormat.TryNormalizeBox(ann.Box, out var normalizedBox))
                {
                    var points = YoloFormat.BoxToPolygon(normalizedBox);
                    if (YoloFormat.TryFormatSegmentLine(exportClassId, points, out var line))
                    {
                        lines.Add(line);
                    }
                }
            }
        }

        return lines;
    }

    private static void WriteDataYaml(IFileSystem fs, string datasetRoot, Dictionary<int, string> names)
    {
        ArgumentNullException.ThrowIfNull(fs);
        var dict = new Dictionary<string, object?>
        {
            ["train"] = "images/train",
            ["val"] = "images/train",
            ["names"] = names,
        };

        var serializer = new SerializerBuilder()
            .WithNamingConvention(CamelCaseNamingConvention.Instance)
            .WithEventEmitter(next => new DoubleQuotedStringYamlEventEmitter(next))
            .Build();
        fs.File.WriteAllText(fs.Path.Combine(datasetRoot, "data.yaml"), serializer.Serialize(dict));
    }

    private static void CopyImage(IFileSystem fs, string source, string dest)
    {
        ArgumentNullException.ThrowIfNull(fs);
        fs.File.Copy(source, dest, overwrite: true);
    }

    private sealed record ExportEntry(ImageItem Image, string DestImageFileName, string LabelStem);

    private sealed record ClassExportMap(
        IReadOnlyDictionary<int, int> ClassIdToExportIndex,
        Dictionary<int, string> ExportNames);
}
