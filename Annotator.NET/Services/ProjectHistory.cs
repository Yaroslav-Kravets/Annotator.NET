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
    private long nextStepId = 1;
    private int index;
    private long cleanStepId;
    private long classesCleanStepId;
    private int depth;

    public ProjectHistory(AnnotationProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
        var id = this.nextStepId++;
        this.steps.Add(new HistoryStep(id, ProjectStore.Clone(project), false, null));
        this.cleanStepId = id;
        this.classesCleanStepId = id;
    }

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
        this.TruncateRedo();
        this.steps[this.index] = current with { Project = ProjectStore.Clone(before) };
        this.steps.Add(current with { Id = this.nextStepId++, Project = ProjectStore.Clone(after) });
        this.index++;
        this.Trim();
    }

    public (AnnotationProject Project, bool RestoresProjectFilePath, string? ProjectFilePath)? TryUndo()
    {
        if (!this.CanUndo)
        {
            return null;
        }

        this.index--;
        return this.RestoreCurrent();
    }

    public (AnnotationProject Project, bool RestoresProjectFilePath, string? ProjectFilePath)? TryRedo()
    {
        if (!this.CanRedo)
        {
            return null;
        }

        this.index++;
        return this.RestoreCurrent();
    }

    public void MarkProjectClean() => this.cleanStepId = this.steps[this.index].Id;

    public void MarkClassesClean() => this.classesCleanStepId = this.steps[this.index].Id;

    public void TagImportReplacingProjectFile(string? pathBefore)
    {
        if (this.index <= 0)
        {
            return;
        }

        var previous = this.steps[this.index - 1];
        this.steps[this.index - 1] = previous with
        {
            RestoresProjectFilePath = true,
            ProjectFilePath = pathBefore,
        };
        var current = this.steps[this.index];
        this.steps[this.index] = current with
        {
            RestoresProjectFilePath = true,
            ProjectFilePath = null,
        };
    }

    public void Reset(AnnotationProject project, bool projectClean, bool classesClean)
    {
        ArgumentNullException.ThrowIfNull(project);
        var id = this.nextStepId++;
        this.steps.Clear();
        this.steps.Add(new HistoryStep(id, ProjectStore.Clone(project), false, null));
        this.index = 0;
        this.depth = 0;
        this.cleanStepId = projectClean ? id : 0;
        this.classesCleanStepId = classesClean ? id : 0;
    }

    private (AnnotationProject Project, bool RestoresProjectFilePath, string? ProjectFilePath) RestoreCurrent()
    {
        var step = this.steps[this.index];
        return (ProjectStore.Clone(step.Project), step.RestoresProjectFilePath, step.ProjectFilePath);
    }

    private bool AppendIfChanged(AnnotationProject current)
    {
        var after = ProjectStore.Clone(current);
        var step = this.steps[this.index];
        if (ProjectStore.ContentEquals(step.Project, after))
        {
            return false;
        }

        this.TruncateRedo();
        this.steps.Add(step with { Id = this.nextStepId++, Project = after });
        this.index++;
        this.Trim();
        return true;
    }

    private void TruncateRedo()
    {
        if (this.index < this.steps.Count - 1)
        {
            this.steps.RemoveRange(this.index + 1, this.steps.Count - this.index - 1);
        }
    }

    private void Trim()
    {
        while (this.steps.Count > MaxSteps)
        {
            this.steps.RemoveAt(0);
            this.index--;
        }

        if (this.index < 0)
        {
            this.index = 0;
        }
    }

    private sealed record HistoryStep(long Id, AnnotationProject Project, bool RestoresProjectFilePath, string? ProjectFilePath);
}
