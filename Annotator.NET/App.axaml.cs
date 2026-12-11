// ---------------------------------------------------------------------------
// Project: YOLO Image Annotator.NET
// Copyright (c) beeengine
// Author: Yaroslav Kravets <beeengine1983@gmail.com>
// ---------------------------------------------------------------------------

namespace Annotator.NET;

using System.IO.Abstractions;
using Annotator.NET.ViewModels;
using Annotator.NET.Views;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (this.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            IFileSystem fileSystem = new FileSystem();
            var vm = new MainViewModel(fileSystem);
            var main = new MainWindow
            {
                DataContext = vm,
            };
            EventHandler? onClosed = null;
            EventHandler<ControlledApplicationLifetimeExitEventArgs>? onExit = null;
            void DisposeViewModel()
            {
                main.Closed -= onClosed;
                desktop.Exit -= onExit;
                vm.Dispose();
            }

            onClosed = (_, _) => DisposeViewModel();
            onExit = (_, _) => DisposeViewModel();

            main.Closed += onClosed;
            desktop.Exit += onExit;
            desktop.MainWindow = main;
        }

        base.OnFrameworkInitializationCompleted();
    }
}
