namespace DriverUpdater.Setup;

static class Program
{
    [STAThread]
    static int Main(string[] arguments)
    {
        var args = SetupArgs.Parse(arguments);
        // Two installers at once would write the same folder. Held for the whole run.
        using var instance = new Mutex(true, @"Global\DriverUpdater-Setup", out var first);
        if (!first) return 1;
        Log.Open(args.LogPath);
        if (args.Silent) return RunSilently(args); // no window: the CI test and scripts

        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new SetupForm(args));
        return 0;
    }

    /// <summary>Updates or repairs what is there; /uninstall removes it. 0 when it worked, 1 otherwise.</summary>
    static int RunSilently(SetupArgs args)
    {
        try
        {
            if (args.Uninstall)
                Job.Uninstall(_ => { }, Log.Write);
            else
            {
                var (startMenu, desktop) = Machine.CurrentShortcuts();
                Job.Install(startMenu, desktop, _ => { }, Log.Write);
            }
            return 0;
        }
        catch (Exception ex)
        {
            Log.Write(ex.ToString());
            return 1;
        }
    }
}
