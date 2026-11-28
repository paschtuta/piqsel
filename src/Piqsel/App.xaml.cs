using System.Windows;
using System.Windows.Media;

namespace Piqsel;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        Core.ImageIO.FallbackDecoder = WpfImaging.Decode;
        Theme.Apply(Theme.LoadPreference(), save: false);
        var window = new MainWindow(e.Args.FirstOrDefault());
        MainWindow = window;
        window.Show();
    }
}
