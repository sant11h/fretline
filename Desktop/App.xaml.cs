using System.Windows;
using Microsoft.Win32;

namespace Fretline;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        string? test = e.Args is ["--smoke", var path, ..] ? path : null;
        SystemEvents.UserPreferenceChanged += PreferencesChanged;
        Exit += (_, _) => SystemEvents.UserPreferenceChanged -= PreferencesChanged;
        var window = new MainWindow(test);
        window.Show();
    }
}
