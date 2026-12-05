// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Services;

using System.Collections.Immutable;
using Annotator.NET.Models;

internal sealed class ImageSnapshot
{
    private readonly ImmutableArray<AnnotationSnapshot> annotations;

    private ImageSnapshot(string absolutePath, ImmutableArray<AnnotationSnapshot> annotations)
    {
        this.AbsolutePath = absolutePath;
        this.annotations = annotations;
    }

    public string AbsolutePath { get; }

    public int AnnotationCount => this.annotations.Length;

    public static ImageSnapshot From(ImageItem item)
    {
        ArgumentNullException.ThrowIfNull(item);

        var sourceAnnotations = item.Annotations;
        if (sourceAnnotations is null || sourceAnnotations.Count == 0)
        {
            return new ImageSnapshot(item.AbsolutePath, ImmutableArray<AnnotationSnapshot>.Empty);
        }

        var builder = ImmutableArray.CreateBuilder<AnnotationSnapshot>(sourceAnnotations.Count);
        foreach (var ann in sourceAnnotations)
        {
            var box = ann.Box is null
                ? null
                : new BoxSnapshot(ann.Box.X, ann.Box.Y, ann.Box.Width, ann.Box.Height);
            var points = ann.PolygonPoints is { Count: > 0 }
                ? ImmutableArray.CreateRange(ann.PolygonPoints)
                : ImmutableArray<double>.Empty;
            builder.Add(new AnnotationSnapshot(ann.Id, ann.ClassId, ann.Kind, box, points));
        }

        return new ImageSnapshot(item.AbsolutePath, builder.MoveToImmutable());
    }

    public bool Matches(ImageItem item)
    {
        ArgumentNullException.ThrowIfNull(item);

        return string.Equals(this.AbsolutePath, item.AbsolutePath, StringComparison.Ordinal)
            && this.MatchesAnnotations(item);
    }

    public bool MatchesAnnotations(ImageItem item)
    {
        ArgumentNullException.ThrowIfNull(item);

        var targetAnnotations = item.Annotations;
        if (targetAnnotations is null)
        {
            return this.annotations.IsEmpty;
        }

        if (this.annotations.Length != targetAnnotations.Count)
        {
            return false;
        }

        for (var i = 0; i < this.annotations.Length; i++)
        {
            if (!AnnotationMatches(this.annotations[i], targetAnnotations[i]))
            {
                return false;
            }
        }

        return true;
    }

    public bool ContentEquals(ImageSnapshot other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(this, other))
        {
            return true;
        }

        if (!string.Equals(this.AbsolutePath, other.AbsolutePath, StringComparison.Ordinal)
            || this.annotations.Length != other.annotations.Length)
        {
            return false;
        }

        for (var i = 0; i < this.annotations.Length; i++)
        {
            if (!SnapshotAnnotationsEqual(this.annotations[i], other.annotations[i]))
            {
                return false;
            }
        }

        return true;
    }

    public ImageItem ToMutable()
    {
        var list = new List<Annotation>(this.annotations.Length);
        foreach (var ann in this.annotations)
        {
            list.Add(new Annotation
            {
                Id = ann.Id,
                ClassId = ann.ClassId,
                Kind = ann.Kind,
                Box = ann.Box is null
                    ? null
                    : new NormalizedBox
                    {
                        X = ann.Box.X,
                        Y = ann.Box.Y,
                        Width = ann.Box.Width,
                        Height = ann.Box.Height,
                    },
                PolygonPoints = ann.PolygonPoints.IsEmpty
                    ? new List<double>()
                    : new List<double>(ann.PolygonPoints),
            });
        }

        return new ImageItem
        {
            AbsolutePath = this.AbsolutePath,
            Annotations = list,
        };
    }

    private static bool AnnotationMatches(AnnotationSnapshot snap, Annotation live)
    {
        if (snap.Id != live.Id
            || snap.ClassId != live.ClassId
            || snap.Kind != live.Kind)
        {
            return false;
        }

        if (!BoxMatches(snap.Box, live.Box))
        {
            return false;
        }

        var livePoints = live.PolygonPoints;
        if (livePoints is null)
        {
            return snap.PolygonPoints.IsEmpty;
        }

        if (snap.PolygonPoints.Length != livePoints.Count)
        {
            return false;
        }

        for (var i = 0; i < snap.PolygonPoints.Length; i++)
        {
            if (!snap.PolygonPoints[i].Equals(livePoints[i]))
            {
                return false;
            }
        }

        return true;
    }

    private static bool BoxMatches(BoxSnapshot? snap, NormalizedBox? live)
    {
        if (snap is null && live is null)
        {
            return true;
        }

        if (snap is null || live is null)
        {
            return false;
        }

        return snap.X.Equals(live.X)
            && snap.Y.Equals(live.Y)
            && snap.Width.Equals(live.Width)
            && snap.Height.Equals(live.Height);
    }

    private static bool SnapshotAnnotationsEqual(AnnotationSnapshot left, AnnotationSnapshot right)
    {
        if (ReferenceEquals(left, right))
        {
            return true;
        }

        if (left.Id != right.Id
            || left.ClassId != right.ClassId
            || left.Kind != right.Kind
            || !Equals(left.Box, right.Box)
            || left.PolygonPoints.Length != right.PolygonPoints.Length)
        {
            return false;
        }

        for (var i = 0; i < left.PolygonPoints.Length; i++)
        {
            if (!left.PolygonPoints[i].Equals(right.PolygonPoints[i]))
            {
                return false;
            }
        }

        return true;
    }

    private sealed record BoxSnapshot(double X, double Y, double Width, double Height);

    private sealed record AnnotationSnapshot(
        Guid Id,
        int ClassId,
        AnnotationKind Kind,
        BoxSnapshot? Box,
        ImmutableArray<double> PolygonPoints);
}
