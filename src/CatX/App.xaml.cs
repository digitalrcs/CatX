using System.Windows;
using System.Security.Principal;

namespace CatX;

public partial class App : System.Windows.Application
{
    private EventWaitHandle? _open;
    private RegisteredWaitHandle? _listener;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        bool review = e.Args.Contains("--review");
        bool tray = !review && e.Args.Contains("--startup");
        if (!review)
        {
            using var identity = WindowsIdentity.GetCurrent();
            var name = $@"Local\CatX.Open.{identity.User}";
            _open = new EventWaitHandle(false, EventResetMode.AutoReset, name, out bool first);
            if (!first)
            {
                if (!tray) _open.Set();
                Shutdown();
                return;
            }
        }

        var window = new MainWindow();
        MainWindow = window;
        if (_open != null)
            _listener = ThreadPool.RegisterWaitForSingleObject(_open, (_, _) =>
                Dispatcher.InvokeAsync(window.ShowFromTray), null, Timeout.Infinite, false);
        window.Start(tray);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _listener?.Unregister(null);
        _open?.Dispose();
        base.OnExit(e);
    }
}
