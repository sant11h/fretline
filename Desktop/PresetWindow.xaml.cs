using System.Windows;
using System.Windows.Controls;

namespace Fretline;

public partial class PresetWindow : Window
{
    readonly PresetLibrary library;
    readonly Profile profile;
    readonly Func<byte[]> capture;

    public PresetWindow(PresetLibrary library, Profile profile, Func<byte[]> capture)
    {
        this.library = library;
        this.profile = profile;
        this.capture = capture;
        InitializeComponent();
        PresetName.MaxLength = PresetLibrary.MaxName;
        Summary.Text = $"Save the current amp, cabinet IR and {profile.MonitorDb:0} dB monitor volume. Keep the original files in place.";
        Saved.ItemsSource = library.Read();
        PresetName.Text = profile.PresetName ?? "";
        UpdateActions();
        Loaded += (_, _) => { PresetName.Focus(); PresetName.SelectAll(); };
    }

    GatewayPreset? Match => Saved.Items.Cast<GatewayPreset>().FirstOrDefault(p =>
        string.Equals(p.Name, PresetName.Text.Trim(), StringComparison.OrdinalIgnoreCase));

    void SelectSaved(object sender, SelectionChangedEventArgs e)
    {
        if (Saved.SelectedItem is GatewayPreset p) PresetName.Text = p.Name;
    }

    void NameChanged(object sender, TextChangedEventArgs e)
    {
        if (IsInitialized) UpdateActions();
    }

    void UpdateActions()
    {
        bool exists = Match != null;
        DeletePreset.IsEnabled = exists;
        SavePreset.IsEnabled = profile.PreferGateway && !string.IsNullOrWhiteSpace(PresetName.Text);
        SavePreset.Content = exists ? "Replace" : "Save";
        Notice.Text = !profile.PreferGateway ? "Choose Gateway in Edit sound to save a preset." :
            exists ? "Choose a new name to keep both sounds." : "Enter a new name or select a preset to replace it.";
    }

    bool Confirm(string question) => MessageBox.Show(this, question, "Gateway presets",
        MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;

    void Commit(object sender, RoutedEventArgs e)
    {
        string name = PresetName.Text.Trim();
        bool replace = Match != null;
        if (replace && !Confirm($"Replace “{name}” with your current sound?")) return;
        try
        {
            library.Save(new(name, profile.MonitorDb, capture()), replace);
            profile.PresetName = name;
            Close();
        }
        catch (Exception ex) { Notice.Text = ex.Message; }
    }

    void Delete(object sender, RoutedEventArgs e)
    {
        if (Match is not { } preset || !Confirm($"Delete “{preset.Name}” from your saved presets?")) return;
        try
        {
            library.Remove(preset.Name);
            if (profile.PresetName == preset.Name) profile.PresetName = null;
            Saved.ItemsSource = library.Read();
            PresetName.Clear();
            UpdateActions();
        }
        catch (Exception ex) { Notice.Text = ex.Message; }
    }
}
