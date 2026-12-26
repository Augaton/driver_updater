using System.Globalization;

namespace DriverUpdater.Setup;

/// <summary>
/// The installer's texts: French is the source and its own key, English comes from the table below (the app does the same,
/// see Common/L.cs). French for a French Windows, English for any other. A text missing here stays in French.
/// </summary>
public static class Texts
{
    public static bool English { get; set; } = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName != "fr";

    public static string T(string french) => English && Table.TryGetValue(french, out var text) ? text : french;

    public static string F(string french, params object?[] values) => string.Format(CultureInfo.CurrentCulture, T(french), values);

    public static readonly Dictionary<string, string> Table = new()
    {
        ["Installation de Driver Updater"] = "Driver Updater setup",
        ["Fermer l'assistant"] = "Close the setup",
        ["Version {0}"] = "Version {0}",
        ["Bienvenue"] = "Welcome",
        ["Options"] = "Options",
        ["Installation"] = "Installing",
        ["Désinstallation"] = "Uninstalling",
        ["Terminé"] = "Done",
        ["Pour tous les utilisateurs · Program Files"] = "For all users · Program Files",
        ["Annuler"] = "Cancel",
        ["Retour"] = "Back",
        ["Suivant"] = "Next",
        ["Installer"] = "Install",
        ["Désinstaller"] = "Uninstall",
        ["Installation…"] = "Installing…",
        ["Désinstallation…"] = "Uninstalling…",
        ["Fermer"] = "Close",

        ["Installer Driver Updater"] = "Install Driver Updater",
        ["Pilotes, logiciels, disques et sécurité de votre PC, au même endroit. L'assistant copie l'appli dans Program Files et prépare ses raccourcis."] =
            "Your PC's drivers, software, disks and security, in one place. This setup copies the app to Program Files and prepares its shortcuts.",
        ["Droits administrateur, une seule fois"] = "Administrator rights, once",
        ["Windows demande l'autorisation pour écrire dans Program Files. Seul un administrateur pourra ensuite remplacer les fichiers de l'appli."] =
            "Windows asks for permission to write to Program Files. Afterwards only an administrator can replace the app's files.",
        ["Un seul fichier"] = "A single file",
        ["Environ {0} Mo. Vous pourrez supprimer le fichier téléchargé après l'installation."] =
            "About {0} MB. You can delete the downloaded file after the installation.",

        ["Driver Updater est déjà installé"] = "Driver Updater is already installed",
        ["Version installée : {0}. Cette installation : {1}."] = "Installed version: {0}. This setup: {1}.",
        ["Mettre à jour vers la version {0}"] = "Update to version {0}",
        ["Vos réglages sont conservés."] = "Your settings are kept.",
        ["Réparer"] = "Repair",
        ["Réinstalle tous les fichiers de l'appli."] = "Reinstalls all the app's files.",
        ["Revenir à la version {0}"] = "Go back to version {0}",
        ["Plus ancienne que celle installée : déconseillé."] = "Older than the installed one: not advised.",
        ["Désinstaller Driver Updater"] = "Uninstall Driver Updater",
        ["Retire l'appli et ses raccourcis."] = "Removes the app and its shortcuts.",
        ["Les réglages de Windows changés depuis l'appli restent en place, et leurs valeurs d'origine sont effacées avec elle. Pour les retrouver, annulez-les d'abord dans l'appli, page Journal."] =
            "The Windows settings changed from the app stay as they are, and their original values are erased with it. To get them back, undo them first in the app, on the Log page.",

        ["Où et comment ?"] = "Where and how?",
        ["Dossier d'installation"] = "Install folder",
        ["Dossier fixe : seul un administrateur peut y écrire, c'est ce qui protège l'appli."] =
            "Fixed folder: only an administrator can write there, which is what protects the app.",
        ["Raccourci du menu Démarrer"] = "Start menu shortcut",
        ["Recommandé."] = "Recommended.",
        ["Raccourci sur le Bureau"] = "Desktop shortcut",

        ["Installation en cours"] = "Installing",
        ["Désinstallation en cours"] = "Uninstalling",
        ["Ça prend quelques secondes."] = "This takes a few seconds.",
        ["Progression de l'installation"] = "Installation progress",
        ["Fermeture de Driver Updater"] = "Closing Driver Updater",
        ["Copie des fichiers"] = "Copying the files",
        ["Suppression des fichiers"] = "Removing the files",
        ["Raccourcis"] = "Shortcuts",
        ["Entrée dans Applications installées"] = "Entry in Installed apps",
        ["Retrait de Applications installées"] = "Removal from Installed apps",
        ["Finalisation"] = "Finishing",

        ["Driver Updater est installé"] = "Driver Updater is installed",
        ["Driver Updater est à jour"] = "Driver Updater is up to date",
        ["Driver Updater est réparé"] = "Driver Updater is repaired",
        ["Driver Updater est désinstallé"] = "Driver Updater is uninstalled",
        ["Vous le trouverez dans le menu Démarrer."] = "You will find it in the Start menu.",
        ["Vous le trouverez sur le Bureau."] = "You will find it on the Desktop.",
        ["Sans raccourci, ouvrez-le depuis {0}."] = "Without a shortcut, open it from {0}.",
        ["Pour le retirer : Paramètres de Windows, Applications installées, Driver Updater."] = "To remove it: Windows Settings, Installed apps, Driver Updater.",
        ["Les fichiers de l'appli et ses raccourcis sont supprimés."] = "The app's files and shortcuts are removed.",
        ["Lancer Driver Updater maintenant"] = "Start Driver Updater now",
        ["L'installation a échoué"] = "The installation failed",
        ["La désinstallation a échoué"] = "The uninstallation failed",

        ["Cet installateur ne contient pas l'application."] = "This setup does not contain the app.",
        ["Impossible de supprimer : {0}"] = "Cannot remove: {0}",
    };
}
