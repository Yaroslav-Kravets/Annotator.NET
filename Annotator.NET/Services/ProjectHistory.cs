// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Services;

using Annotator.NET.Models;

public sealed class ProjectHistory
{
    private const int MaxSteps = 100;

    private readonly List<HistoryStep> steps = new();
    private readonly Dictionary<long, string?> epochFilePaths = new();
    private long nextStepId = 1;
    private long nextFileEpoch = 1;
    private int index;
    private long cleanStepId;
    private long classesCleanStepId;
    private int depth;

    public ProjectHistory(AnnotationProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
        var id = this.nextStepId++;
        var epoch = this.nextFileEpoch++;
        this.steps.Add(new HistoryStep(id, ProjectSnapshot.Capture(project), epoch));
        this.epochFilePaths[epoch] = null;
        this.cleanStepId = id;
        this.classesCleanStepId = id;
    }

    internal ProjectSnapshot CurrentSnapshot => this.steps[this.index].Snapshot;

    internal int StepCount => this.steps.Count;

    internal ProjectSnapshot GetStepSnapshot(int stepIndex) => this.steps[stepIndex].Snapshot;

    public bool IsSuppressed { get; set; }

    public bool CanUndo => this.index > 0 && this.depth == 0 && !this.IsSuppressed;

    public bool CanRedo => this.index < this.steps.Count - 1 && this.depth == 0 && !this.IsSuppressed;

    public bool IsProjectDirty => this.steps[this.index].Id != this.cleanStepId;

    public bool AreClassesDirty => this.steps[this.index].Id != this.classesCleanStepId;

    public void BeginBatch()
    {
        if (this.IsSuppressed)
        {
            return;
        }

        this.depth++;
    }

    public bool EndBatch(AnnotationProject current)
    {
        ArgumentNullException.ThrowIfNull(current);
        if (this.IsSuppressed || this.depth == 0)
        {
            return false;
        }

        this.depth--;
        if (this.depth > 0)
        {
            return false;
        }

        return this.AppendIfChanged(current);
    }

    public void CommitBeforeAndAfter(AnnotationProject before, AnnotationProject after)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        if (this.IsSuppressed || this.depth > 0 || ProjectStore.ContentEquals(before, after))
        {
            return;
        }

