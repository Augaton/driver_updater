using System.ComponentModel;

namespace DriverUpdater.Setup;

/// <summary>
/// The wizard: Bienvenue, Options, Installation, Terminé. Opened on a PC that already has the app, the first page
/// offers what makes sense instead (update, repair, go back, uninstall), and uninstalling skips the options.
/// </summary>
public sealed class SetupForm : Form
{
    internal enum Page { Welcome, Options, Progress, Done }

    // Layout, in design pixels (96 DPI): see Look.S.
    const int TitleHeight = 36, FootHeight = 64, SideWidth = 208, PageWidth = 440;

    readonly SetupArgs args;
    readonly string? installed;
    readonly int comparison;

    readonly Panel title = new() { BackColor = Look.Chrome, Dock = DockStyle.Top };
    readonly Panel side = new() { BackColor = Look.Panel, Dock = DockStyle.Left };
    readonly Panel foot = new() { BackColor = Look.Panel, Dock = DockStyle.Bottom };
    readonly Panel content = new() { BackColor = Look.Void, Dock = DockStyle.Fill, Padding = new Padding(Look.S(36), Look.S(22), Look.S(36), Look.S(16)) };
    readonly CloseBox closeButton = new() { BackColor = Look.Chrome };
    readonly StepList steps = new() { BackColor = Look.Panel };
    readonly WizardButton secondary = new() { BackColor = Look.Panel };
    readonly WizardButton primary = new() { Primary = true, BackColor = Look.Panel };
    readonly Label footText = Words("", 12, Look.Muted);
    readonly Label titleText = Words("", 12, Look.Muted);
    readonly Label versionText = Words("", 12, Look.Muted);

    readonly FlowLayoutPanel welcome = PageFlow(), options = PageFlow(), progress = PageFlow(), done = PageFlow();
    readonly Label welcomeTitle = Words("", 26, Look.Ink, display: true), welcomeText = Words("", 14, Look.Muted);
    readonly FlowLayoutPanel choices = Flow();
    readonly Label removeNote = Words("", 12, Look.Muted);
    readonly OptionRow startMenuBox, desktopBox, launchBox;
    readonly Label progressTitle = Words("", 22, Look.Ink, display: true), progressText = Words("", 14, Look.Muted), percentText = Words("", 12, Look.Muted);
    readonly ProgressTrack bar = new();
    readonly TaskList tasks = new();
    readonly Badge badge = new();
    readonly Label doneTitle = Words("", 26, Look.Ink, display: true), doneText = Words("", 14, Look.Muted);

    ChoiceCard? installChoice, removeChoice;
    Page page;
    bool uninstalling, running;
    string? failure;
    Point dragFrom;

    public SetupForm(SetupArgs args) : this(args, Machine.InstalledVersion()) { }

    // The version already installed is a parameter so the tests can show the "already installed" page on any PC.
    internal SetupForm(SetupArgs args, string? installed)
    {
        this.args = args;
        this.installed = installed;
        comparison = Machine.CompareWithInstalled(installed);

        Text = Texts.T("Installation de Driver Updater");
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(Look.S(760), Look.S(500));
        BackColor = Look.Void;
        Padding = new Padding(1);
        DoubleBuffered = true;
        AcceptButton = primary;

        startMenuBox = new OptionRow { Text = Texts.T("Raccourci du menu Démarrer"), Hint = Texts.T("Recommandé."), BackColor = Look.Void };
        desktopBox = new OptionRow { Text = Texts.T("Raccourci sur le Bureau"), Size = new Size(Look.S(PageWidth), Look.S(40)), BackColor = Look.Void };
        launchBox = new OptionRow { Text = Texts.T("Lancer Driver Updater maintenant"), Size = new Size(Look.S(PageWidth), Look.S(40)), BackColor = Look.Void, Checked = true };
        (startMenuBox.Checked, desktopBox.Checked) = Machine.CurrentShortcuts();

        BuildFrame();
        BuildPages();
        FillWelcome();
        Go(Page.Welcome);
    }

    static Label Words(string text, float size, Color color, bool display = false) => new()
    {
        Text = text, Font = Look.Font(size, display: display), ForeColor = color, AutoSize = true, UseMnemonic = false,
        MaximumSize = new Size(Look.S(PageWidth + 38), 0), Margin = Padding.Empty,
    };

    static FlowLayoutPanel Flow() => new()
    {
        FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, Margin = Padding.Empty, BackColor = Look.Void,
    };

    static FlowLayoutPanel PageFlow() => new()
    {
        FlowDirection = FlowDirection.TopDown, WrapContents = false, Dock = DockStyle.Fill, BackColor = Look.Void, Visible = false,
    };

