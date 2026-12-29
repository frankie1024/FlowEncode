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
        Loaded += (_, _) => ApplyVerticalFillLayout();
        SettingsScrollViewer.SizeChanged += (_, _) => ApplyVerticalFillLayout();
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
        ConfigureAutoRows(SettingsControlsGrid, compactLayout ? 2 : 1);
        // The host applies layout before this view is measured on first navigation.
        var stackDependencyHeader = compactLayout || availableWidth < 860;
        ConfigureAutoRows(SettingsDependencyHeaderGrid, stackDependencyHeader ? 2 : 1);
        SettingsDependencyHeaderGrid.ColumnSpacing = stackDependencyHeader ? 0 : UiTokens.SpacingL;
        SettingsDependencyHeaderGrid.RowSpacing = stackDependencyHeader ? UiTokens.SpacingM : 0;
        Grid.SetColumnSpan(SettingsDependencyTitleGrid, stackDependencyHeader ? 2 : 1);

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

        Grid.SetColumn(SettingsTogglePanel, compactLayout ? 0 : 1);
        Grid.SetRow(SettingsTogglePanel, compactLayout ? 1 : 0);
        Grid.SetRow(SettingsDependencyActions, stackDependencyHeader ? 1 : 0);
        Grid.SetColumn(SettingsDependencyActions, stackDependencyHeader ? 0 : 1);
        Grid.SetColumnSpan(SettingsDependencyActions, stackDependencyHeader ? 2 : 1);
        SettingsDependencyActions.HorizontalAlignment = stackDependencyHeader ? HorizontalAlignment.Left : HorizontalAlignment.Right;
        SettingsDependencyActions.Orientation = availableWidth < 460 ? Orientation.Vertical : Orientation.Horizontal;
        ScheduleVerticalFillRefresh();
    }

    private void SetupGuideCardExpander_Loaded(object sender, RoutedEventArgs e)
    {
        if (SettingsScrollViewer.ActualHeight > 0)
        {
            ApplyVerticalFillLayout();
        }
        else
        {
            ScheduleVerticalFillRefresh();
        }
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
        if (viewportHeight <= 0 || SettingsOverviewCard.ActualHeight <= 0)
        {
            return;
        }

        var expanders = CollectSetupGuideExpanders();
        if (expanders.Count == 0)
        {
            SettingsDependencyCard.MinHeight = 0;
            return;
        }

        // Measure the fixed content independently of the spacing applied on the last pass.
        // Side-by-side panels share three gaps. Stacked panels each need their own set.
        var formGaps = SettingsControlsGrid.RowDefinitions.Count * (SettingsGeneralRows.RowDefinitions.Count - 1);
        var fixedOverview = SettingsOverviewCard.ActualHeight - formGaps * SettingsGeneralRows.RowSpacing;
        var available = viewportHeight - ContentStack.Padding.Top - ContentStack.Padding.Bottom
            - ContentStack.Spacing - fixedOverview;
        var fixedDependencies = SettingsDependencyCard.Padding.Top + SettingsDependencyCard.Padding.Bottom
            + SettingsDependencyCard.BorderThickness.Top + SettingsDependencyCard.BorderThickness.Bottom
            + SettingsDependencyHeaderGrid.ActualHeight + SettingsDependencyCardStack.Spacing;
        if (SettingsPathStatusText.Visibility == Visibility.Visible)
            fixedDependencies += SettingsPathStatusText.ActualHeight + SettingsDependencyCardStack.Spacing;

        // Only the collapsed headers count towards the single-page layout. Expanded content can scroll.
        foreach (var expander in expanders)
        {
            var labelHeight = (expander.HeaderContent as FrameworkElement)?.ActualHeight ?? 0;
            fixedDependencies += Math.Max(32, labelHeight) + 2; // Chevron and border.
        }

        var (formGap, rowGap, headerPadY) = CalculateSpacing(available - fixedDependencies, formGaps, expanders.Count);
        SettingsGeneralRows.RowSpacing = formGap;
        SettingsBehaviorRows.RowSpacing = formGap;
        // Each row gap can round up by half a pixel before the next measure pass.
        SettingsDependencyCard.MinHeight = Math.Max(0, Math.Floor(available - (formGap + 0.5) * formGaps));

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

    private static (double FormGap, double RowGap, double HeaderPadding) CalculateSpacing(
        double space, int formGaps, int groups)
    {
        const double minGap = 4, minPadding = 2;
        const double preferredFormGap = 10, preferredRowGap = 8, preferredPadding = 10;
        var rowGaps = groups - 1;
        // Keep room for rounding the header borders and padding at fractional display scales.
        var minimum = (formGaps + rowGaps) * minGap + groups * (2 * minPadding + 2);
        var extra = Math.Max(0, space - minimum);

        // Compress both sets of gaps together on short windows, keeping the two forms aligned.
        var preferredExtra = (preferredFormGap - minGap) * formGaps
            + (preferredRowGap - minGap) * rowGaps + (preferredPadding - minPadding) * 2 * groups;
        var scale = preferredExtra > 0 ? Math.Min(1, extra / preferredExtra) : 0;
        var formGap = minGap + Math.Floor((preferredFormGap - minGap) * scale);
        var rowGap = minGap + Math.Floor((preferredRowGap - minGap) * scale);
        var remaining = extra - (formGap - minGap) * formGaps - (rowGap - minGap) * rowGaps;
        var padding = Math.Min(18, minPadding + Math.Floor(remaining / (2 * groups)));
        return (formGap, rowGap, padding);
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
            generalViewModel.Texts.ErrorUpdateCheckFailedTitle,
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
            generalViewModel.Texts.ErrorOperationFailedTitle,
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
                DependenciesViewModel.Texts.ErrorRefreshFailedTitle,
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
                DependenciesViewModel.Texts.ErrorUpdateCheckFailedTitle,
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
        var path = (sender as FrameworkElement)?.Tag as string;
        if (string.IsNullOrWhiteSpace(path))
        {
            path = GeneralViewModel?.WorkspaceRootPath;
        }

        if (!string.IsNullOrWhiteSpace(path))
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
                generalViewModel.Texts.SelectWorkspaceDirectoryDialogTitle,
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

    private async void EditOutputNamingButton_Click(object sender, RoutedEventArgs e)
    {
        var generalViewModel = GeneralViewModel;
        if (generalViewModel is null)
        {
            return;
        }

        await RunGeneralGuardedAsync(
            "Failed to edit output naming template",
            generalViewModel.Texts.ErrorSaveSettingsFailedTitle,
            async () =>
            {
                var updated = await NamingAndPreflightDialogs.ShowOutputNamingDialogAsync(
                    XamlRoot,
                    ActualTheme,
                    generalViewModel.Texts,
                    generalViewModel.OutputNamingTemplateText,
                    nameof(SettingsView));
                if (updated is not null)
                {
                    generalViewModel.ApplyOutputNamingTemplateAndSave(updated);
                }
            });
    }

    private async void EditPreflightRulesButton_Click(object sender, RoutedEventArgs e)
    {
        var generalViewModel = GeneralViewModel;
        if (generalViewModel is null)
        {
            return;
        }

        await RunGeneralGuardedAsync(
            "Failed to edit encode preflight rules",
            generalViewModel.Texts.ErrorSaveSettingsFailedTitle,
            async () =>
            {
                var updated = await NamingAndPreflightDialogs.ShowPreflightRulesDialogAsync(
                    XamlRoot,
                    ActualTheme,
                    generalViewModel.Texts,
                    generalViewModel.CurrentEncodePreflightOptions,
                    nameof(SettingsView));
                if (updated is not null)
                {
                    generalViewModel.ApplyEncodePreflightOptionsAndSave(updated);
                }
            });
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
            GeneralViewModel?.Texts.OkButton ?? AppText.Fallback.OkButton,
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
