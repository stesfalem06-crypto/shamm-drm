using System.Windows;

namespace XSportOrganizer;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        try
        {
            var tier = System.Windows.Media.RenderCapability.Tier >> 16;
            if (tier == 0 || SystemParameters.IsRemoteSession)
                System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
        }
        catch { }
        base.OnStartup(e);
    }
}