    // The title bar, the side and the foot, around the page.
    void BuildFrame()
    {
        title.Height = Look.S(TitleHeight);
        title.Paint += (_, e) =>
        {
            Look.Logo(e.Graphics, new Rectangle(Look.S(14), Look.S(10), Look.S(16), Look.S(16)));
        };
        titleText.Text = Text;
        titleText.Location = new Point(Look.S(38), (title.Height - titleText.PreferredHeight) / 2);
        closeButton.Location = new Point(Look.S(760) - Look.S(2) - closeButton.Width - Look.S(4), Look.S(3));
        closeButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        closeButton.AccessibleName = Texts.T("Fermer l'assistant");
        closeButton.Click += (_, _) => Close();
        title.Controls.AddRange([titleText, closeButton]);
        // The bar moves the window: it has no border to take hold of.
        foreach (Control bar in new Control[] { title, titleText }) { bar.MouseDown += (_, e) => dragFrom = e.Location; bar.MouseMove += Drag; }

        side.Width = Look.S(SideWidth);
        side.Paint += (_, e) =>
        {
            Look.Logo(e.Graphics, new Rectangle(Look.S(20), Look.S(28), Look.S(36), Look.S(36)));
            using var edge = new Pen(Look.Edge);
            e.Graphics.DrawLine(edge, side.Width - 1, 0, side.Width - 1, side.Height);
        };
        var name = Words("Driver Updater", 20, Look.Ink, display: true);
        name.Location = new Point(Look.S(20), Look.S(76));
        versionText.Text = Texts.F("Version {0}", Machine.ThisVersion);
        versionText.Location = new Point(Look.S(20), Look.S(106));
        steps.Location = new Point(Look.S(20), Look.S(152));
        steps.Size = new Size(Look.S(SideWidth - 40), Look.S(150));
        side.Controls.AddRange([name, versionText, steps]);

        foot.Height = Look.S(FootHeight);
        foot.Paint += (_, e) =>
        {
            using var edge = new Pen(Look.Edge);
            e.Graphics.DrawLine(edge, 0, 0, foot.Width, 0);
        };
        footText.Text = Texts.T("Pour tous les utilisateurs · Program Files");
        footText.Location = new Point(Look.S(24), (foot.Height - footText.PreferredHeight) / 2);
        primary.Click += (_, _) => OnPrimary();
        secondary.Click += (_, _) => OnSecondary();
        foot.Controls.AddRange([footText, secondary, primary]);
        foot.Resize += (_, _) => LayoutFoot();

        // The page first: docked last, it takes what the others leave.
        Controls.Add(content);
        Controls.Add(side);
        Controls.Add(foot);
        Controls.Add(title);
    }

