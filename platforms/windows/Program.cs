using Microsoft.UI.Dispatching;
namespace Caja.Windows;

public sealed partial class CajaApplication : Application
{
    static CajaApplication? current;
    MainWindow? window;
    static readonly string Folder = Environment.GetEnvironmentVariable("CAJA_TEST_PROFILE") ??
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Caja", "Offline");
    [STAThread]
    static void Main()
    {
        Directory.CreateDirectory(Folder);
        using var mutex = new Mutex(true, @"Local\CajaOffline-" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(Folder)))[..16], out bool first);
        if (!first) { File.WriteAllText(Path.Combine(Folder, "activate"), ""); return; }
        try
        {
            WinRT.ComWrappersSupport.InitializeComWrappers();
            Application.Start(p =>
            {
                SynchronizationContext.SetSynchronizationContext(new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread()));
                current = new CajaApplication();
            });
        }
        catch (Exception e) { Log(e); throw; }
    }
    static void Log(Exception error)
    {
        try { File.AppendAllText(Path.Combine(Folder, "diagnostics.log"), $"{DateTimeOffset.Now:u} {error}\n"); } catch (IOException) { }
    }
    public CajaApplication()
    {
        UnhandledException += (_, e) => Log(e.Exception);
        try { InitializeComponent(); } catch (Exception ex) { Log(ex); throw; }
    }
    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        try { window = new MainWindow(new AppServices(Folder, new Workspace(Path.Combine(Folder, "caja.db")), new ModelClient(Path.Combine(Folder, "model.bin")))); window.Activate(); window.Start(); }
        catch (Exception e) { Log(e); throw; }
    }
}