        var current = this.steps[this.index];
        var beforeSnapshot = ProjectSnapshot.Capture(before, current.Snapshot);
        var afterSnapshot = ProjectSnapshot.Capture(after, beforeSnapshot);
        this.PushBeforeAndAfter(beforeSnapshot, afterSnapshot);
    }

    internal void CommitBeforeAndAfterSnapshot(ProjectSnapshot before, AnnotationProject after)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        if (this.IsSuppressed || this.depth > 0)
        {
            return;
        }

        var (afterSnapshot, changed) = ProjectSnapshot.CaptureIfChanged(after, before);
        if (!changed)
        {
            return;
        }

        this.PushBeforeAndAfter(before, afterSnapshot);
    }

    internal void CommitImageEdit(
        int imageIndex,
        ImageSnapshot beforeImage,
        ImageSnapshot afterImage,
        AnnotationProject currentProject)
    {
        ArgumentNullException.ThrowIfNull(beforeImage);
        ArgumentNullException.ThrowIfNull(afterImage);
        ArgumentNullException.ThrowIfNull(currentProject);
        if (this.IsSuppressed || this.depth > 0 || beforeImage.ContentEquals(afterImage))
        {
            return;
        }

        var current = this.steps[this.index];
        if (imageIndex >= 0
            && imageIndex < current.Snapshot.Images.Length
            && current.Snapshot.Version == currentProject.Version
            && current.Snapshot.Images.Length == currentProject.Images.Count
            && current.Snapshot.ClassesMatch(currentProject.Classes)
            && string.Equals(current.Snapshot.Images[imageIndex].AbsolutePath, beforeImage.AbsolutePath, StringComparison.Ordinal)
            && string.Equals(currentProject.Images[imageIndex].AbsolutePath, afterImage.AbsolutePath, StringComparison.Ordinal))
        {
            var beforeSnapshot = current.Snapshot.WithImage(imageIndex, beforeImage);
            var afterSnapshot = beforeSnapshot.WithImage(imageIndex, afterImage);
            if (!ReferenceEquals(beforeSnapshot, afterSnapshot))
            {
                this.PushBeforeAndAfter(beforeSnapshot, afterSnapshot);
            }

            return;
        }

        var fallbackAfter = ProjectSnapshot.Capture(currentProject, current.Snapshot);
        var fallbackBefore = imageIndex >= 0
            && imageIndex < fallbackAfter.Images.Length
            && string.Equals(fallbackAfter.Images[imageIndex].AbsolutePath, beforeImage.AbsolutePath, StringComparison.Ordinal)
            ? fallbackAfter.WithImage(imageIndex, beforeImage)
            : current.Snapshot;
        if (!fallbackBefore.ContentEquals(fallbackAfter))
        {
            this.PushBeforeAndAfter(fallbackBefore, fallbackAfter);
        }
    }

    public (AnnotationProject Project, bool RestoresProjectFilePath, string? ProjectFilePath)? TryUndo()
    {
        return this.TryUndoSnapshot() is { } step
            ? (step.Snapshot.ToMutable(), step.RestoresProjectFilePath, step.ProjectFilePath)
            : null;
    }

    public (AnnotationProject Project, bool RestoresProjectFilePath, string? ProjectFilePath)? TryRedo()
    {
        return this.TryRedoSnapshot() is { } step
            ? (step.Snapshot.ToMutable(), step.RestoresProjectFilePath, step.ProjectFilePath)
            : null;
    }

    internal (ProjectSnapshot Snapshot, bool RestoresProjectFilePath, string? ProjectFilePath)? TryUndoSnapshot()
    {
        if (!this.CanUndo)
        {
            return null;
        }

        var previousEpoch = this.steps[this.index].FileEpoch;
        this.index--;
        return this.RestoreCurrentSnapshot(previousEpoch);
    }

    internal (ProjectSnapshot Snapshot, bool RestoresProjectFilePath, string? ProjectFilePath)? TryRedoSnapshot()
    {
        if (!this.CanRedo)
        {
            return null;
        }

        var previousEpoch = this.steps[this.index].FileEpoch;
        this.index++;
        return this.RestoreCurrentSnapshot(previousEpoch);
    }

    public void MarkProjectClean() => this.cleanStepId = this.steps[this.index].Id;

    public void MarkClassesClean() => this.classesCleanStepId = this.steps[this.index].Id;

    public void SetCurrentProjectFilePath(string? projectFilePath)
    {
        this.epochFilePaths[this.steps[this.index].FileEpoch] = projectFilePath;
    }

    public void TagImportReplacingProjectFile(string? pathBefore)
    {
        if (this.index <= 0 || this.index != this.steps.Count - 1)
        {
            return;
        }

        var previous = this.steps[this.index - 1];
        this.epochFilePaths[previous.FileEpoch] = pathBefore;

        var current = this.steps[this.index];
        var newEpoch = this.nextFileEpoch++;
        this.steps[this.index] = current with { FileEpoch = newEpoch };
        this.epochFilePaths[newEpoch] = null;
        this.PruneUnusedEpochs();
    }

    public void Reset(AnnotationProject project, bool projectClean, bool classesClean)
    {
        ArgumentNullException.ThrowIfNull(project);
        var id = this.nextStepId++;
        var epoch = this.nextFileEpoch++;
        this.steps.Clear();
        this.epochFilePaths.Clear();
        this.steps.Add(new HistoryStep(id, ProjectSnapshot.Capture(project), epoch));
        this.epochFilePaths[epoch] = null;
        this.index = 0;
        this.depth = 0;
        this.cleanStepId = projectClean ? id : 0;
        this.classesCleanStepId = classesClean ? id : 0;
    }

    private (ProjectSnapshot Snapshot, bool RestoresProjectFilePath, string? ProjectFilePath) RestoreCurrentSnapshot(long previousEpoch)
    {
        var step = this.steps[this.index];
        if (step.FileEpoch == previousEpoch)
        {
            return (step.Snapshot, false, null);
        }

        this.epochFilePaths.TryGetValue(step.FileEpoch, out var projectFilePath);
        return (step.Snapshot, true, projectFilePath);
    }

    private bool AppendIfChanged(AnnotationProject current)
    {
        var step = this.steps[this.index];
        var (after, changed) = ProjectSnapshot.CaptureIfChanged(current, step.Snapshot);
        if (!changed)
        {
            return false;
        }

        this.TruncateRedo();
        this.steps.Add(new HistoryStep(this.nextStepId++, after, step.FileEpoch));
        this.index++;
        this.Trim();
        return true;
    }

    private void PushBeforeAndAfter(ProjectSnapshot beforeSnapshot, ProjectSnapshot afterSnapshot)
    {
        var current = this.steps[this.index];
        this.TruncateRedo();
        this.steps[this.index] = current with { Snapshot = beforeSnapshot };
        this.steps.Add(new HistoryStep(this.nextStepId++, afterSnapshot, current.FileEpoch));
        this.index++;
        this.Trim();
    }

    private void TruncateRedo()
    {
        if (this.index < this.steps.Count - 1)
        {
            this.steps.RemoveRange(this.index + 1, this.steps.Count - this.index - 1);
            this.PruneUnusedEpochs();
        }
    }

    private void Trim()
    {
        var removed = false;
        while (this.steps.Count > MaxSteps)
        {
            this.steps.RemoveAt(0);
            this.index--;
            removed = true;
        }

        if (this.index < 0)
        {
            this.index = 0;
        }

        if (removed)
        {
            this.PruneUnusedEpochs();
        }
    }

    private void PruneUnusedEpochs()
    {
        if (this.epochFilePaths.Count <= 1)
        {
            return;
        }

        var active = new HashSet<long>();
        foreach (var step in this.steps)
        {
            active.Add(step.FileEpoch);
        }

        foreach (var epoch in this.epochFilePaths.Keys.ToList())
        {
            if (!active.Contains(epoch))
            {
                this.epochFilePaths.Remove(epoch);
            }
        }
    }

    private sealed record HistoryStep(long Id, ProjectSnapshot Snapshot, long FileEpoch);
}
