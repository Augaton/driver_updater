using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;
using DriverUpdater.Setup;
using Xunit;

// The installer's window, page by page, drawn to a PNG next to the app's ("setup-*"): nothing is installed.
// One at a time with SmokeTests, which owns the process's WPF Application.
[Collection("WPF")]
public sealed class SetupFormTests
{
    [Fact]
    public void Every_page_of_the_wizard_renders()
    {
        var folder = Path.Combine(RepoRoot(), "screenshots");
        Directory.CreateDirectory(folder);
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                Application.EnableVisualStyles();
                var english = Environment.GetEnvironmentVariable("DRIVERUPDATER_LANG") == "en";
                Texts.English = english;
                var prefix = english ? "en-" : "";
                var none = new SetupArgs(false, false, null);
                var thisVersion = DriverUpdater.Setup.Machine.ThisVersion;

                Capture(folder, prefix + "setup-1-welcome", new SetupForm(none, null), SetupForm.Page.Welcome);
                Capture(folder, prefix + "setup-2-options", new SetupForm(none, null), SetupForm.Page.Options);
                Capture(folder, prefix + "setup-3-progress", new SetupForm(none, null), SetupForm.Page.Progress, 62);
                Capture(folder, prefix + "setup-4-done", new SetupForm(none, null), SetupForm.Page.Done, 100);
                Capture(folder, prefix + "setup-5-failed", new SetupForm(none, null), SetupForm.Page.Done, 40, "Accès refusé : DriverUpdater.exe");
                // Already installed: an older, the same and a newer version than this setup's.
                Capture(folder, prefix + "setup-6-update", new SetupForm(none, "0.1.0"), SetupForm.Page.Welcome);
                Capture(folder, prefix + "setup-7-repair", new SetupForm(none, thisVersion), SetupForm.Page.Welcome);
                Capture(folder, prefix + "setup-8-uninstall", new SetupForm(new SetupArgs(true, false, null), thisVersion), SetupForm.Page.Welcome);
            }
            catch (Exception ex)
            {
                error = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error is not null) throw new Exception("La fenêtre de l'installateur ne s'affiche pas : " + error, error);
    }

    static void Capture(string folder, string name, SetupForm form, SetupForm.Page page, int percent = 0, string? failure = null)
    {
        using (form)
        {
            form.StartPosition = FormStartPosition.Manual;
            form.Location = new Point(-20000, 0);
            form.ShowInTaskbar = false;
            form.Show();
            form.Preview(page, percent, failure);
            Application.DoEvents();
            using (var bitmap = new Bitmap(form.Width, form.Height))
            {
                form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, form.Size));
                bitmap.Save(Path.Combine(folder, name + ".png"), ImageFormat.Png);
            }

            // Nothing may be cut off: the page shown ends above the foot with the buttons.
            var (shown, button) = form.Inspect;
            var bottom = form.PointToClient(shown.PointToScreen(new Point(0, shown.PreferredSize.Height))).Y;
            var foot = form.PointToClient(button.PointToScreen(Point.Empty)).Y;
            Assert.True(bottom <= foot, $"{name} : la page descend jusqu'à {bottom}, les boutons commencent à {foot}.");
        }
    }

    static string RepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "DriverUpdater.sln")))
            directory = directory.Parent;
        return directory?.FullName ?? AppContext.BaseDirectory;
    }
}
