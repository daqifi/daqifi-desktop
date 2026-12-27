using Daqifi.Desktop.Common.Loggers;
using Daqifi.Desktop.Helpers;
using Daqifi.Desktop.ViewModels;
using System.Reflection;
using System.Windows;

namespace Daqifi.Desktop;

/// <summary>
/// Interaction logic for MainWindow.xaml
/// </summary>
public partial class MainWindow
{
    private readonly AppLogger _appLogger = AppLogger.Instance;

    public MainWindow()
    {
        try
        {
            InitializeComponent();

            // AssemblyName.Version is null only for an assembly built without a version; the build
            // sets AssemblyVersion repo-wide, so fall back rather than crash the main window.
            var version = Assembly.GetExecutingAssembly().GetName().Version;
            Title = version != null
                ? $"DAQiFi v{version.Major}.{version.Minor}.{version.Build}"
                : "DAQiFi";

            Loaded += (_, _) => KeepClearOfTaskbar();

            Closing += (sender, e) =>
            {
                if (DataContext is DaqifiViewModel viewModel)
                {
                    viewModel.Dispose();
                }
            };
        }
        catch (Exception ex)
        {
            _appLogger.Error(ex, "Error in MainWindow");
        }

        DataContext = new DaqifiViewModel();
    }

    /// <summary>
    /// Windows can open the window partly behind the taskbar on a small screen, which hides the buttons of
    /// a dialog. Done once loaded, because the size comes from bindings.
    /// </summary>
    private void KeepClearOfTaskbar()
    {
        if (WindowState != WindowState.Normal)
        {
            return;
        }

        var bounds = WindowPlacement.FitInside(
            new Rect(Left, Top, ActualWidth, ActualHeight), SystemParameters.WorkArea);
        Left = bounds.Left;
        Top = bounds.Top;
        Width = bounds.Width;
        Height = bounds.Height;
    }
}
