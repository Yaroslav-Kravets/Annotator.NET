using Annotator.NET.Services;
using Annotator.NET.ViewModels;
using Avalonia.Controls;
using Avalonia.Input;

namespace Annotator.NET.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        KeyDown += OnKeyDown;
    }

    private void OnLoaded(object? sender, global::Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (DataContext is MainViewModel vm)
        {
            vm.AttachServices(new FileDialogService(this), new UserInteractionService(this));
            vm.ShowManualRequested += (_, _) =>
            {
                new HelpWindow(ManualContent.Load())
                {
                    WindowStartupLocation = WindowStartupLocation.CenterOwner
                }.ShowDialog(this);
            };
            Canvas.AnnotationCreated += (_, ann) => vm.CommitAnnotation(ann);
            Canvas.SelectionChanged += (_, ann) => vm.SelectAnnotation(ann);
            Canvas.AnnotationClassChanged += (_, e) =>
            {
                vm.ChangeAnnotationClass(e.Annotation, e.NewClassId);
                Canvas.InvalidateVisual();
            };
        }
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is not MainViewModel vm)
            return;
        if (e.Key == Key.V)
            vm.CurrentTool = EditorTool.Select;
        if (e.Key == Key.B)
            vm.CurrentTool = EditorTool.Box;
        if (e.Key == Key.P)
            vm.CurrentTool = EditorTool.Polygon;
        if (e.KeyModifiers.HasFlag(KeyModifiers.Control) && e.Key == Key.S)
            _ = vm.SaveProjectCommand.ExecuteAsync(null);
        if (e.Key == Key.F1)
            vm.ShowManualCommand.Execute(null);
        if (e.Key == Key.Left)
            vm.PreviousImageCommand.Execute(null);
        if (e.Key == Key.Right)
            vm.NextImageCommand.Execute(null);
        if (e.Key == Key.Delete)
            _ = vm.DeleteSelectedAnnotationCommand.ExecuteAsync(null);
    }
}
