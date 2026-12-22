using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Fretline.Audio;
using NAudio.Vst3;

namespace Fretline;

// Gateway creates its own child HWND. The empty WPF content sizes the client
// area while leaving the title bar and DPI conversion to WPF.
internal sealed class GatewayWindow : Window
{
    readonly Vst3PluginView view;
    readonly Border host = new();

    public GatewayWindow(GatewayEffect effect)
    {
        Title = effect.Description;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight;
        Content = host;
        view = effect.CreateView();
        view.Resized += (_, size) => Resize(size);
        Closing += (_, _) => view.Dispose();
    }

    public void Open()
    {
        var handle = new WindowInteropHelper(this).EnsureHandle();
        Resize(view.GetSize());
        Show();
        view.AttachTo(handle, (float)VisualTreeHelper.GetDpi(this).DpiScaleX);
        Resize(view.GetSize());
    }

    void Resize(Vst3ViewSize size)
    {
        var dpi = VisualTreeHelper.GetDpi(this);
        host.Width = size.Width / dpi.DpiScaleX;
        host.Height = size.Height / dpi.DpiScaleY;
    }
}
