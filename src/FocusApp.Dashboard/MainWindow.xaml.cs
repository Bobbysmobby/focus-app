using System.Windows;
using FocusApp.Core.Policy;

namespace FocusApp.Dashboard;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        Body.Text = "The full dashboard comes in a later version. Use the Focus tray app to try grayscale. "
            + "Both will share policy schema version " + PolicyDocument.CurrentSchemaVersion + ".";
    }
}
