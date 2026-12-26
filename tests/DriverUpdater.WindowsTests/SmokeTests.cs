using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DriverUpdater;
using Xunit;

// Nothing here installs or deletes anything on the machine, except a scheduled task and a
// startup entry that their own tests create and remove.
[Collection("WPF")]
public sealed class SmokeTests
{
    // XAML errors only surface at run time: build the real window, load what it can read
    // locally, and render every section to a PNG. The pipeline publishes them, so the look of
    // the app can be checked without a Windows PC at hand. One test for both: WPF allows a
    // single Application per process.
    [Fact]
    public void Main_window_loads_and_every_section_renders()
    {
        var folder = Path.Combine(RepoRoot(), "screenshots");
        Directory.CreateDirectory(folder);
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
                var app = new App();
                app.InitializeComponent();
                // new App() has queued its own start-up (Windows' language, theme, a window): let
                // it run first, or it would undo the language this test asks for.
                Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background);
                // The captures in French, or in English when the pipeline asks (DRIVERUPDATER_LANG=en).
                var language = Environment.GetEnvironmentVariable("DRIVERUPDATER_LANG") ?? "fr";
                App.UseLanguage(language);
                // Dark whatever this PC uses, or light when the pipeline asks (DRIVERUPDATER_THEME=light):
                // the readability check below then covers that palette.
                var light = Environment.GetEnvironmentVariable("DRIVERUPDATER_THEME") == "light";
                app.ApplyTheme(light);
                var window = new MainWindow
                {
                    WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = 0,
                    ShowActivated = false, ShowInTaskbar = false,
                };
                window.Show();
                Settle((FrameworkElement)window.Content);
                // Opens on the dashboard, with each page's text style applied (not Windows' black).
                Assert.Same(window.HomeTab, window.Tabs.SelectedItem);
                Assert.Equal(((SolidColorBrush)app.Resources["Ink"]).Color, ((SolidColorBrush)window.HomeTab.Foreground).Color);
                Pump(window.LoadLocalData());
                // Crashes, and a driver they started with: a build machine has neither.
                var now = DateTime.Now;
                window.ShowCrashes(new CrashHistory(now.AddDays(-40),
                    [
                        new(now.AddHours(-3), null, Crash.Nvidia), new(now.AddDays(-1), 0x116, Crash.Nvidia),
                        new(now.AddDays(-2), 0xD1), new(now.AddDays(-20), 0x124),
                    ]),
                    [
                        new DeviceDriver
                        {
                            DeviceId = @"PCI\VEN_10DE&DEV_2786\1", Name = "NVIDIA GeForce RTX 4070", Class = "Display", Provider = "NVIDIA",
                            Version = "32.0.16.2124", Date = now.AddDays(-12), Signed = true, Problem = 0, InfName = "oem12.inf",
                            HardwareIds = [@"PCI\VEN_10DE&DEV_2786"], InstalledOn = now.AddDays(-4),
                        },
                    ]);
                Assert.Equal(Visibility.Visible, window.CrashNotice.Visibility);
                // A newer BIOS: the longest text its card shows.
                window.ShowBios(new BiosRelease("1.0.3.0", now.AddDays(-10), BiosVerdict.Update, FromMicrosoft: true));
                // Every device in the report, each state in its color: the chosen-row check below
                // must meet them on any PC, not only on one with a faulty device.
                window.ShowUpToDate.IsChecked = true;
                window.ShowUpToDate.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

                // The menu lists every page once, in order, under its branch.
                var pages = window.Tabs.Items.OfType<TabItem>().Where(t => t.IsEnabled).ToList();
                var menu = window.Nav.Items.OfType<TreeViewItem>()
                    .SelectMany(i => i.Tag is TabItem ? [i] : i.Items.OfType<TreeViewItem>())
                    .Select(i => i.Tag).ToList();
                Assert.Equal(pages, menu);

