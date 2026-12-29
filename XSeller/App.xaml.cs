using System.Windows;
using XSeller.Services;

namespace XSeller;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        StartupLog.Write("OnStartup begin");
        DispatcherUnhandledException += (_, args) =>
        {
            StartupLog.Write(args.Exception, "DispatcherUnhandledException");
            if (Environment.GetEnvironmentVariable("XSELLER_SMOKE") != "1")
            {
                try
                {
                    MessageBox.Show(
                        "X Seller hit an error.\n\n" + args.Exception.Message +
                        "\n\nDetails were written to:\n" + StartupLog.PrimaryPath,
                        "X Seller", MessageBoxButton.OK, MessageBoxImage.Error);
                }
                catch { }
            }
            args.Handled = true;
            if (MainWindow == null || !MainWindow.IsLoaded)
                Shutdown(1);
        };
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if (args.ExceptionObject is Exception ex) StartupLog.Write(ex, "UnhandledException");
            else StartupLog.Write("UnhandledException: " + args.ExceptionObject);
        };

        // Install once → use: no wizard, no extra steps
        try { FirstRunBootstrap.Run(); }
        catch (Exception ex) { StartupLog.Write(ex, "FirstRunBootstrap"); }
        // Encrypted DB backups: restore a newer/healthier copy before anything opens the main DB.
        try { BackupService.StartupRestore(); }
        catch (Exception ex) { StartupLog.Write(ex, "Backup restore"); }
        // Weak GPU (tier 0), remote desktop or broken drivers: software rendering is smoother and avoids glitches.
        try
        {
            var tier = System.Windows.Media.RenderCapability.Tier >> 16;
            if (tier == 0 || SystemParameters.IsRemoteSession ||
                Environment.GetEnvironmentVariable("XSELLER_SOFTWARE_RENDER") == "1")
                System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
        }
        catch { }
                // Fail early with a clear message if the native crypto DLL is missing (common after a bad unzip).
        try { Services.NativeCrypto.EnsureLoaded(); }
        catch (Exception ex)
        {
            StartupLog.Write(ex, "Native crypto");
            if (Environment.GetEnvironmentVariable("XSELLER_SMOKE") != "1")
                MessageBox.Show(ex.Message + "\n\nLog: " + StartupLog.PrimaryPath, "X Seller — crypto library missing", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(2);
            return;
        }
        StartupLog.Write("OnStartup continuing to main window");
        base.OnStartup(e);
    }
}
