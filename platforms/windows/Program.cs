using Microsoft.UI.Dispatching;
using System.Security.Cryptography;
using System.Text;
namespace Caja.Windows;

public sealed partial class CajaApplication : Application
{
    static CajaApplication? current;
    readonly EventWaitHandle exitRequest;
    MainWindow? window;
    static readonly string Folder = Environment.GetEnvironmentVariable("CAJA_TEST_PROFILE") ??
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Caja", "Offline");

    static bool UnderMaintenance()
    {
        var path = Path.GetFullPath(Environment.ProcessPath!).ToUpperInvariant();
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(path)))[..16];
        try
        {
            if (!Mutex.TryOpenExisting(@"Local\Caja.Maintenance." + key, out var gate)) return false;
            gate.Dispose();
            return true;
        }
        catch (UnauthorizedAccessException) { return true; }
    }

    [STAThread]
    static void Main()
    {
        // Register before checking the installer gate so an in-flight launch
        // either sees the gate or can already receive a shutdown request.
        using var request = new EventWaitHandle(false, EventResetMode.AutoReset,
            @"Local\Caja.Maintenance.Exit." + Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture));
        if (UnderMaintenance()) return;
        Directory.CreateDirectory(Folder);
        using var mutex = new Mutex(true, @"Local\CajaOffline-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Folder)))[..16], out bool first);
        if (!first) { File.WriteAllText(Path.Combine(Folder, "activate"), ""); return; }
        try
        {
            WinRT.ComWrappersSupport.InitializeComWrappers();
            Application.Start(p =>
            {
                SynchronizationContext.SetSynchronizationContext(new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread()));
                current = new CajaApplication(request);
            });
        }
        catch (Exception e) { Log(e); throw; }
    }
    static void Log(Exception error)
    {
        try { File.AppendAllText(Path.Combine(Folder, "diagnostics.log"), $"{DateTimeOffset.Now:u} {error}\n"); } catch (IOException) { }
    }
    CajaApplication(EventWaitHandle request)
    {
        exitRequest = request;
        UnhandledException += (_, e) => Log(e.Exception);
        try { InitializeComponent(); } catch (Exception ex) { Log(ex); throw; }
    }
    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        try
        {
            if (exitRequest.WaitOne(0)) { Exit(); return; }
            window = new MainWindow(new AppServices(Folder, new Workspace(Path.Combine(Folder, "caja.db")), new ModelClient(Path.Combine(Folder, "model.bin"))));
            window.Activate();
            window.Start(exitRequest);
        }
        catch (Exception e) { Log(e); throw; }
    }
}


