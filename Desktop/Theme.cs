using System.IO;
using System.Windows;
using Microsoft.Win32;

namespace Fretline;

public enum ThemeChoice { System, Light, Dark }

public partial class App
{
    // Keep the native controls and Fretline's custom controls on the same palette.
    static readonly (string Key, string Light, string Dark)[] Palette =
    [
        ("Page",         "#F4F6F9", "#101722"),
        ("Surface",      "#FFFFFF", "#1A2535"),
        ("Ink",          "#192538", "#F0F4FA"),
        ("Muted",        "#59697E", "#B4C3D6"),
        ("Line",         "#DFE5EC", "#38485E"),
        ("Action",       "#192538", "#FF996D"),
        ("ActionText",   "#FFFFFF", "#1B2230"),
        ("Rust",         "#C24418", "#FF9F75"),
        ("WarmSurface",  "#FFF0E7", "#412D29"),
        ("WarmLine",     "#ED7343", "#FF8958"),
        ("ReviewFill",   "#FFF4E4", "#403021"),
        ("ReviewLine",   "#EDBE8F", "#9F7046"),
        ("Good",         "#116750", "#73E0BB"),
        ("GoodSurface",  "#E0F5EB", "#153B36"),
        ("GoodLine",     "#A7DBCA", "#31685A"),
        ("TrackFill",    "#DEE5EE", "#394960"),
        ("QuietSurface", "#EAF0F6", "#2B394B"),
        ("OutputLevel",  "#3A69BC", "#7EB2FF"),
        ("Sidebar",      "#151F30", "#0C121C"),
    ];

    ThemeChoice preference;
    bool? dark;

    static bool WindowsUsesDarkMode()
    {
        try
        {
            return Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                "AppsUseLightTheme", 1) is 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return false;
        }
    }

    internal void ChooseTheme(ThemeChoice choice)
    {
        preference = choice;
        ApplyTheme(choice == ThemeChoice.System && WindowsUsesDarkMode());
    }

    void PreferencesChanged(object sender, UserPreferenceChangedEventArgs args) =>
        Dispatcher.InvokeAsync(() =>
        {
            if (preference == ThemeChoice.System) ApplyTheme(WindowsUsesDarkMode());
        });

    internal void ApplyTheme(bool windowsDark)
    {
        bool useDark = preference == ThemeChoice.Dark || (preference == ThemeChoice.System && windowsDark);
        if (dark == useDark) return;
        dark = useDark;
#pragma warning disable WPF0001 // WPF 10 marks the programmatic theme setter as experimental.
        ThemeMode = useDark ? ThemeMode.Dark : ThemeMode.Light;
#pragma warning restore WPF0001
        foreach (var (key, lightColor, darkColor) in Palette)
            Resources[key] = Paint.Color(useDark ? darkColor : lightColor);
    }
}
