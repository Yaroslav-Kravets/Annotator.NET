// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.ViewModels;

using System.Collections.ObjectModel;
using Annotator.NET.Models;
using Annotator.NET.Services;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

public partial class ClassEditorViewModel : ObservableObject
{
    private readonly IReadOnlySet<int> usedClassIds;
    private readonly IUserInteractionService ui;

    public ClassEditorViewModel(
        IEnumerable<LabelClass> classes,
        IReadOnlySet<int> usedClassIds,
        IUserInteractionService ui)
    {
        ArgumentNullException.ThrowIfNull(classes);
        ArgumentNullException.ThrowIfNull(usedClassIds);
        ArgumentNullException.ThrowIfNull(ui);
        this.usedClassIds = usedClassIds;
        this.ui = ui;
        this.Rows = new ObservableCollection<ClassEditRowViewModel>();
        foreach (var source in classes.OrderBy(c => c.Id))
        {
            this.Rows.Add(ClassEditRowViewModel.From(source));
        }

        this.Rows.CollectionChanged += (_, _) => this.RemoveRowCommand.NotifyCanExecuteChanged();
    }

    public ObservableCollection<ClassEditRowViewModel> Rows { get; }

    [RelayCommand]
    private void AddRow()
    {
        var nextId = this.Rows.Count == 0 ? 0 : this.Rows.Max(r => r.Id) + 1;
        var hex = ClassColors.ForId(nextId);
        this.Rows.Add(new ClassEditRowViewModel(nextId, $"class{nextId}", Color.Parse(hex), hex));
    }

    [RelayCommand(CanExecute = nameof(CanRemoveRow))]
    private async Task RemoveRowAsync(ClassEditRowViewModel? row)
    {
        if (row is null || !this.Rows.Contains(row) || this.Rows.Count <= 1)
        {
            return;
        }

        if (this.usedClassIds.Contains(row.Id))
        {
            var validation = new ValidationResult();
            validation.AddError("Cannot delete: annotations still use this class.");
            await this.ui.ShowValidationAsync("Delete class", validation);
            return;
        }

        var ok = await this.ui.ConfirmAsync("Delete class", $"Delete class \"{row.Name}\"?");
        if (!ok)
        {
            return;
        }

        this.Rows.Remove(row);
    }

    public bool TryBuild(out List<LabelClass> classes, out ValidationResult validation)
    {
        validation = new ValidationResult();
        if (this.Rows.Count == 0)
        {
            validation.AddError("At least one class is required.");
        }

        foreach (var row in this.Rows)
        {
            if (string.IsNullOrWhiteSpace(row.Name))
            {
                validation.AddError($"Class id {row.Id} has an empty name.");
            }
        }

        if (!validation.IsValid)
        {
            classes = new List<LabelClass>();
            return false;
        }

        classes = this.Rows.Select(r => r.ToLabelClass()).OrderBy(c => c.Id).ToList();
        return true;
    }

    public Task ShowErrorsAsync(ValidationResult validation)
    {
        ArgumentNullException.ThrowIfNull(validation);
        return this.ui.ShowValidationAsync("Edit classes", validation);
    }

    private bool CanRemoveRow(ClassEditRowViewModel? row)
        => row is not null && this.Rows.Contains(row) && this.Rows.Count > 1;
}
