// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET.Views;

using Annotator.NET.Models;
using Annotator.NET.ViewModels;
using Avalonia.Controls;
using Avalonia.Interactivity;

public partial class ClassEditorWindow : Window
{
    public ClassEditorWindow()
    {
        this.InitializeComponent();
    }

    public ClassEditorWindow(IReadOnlyList<LabelClass> classes, IReadOnlySet<int> usedClassIds)
        : this()
    {
        ArgumentNullException.ThrowIfNull(classes);
        ArgumentNullException.ThrowIfNull(usedClassIds);
        this.DataContext = new ClassEditorViewModel(classes, usedClassIds, new UserInteractionService(this));
    }

    public IReadOnlyList<LabelClass>? AcceptedClasses { get; private set; }

    private async void OnOkClick(object? sender, RoutedEventArgs e)
    {
        if (this.DataContext is not ClassEditorViewModel editor)
        {
            return;
        }

        if (!editor.TryBuild(out var classes, out var validation))
        {
            await editor.ShowErrorsAsync(validation);
            return;
        }

        this.AcceptedClasses = classes;
        this.Close();
    }

    private void OnCancelClick(object? sender, RoutedEventArgs e) => this.Close();
}
