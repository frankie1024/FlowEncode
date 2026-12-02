using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using FlowEncode.Controls.Shared;
using FlowEncode.Domain;
using FlowEncode.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.ApplicationModel.DataTransfer;

namespace FlowEncode.Controls.Settings;

public sealed partial class SettingsView : UserControl
{
    internal ISettingsViewHost? Host { get; set; }

    private SettingsViewModel? ViewModel => DataContext as SettingsViewModel;
    private SettingsGeneralViewModel? GeneralViewModel => ViewModel?.General;
    private SettingsDependenciesViewModel? DependenciesViewModel => ViewModel?.Dependencies;

    private bool _verticalFillRefreshScheduled;

    public SettingsView()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            SyncMcpHelpVisibility();
            ScheduleVerticalFillRefresh();
        };
        SettingsScrollViewer.SizeChanged += (_, _) => ScheduleVerticalFillRefresh();
        SettingsOverviewCard.SizeChanged += (_, _) => ScheduleVerticalFillRefresh();
        SettingsDependencyHeaderGrid.SizeChanged += (_, _) => ScheduleVerticalFillRefresh();
        SettingsPathStatusText.SizeChanged += (_, _) => ScheduleVerticalFillRefresh();
        SettingsPathStatusText.RegisterPropertyChangedCallback(TextBlock.TextProperty, (_, _) =>
        {
            SettingsPathStatusText.Visibility = string.IsNullOrWhiteSpace(SettingsPathStatusText.Text) ? Visibility.Collapsed : Visibility.Visible;
            ScheduleVerticalFillRefresh();
        });
    }

    public void ApplyLayout(double availableWidth, bool compactLayout, Thickness contentPadding)
    {
        ContentStack.Padding = contentPadding;
        SettingsOverviewGrid.ColumnSpacing = compactLayout ? 0 : UiTokens.SpacingXXL;
        SettingsControlsGrid.ColumnSpacing = compactLayout ? 0 : UiTokens.SpacingL;
        SettingsControlsGrid.RowSpacing = compactLayout ? UiTokens.SpacingM : 0;
        ConfigureAutoRows(SettingsOverviewGrid, compactLayout ? 3 : 2);
        ConfigureAutoRows(SettingsControlsGrid, compactLayout ? 3 : 1);
        // The host applies layout before this view is measured on first navigation.
        var stackDependencyHeader = compactLayout || availableWidth < 1000;
        ConfigureAutoRows(SettingsDependencyHeaderGrid, stackDependencyHeader ? 2 : 1);
        SettingsDependencyHeaderGrid.RowSpacing = stackDependencyHeader ? UiTokens.SpacingM : 0;

        SettingsOverviewSecondaryColumn.Width = compactLayout
            ? new GridLength(0)
            : GridLength.Auto;
        Grid.SetRow(SettingsActionPanel, compactLayout ? 1 : 0);
        Grid.SetColumn(SettingsActionPanel, compactLayout ? 0 : 1);
        Grid.SetColumnSpan(SettingsActionPanel, compactLayout ? 2 : 1);
        SettingsActionPanel.HorizontalAlignment = compactLayout ? HorizontalAlignment.Left : HorizontalAlignment.Right;
        SettingsActionPanel.Margin = compactLayout ? new Thickness(0, 2, 0, 0) : new Thickness(0);

        SettingsControlsSecondaryColumn.Width = compactLayout
            ? new GridLength(0)
            : new GridLength(1, GridUnitType.Star);
        Grid.SetRow(SettingsControlsGrid, compactLayout ? 2 : 1);
        Grid.SetColumn(SettingsControlsGrid, 0);
        Grid.SetColumnSpan(SettingsControlsGrid, 2);

        Grid.SetColumn(SettingsSelectorsPanel, 0);
        Grid.SetRow(SettingsSelectorsPanel, 0);
        Grid.SetRowSpan(SettingsSelectorsPanel, 1);

        Grid.SetColumn(SettingsTogglePanel, compactLayout ? 0 : 1);
        Grid.SetRow(SettingsTogglePanel, compactLayout ? 1 : 0);
        Grid.SetRowSpan(SettingsTogglePanel, 1);
        SettingsControlsTertiaryColumn.Width = compactLayout ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
        Grid.SetColumn(SettingsWorkspacePanel, compactLayout ? 0 : 2);
        Grid.SetColumnSpan(SettingsWorkspacePanel, 1);
        Grid.SetRow(SettingsWorkspacePanel, compactLayout ? 2 : 0);
        Grid.SetRow(SettingsDependencyActions, stackDependencyHeader ? 1 : 0);
        Grid.SetColumn(SettingsDependencyActions, stackDependencyHeader ? 0 : 1);
        Grid.SetColumnSpan(SettingsDependencyActions, stackDependencyHeader ? 2 : 1);
        SettingsDependencyActions.HorizontalAlignment = stackDependencyHeader ? HorizontalAlignment.Left : HorizontalAlignment.Right;
        SettingsDependencyActions.Orientation = compactLayout ? Orientation.Vertical : Orientation.Horizontal;
        ScheduleVerticalFillRefresh();
    }

    private void SetupGuideCardExpander_Loaded(object sender, RoutedEventArgs e)
    {
        ScheduleVerticalFillRefresh();
    }

    private void ScheduleVerticalFillRefresh()
    {
        if (_verticalFillRefreshScheduled)
        {
            return;
        }

        _verticalFillRefreshScheduled = true;
        if (!DispatcherQueue.TryEnqueue(() =>
            {
                _verticalFillRefreshScheduled = false;
                ApplyVerticalFillLayout();
            }))
        {
            _verticalFillRefreshScheduled = false;
        }
    }

    private void ApplyVerticalFillLayout()
    {
        var viewportHeight = SettingsScrollViewer.ActualHeight;
        if (viewportHeight <= 0)
        {
            return;
        }

        var expanders = CollectSetupGuideExpanders();
        if (expanders.Count == 0)
        {
            SettingsDependencyCard.MinHeight = 0;
            return;
        }

        const double baseSectionSpacing = 16;
        const double baseHeaderGap = 12;
        const double baseHeaderPadY = 11;
        const double baseRowGap = 12;
        const double baseRowHeight = 56;

        var contentPaddingV = ContentStack.Padding.Top + ContentStack.Padding.Bottom;
        var overviewHeight = SettingsOverviewCard.ActualHeight;
        var cardPaddingV = SettingsDependencyCard.Padding.Top
            + SettingsDependencyCard.Padding.Bottom
            + SettingsDependencyCard.BorderThickness.Top
            + SettingsDependencyCard.BorderThickness.Bottom;
        var headerHeight = SettingsDependencyHeaderGrid.ActualHeight;
        var isStatusVisible = SettingsPathStatusText.Visibility == Visibility.Visible;
        var statusHeight = isStatusVisible
            ? SettingsPathStatusText.ActualHeight + baseHeaderGap
            : 0;
        var stackGapCount = isStatusVisible ? 2 : 1;

        var availableCardHeight = viewportHeight - contentPaddingV - overviewHeight - baseSectionSpacing;
        var baseRowsHeight = (expanders.Count * baseRowHeight) + (Math.Max(0, expanders.Count - 1) * baseRowGap);
        var extra = availableCardHeight - cardPaddingV - headerHeight - statusHeight - baseHeaderGap - baseRowsHeight;

        double sectionSpacing = baseSectionSpacing;
        double headerGap = baseHeaderGap;
        double headerPadY = baseHeaderPadY;
        double rowGap = baseRowGap;

        if (extra > 8)
        {
            var sectionAdd = Math.Min(8, Math.Floor(extra * 0.05));
            var headerGapAdd = Math.Min(12, Math.Floor((extra * 0.08) / stackGapCount));
            sectionSpacing = baseSectionSpacing + sectionAdd;
            headerGap = baseHeaderGap + headerGapAdd;

            var remaining = Math.Max(0, extra - sectionAdd - (headerGapAdd * stackGapCount));
            var padAddPerSide = Math.Min(17, Math.Floor((remaining * 0.55) / (expanders.Count * 2)));
            headerPadY = baseHeaderPadY + padAddPerSide;

            var afterPad = Math.Max(0, remaining - (padAddPerSide * expanders.Count * 2));
            if (expanders.Count > 1)
            {
                var gapAdd = Math.Min(44, Math.Floor(afterPad / (expanders.Count - 1)));
                rowGap = baseRowGap + gapAdd;
            }
        }

        ContentStack.Spacing = sectionSpacing;
        SettingsDependencyCardStack.Spacing = headerGap;
        var targetMinCardHeight = Math.Max(0, Math.Floor(viewportHeight - contentPaddingV - overviewHeight - sectionSpacing));
        SettingsDependencyCard.MinHeight = targetMinCardHeight;

        var headerPadding = new Thickness(16, headerPadY, 12, headerPadY);
        for (var i = 0; i < expanders.Count; i++)
        {
            var expander = expanders[i];
            expander.HeaderPadding = headerPadding;
            expander.Margin = i < expanders.Count - 1
                ? new Thickness(0, 0, 0, rowGap)
                : new Thickness(0);
        }
    }

    private List<AnimatedExpander> CollectSetupGuideExpanders()
    {
        var results = new List<AnimatedExpander>();
        var count = SetupGuideCardsControl.Items.Count;
        for (var i = 0; i < count; i++)
        {
            if (SetupGuideCardsControl.ContainerFromIndex(i) is not DependencyObject container)
            {
                continue;
            }

            var expander = FindDescendant<AnimatedExpander>(container);
            if (expander is not null)
            {
                results.Add(expander);
            }
        }

        return results;
    }

    private static T? FindDescendant<T>(DependencyObject root) where T : DependencyObject
    {
        if (root is T match)
        {
            return match;
        }

        var childCount = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < childCount; i++)
        {
            var found = FindDescendant<T>(VisualTreeHelper.GetChild(root, i));
            if (found is not null)
            {
                return found;
            }
        }

        return null;
    }

    private static void ConfigureAutoRows(Grid grid, int rowCount)
    {
        if (grid.RowDefinitions.Count == rowCount) return;
        grid.RowDefinitions.Clear();
        for (var index = 0; index < rowCount; index++)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        }
    }

    private async void CheckUpdatesButton_Click(object sender, RoutedEventArgs e)
    {
        var generalViewModel = GeneralViewModel;
        if (Host is null || generalViewModel is null)
        {
            return;
        }

        await RunGeneralGuardedAsync(
            "Failed to handle app update action",
            generalViewModel.Texts.ErrorSaveFailedTitle,
            Host.HandleAppUpdateAsync);
    }

    private async void OpenSetupGuideButton_Click(object sender, RoutedEventArgs e)
    {
        var generalViewModel = GeneralViewModel;
        if (Host is null || generalViewModel is null)
        {
            return;
        }

        await RunGeneralGuardedAsync(
            "Failed to open setup guide",
            generalViewModel.Texts.ErrorSaveFailedTitle,
            Host.OpenSetupGuideAsync);
    }

    private async void RefreshSetupGuideButton_Click(object sender, RoutedEventArgs e)
    {
        if (DependenciesViewModel is not null)
        {
            await SetupDependencyInteractionHelper.RunGuardedAsync(
                DependenciesViewModel,
                this,
                nameof(SettingsView),
                "Failed to refresh setup guide",
                DependenciesViewModel.Texts.ErrorSaveFailedTitle,
                () => DependenciesViewModel.RefreshSetupGuideAsync());
        }
    }

    private async void CheckSetupDependencyUpdatesButton_Click(object sender, RoutedEventArgs e)
    {
        if (DependenciesViewModel is not null)
        {
            await SetupDependencyInteractionHelper.RunGuardedAsync(
                DependenciesViewModel,
                this,
                nameof(SettingsView),
                "Failed to check setup dependency updates",
                DependenciesViewModel.Texts.ErrorSaveFailedTitle,
                () => DependenciesViewModel.CheckSetupDependencyUpdatesAsync(DependenciesViewModel.IsSetupGuideOpen));
        }
    }

    private async void WriteSystemPathButton_Click(object sender, RoutedEventArgs e)
    {
        var dependencies = DependenciesViewModel;
        if (dependencies is not null)
        {
            await SetupDependencyInteractionHelper.RunGuardedAsync(
                dependencies,
                this,
                nameof(SettingsView),
                "Write tool directories to the system PATH",
                dependencies.Texts.SystemPathErrorTitle,
                dependencies.WriteSystemPathAsync);
        }
    }

    private void OpenTaggedFolderButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string path } && !string.IsNullOrWhiteSpace(path))
        {
            SetupDependencyInteractionHelper.OpenPath(path);
        }
    }

    private async void BrowseWorkspaceFolderButton_Click(object sender, RoutedEventArgs e)
    {
        var generalViewModel = GeneralViewModel;
        if (generalViewModel is null || Host is null)
        {
            return;
        }

        try
        {
            var folderPath = WindowInteractionHelper.PickFolderPath(
                WindowInteractionHelper.GetMainWindowHandle(),
                generalViewModel.Texts.ChooseFolderButton,
                generalViewModel.WorkspaceRootPath);
            if (folderPath is null)
            {
                return;
            }

            var error = await generalViewModel.PrepareWorkspaceRootChangeAsync(folderPath);
            if (!string.IsNullOrWhiteSpace(error))
            {
                await ShowGeneralMessageAsync(generalViewModel.Texts.ErrorSaveSettingsFailedTitle, error);
                return;
            }

            var persisted = await Host.PersistSettingsAsync(refreshTemplateLibrary: true);
            if (!persisted)
            {
                generalViewModel.CancelPreparedWorkspaceRootChange();
                return;
            }

            if (DependenciesViewModel is not null)
            {
                await DependenciesViewModel.RefreshSetupGuideAsync();
            }
        }
        catch (Exception ex)
        {
            GeneralViewModel?.CancelPreparedWorkspaceRootChange();
            SetupDependencyInteractionHelper.TryWriteDiagnostic(nameof(SettingsView), $"Failed to browse workspace folder. {ex.GetType().Name}: {ex.Message}");
            await ShowGeneralMessageAsync(generalViewModel.Texts.ErrorSaveSettingsFailedTitle, ex.Message);
        }
    }

    private async void ThemeSelectorComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var generalViewModel = GeneralViewModel;
        if (Host is not null && generalViewModel is not null)
        {
            await RunGeneralGuardedAsync(
                "Failed to persist theme selection",
                generalViewModel.Texts.ErrorSaveSettingsFailedTitle,
                () => Host.PersistSettingsAsync(refreshTemplateLibrary: false));
        }
    }

    private async void LanguageSelectorComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var generalViewModel = GeneralViewModel;
        if (Host is not null && generalViewModel is not null)
        {
            await RunGeneralGuardedAsync(
                "Failed to persist language selection",
                generalViewModel.Texts.ErrorSaveSettingsFailedTitle,
                () => Host.PersistSettingsAsync(refreshTemplateLibrary: true));
        }
    }

    private void SyncMcpHelpVisibility()
    {
        if (McpHelpButton is null || McpAutomationToggle is null) return;
        McpHelpButton.Visibility = McpAutomationToggle.IsOn ? Visibility.Visible : Visibility.Collapsed;
        if (!McpAutomationToggle.IsOn) McpConnectionFlyout?.Hide();
    }

    private void McpAutomationToggle_Toggled(object sender, RoutedEventArgs e)
    {
        SyncMcpHelpVisibility();
        SettingsToggle_Toggled(sender, e);
    }

    private void McpConnectionFlyout_Opening(object sender, object e)
    {
        McpHelpContent.DataContext = GeneralViewModel;
        McpCopyLabel.Text = GeneralViewModel?.Texts.McpCopyConfigButton ?? "Copy connection configuration";
        McpCopyErrorText.Visibility = Visibility.Collapsed;
    }

    private void CopyMcpConfigButton_Click(object sender, RoutedEventArgs e)
    {
        var general = GeneralViewModel;
        if (general is null || string.IsNullOrWhiteSpace(general.McpConnectionConfig)) return;
        try
        {
            var package = new DataPackage();
            package.SetText(general.McpConnectionConfig);
            Clipboard.SetContent(package);
            McpCopyLabel.Text = general.Texts.McpConfigCopied;
            McpCopyErrorText.Visibility = Visibility.Collapsed;
        }
        catch (Exception)
        {
            McpCopyErrorText.Text = general.Texts.McpConfigCopyFailed;
            McpCopyErrorText.Visibility = Visibility.Visible;
        }
    }

    private async void SettingsToggle_Toggled(object sender, RoutedEventArgs e)
    {
        var generalViewModel = GeneralViewModel;
        if (Host is not null && generalViewModel is not null)
        {
            await RunGeneralGuardedAsync(
                "Failed to persist settings toggle state",
                generalViewModel.Texts.ErrorSaveSettingsFailedTitle,
                async () =>
                {
                    var persisted = await Host.PersistSettingsAsync(refreshTemplateLibrary: false);
                    if (persisted
                        && ReferenceEquals(sender, PreferSystemEncodersToggle)
                        && DependenciesViewModel is not null)
                    {
                        await DependenciesViewModel.RefreshSetupGuideAsync();
                    }
                });
        }
    }

    private void SetupGuideCardExpander_CollapsedCompleted(object sender, RoutedEventArgs args)
    {
        if (sender is not FrameworkElement expander)
        {
            return;
        }

        DispatcherQueue.TryEnqueue(() =>
        {
            if (SettingsScrollViewer.Content is not FrameworkElement scrollContent)
            {
                return;
            }

            var transform = expander.TransformToVisual(scrollContent);
            var expanderTop = transform.TransformPoint(new Point(0, 0)).Y;
            var targetOffset = Math.Max(0, expanderTop - UiTokens.SpacingS);
            if (SettingsScrollViewer.VerticalOffset <= targetOffset)
            {
                return;
            }

            SettingsScrollViewer.ChangeView(null, targetOffset, null, true);
        });
    }

    private async Task RunGeneralGuardedAsync(string diagnosticAction, string errorTitle, Func<Task> action)
    {
        await UiActionGuard.RunAsync(
            this,
            nameof(SettingsView),
            diagnosticAction,
            errorTitle,
            GeneralViewModel?.Texts.OkButton ?? "OK",
            action);
    }

    private async Task ShowGeneralMessageAsync(string title, string message)
    {
        if (GeneralViewModel is null)
        {
            return;
        }

        await WindowInteractionHelper.ShowMessageAsync(
            XamlRoot,
            ActualTheme,
            GeneralViewModel.Texts.OkButton,
            title,
            message);
    }
}
