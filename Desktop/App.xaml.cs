using System.Windows;

namespace Fretline;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        string? test = e.Args is ["--smoke", var path, ..] ? path : null;
        var window = new MainWindow(test);
        window.Show();
    }
}
