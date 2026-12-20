using System.Windows;

namespace HumanTyper;

public partial class App : Application
{
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Test hook: HumanTyper.exe --type-into <hwnd> <file> [wpm]
        if (e.Args.Length >= 3 && e.Args[0] == "--type-into")
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            int code = await CliTyper.RunAsync(e.Args);
            Shutdown(code);
            return;
        }

        new MainWindow().Show();
    }
}
