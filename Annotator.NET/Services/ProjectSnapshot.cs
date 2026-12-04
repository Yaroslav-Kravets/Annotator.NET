// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Services;

using System.Collections.Immutable;
using Annotator.NET.Models;

internal sealed class ProjectSnapshot
{
    private readonly ImmutableArray<LabelClassSnapshot> classes;

    private ProjectSnapshot(
        int version,
        ImmutableArray<LabelClassSnapshot> classes,
        ImmutableArray<ImageSnapshot> images)
    {
        this.Version = version;
        this.classes = classes;
        this.Images = images;
    }

    public int Version { get; }

    public ImmutableArray<ImageSnapshot> Images { get; }

    public static ProjectSnapshot Capture(AnnotationProject project, ProjectSnapshot? baseline = null)
    {
        ArgumentNullException.ThrowIfNull(project);
        return CaptureIfChanged(project, baseline).Snapshot;
    }

    public static (ProjectSnapshot Snapshot, bool Changed) CaptureIfChanged(
        AnnotationProject project,
        ProjectSnapshot? baseline = null)
    {
        ArgumentNullException.ThrowIfNull(project);

        var (capturedClasses, classesChanged) = CaptureClasses(project.Classes, baseline);
        var (capturedImages, imagesChanged) = CaptureImages(project.Images, baseline);
        var versionChanged = baseline is null || baseline.Version != project.Version;

        if (baseline is not null && !versionChanged && !classesChanged && !imagesChanged)
        {
            return (baseline, false);
        }

        return (new ProjectSnapshot(project.Version, capturedClasses, capturedImages), true);
    }

    public ProjectSnapshot WithImage(int index, ImageSnapshot image)
    {
        ArgumentNullException.ThrowIfNull(image);
        if ((uint)index >= (uint)this.Images.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(index));
        }

        if (ReferenceEquals(this.Images[index], image) || this.Images[index].ContentEquals(image))
        {
            return this;
        }

        return new ProjectSnapshot(this.Version, this.classes, this.Images.SetItem(index, image));
    }

    public bool ClassesMatch(IReadOnlyList<LabelClass>? targetClasses)
    {
        if (targetClasses is null)
        {
            return this.classes.IsEmpty;
        }

        if (this.classes.Length != targetClasses.Count)
        {
            return false;
        }

        for (var i = 0; i < this.classes.Length; i++)
        {
            var snap = this.classes[i];
            var live = targetClasses[i];
            if (snap.Id != live.Id
                || !string.Equals(snap.Name, live.Name, StringComparison.Ordinal)
                || !string.Equals(snap.ColorArgb, live.ColorArgb, StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    public bool ContentEquals(ProjectSnapshot other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(this, other))
        {
            return true;
        }

        if (this.Version != other.Version || !this.ClassesEqual(other.classes))
        {
            return false;
        }

        if (this.Images.Length != other.Images.Length)
        {
            return false;
        }

        for (var i = 0; i < this.Images.Length; i++)
        {
            if (!this.Images[i].ContentEquals(other.Images[i]))
            {
                return false;
            }
        }

        return true;
    }

    public List<LabelClass> CloneClasses()
    {
        var list = new List<LabelClass>(this.classes.Length);
        foreach (var cls in this.classes)
        {
            list.Add(new LabelClass
            {
                Id = cls.Id,
                Name = cls.Name,
                ColorArgb = cls.ColorArgb,
            });
        }

        return list;
    }

    public AnnotationProject ToMutable()
    {
        var images = new List<ImageItem>(this.Images.Length);
        foreach (var image in this.Images)
        {
            images.Add(image.ToMutable());
        }

        return new AnnotationProject
        {
            Version = this.Version,
            Classes = this.CloneClasses(),
            Images = images,
        };
    }

    private static (ImmutableArray<LabelClassSnapshot> Classes, bool Changed) CaptureClasses(
        IReadOnlyList<LabelClass>? sourceClasses,
        ProjectSnapshot? baseline)
    {
        if (baseline is not null && baseline.ClassesMatch(sourceClasses))
        {
            return (baseline.classes, false);
        }

        if (sourceClasses is null || sourceClasses.Count == 0)
        {
            return (ImmutableArray<LabelClassSnapshot>.Empty, true);
        }

        var builder = ImmutableArray.CreateBuilder<LabelClassSnapshot>(sourceClasses.Count);
        foreach (var cls in sourceClasses)
        {
            builder.Add(new LabelClassSnapshot(cls.Id, cls.Name, cls.ColorArgb));
        }

        return (builder.MoveToImmutable(), true);
    }

    private static (ImmutableArray<ImageSnapshot> Images, bool Changed) CaptureImages(
        IReadOnlyList<ImageItem>? sourceImages,
        ProjectSnapshot? baseline)
    {
        if (sourceImages is null || sourceImages.Count == 0)
        {
            var wasEmpty = baseline is not null && baseline.Images.IsEmpty;
            return (wasEmpty ? baseline!.Images : ImmutableArray<ImageSnapshot>.Empty, !wasEmpty);
        }

        if (baseline is null || baseline.Images.IsEmpty)
        {
            var fresh = ImmutableArray.CreateBuilder<ImageSnapshot>(sourceImages.Count);
            foreach (var item in sourceImages)
            {
                fresh.Add(ImageSnapshot.From(item));
            }

            return (fresh.MoveToImmutable(), true);
        }

        var baselineImages = baseline.Images;
        var sameSequenceAndContent = sourceImages.Count == baselineImages.Length;
        Dictionary<string, ImageSnapshot>? lookup = null;
        var builder = ImmutableArray.CreateBuilder<ImageSnapshot>(sourceImages.Count);

        for (var i = 0; i < sourceImages.Count; i++)
        {
            var item = sourceImages[i];
            ImageSnapshot? reused = null;

            if (i < baselineImages.Length
                && string.Equals(baselineImages[i].AbsolutePath, item.AbsolutePath, StringComparison.Ordinal))
            {
                if (baselineImages[i].MatchesAnnotations(item))
                {
                    reused = baselineImages[i];
                }
            }
            else
            {
                sameSequenceAndContent = false;
                lookup ??= BuildImageLookup(baselineImages);
                if (lookup.TryGetValue(item.AbsolutePath, out var candidate)
                    && candidate.MatchesAnnotations(item))
                {
                    reused = candidate;
                }
            }

            if (reused is null)
            {
                sameSequenceAndContent = false;
                builder.Add(ImageSnapshot.From(item));
            }
            else
            {
                builder.Add(reused);
            }
        }

        if (sameSequenceAndContent)
        {
            return (baselineImages, false);
        }

        return (builder.MoveToImmutable(), true);
    }

    private static Dictionary<string, ImageSnapshot> BuildImageLookup(ImmutableArray<ImageSnapshot> images)
    {
        var map = new Dictionary<string, ImageSnapshot>(images.Length, StringComparer.Ordinal);
        foreach (var image in images)
        {
            map.TryAdd(image.AbsolutePath, image);
        }

        return map;
    }

    private bool ClassesEqual(ImmutableArray<LabelClassSnapshot> other)
    {
        if (this.classes.Length != other.Length)
        {
            return false;
        }

        for (var i = 0; i < this.classes.Length; i++)
        {
            if (this.classes[i] != other[i])
            {
                return false;
            }
        }

        return true;
    }

    private sealed record LabelClassSnapshot(int Id, string Name, string ColorArgb);
}
