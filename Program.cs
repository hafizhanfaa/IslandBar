namespace IslandBar;

static class Program
{
    // Catatan galat di %LOCALAPPDATA%\IslandBar\apps.log
    static void Log(string msg)
    {
        try
        {
            var dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "IslandBar");
            Directory.CreateDirectory(dir);
            var path = System.IO.Path.Combine(dir, "apps.log");
            if (File.Exists(path) && new FileInfo(path).Length > 200_000) File.Delete(path);
            File.AppendAllText(path, $"{DateTime.Now:HH:mm:ss.fff} {msg}{Environment.NewLine}");
        }
        catch { }
    }

    [STAThread]
    static int Main()
    {
        // Hanya boleh satu instance
        using var mutex = new Mutex(true, "IslandBar.SingleInstance", out bool created);
        if (!created) return 0;

        // Galat tak tertangani dicatat ke %LOCALAPPDATA%\IslandBar\apps.log dan aplikasi tetap berjalan
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => Log("ThreadException: " + e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log("Unhandled: " + e.ExceptionObject);

        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.SetColorMode(SystemColorMode.Dark);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        Task.Run(() => { IslandBar.Services.MediaService.Warm(); IslandBar.Services.WeatherService.Preload(); });   // dipanaskan paralel dengan pembuatan jendela

        var app = new TrayApp();
        Power.Init();
        Motion.Init();
        Application.Run(app);
        app.Cleanup();
        return 0;
    }
}
