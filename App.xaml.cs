using System.Windows;
using DnsSwitcher.Views;

namespace DnsSwitcher;

public partial class App : Application
{
    private void OnStartup(object sender, StartupEventArgs e)
    {
        bool startMinimized = e.Args.Any(arg =>
            string.Equals(arg, "--minimized", StringComparison.OrdinalIgnoreCase));

        MainWindow mainWindow = new(startMinimized);
        MainWindow = mainWindow;

        if (!startMinimized)
        {
            mainWindow.Show();
        }
    }
}