    void Drag(object? sender, MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && sender is Control from)
            Location += new Size(e.Location.X - dragFrom.X, e.Location.Y - dragFrom.Y);
    }

    void LayoutFoot()
    {
        var y = (foot.Height - primary.Height) / 2;
        primary.FitText();
        primary.Location = new Point(foot.Width - Look.S(24) + Look.S(2) - primary.Width, y);
        secondary.FitText();
        secondary.Location = new Point(primary.Left - Look.S(8) - secondary.Width, y);
    }

    void BuildPages()
    {
        welcomeTitle.Margin = new Padding(0, 0, 0, Look.S(14));
        welcome.Controls.AddRange([welcomeTitle, welcomeText]);
        choices.Margin = new Padding(0, Look.S(18), 0, 0);
        welcome.Controls.Add(choices);

        var optionsTitle = Words(Texts.T("Où et comment ?"), 22, Look.Ink, display: true);
        var folderLabel = Words(Texts.T("Dossier d'installation"), 12, Look.Muted);
        folderLabel.Margin = new Padding(0, Look.S(16), 0, Look.S(6));
        var folder = new FolderField { Text = Machine.AppDir, AccessibleName = Texts.T("Dossier d'installation") };
        var folderHint = Words(Texts.T("Dossier fixe : seul un administrateur peut y écrire, c'est ce qui protège l'appli."), 12, Look.Muted);
        folderHint.Margin = new Padding(0, Look.S(6), 0, Look.S(16));
        folderHint.MaximumSize = new Size(Look.S(PageWidth), 0);
        desktopBox.Margin = new Padding(0, Look.S(2), 0, 0);
        options.Controls.AddRange([optionsTitle, folderLabel, folder, folderHint, startMenuBox, desktopBox]);

        progressText.Text = Texts.T("Ça prend quelques secondes.");
        progressText.Margin = new Padding(0, Look.S(16), 0, Look.S(16));
        bar.Width = Look.S(PageWidth + 38);
        bar.AccessibleName = Texts.T("Progression de l'installation");
        percentText.Margin = new Padding(0, Look.S(8), 0, Look.S(14));
        tasks.Size = new Size(Look.S(PageWidth), Look.S(28 * 5));
        progress.Controls.AddRange([progressTitle, progressText, bar, percentText, tasks]);

        badge.Margin = new Padding(0, 0, 0, Look.S(16));
        doneTitle.Margin = new Padding(0, 0, 0, Look.S(14));
        doneText.MaximumSize = new Size(Look.S(420), 0);
        launchBox.Margin = new Padding(Look.S(-10), Look.S(16), 0, 0);
        done.Controls.AddRange([badge, doneTitle, doneText, launchBox]);

        content.Controls.AddRange([welcome, options, progress, done]);
    }

    void FillWelcome()
    {
        if (installed is null)
        {
            welcomeTitle.Text = Texts.T("Installer Driver Updater");
            welcomeText.Text = Texts.T("Pilotes, logiciels, disques et sécurité de votre PC, au même endroit. L'assistant copie l'appli dans Program Files et prépare ses raccourcis.");
            welcomeText.MaximumSize = new Size(Look.S(PageWidth), 0);
            var self = Environment.ProcessPath;
            var megabytes = self is not null && File.Exists(self) ? (int)Math.Round(new FileInfo(self).Length / 1048576.0) : 0;
            var admin = new InfoCard((g, box) => Look.Shield(g, box, Look.Success), Texts.T("Droits administrateur, une seule fois"),
                Texts.T("Windows demande l'autorisation pour écrire dans Program Files. Seul un administrateur pourra ensuite remplacer les fichiers de l'appli."))
            { Margin = new Padding(0, Look.S(20), 0, Look.S(10)) };
            var file = new InfoCard((g, box) => Look.Download(g, box, Look.AccentText), Texts.T("Un seul fichier"),
                Texts.F("Environ {0} Mo. Vous pourrez supprimer le fichier téléchargé après l'installation.", megabytes))
            { Margin = Padding.Empty };
            welcome.Controls.Add(admin);
            welcome.Controls.Add(file);
            return;
        }

        welcomeTitle.Text = Texts.T("Driver Updater est déjà installé");
        welcomeText.Text = Texts.F("Version installée : {0}. Cette installation : {1}.", installed, Machine.ThisVersion);
        installChoice = comparison switch
        {
            > 0 => Choice(Texts.F("Mettre à jour vers la version {0}", Machine.ThisVersion), Texts.T("Vos réglages sont conservés.")),
            0 => Choice(Texts.T("Réparer"), Texts.T("Réinstalle tous les fichiers de l'appli.")),
            _ => Choice(Texts.F("Revenir à la version {0}", Machine.ThisVersion), Texts.T("Plus ancienne que celle installée : déconseillé.")),
        };
        removeChoice = Choice(Texts.T("Désinstaller Driver Updater"), Texts.T("Retire l'appli et ses raccourcis."));
        // Said before, not after: uninstalling erases what undoing needs (Machine.ForgetWeeklyCheck).
        removeNote.Text = Texts.T("Les réglages de Windows changés depuis l'appli restent en place, et leurs valeurs d'origine sont effacées avec elle. Pour les retrouver, annulez-les d'abord dans l'appli, page Journal.");
        removeNote.MaximumSize = new Size(Look.S(PageWidth), 0);
        removeNote.Margin = new Padding(0, Look.S(8), 0, 0);
        welcome.Controls.Add(removeNote);
        (args.Uninstall ? removeChoice : installChoice).Checked = true;
        installChoice.CheckedChanged += (_, _) => Go(page);
    }

    ChoiceCard Choice(string text, string hint)
    {
        var choice = new ChoiceCard { Text = text, Hint = hint, BackColor = Look.Void, Margin = new Padding(0, 0, 0, Look.S(8)) };
        choices.Controls.Add(choice);
        return choice;
    }

    /// <summary>For the tests' screenshots: a page as it looks at that point, without installing anything.</summary>
    internal void Preview(Page shown, int percent = 0, string? error = null)
    {
        if (shown is Page.Progress or Page.Done) BuildTasks(uninstalling);
        Report(percent);
        failure = error;
        if (shown == Page.Done) ShowDone(uninstalling);
        Go(shown);
    }

    /// <summary>The page on show: what the tests check for cut-off text.</summary>
    internal Control PageShown => page switch { Page.Welcome => welcome, Page.Options => options, Page.Progress => progress, _ => done };

    void Go(Page next)
    {
        page = next;
        uninstalling = removeChoice?.Checked == true || (page >= Page.Progress && uninstalling);
        removeNote.Visible = uninstalling;
        welcome.Visible = page == Page.Welcome;
        options.Visible = page == Page.Options;
        progress.Visible = page == Page.Progress;
        done.Visible = page == Page.Done;
        closeButton.Enabled = secondary.Enabled = !running;
        secondary.Visible = page is Page.Welcome or Page.Options;
        primary.Enabled = page != Page.Progress;
        (secondary.Text, primary.Text) = page switch
        {
            Page.Welcome => (Texts.T("Annuler"), Texts.T(uninstalling ? "Désinstaller" : "Suivant")),
            Page.Options => (Texts.T("Retour"), Texts.T("Installer")),
            Page.Progress => ("", Texts.T(uninstalling ? "Désinstallation…" : "Installation…")),
            _ => ("", Texts.T(failure is null ? "Terminé" : "Fermer")),
        };
        LayoutFoot();
        RenderSteps();
    }

    void RenderSteps()
    {
        string[] labels = uninstalling
            ? [Texts.T("Bienvenue"), Texts.T("Désinstallation"), Texts.T("Terminé")]
            : [Texts.T("Bienvenue"), Texts.T("Options"), Texts.T("Installation"), Texts.T("Terminé")];
        var current = uninstalling ? page switch { Page.Welcome => 0, Page.Progress => 1, _ => 2 } : (int)page;
        // At the end: all ticked, or stopped at the step that failed (the one before "Terminé").
        if (page == Page.Done) current = failure is null ? labels.Length : labels.Length - 2;
        steps.Show(labels, current);
    }

    void OnPrimary()
    {
        switch (page)
        {
            case Page.Welcome:
                if (uninstalling) Run(); else Go(Page.Options);
                break;
            case Page.Options:
                Run();
                break;
            case Page.Done:
                if (failure is null && !uninstalling && launchBox.Checked)
                {
                    try { Machine.LaunchApp(); }
                    catch (Exception ex) when (ex is Win32Exception or InvalidOperationException) { Log.Write(ex.Message); }
                }
                Close();
                break;
        }
    }

    void OnSecondary()
    {
        if (page == Page.Options) Go(Page.Welcome); else Close();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        // Half a copy is worse than either end: no way out while files are moving.
        if (running) e.Cancel = true;
        base.OnFormClosing(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using var edge = new Pen(Look.EdgeStrong);
        e.Graphics.DrawRectangle(edge, 0, 0, Width - 1, Height - 1);
    }

    async void Run()
    {
        var remove = uninstalling;
        bool startMenu = startMenuBox.Checked, desktop = desktopBox.Checked;
        running = true;
        BuildTasks(remove);
        Report(0);
        Go(Page.Progress);

        IProgress<int> report = new Progress<int>(Report);
        try
        {
            await Task.Run(() =>
            {
                if (remove) Job.Uninstall(report.Report, Log.Write);
                else Job.Install(startMenu, desktop, report.Report, Log.Write);
            });
        }
        catch (Exception ex)
        {
            failure = ex.Message;
            Log.Write(ex.ToString());
        }
        if (failure is null)
        {
            Report(100);
            await Task.Delay(500);
        }
        running = false;
        ShowDone(remove);
        Go(Page.Done);
    }

    void BuildTasks(bool remove)
    {
        progressTitle.Text = Texts.T(remove ? "Désinstallation en cours" : "Installation en cours");
        tasks.Set(
        [
            Texts.T("Fermeture de Driver Updater"),
            Texts.T(remove ? "Suppression des fichiers" : "Copie des fichiers"),
            Texts.T("Raccourcis"),
            Texts.T(remove ? "Retrait de Applications installées" : "Entrée dans Applications installées"),
            Texts.T("Finalisation"),
        ]);
    }

    void Report(int percent)
    {
        bar.Value = percent;
        percentText.Text = $"{percent} %";
        tasks.Percent = percent;
    }

    void ShowDone(bool remove)
    {
        var ok = failure is null;
        badge.Ok = ok;
        launchBox.Visible = ok && !remove;
        if (!ok)
        {
            doneTitle.Text = Texts.T(remove ? "La désinstallation a échoué" : "L'installation a échoué");
            doneText.Text = failure;
        }
        else if (remove)
        {
            doneTitle.Text = Texts.T("Driver Updater est désinstallé");
            doneText.Text = Texts.T("Les fichiers de l'appli et ses raccourcis sont supprimés.");
        }
        else
        {
            doneTitle.Text = Texts.T(installed is null || comparison < 0 ? "Driver Updater est installé" : comparison == 0 ? "Driver Updater est réparé" : "Driver Updater est à jour");
            var where = startMenuBox.Checked ? Texts.T("Vous le trouverez dans le menu Démarrer.")
                : desktopBox.Checked ? Texts.T("Vous le trouverez sur le Bureau.")
                : Texts.F("Sans raccourci, ouvrez-le depuis {0}.", Machine.AppDir);
            doneText.Text = where + " " + Texts.T("Pour le retirer : Paramètres de Windows, Applications installées, Driver Updater.");
        }
        launchBox.Checked = true;
    }
}
