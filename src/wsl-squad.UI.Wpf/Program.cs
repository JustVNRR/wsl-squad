using Velopack;

using WslSquad.UI.Wpf.Services;

namespace WslSquad.UI.Wpf;

internal static class Program
{
    [STAThread]
    public static void Main()
    {
        VelopackApp.Build()
            .OnAfterInstallFastCallback(_ => UserPathRegistration.EnsureOnUserPath(AppContext.BaseDirectory))
            .OnAfterUpdateFastCallback(_ => UserPathRegistration.EnsureOnUserPath(AppContext.BaseDirectory))
            .OnBeforeUninstallFastCallback(_ => UserPathRegistration.RemoveFromUserPath(AppContext.BaseDirectory))
            .Run();

        App app = new();
        app.InitializeComponent();
        app.Run();
    }
}