                var root = (FrameworkElement)window.Content;
                var background = (Brush)app.Resources["Void"];
                var unreadable = new List<string>();
                var misplaced = new List<string>();
                var widths = new Dictionary<string, double>();
                int index = 0;
                var prefix = (language == "en" ? "en-" : "") + (light ? "light-" : "");
                // Before the pages open: some then write in the status bar once they have read the PC.
                RunDriversAndSoftwareTogether(window, root, () =>
                {
                    Save(Render(root, background), Path.Combine(folder, $"{prefix}00-DeuxOperations.png"));
                    unreadable.AddRange(Unreadable(root, "Deux opérations"));
                });
                foreach (var tab in pages.Where(t => t.Name.Length > 0))
                {
                    window.Tabs.SelectedItem = tab;
                    Settle(root);
                    Assert.Same(tab, (window.Nav.SelectedItem as TreeViewItem)?.Tag); // the menu follows the page
                    Save(Render(root, background), Path.Combine(folder, $"{prefix}{++index:00}-{tab.Name}.png"));
                    AssertAccessible(tab);
                    // A title left without room by its own buttons wraps letter by letter and pushes the page out of sight.
                    foreach (var header in Descendants((DependencyObject)tab.Content).OfType<PageHeader>().Where(h => h.IsVisible))
                        Assert.True(header.ActualHeight < root.ActualHeight / 3, $"{tab.Name} : l'en-tête prend {header.ActualHeight:0} px de haut.");
                    misplaced.AddRange(Misplaced(tab));
                    if (tab.Content is ScrollViewer { Content: FrameworkElement page }) widths[tab.Name] = Math.Round(page.ActualWidth);
                    if (language == "en") AssertNoFrenchLeft(root);
                    unreadable.AddRange(Unreadable(root, tab.Name));
                    unreadable.AddRange(UnreadableWhenUsed(root, tab.Name));
                    if (tab.Content is ScrollViewer { ScrollableHeight: > 0 } scroller)
                    {
                        scroller.ScrollToEnd();
                        Settle(root);
                        Save(Render(root, background), Path.Combine(folder, $"{prefix}{index:00}-{tab.Name}-fin.png"));
                        scroller.ScrollToHome();
                    }
                }
                DriveLikeAUser(window, root);
                if (language == "fr") SaveForReadme(window, root, background, Path.Combine(folder, "docs"), light ? "clair" : "sombre");
                window.Close();
                Assert.True(misplaced.Count == 0, "Mal placé :\n" + string.Join("\n", misplaced));
                // With or without a scroll bar, every page has the same width: its buttons do not move from one to the next.
                Assert.True(widths.Values.Distinct().Count() == 1, "Largeurs de page : " + string.Join(", ", widths));
                Assert.True(unreadable.Count == 0, "Texte peu lisible sur son fond :\n" + string.Join("\n", unreadable.Distinct()));
            }
            catch (Exception e)
            {
                error = e;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromMinutes(4)), "Le rendu des sections n'a pas fini à temps.");

        Assert.Null(error);
        Assert.NotEmpty(Directory.GetFiles(folder, "*.png"));
    }

    // Runs the dispatcher until the task is done: its continuations need the UI thread.
    static void Pump(Task task)
    {
        var frame = new DispatcherFrame();
        task.ContinueWith(_ => frame.Continue = false, TaskScheduler.Default);
        Dispatcher.PushFrame(frame);
        task.GetAwaiter().GetResult();
    }

    // In English, nothing shown (templates included) is still a French text that has its translation.
    static void AssertNoFrenchLeft(DependencyObject root)
    {
        var french = new List<string>();
        void Visit(DependencyObject node)
        {
            if (node is TextBlock text)
            {
                if (Untranslated(text.Text)) french.Add(text.Text);
                french.AddRange(text.Inlines.OfType<Run>().Select(r => r.Text).Where(Untranslated));
            }
            if (node is FrameworkElement element && Untranslated(AutomationProperties.GetName(element)))
                french.Add(AutomationProperties.GetName(element));
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++) Visit(VisualTreeHelper.GetChild(node, i));
        }
        Visit(root);
        Assert.True(french.Count == 0, "Still in French: " + string.Join(" | ", french.Distinct()));

        static bool Untranslated(string? text) => !string.IsNullOrEmpty(text) && L.TryTranslate(text, out var english) && english != text;
    }

    // Every button, field and choice on the page has a name a screen reader can say.
    static void AssertAccessible(TabItem page)
    {
        // Parts of standard controls (scroll bar arrows, column headers, the list of a combo box)
        // are named by Windows itself; what this app's own XAML and templates put on the page is
        // checked.
        foreach (var element in Descendants((DependencyObject)page.Content).OfType<Control>()
                     .Where(c => c.IsVisible && c is ButtonBase or TextBox or ComboBox
                                 && c is not DataGridColumnHeader && c.TemplatedParent is null or ContentPresenter))
        {
            var peer = UIElementAutomationPeer.CreatePeerForElement(element);
            Assert.False(string.IsNullOrWhiteSpace(peer?.GetName()),
                $"Page « {page.Header} » : un {element.GetType().Name} sans nom accessible ({(element as ContentControl)?.Content}).");
        }
    }

    // What a look at the captures would catch: a page title on two lines because its buttons leave it
    // no room, a column title cut short, or not level with the texts under it.
    static IEnumerable<string> Misplaced(TabItem page)
    {
        foreach (var header in Descendants((DependencyObject)page.Content).OfType<PageHeader>().Where(h => h.IsVisible))
        {
            var title = Descendants(header).OfType<TextBlock>().First(t => t.Text == header.Title);
            if (title.ActualHeight > title.FontSize * 2) yield return $"{page.Name} : le titre « {title.Text} » prend deux lignes";
        }
        foreach (var grid in Descendants((DependencyObject)page.Content).OfType<DataGrid>().Where(g => g.IsVisible))
        {
            var row = Descendants(grid).OfType<DataGridRow>().FirstOrDefault(r => r.IsVisible);
            foreach (var header in Descendants(grid).OfType<DataGridColumnHeader>().Where(h => h.IsVisible && h.Column is not null))
            {
                if (Descendants(header).OfType<TextBlock>().FirstOrDefault(t => t.IsVisible && t.Text.Length > 0) is not { } title) continue;
                if (LayoutInformation.GetLayoutClip(title) is not null) yield return $"{page.Name} : la colonne « {title.Text} » est coupée";
                if (row is null || header.Column.GetCellContent(row) is not { } cell) continue;
                // The text, or the check box itself rather than the mark in it.
                var shown = cell as TextBlock ?? Descendants(cell).OfType<FrameworkElement>().FirstOrDefault(e => e.IsVisible && e is TextBlock or CheckBox);
                if (shown is null) continue;
                double gap = shown.TransformToAncestor(grid).Transform(default).X - title.TransformToAncestor(grid).Transform(default).X;
                if (Math.Abs(gap) > 1) yield return $"{page.Name} : la colonne « {title.Text} » est décalée de {gap:0.#} px";
            }
        }
    }

    // Every text must stand out from what is painted behind it, as WCAG asks: 4.5:1, 3:1 for
    // large text and icons. Black text on the near-black pages (a popup, a selected row, a
    // control the dark theme does not reach) is what this catches. A disabled control is held
    // to 3:1: it may fade, it must still be read.
    static IEnumerable<string> Unreadable(DependencyObject root, string where)
    {
        // A scroll bar's arrows stay hidden until the pointer comes, by the Windows 11 design.
        foreach (var text in Descendants(root).OfType<TextBlock>()
                     .Where(t => t.IsVisible && t.ActualWidth > 0 && !string.IsNullOrWhiteSpace(t.Text))
                     .Where(t => !Ancestors(t).OfType<ScrollBar>().Any()))
        {
            if (text.Foreground is not SolidColorBrush { Color: var ink } || BackgroundBehind(text) is not { } back) continue;
            var shown = Over(ink, back, OpacityOf(text));
            bool large = text.FontSize >= 24 || text.FontSize >= 18.66 && text.FontWeight.ToOpenTypeWeight() >= 700;
            bool icon = text.FontFamily.Source.Contains("Icons", StringComparison.Ordinal);
            bool disabled = Ancestors(text).OfType<UIElement>().Any(e => !e.IsEnabled);
            double needed = large || icon || disabled ? 3 : 4.5;
            double ratio = Contrast(shown, back);
            if (ratio < needed)
                yield return $"{where} : « {text.Text.Trim()} » {shown} sur {back} = {ratio:0.0}:1{(disabled ? " (désactivé)" : "")}";
        }
    }

    // The same, in the states a page does not show at rest: a folded part open, a row chosen in
    // each list, each drop-down open.
    static IEnumerable<string> UnreadableWhenUsed(FrameworkElement root, string where)
    {
        var found = new List<string>();
        foreach (var expander in Descendants(root).OfType<Expander>().Where(x => x.IsVisible && !x.IsExpanded).ToList())
        {
            expander.IsExpanded = true;
            Settle(root);
            found.AddRange(Unreadable(expander, where + " (dépliée)"));
            expander.IsExpanded = false;
        }
        foreach (var grid in Descendants(root).OfType<DataGrid>().Where(g => g.IsVisible && g.Items.Count > 0).ToList())
        {
            grid.SelectedIndex = 0;
            Settle(root);
            found.AddRange(Unreadable(grid, where + " (ligne choisie)"));
            grid.SelectedIndex = -1;
        }
        foreach (var combo in Descendants(root).OfType<ComboBox>().Where(c => c.IsVisible && c.IsEnabled).ToList())
        {
            combo.IsDropDownOpen = true;
            Settle(root);
            if (combo.Template.FindName("PART_Popup", combo) is Popup { Child: { } list })
            {
                Settle((UIElement)list);
                found.AddRange(Unreadable(list, where + " (liste ouverte)"));
            }
            combo.IsDropDownOpen = false;
        }
        Settle(root);
        return found;
    }

    static IEnumerable<DependencyObject> Ancestors(DependencyObject element)
    {
        for (var node = element; node is not null; node = VisualTreeHelper.GetParent(node) ?? LogicalTreeHelper.GetParent(node))
            yield return node;
    }

    // What is painted behind: the nearest panels and borders with a color, see-through ones blended
    // onto the first solid one. Controls paint their Background through such a border of their
    // template. A gradient or an image behind is not judged.
    static Color? BackgroundBehind(TextBlock text)
    {
        var layers = new List<Color>();
        foreach (var node in Ancestors(text))
        {
            var brush = node switch
            {
                TextBlock t => t.Background,
                Panel p => p.Background,
                Border b => b.Background,
                _ => null,
            };
            if (brush is null || brush is SolidColorBrush { Color.A: 0 }) continue;
            if (brush is not SolidColorBrush solid) return null;
            layers.Add(solid.Color);
            if (solid.Color.A == 255) break;
        }
        if (layers.Count == 0 || layers[^1].A != 255) return null;
        var color = layers[^1];
        for (int i = layers.Count - 2; i >= 0; i--) color = Over(layers[i], color, 1);
        return color;
    }

    static double OpacityOf(DependencyObject element) =>
        Ancestors(element).OfType<UIElement>().Aggregate(1.0, (product, e) => product * e.Opacity);

    static Color Over(Color top, Color under, double opacity)
    {
        double a = top.A / 255.0 * opacity;
        byte Mix(byte t, byte u) => (byte)Math.Round(t * a + u * (1 - a));
        return Color.FromRgb(Mix(top.R, under.R), Mix(top.G, under.G), Mix(top.B, under.B));
    }

    static double Contrast(Color a, Color b)
    {
        static double Channel(byte c) => c / 255.0 <= 0.03928 ? c / 255.0 / 12.92 : Math.Pow((c / 255.0 + 0.055) / 1.055, 2.4);
        static double Luminance(Color c) => 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);
        double l1 = Luminance(a), l2 = Luminance(b);
        return (Math.Max(l1, l2) + 0.05) / (Math.Min(l1, l2) + 0.05);
    }

    static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            yield return child;
            foreach (var deeper in Descendants(child)) yield return deeper;
        }
    }

    // Drivers and software do not wait for each other, each with its own line and its own "Arrêter". A
    // second operation of either kind, and one that runs alone, are refused until they end.
    static void RunDriversAndSoftwareTogether(MainWindow window, FrameworkElement root, Action whileBothRun)
    {
        var started = new List<string>();
        Task Run(Lane lane, string name, TaskCompletionSource<string> end) => window.RunBusy(lane, name, stop =>
        {
            started.Add(name);
            return end.Task.WaitAsync(stop);
        });
        var (driversEnd, softwareEnd) = (new TaskCompletionSource<string>(), new TaskCompletionSource<string>());

        var drivers = Run(Lane.Drivers, "D1", driversEnd);
        Assert.False(window.ScanButton.IsEnabled);
        Assert.False(window.SfcButton.IsEnabled);
        Assert.True(window.SearchSoftwareButton.IsEnabled);
        var software = Run(Lane.Software, "S1", softwareEnd);
        Assert.False(window.SearchSoftwareButton.IsEnabled);
        Settle(root);
        Assert.Equal(("D1", "S1"), (window.StatusText.Text, window.SoftwareStatusText.Text));
        Assert.True(window.StopButton.IsVisible && window.SoftwareStopButton.IsVisible);
        whileBothRun();

        foreach (var lane in new[] { Lane.Drivers, Lane.Software, Lane.Alone }) Pump(Run(lane, "refused", new()));
        Assert.Equal(["D1", "S1"], started);

        // "Arrêter" on the software's line stops that operation only.
        window.SoftwareStopButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Pump(software);
        Assert.False(drivers.IsCompleted);
        Assert.True(window.SearchSoftwareButton.IsEnabled);
        Assert.False(window.ScanButton.IsEnabled);
        Assert.False(window.SfcButton.IsEnabled);

        driversEnd.SetResult("D1 done");
        Pump(drivers);
        Settle(root);
        Assert.Equal("D1 done", window.StatusText.Text);
        Assert.True(window.SoftwareLine.IsVisible); // its result stays until the next operation
        Assert.True(window.ScanButton.IsEnabled && window.SfcButton.IsEnabled);

        // Alone, the software's line takes the place of the other: the bar does not grow.
        var alone = new TaskCompletionSource<string>();
        var next = Run(Lane.Software, "S2", alone);
        Settle(root);
        Assert.False(window.MainLine.IsVisible);
        alone.SetResult("S2 done");
        Pump(next);
        Assert.Equal("S2 done", window.SoftwareStatusText.Text);

        // And the other way round, which leaves the bar as it was for the captures of the pages.
        Pump(window.RunBusy(Lane.Drivers, "D2", () => Task.FromResult(L.T("Prêt."))));
        Settle(root);
        Assert.False(window.SoftwareLine.IsVisible);
    }

    // Through UI Automation, as Narrator or a test tool would: the menu opens every page, a
    // branch closes and opens, and the dashboard's tiles lead where they say.
    static void DriveLikeAUser(MainWindow window, FrameworkElement root)
    {
        foreach (var item in window.Nav.Items.OfType<TreeViewItem>()
                     .SelectMany(i => i.Tag is TabItem ? [i] : i.Items.OfType<TreeViewItem>()))
        {
            item.IsSelected = true;
            Settle(root);
            Assert.Same(item.Tag, window.Tabs.SelectedItem);
        }

        var branch = window.Nav.Items.OfType<TreeViewItem>().First(i => i.Tag is null);
        var page = (TreeViewItem)branch.Items[0]!;
        var expander = (IExpandCollapseProvider)UIElementAutomationPeer.CreatePeerForElement(branch).GetPattern(PatternInterface.ExpandCollapse)!;
        expander.Collapse();
        Settle(root);
        Assert.False(page.IsVisible);
        expander.Expand();
        Settle(root);
        Assert.True(page.IsVisible);

        window.Tabs.SelectedItem = window.HomeTab;
        Settle(root);
        foreach (var tile in Descendants((DependencyObject)window.HomeTab.Content).OfType<Button>().Where(b => b.Tag is string { Length: > 0 }))
        {
            window.Tabs.SelectedItem = window.HomeTab;
            Settle(root);
            // Only the text that ends with "…" may lack room, never the name of the cell or its figure.
            foreach (var text in Descendants(tile).OfType<TextBlock>().Where(t => t.TextTrimming == TextTrimming.None))
                Assert.True(LayoutInformation.GetLayoutClip(text) is null, $"Accueil : « {text.Text} » est coupé.");
            ((IInvokeProvider)UIElementAutomationPeer.CreatePeerForElement(tile).GetPattern(PatternInterface.Invoke)!).Invoke();
            Settle(root);
            Assert.Same(window.FindName((string)tile.Tag), window.Tabs.SelectedItem);
        }
    }

    // Layout, then everything the dispatcher queued behind it (bindings, Loaded, column
    // sizing), then the layout that work asked for.
    static void Settle(UIElement root)
    {
        for (int pass = 0; pass < 3; pass++)
        {
            root.UpdateLayout();
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        }
    }

    // The README's pictures, to copy from the artifact into docs/. The dashboard shows an example PC, the same at
    // each version: the machine this runs on is a virtual one, with nothing to update.
    static void SaveForReadme(MainWindow window, FrameworkElement root, Brush background, string folder, string theme)
    {
        static ReportRow Row(string name, string kind, string version, string date, string source = "", string offer = "") => new()
        {
            Device = new DeviceDriver
            {
                DeviceId = name, Name = name, Class = kind, Provider = "", Version = version, Date = DateTime.ParseExact(date, "dd/MM/yyyy", null),
                Signed = true, Problem = 0, InfName = "", HardwareIds = [],
            },
            Verdict = offer.Length > 0 ? Verdict.Update : Verdict.UpToDate,
            Offer = offer.Length > 0 ? new DriverOffer(name, source, null, null, offer) : null,
            Selected = offer.Length > 0 && source != DriverOffer.Nvidia,
        };
        window.PcTitle.Text = "LENOVO Legion T5";
        window.PcSummary.Text = "BIOS M50KT40A (14/05/2026)\nNVIDIA GeForce RTX 4070\n32 Go de mémoire, 24 cœurs logiques";
        window.CrashNotice.Visibility = Visibility.Collapsed;
        window.report =
        [
            Row("Intel(R) Ethernet Connection I219-V", "Net", "12.19.2.45", "12/03/2026", DriverOffer.WindowsUpdate, "12.19.2.60 — 03/11/2026"),
            Row("NVIDIA GeForce RTX 4070", "Display", "32.0.16.2088", "18/11/2026", DriverOffer.Nvidia, "621.50 — 15/12/2026 (page Carte graphique)"),
            Row("Realtek High Definition Audio", "MEDIA", "6.0.9549.1", "28/10/2025", DriverOffer.Catalog, "6.0.9800.1 — 20/10/2026"),
            Row("Contrôleur NVM Express standard", "SCSIAdapter", "10.0.26100.1150", "21/06/2006"),
            Row("Intel(R) Management Engine Interface", "System", "2514.7.16.0", "02/04/2026"),
            Row("Intel(R) Serial IO I2C Host Controller", "System", "30.100.2417.30", "23/04/2026"),
            Row("Intel(R) Wi-Fi 6E AX211 160MHz", "Net", "23.160.0.4", "08/09/2026"),
            .. Enumerable.Range(0, 24).Select(_ => Row("13th Gen Intel(R) Core(TM) i7-13700F", "Processor", "10.0.26100.1150", "21/04/2009")),
        ];
        window.ShowReport();
        window.ScanStatus.Text = "Analyse du 26/12 à 10:30. Tout ce qui est à mettre à jour est coché.";
        (window.TileSoftwareValue.Text, window.TileSoftwareText.Text) = ("4", "logiciels à mettre à jour");
        (window.TileStartupValue.Text, window.TileStartupText.Text) = ("11", "lancés avec Windows");
        (window.TileSecurityValue.Text, window.TileSecurityText.Text) = ("OK", "antivirus et pare-feu actifs");
        (window.TileDisksValue.Text, window.TileDisksText.Text) = ("OK", "2 disques en bon état");
        window.StatusText.Text = "Analyse terminée : 3 pilotes à mettre à jour. Pilote NVIDIA plus récent : il s'installe depuis la page Carte graphique.";

        // As large as the window opens on a PC: the pipeline's screen has no room for it, and Windows shrinks it there.
        // A canvas lets what it holds be larger than itself.
        window.Content = null;
        (root.Width, root.Height) = (1224, 761);
        window.Content = new Canvas { Children = { root } };

        // At that size, the example's sources (every one there is) show whole.
        window.Tabs.SelectedItem = window.HomeTab;
        Settle(root);
        var source = window.ReportGrid.Columns.Single(c => c.Header is "Source");
        var sources = Descendants(window.ReportGrid).OfType<DataGridRow>().Where(r => r.IsVisible)
            .Select(r => source.GetCellContent(r)).OfType<TextBlock>().ToList();
        Assert.Contains(sources, t => t.Text == DriverOffer.WindowsUpdate);
        Assert.DoesNotContain(sources, App.IsCut);

        Directory.CreateDirectory(folder);
        foreach (var (page, name) in new[] { (window.HomeTab, "accueil"), (window.TuningTab, "reglages") })
        {
            window.Tabs.SelectedItem = page;
            Settle(root);
            Assert.Equal(new Size(1224, 761), root.RenderSize);
            Save(Render(root, background, scale: 2), Path.Combine(folder, $"{name}-{theme}.png")); // sharp on a dense screen
        }
    }

    // The window's content as it is on screen, clipped to the window like the user sees it.
    static RenderTargetBitmap Render(FrameworkElement root, Brush background, int scale = 1)
    {
        var size = new Size(root.ActualWidth, root.ActualHeight);
        var backdrop = new DrawingVisual();
        using (var drawing = backdrop.RenderOpen())
            drawing.DrawRectangle(background, null, new Rect(size));
        var bitmap = new RenderTargetBitmap((int)size.Width * scale, (int)size.Height * scale, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bitmap.Render(backdrop);
        bitmap.Render(root);
        return bitmap;
    }

    static void Save(BitmapSource image, string path)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var file = File.Create(path);
        encoder.Save(file);
    }

    static string RepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "DriverUpdater.sln")))
            directory = directory.Parent;
        return directory?.FullName ?? AppContext.BaseDirectory;
    }

    [Fact]
    public void Lists_disks()
    {
        var disks = SystemInfo.Disks();

        Assert.NotEmpty(disks);
        Assert.All(disks, d => Assert.False(string.IsNullOrEmpty(d.Health)));
    }


    [Fact]
    public void Lists_graphics_cards_without_failing() => SystemInfo.Gpus();

    [Fact]
    public void Identifies_the_computer() =>
        Assert.False(string.IsNullOrEmpty(SystemInfo.Computer().Name));

    [Fact]
    public void Reads_the_driver_history_without_failing() => WindowsUpdateDrivers.History();

    // The query itself is what this checks: Windows refuses a malformed one, or a log it does not know.
    [Fact]
    public void Reads_the_crashes_windows_noted()
    {
        var history = CrashLog.Read();

        Assert.InRange(history.Since, DateTime.Now.AddDays(-61), DateTime.Now);
        Assert.All(history.Crashes, c => Assert.False(string.IsNullOrEmpty(c.Title)));
    }

    [Fact]
    public void Knows_when_each_driver_was_installed()
    {
        var dates = DriverInventory.Scan().Where(d => d.HasDriver).Select(d => d.InstalledOn).ToList();

        Assert.Contains(dates, d => d is not null);
        Assert.All(dates.OfType<DateTime>(), d => Assert.InRange(d, new DateTime(2015, 1, 1), DateTime.Now.AddDays(1)));
    }

    // The whole elevation path for real: runas, private pipe, client check, JSON, result.
    // Task.Run and the timeout: should Windows ever show a consent prompt here, nobody would
    // answer it, and the test must fail rather than hang the pipeline.
    [Fact(Timeout = 120_000)]
    public async Task Administrator_helper_answers_through_its_pipe()
    {
        var exe = AppExe();
        var version = await Task.Run(() => Elevation.RunAsync<string>(AdminCommand.Version, [], new Progress<string>(), _ => false, exe));

        Assert.Equal(typeof(App).Assembly.GetName().Version!.ToString(), version);
    }

    // The tests run in another program than Driver Updater's window: any real command must
    // be refused, even though Windows let the helper start as administrator.
    [Fact(Timeout = 120_000)]
    public async Task Administrator_helper_obeys_only_driver_updater_s_window()
    {
        var exe = AppExe();
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => Task.Run(() =>
            Elevation.RunAsync<HealthReport>(AdminCommand.Health, [], new Progress<string>(), _ => false, exe)));

        // The helper speaks the language set in Settings, or Windows' own: English on the runners.
        var helperLanguage = L.Resolve(Settings.Language, System.Globalization.CultureInfo.CurrentUICulture);
        Assert.StartsWith(helperLanguage == "en" ? "Refused:" : "Refusé :", error.Message);
    }

    [Fact]
    public void Takes_the_inventory_of_every_device()
    {
        var devices = DriverInventory.Scan();

        Assert.Contains(devices, d => d.HasDriver);
        Assert.DoesNotContain(devices, d => d.DeviceId == @"HTREE\ROOT\0"); // the tree's root, never a driver
        CatalogScope.Select(devices); // must not fail on real hardware IDs
    }

    [Fact]
    public void Reads_what_the_maker_knows_the_pc_by() => Assert.NotEqual("", SystemInfo.Bios().Version);

    // Real lists, the only place the unpacking of Dell's is tried. ASUS is left out: its page is
    // undocumented, and may refuse a build machine.
    [Theory]
    [InlineData("LENOVO", "82WK", "", "", null, "KWCN51WW")]
    [InlineData("Dell Inc.", "Inspiron 15 3520", "0B65", "", null, "1.9.0")]
    [InlineData("HP", "", "", "8730", null, "S79 Ver. 01.25.00")]
    [InlineData("Acer", "", "", "", "e1ffe4c6-33e2-4190-ee0b-b3f619903416", "V1.01")] // in Microsoft's catalog
    public async Task Makers_still_publish_their_bios_versions(string maker, string model, string sku, string board, string? firmware, string installed)
    {
        var latest = await BiosCheck.LatestAsync(new BiosIdentity(maker, model, sku, maker, board, installed, firmware is null ? null : new Guid(firmware)));

        Assert.Equal(BiosVerdict.Update, latest?.Verdict);
        Assert.NotNull(latest!.Date);
    }

    // Reads the real driver store through Get-WindowsDriver (JSON), deletes nothing.
    [Fact]
    public async Task Reads_the_driver_store() => await DriverStore.RemovableAsync(_ => { });

    [Fact]
    public void Watches_devices_without_failing() => new DeviceWatcher().Dispose();

    [Fact]
    public void Reports_on_every_device()
    {
        var devices = DriverInventory.Scan();

        var report = DriverReport.Build(devices, [], new Dictionary<string, DriverOffer>());

        Assert.Equal(devices.Count, report.Count);
        Assert.DoesNotContain(report, r => r.Selected); // nothing on offer, nothing ticked
    }

    [Fact]
    public void Detects_game_components_from_installed_programs()
    {
        var names = InstalledPrograms.List().Select(p => p.Name).ToList();

        foreach (var component in GameComponent.All) component.IsIn(names); // must not fail on real names
    }

    [Fact]
    public void Lists_startup_programs_without_failing() => StartupApps.List();

    [Fact]
    public void Lists_installed_programs() => Assert.NotEmpty(InstalledPrograms.List());

    [Fact]
    public async Task Measures_performance()
    {
        var report = await PerfAnalyzer.MeasureAsync(TimeSpan.FromSeconds(1), new Progress<double>());

        Assert.True(report.System.MemoryTotal > 0);
        Assert.NotEmpty(report.Apps);
        Assert.NotEmpty(report.Findings);
    }

    [Fact]
    public void Reads_boot_measurements_without_failing() => BootLog.Read();

    [Fact]
    public void Switches_a_startup_entry_off_and_on_like_task_manager()
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        var name = "DriverUpdater-test-" + Guid.NewGuid().ToString("N");
        using (var run = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(RunKey))
            run.SetValue(name, @"C:\does-not-exist\test.exe"); // never a real program, should cleanup fail
        try
        {
            StartupApps.SetEnabled(StartupApps.Run, name, machine: false, enabled: false);
            Assert.False(StartupApps.List().Single(e => e.Name == name).Enabled);
            StartupApps.SetEnabled(StartupApps.Run, name, machine: false, enabled: true);
            Assert.True(StartupApps.List().Single(e => e.Name == name).Enabled);
        }
        finally
        {
            using (var run = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey, writable: true))
                run?.DeleteValue(name, throwOnMissingValue: false);
            using var approved = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run", writable: true);
            approved?.DeleteValue(name, throwOnMissingValue: false);
        }
    }

    // A canary on the live Microsoft Update Catalog: fails as soon as its pages change shape.
    [Fact]
    public async Task Microsoft_update_catalog_still_reads_and_resolves_downloads()
    {
        using var http = new System.Net.Http.HttpClient();
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) DriverUpdater");
        var entries = Catalog.ParseSearch(await http.GetStringAsync(Catalog.SearchUrl + Uri.EscapeDataString(@"PCI\VEN_10EC&DEV_8168")));
        var entry = Assert.Single(entries.Where(e => Catalog.Fits(e, Environment.OSVersion.Version.Build)).Take(1));

        var dialog = await http.PostAsync(Catalog.DownloadDialogUrl,
            new System.Net.Http.FormUrlEncodedContent([new("updateIDs", Catalog.DownloadRequest(entry.UpdateId))]));
        var download = Catalog.ParseDownload(await dialog.Content.ReadAsStringAsync());

        Assert.NotNull(download);
        Assert.True(Catalog.IsTrustedDownload(download.Value.Url), download.Value.Url);
    }

    // DriverUpdater.exe as built for this configuration, found from the repository root.
    static string AppExe()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "DriverUpdater.sln")))
            directory = directory.Parent;
        Assert.NotNull(directory);
        var configuration = AppContext.BaseDirectory.Contains(@"\Release\") ? "Release" : "Debug";
        var exe = Path.Combine(directory.FullName, "src", "DriverUpdater", "bin", configuration, "net10.0-windows", "DriverUpdater.exe");
        Assert.True(File.Exists(exe), $"Introuvable : {exe}");
        return exe;
    }

    [Fact]
    public void Lists_batteries_without_failing() => SystemInfo.Batteries();

    [Fact]
    public void Reads_installed_driver_versions()
    {
        var drivers = InstalledDrivers.ByHardwareId(DriverInventory.Scan());

        Assert.NotEmpty(drivers);
        Assert.All(drivers.Values, d => Assert.False(string.IsNullOrEmpty(d.Version)));
    }

    [Theory]
    [InlineData("Microsoft.Update.Session")]
    [InlineData("Microsoft.Update.UpdateColl")]
    [InlineData("Schedule.Service")]
    public void Windows_components_exist(string progId) =>
        Assert.NotNull(Type.GetTypeFromProgID(progId));

    [Fact]
    public void Task_Scheduler_accepts_the_weekly_task()
    {
        var name = "Driver Updater test " + Guid.NewGuid().ToString("N");
        WeeklyCheck.Enable(@"C:\Program Files\Driver Updater\DriverUpdater.exe", name);
        try
        {
            Assert.True(WeeklyCheck.IsEnabled(name));
        }
        finally
        {
            WeeklyCheck.Disable(name);
        }
        Assert.False(WeeklyCheck.IsEnabled(name));
    }

    // ---- "Réglages de jeu" and security -------------------------------------------------------

    [Fact]
    public void Reads_the_state_of_every_tweak_without_changing_it()
    {
        foreach (var tweak in TweakCatalog.All)
        {
            Tuner.State(tweak);
            Tuner.CanUndo(tweak);
        }
    }

    // The real registry, as the app uses it: undoing puts back exactly what was there.
    [Fact]
    public void Applies_and_undoes_a_user_tweak_exactly()
    {
        var tweak = TweakCatalog.Find("advertising-id-off")!;
        var registry = new WindowsRegistry();
        var before = tweak.Values.Select(v => registry.Get(v.Hive, v.Key, v.Name)).ToList();
        Tuner.Apply(tweak);
        Assert.Equal(TweakState.Applied, Tuner.State(tweak));
        Assert.True(Tuner.CanUndo(tweak));
        Tuner.Undo(tweak);
        Assert.Equal(before, tweak.Values.Select(v => registry.Get(v.Hive, v.Key, v.Name)).ToList());
        Assert.False(Tuner.CanUndo(tweak));
    }

    [Fact]
    public void Runs_the_hardware_checks() => Assert.NotEmpty(PcChecks.Run());

    [Fact]
    public void Lists_screens_without_failing() => Displays.Screens();

    [Fact]
    public void Looks_for_steam_games_without_failing() => SteamGames.Find();

    // What was checked is what runs: nobody can rewrite, rename or delete the installer meanwhile.
    [Fact]
    public void A_checked_installer_cannot_be_swapped_before_it_starts()
    {
        var folder = Directory.CreateTempSubdirectory("DriverUpdater-test-");
        var path = Path.Combine(folder.FullName, "setup.exe");
        File.WriteAllText(path, "checked");
        try
        {
            using (new VerifiedInstaller(path, new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read)))
            {
                Assert.Throws<IOException>(() => File.WriteAllText(path, "swapped"));
                Assert.Throws<IOException>(() => File.Move(path, path + ".old"));
                Assert.Throws<IOException>(() => File.Delete(path));
                Assert.Equal("checked", File.ReadAllText(path));
            }
            File.Delete(path);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    // What keeps the administrator helper from being steered by a planted link.
    [Fact]
    public void Refuses_folders_swapped_for_links()
    {
        // Next to the tests, not in %TEMP%: its path may hold short 8.3 names (RUNNER~1).
        var root = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, "links-" + Guid.NewGuid().ToString("N"))).FullName;
        try
        {
            var real = Directory.CreateDirectory(Path.Combine(root, "real", "sub")).FullName;
            Assert.NotNull(NativeFiles.GenuineFolder(real));
            using (NativeFiles.PinParents(root, real))
                Assert.Throws<IOException>(() => Directory.Move(Path.Combine(root, "real"), Path.Combine(root, "moved")));
            Directory.Move(Path.Combine(root, "real"), Path.Combine(root, "moved")); // free again once unpinned
            Directory.Move(Path.Combine(root, "moved"), Path.Combine(root, "real"));

            var link = Path.Combine(root, "link");
            Directory.CreateSymbolicLink(link, Path.Combine(root, "real"));
            Assert.Null(NativeFiles.GenuineFolder(link));
            Assert.Throws<InvalidOperationException>(() => NativeFiles.PinParents(root, Path.Combine(link, "sub", "x")));
            Assert.ThrowsAny<Exception>(() => NativeFiles.CreateNewFolder(real));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    // Old installers go (an NVIDIA driver is close to 1 GB); anything else stays.
    [Fact]
    public void Cleans_only_its_own_old_downloads()
    {
        var temp = Path.GetTempPath();
        var old = Directory.CreateDirectory(Path.Combine(temp, "DriverUpdater-" + Guid.NewGuid().ToString("N")));
        var recent = Directory.CreateDirectory(Path.Combine(temp, "DriverUpdater-" + Guid.NewGuid().ToString("N")));
        var other = Directory.CreateDirectory(Path.Combine(temp, "DriverUpdater-keep-" + Guid.NewGuid().ToString("N")));
        try
        {
            File.WriteAllText(Path.Combine(old.FullName, "setup.exe"), "old");
            Directory.SetCreationTimeUtc(old.FullName, DateTime.UtcNow.AddDays(-3));
            Directory.SetCreationTimeUtc(other.FullName, DateTime.UtcNow.AddDays(-3));

            UpdateCheck.CleanOldDownloads();

            Assert.False(old.Exists && Directory.Exists(old.FullName));
            Assert.True(Directory.Exists(recent.FullName));
            Assert.True(Directory.Exists(other.FullName));
        }
        finally
        {
            foreach (var folder in new[] { old, recent, other })
                if (Directory.Exists(folder.FullName)) folder.Delete(recursive: true);
        }
    }

    [Fact]
    public void Reads_the_machine_facts_the_gaming_checks_need()
    {
        Machine.IsDualDieX3D();
        Machine.GameBarInstalled();
        _ = Machine.HasBattery; // through powrprof's own structure
        Assert.NotNull(Machine.ActivePowerPlan());
        Machine.OnHardDisk(Environment.SystemDirectory); // null is fine: virtual disks may not say
        Displays.Adapters();
    }

    [Fact]
    public void Checks_signatures_like_windows_does()
    {
        // dotnet.exe carries Microsoft's own Authenticode signature (certificate ".NET", organization
        // Microsoft Corporation): the strict check wants both names to be the company's.
        var signed = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "dotnet", "dotnet.exe");
        using (var file = new FileStream(signed, FileMode.Open, FileAccess.Read, FileShare.Read))
        using (var signer = Authenticode.Signer(file.SafeFileHandle, signed))
        {
            Assert.NotNull(signer);
            Assert.Contains("O=Microsoft Corporation", signer.Subject);
            Assert.False(Authenticode.IsSignedBy(signer, "NVIDIA Corporation"));
        }

        var unsigned = Path.Combine(Directory.CreateTempSubdirectory("DriverUpdater-test-").FullName, "setup.exe");
        File.WriteAllBytes(unsigned, [0x4D, 0x5A, 1, 2, 3]);
        using (var file = new FileStream(unsigned, FileMode.Open, FileAccess.Read, FileShare.Read))
            Assert.Null(Authenticode.Signer(file.SafeFileHandle, unsigned));
    }

    // NVIDIA's lookup is undocumented: this fails the day it changes, before users notice.
    [Fact]
    public async Task Nvidia_still_answers_for_a_current_card()
    {
        var card = new DeviceDriver
        {
            DeviceId = @"PCI\VEN_10DE&DEV_2684\TEST", Name = "NVIDIA GeForce RTX 4090", Class = "Display", Provider = "NVIDIA",
            Version = "32.0.15.6094", Date = null, Signed = true, Problem = 0, InfName = "oem1.inf", HardwareIds = [@"PCI\VEN_10DE&DEV_2684"],
        };
        var found = await NvidiaDrivers.LatestAsync([card], laptop: false);

        var release = Assert.Single(found).Value;
        Assert.True(Version.TryParse(release.Version, out var version) && version.Major >= 500);
        Assert.True(NvidiaModel.IsTrustedDownload(release.DownloadUrl));
    }

    [Fact]
    public void Reads_the_security_status()
    {
        var state = SecurityStatus.Read(askWindowsUpdate: false);
        Assert.NotNull(state.FirewallOn);
        Assert.Null(state.PendingUpdates);
    }

    [Fact]
    public void Windows_update_listing_skips_a_flagged_nvidia_driver_only()
    {
        DriverUpdate Update(string title, string hardwareId) => new() { Com = new object(), Title = title, UpdateId = "x", HardwareId = hardwareId };
        Assert.True(WindowsUpdateDrivers.IsFlagged(Update("NVIDIA - Display - 32.0.16.2124", @"PCI\VEN_10DE&DEV_2504")));
        Assert.False(WindowsUpdateDrivers.IsFlagged(Update("NVIDIA - Display - 32.0.16.2140", @"PCI\VEN_10DE&DEV_2504")));
        Assert.False(WindowsUpdateDrivers.IsFlagged(Update("Advanced Micro Devices - Display - 32.0.16.2124", @"PCI\VEN_1002&DEV_744C")));
        Assert.False(WindowsUpdateDrivers.IsFlagged(Update("Realtek - Net - 10.70.0.0", @"PCI\VEN_10EC&DEV_8168")));
    }

    [Fact]
    public void A_driver_taken_off_is_listed_unticked_and_left_out_of_the_report()
    {
        const string id = @"PCI\VEN_10EC&DEV_8168";
        DriverUpdate Update(string version) => new() { Com = new object(), Title = "Realtek - Net - " + version, UpdateId = version, HardwareId = id, Selected = true };
        var device = new DeviceDriver
        {
            DeviceId = id + @"\1", Name = "Realtek", Class = "Net", Provider = "Realtek", Version = "10.50.0.0", Date = null, Signed = true,
            Problem = 0, InfName = "oem1.inf", HardwareIds = [id], RolledBackFrom = new Version(10, 65, 0, 0),
        };
        var (bad, newer) = (Update("10.65.0.0"), Update("10.70.0.0"));
        foreach (var update in new[] { bad, newer }) update.MarkRolledBack([device]);

        Assert.Equal((true, false), (bad.RolledBack, bad.Selected));
        Assert.Equal((false, true), (newer.RolledBack, newer.Selected));
        Assert.Equal("10.70.0.0", Assert.Single(DriverOffers.From([bad, newer])).Offer.UpdateId);
    }

    [Fact]
    public void The_shell_answers_what_the_recycle_bin_holds() =>
        Assert.NotNull(RecycleBin.Query()); // null: it refused the structure's size, and the bin always looked empty

    [Fact]
    public void Reads_only_a_real_backup_folder_and_refuses_anything_else_without_throwing()
    {
        var root = Directory.CreateTempSubdirectory("DriverUpdaterBackup").FullName;
        try
        {
            Assert.Null(DriverBackup.Read(root)); // empty
            Directory.CreateDirectory(Path.Combine(root, "Documents"));
            File.WriteAllText(Path.Combine(root, "Documents", "a.inf"), "");
            Assert.Null(DriverBackup.Read(root)); // a subfolder not named like a store package

            Directory.Delete(Path.Combine(root, "Documents"), recursive: true);
            Directory.CreateDirectory(Path.Combine(root, "oem12.inf"));
            File.WriteAllText(Path.Combine(root, "oem12.inf", "driver.inf"), "");
            Assert.Equal(["driver.inf"], DriverBackup.Read(root));

            File.WriteAllText(Path.Combine(root, "stray.inf"), "");
            Assert.Null(DriverBackup.Read(root)); // an INF of its own at the top
            Assert.Null(DriverBackup.Read(Path.Combine(root, "missing"))); // no such folder
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
