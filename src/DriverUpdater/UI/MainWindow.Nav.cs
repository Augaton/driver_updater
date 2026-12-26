using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace DriverUpdater.UI;

// The menu: a tree built from the pages themselves, so a page added to MainWindow.xaml appears
// in it with no other change. A TabItem with the Section style starts a branch; the pages that
// follow belong to it. A Section without a title goes back to the root.
public partial class MainWindow
{
    readonly Dictionary<TabItem, TreeViewItem> navItems = [];
    readonly Dictionary<TabItem, Border> navBadges = [];
    DispatcherTimer? navDelay;

    void BuildNav()
    {
        // Closing the branch of the open page moves the selection to the branch: opening it
        // again shows the page as current again.
        Nav.AddHandler(TreeViewItem.ExpandedEvent, new RoutedEventHandler((_, e) =>
        {
            if (Tabs.SelectedItem is TabItem open && navItems.TryGetValue(open, out var item) && item.Parent == e.OriginalSource)
                item.IsSelected = true;
        }));
        var section = (Style)FindResource("Section");
        ItemsControl branch = Nav;
        bool backToRoot = false;
        foreach (var tab in Tabs.Items.OfType<TabItem>())
        {
            if (tab.Style == section && string.IsNullOrEmpty(tab.Header as string))
            {
                branch = Nav;
                backToRoot = true;
                continue;
            }
            if (tab.Style == section)
            {
                var group = new TreeViewItem { Header = tab.Header, Style = (Style)FindResource("NavGroup") };
                Nav.Items.Add(group);
                branch = group;
                continue;
            }
            // The icon, the name, and on the right the number of updates waiting (hidden while there is none).
            var label = new DockPanel { LastChildFill = true };
            var icon = new TextBlock
            {
                Text = tab.Tag as string ?? "", FontFamily = (System.Windows.Media.FontFamily)FindResource("Icons"),
                FontSize = 16, Width = 18, Margin = new Thickness(0, 0, 14, 0), VerticalAlignment = VerticalAlignment.Center,
            };
            var count = new TextBlock { FontSize = 12, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            count.SetResourceReference(TextBlock.ForegroundProperty, "Void");
            var badge = new Border
            {
                Child = count, CornerRadius = new CornerRadius(9), MinWidth = 18, Padding = new Thickness(6, 1, 6, 1),
                VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed,
            };
            badge.SetResourceReference(Border.BackgroundProperty, "Accent");
            DockPanel.SetDock(icon, Dock.Left);
            DockPanel.SetDock(badge, Dock.Right);
            label.Children.Add(icon);
            label.Children.Add(badge);
            label.Children.Add(new TextBlock { Text = (string)tab.Header, VerticalAlignment = VerticalAlignment.Center });
            navBadges[tab] = badge;
            var item = new TreeViewItem { Header = label, Tag = tab, Style = (Style)FindResource("NavPage") };
            System.Windows.Automation.AutomationProperties.SetName(item, (string)tab.Header);
            if (backToRoot)
            {
                // Without a title of its own, a line says these pages are not part of the branch above.
                (item.Margin, item.Padding, item.BorderThickness) = (new Thickness(0, 12, 0, 0), new Thickness(0, 10, 0, 0), new Thickness(0, 1, 0, 0));
                backToRoot = false;
            }
            branch.Items.Add(item);
            navItems[tab] = item;
        }
        if (Tabs.SelectedItem is TabItem selected && navItems.TryGetValue(selected, out var current)) current.IsSelected = true;
    }

    /// <summary>The updates waiting, on the menu: Windows Update's drivers and the software.</summary>
    void ShowNavBadges()
    {
        foreach (var (tab, count) in new[] { (DriversTab, drivers.Count), (SoftwareTab, software.Count) })
        {
            if (!navBadges.TryGetValue(tab, out var badge)) continue;
            ((TextBlock)badge.Child).Text = count.ToString();
            badge.Visibility = count > 0 ? Visibility.Visible : Visibility.Collapsed;
            System.Windows.Automation.AutomationProperties.SetName(navItems[tab], count > 0 ? L.F("{0} ({1})", (string)tab.Header, count) : (string)tab.Header);
        }
    }

    // A page chosen in the menu opens; a branch title only opens or closes its branch. Going
    // through the menu with the arrow keys opens the page the user stops on, not every page on
    // the way (some read a lot when first opened).
    void OnNavSelected(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        navDelay?.Stop();
        if (e.NewValue is not TreeViewItem { Tag: TabItem page } || Tabs.SelectedItem == page) return;
        if (!Keyboard.IsKeyDown(Key.Up) && !Keyboard.IsKeyDown(Key.Down) && !Keyboard.IsKeyDown(Key.Home) && !Keyboard.IsKeyDown(Key.End))
        {
            Tabs.SelectedItem = page;
            return;
        }
        navDelay ??= new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
        navDelay.Tick -= OnNavDelay;
        navDelay.Tick += OnNavDelay;
        navDelay.Start();
    }

    void OnNavDelay(object? sender, EventArgs e)
    {
        navDelay!.Stop();
        if (Nav.SelectedItem is TreeViewItem { Tag: TabItem page }) Tabs.SelectedItem = page;
    }

    // A page opened from elsewhere (a tile, a link) is shown as current in the menu.
    void ShowInNav(TabItem tab)
    {
        if (!navItems.TryGetValue(tab, out var item) || item.IsSelected) return;
        if (item.Parent is TreeViewItem group) group.IsExpanded = true;
        item.IsSelected = true;
        item.BringIntoView();
    }
}
