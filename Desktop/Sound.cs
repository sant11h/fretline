using System.IO;
using System.Windows;
using System.Windows.Controls;
using Fretline.Audio;

namespace Fretline;

public partial class MainWindow
{
    bool refreshingSounds;

    void RefreshPresets()
    {
        refreshingSounds = true;
        try
        {
            var presets = store.Presets.Read();
            SoundPicker.ItemsSource = presets;
            SoundPicker.SelectedItem = presets.FirstOrDefault(p => p.Name == profile.PresetName);
            SoundPlaceholder.Text = !profile.PreferGateway ? "Clean input" :
                presets.Length == 0 ? "No saved presets" : "Custom sound";
            SoundPlaceholder.Visibility = Show(SoundPicker.SelectedIndex < 0);
            SoundPicker.IsEnabled = presets.Length > 0;
        }
        catch (Exception ex) { Warning.Text = "Could not read presets. " + ex.Message; }
        finally { refreshingSounds = false; }
    }

    void EditSound(object sender, RoutedEventArgs e) => OpenSettings(null, true);

    byte[] CaptureSound()
    {
        if (engine.Monitor is { } monitor) return monitor.CapturePreset();
        if (File.Exists(store.GatewayStateFile)) return File.ReadAllBytes(store.GatewayStateFile);
        throw new InvalidOperationException("Start listening and open Gateway in Edit sound first.");
    }

    void ManagePresets(object sender, RoutedEventArgs e)
    {
        modal = true;
        try
        {
            new PresetWindow(store.Presets, profile, CaptureSound) { Owner = this }.ShowDialog();
            RefreshPresets();
            Save();
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Gateway presets"); }
        finally { modal = false; Arm(); }
    }

    void SwitchPreset(object sender, SelectionChangedEventArgs e)
    {
        if (refreshingSounds || SoundPicker.SelectedItem is not GatewayPreset preset) return;
        try
        {
            if (engine.Monitor is { } monitor)
                monitor.ApplyPreset(preset.State, preset.VolumeDb);
            else
            {
                // Validate offline selections before replacing the last working sound.
                using var check = new GatewayEffect(48000, 256, preset.State);
                PresetLibrary.WriteFile(store.GatewayStateFile, preset.State);
            }
            profile.PresetName = preset.Name;
            profile.PreferGateway = true;
            profile.MonitorDb = preset.VolumeDb;
            SoundPlaceholder.Visibility = Visibility.Collapsed;
            RefreshMonitorAction();
            Save();
        }
        catch (Exception ex)
        {
            RefreshPresets();
            MessageBox.Show(this, ex.Message, "Could not load Gateway preset");
        }
    }
}
