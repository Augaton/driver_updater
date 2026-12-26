using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace DriverUpdater.UI;

// "Paramètres" page: the user's choices, saved as soon as they are made.
public partial class MainWindow
{
    bool loadingSettings;

    void LoadSettings()
    {
        loadingSettings = true;
        try
        {
            WeeklyNvidiaBox.IsChecked = Settings.WeeklyNvidia;
            WeeklySoftwareBox.IsChecked = Settings.WeeklySoftware;
            WeeklyNvidiaBox.IsEnabled = WeeklySoftwareBox.IsEnabled = WeeklyCheckBox.IsChecked == true;
            (Settings.NvidiaStudio ? StudioRadio : GameReadyRadio).IsChecked = true;
            LanguageBox.SelectedItem = LanguageBox.Items.OfType<ComboBoxItem>().First(i => (string)i.Tag == Settings.Language);
            AboutText.Text = L.F("Driver Updater {0}, sous licence MIT. ", typeof(MainWindow).Assembly.GetName().Version?.ToString(3)) +
                             L.T("Il ne contacte que Windows Update, le catalogue Microsoft, NVIDIA pour ses cartes, winget et GitHub pour ses propres mises à jour.");
        }
        finally
        {
            loadingSettings = false;
        }
    }

    void OnSettingChanged(object sender, RoutedEventArgs e)
    {
        if (loadingSettings) return;
        Settings.WeeklyNvidia = WeeklyNvidiaBox.IsChecked == true;
        Settings.WeeklySoftware = WeeklySoftwareBox.IsChecked == true;
        bool studio = StudioRadio.IsChecked == true;
        if (studio != Settings.NvidiaStudio)
        {
            Settings.NvidiaStudio = studio;
            // The graphics card page asks NVIDIA again for the other kind of driver.
            nvidiaReleases = [];
            openedTabs.Remove(GpuTab);
        }
        SetStatus(L.T("Paramètre enregistré."));
    }

    void OnLanguageChanged(object sender, SelectionChangedEventArgs e)
    {
        if (loadingSettings || LanguageBox.SelectedItem is not ComboBoxItem { Tag: string language }) return;
        Settings.Language = language;
        bool changes = L.Resolve(language, CultureInfo.CurrentUICulture) != L.Language;
        RestartButton.Visibility = changes ? Visibility.Visible : Visibility.Collapsed;
        SetStatus(L.T("Langue enregistrée : elle s'appliquera au prochain démarrage."));
    }

    const string BackupFilter = "Driver Updater (*.json)|*.json";

    void OnExportSettings(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.SaveFileDialog { Filter = BackupFilter, FileName = "driver-updater-parametres.json" };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            File.WriteAllText(dialog.FileName, new SettingsBackup(Settings.Language, Settings.NvidiaStudio, Settings.WeeklyNvidia,
                Settings.WeeklySoftware, Settings.CatalogHidden.Order().ToList()).ToJson());
            SetStatus(L.T("Paramètres exportés."));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            SetStatus(L.T("Erreur : ") + Errors.Describe(ex));
        }
    }

    void OnImportSettings(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = BackupFilter };
        if (dialog.ShowDialog(this) != true) return;
        SettingsBackup? backup;
        try
        {
            // A settings file is a few kilobytes: anything bigger is not one.
            backup = new FileInfo(dialog.FileName).Length > 1 << 20 ? null : SettingsBackup.Parse(File.ReadAllText(dialog.FileName));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            SetStatus(L.T("Erreur : ") + Errors.Describe(ex));
            return;
        }
        if (backup is null)
        {
            SetStatus(L.T("Ce fichier n'est pas une sauvegarde de paramètres de Driver Updater."));
            return;
        }
        if (Ask(L.T("Remplacer vos paramètres par ceux de ce fichier ?\n\nLes pilotes de fabricants masqués du fichier s'ajoutent aux vôtres.")) != MessageBoxResult.Yes)
            return;
        bool languageChanged = backup.Language != Settings.Language;
        Settings.Language = backup.Language;
        Settings.NvidiaStudio = backup.NvidiaStudio;
        Settings.WeeklyNvidia = backup.WeeklyNvidia;
        Settings.WeeklySoftware = backup.WeeklySoftware;
        Settings.CatalogHidden = Settings.CatalogHidden.Union(backup.CatalogHidden, StringComparer.OrdinalIgnoreCase).ToHashSet();
        nvidiaReleases = [];
        openedTabs.Remove(GpuTab);
        LoadSettings();
        RestartButton.Visibility = languageChanged && L.Resolve(backup.Language, CultureInfo.CurrentUICulture) != L.Language
            ? Visibility.Visible : Visibility.Collapsed;
        SetStatus(L.T("Paramètres importés."));
    }

    /// <summary>Starts the app again, in the language just chosen.</summary>
    void OnRestart(object sender, RoutedEventArgs e)
    {
        bool closed = false;
        Closed += (_, _) => closed = true;
        Close(); // an administrator action under way is asked about first
        if (!closed) return;
        App.ReleaseWindow(); // or the new copy would find this one and step aside
        Process.Start(Environment.ProcessPath!);
    }

    /// <summary>
    /// Opened from the weekly check's notification: on the page of what is new, with every list it
    /// found filled in, so the other pages show their part too.
    /// </summary>
    internal void ShowWeekly(WeeklyPage page, List<DriverUpdate> drivers, List<CatalogDriver> makers, List<SoftwareUpdate> software)
    {
        if (drivers.Count > 0) _ = ShowUpdates(drivers, L.T("Trouvé par la vérification hebdomadaire."));
        if (makers.Count > 0) ShowCatalog(makers);
        if (software.Count > 0) ShowSoftware(software);
        Tabs.SelectedItem = page switch
        {
            WeeklyPage.Drivers => DriversTab,
            WeeklyPage.Makers => CatalogTab,
            WeeklyPage.Nvidia => GpuTab,
            WeeklyPage.Software => SoftwareTab,
            _ => HomeTab, // a new version of this app: its banner is above every page
        };
    }
}
