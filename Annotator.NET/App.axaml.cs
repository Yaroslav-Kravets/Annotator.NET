using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Annotator.NET.ViewModels;
using Annotator.NET.Views;

namespace Annotator.NET;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var main = new MainWindow
            {
                DataContext = new MainViewModel()
            };
            desktop.MainWindow = main;
        }

        base.OnFrameworkInitializationCompleted();
    }
}
