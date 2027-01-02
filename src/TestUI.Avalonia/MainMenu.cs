using System.Collections.ObjectModel;
using System.Collections.Specialized;

using Avalonia.Controls;

using TestUI.Presentation;

namespace TestUI.Desktop;

/// <summary>Creates the standard menus. macOS shows them at the top of the screen, other systems in the window.</summary>
internal static class MainMenu
{
    public static NativeMenu Create(MainViewModel viewModel)
    {
        var recent = new NativeMenuItem(Strings.MenuRecentFiles) { Menu = [] };
        UpdateRecentFiles();
        viewModel.Settings.RecentFiles.CollectionChanged += OnRecentFilesChanged;

        return
        [
            CreateMenu(Strings.MenuFile, Create(viewModel.Open), recent, Create(viewModel.CloseAll), new NativeMenuItemSeparator(), Create(viewModel.OpenSettings), new NativeMenuItemSeparator(), Create(viewModel.Exit)),
            CreateMenu(
                Strings.MenuView,
                CreateMenu(Strings.ActionGroupBy, [.. viewModel.Groupings.Select(Create)]),
                CreateMenu(Strings.ActionSortBy, [.. viewModel.Sortings.Select(Create)]),
                new NativeMenuItemSeparator(),
                Create(viewModel.ExpandAll),
                Create(viewModel.CollapseAll),
                Create(viewModel.NextFailure),
                Create(viewModel.PreviousFailure),
                new NativeMenuItemSeparator(),
                Create(viewModel.ToggleLog)),
            CreateMenu(
                Strings.MenuTest,
                Create(viewModel.RunAll),
                Create(viewModel.RunSelected),
                Create(viewModel.RunFailed),
                Create(viewModel.RunUntilFailure),
                Create(viewModel.Repeat),
                Create(viewModel.Stop),
                new NativeMenuItemSeparator(),
                Create(viewModel.NewSession),
                Create(viewModel.RunInNewSession),
                Create(viewModel.SaveSession),
                Create(viewModel.CloseSession),
                Create(viewModel.NextSession),
                Create(viewModel.PreviousSession),
                new NativeMenuItemSeparator(),
                CreateMenu(Strings.MenuConfiguration, [.. viewModel.Configurations.Select(Create)]),
                CreateMenu(Strings.MenuFramework, viewModel.Frameworks),
                CreateMenu(Strings.MenuBeforeRun, [.. viewModel.BuildPolicies.Select(Create)]),
                new NativeMenuItemSeparator(),
                Create(viewModel.Build),
                Create(viewModel.Refresh),
                new NativeMenuItemSeparator(),
                Create(viewModel.OpenSource),
                Create(viewModel.CopyName),
                Create(viewModel.CopyDetails)),
            CreateMenu(Strings.MenuHelp, Create(viewModel.Documentation), Create(viewModel.ReportProblem), new NativeMenuItemSeparator(), Create(viewModel.About)),
        ];

        void OnRecentFilesChanged(object? sender, NotifyCollectionChangedEventArgs e)
        {
            UpdateRecentFiles();
        }

        void UpdateRecentFiles()
        {
            var items = recent.Menu!.Items;
            items.Clear();
            recent.IsEnabled = viewModel.Settings.RecentFiles.Count > 0;

            foreach (var file in viewModel.Settings.RecentFiles)
            {
                items.Add(new NativeMenuItem(file.Path) { Command = file.Open });
            }

            items.Add(new NativeMenuItemSeparator());
            items.Add(Create(viewModel.ClearRecentFiles));
        }
    }

    private static NativeMenuItem CreateMenu(string header, params NativeMenuItemBase[] items)
    {
        var menu = new NativeMenu();

        foreach (var item in items)
        {
            menu.Items.Add(item);
        }

        return new NativeMenuItem(header) { Menu = menu };
    }

    /// <summary>Creates a menu whose choices change, such as the target frameworks of the modules.</summary>
    private static NativeMenuItem CreateMenu(string header, ObservableCollection<MenuOption> options)
    {
        var menu = CreateMenu(header);
        Fill();
        options.CollectionChanged += (_, _) => Fill();

        return menu;

        void Fill()
        {
            var items = menu.Menu!.Items;
            items.Clear();

            foreach (var option in options)
            {
                items.Add(Create(option));
            }
        }
    }

    private static NativeMenuItem Create(UserAction action)
    {
        var item = new NativeMenuItem(action.Label) { Command = action.Command, Gesture = Converters.ParseGesture(action.Shortcut) };
        action.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName is nameof(UserAction.Label))
            {
                item.Header = action.Label;
            }
        };

        return item;
    }

    private static NativeMenuItemBase Create(MenuOption option)
    {
        var item = new NativeMenuItem(option.Label) { Command = option.Select, ToggleType = MenuItemToggleType.Radio, IsChecked = option.IsSelected };
        option.PropertyChanged += (_, _) => item.IsChecked = option.IsSelected;

        return item;
    }
}
