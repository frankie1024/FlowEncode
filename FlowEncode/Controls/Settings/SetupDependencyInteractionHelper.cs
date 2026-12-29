using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using FlowEncode.Application;
using FlowEncode.Controls.Shared;
using FlowEncode.Domain;
using FlowEncode.Infrastructure;
using FlowEncode.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace FlowEncode.Controls.Settings;

internal static class SetupDependencyInteractionHelper
{
    public static Task ShowJetpackPackagesAsync(
        FrameworkElement owner,
        AppText texts,
        SetupGuideDependencyItemViewModel item,
        string diagnosticSource)
    {
        var search = new TextBox { PlaceholderText = texts.JetpackPackagesSearch };
        AutomationProperties.SetName(search, texts.JetpackPackagesSearch);
        var rows = new StackPanel { Spacing = UiTokens.SpacingS };
        var scroll = new ScrollViewer
        {
            MaxHeight = 280,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollMode = ScrollMode.Disabled,
            Content = rows
        };
        var panel = new StackPanel { Spacing = UiTokens.SpacingM, MinWidth = 360 };
        panel.Children.Add(search);
        panel.Children.Add(scroll);

        var readyBrush = UiTokens.GetThemeBrush(owner, "AppSuccessBrush");
        var missingBrush = UiTokens.GetThemeBrush(owner, "AppWarningBrush");

        void FilterRows()
        {
            var query = search.Text.Trim();
            rows.Children.Clear();
            foreach (var package in item.PythonPackages)
            {
                if (!package.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
                    && !package.InstalledVersion.Contains(query, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var packageLabel = string.IsNullOrWhiteSpace(package.InstalledVersion)
                    ? package.Name
                    : $"{package.Name}  {package.InstalledVersion}";
                var row = new Grid { ColumnSpacing = UiTokens.SpacingL };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.Children.Add(new TextBlock { Text = packageLabel, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true });
                var state = new TextBlock
                {
                    Text = texts.JetpackPackageState(package),
                    Foreground = package.IsReady ? readyBrush : missingBrush
                };
                Grid.SetColumn(state, 1);
                row.Children.Add(state);
                rows.Children.Add(row);
            }

            if (rows.Children.Count == 0)
                rows.Children.Add(new TextBlock { Text = texts.JetpackPackagesNoMatches, TextWrapping = TextWrapping.Wrap });

            scroll.ChangeView(null, 0, null, true);
        }

        FilterRows();
        search.TextChanged += (_, _) => FilterRows();
        return WindowInteractionHelper.ShowContentDialogAsync(new ContentDialog
        {
            XamlRoot = owner.XamlRoot,
            RequestedTheme = owner.ActualTheme,
            Title = texts.JetpackPackagesTitle,
            Content = panel,
            CloseButtonText = texts.OkButton
        }, diagnosticSource);
    }

    public static void ShowMoreDependencyActions(
        ISetupDependencyModuleViewModel viewModel,
        FrameworkElement owner,
        FrameworkElement button,
        SetupGuideDependencyItemViewModel item,
        string diagnosticSource)
    {
        var texts = viewModel.Texts;
        var menu = new MenuFlyout();
        if (item.SupportsUpdateCheck)
        {
            var checkItem = new MenuFlyoutItem
            {
                Text = texts.CheckUpdatesButton,
                IsEnabled = item.CheckUpdateActionEnabled,
                Icon = new FontIcon { Glyph = "\uE72C" }
            };
            checkItem.Click += async (_, _) => await CheckSingleDependencyUpdateAsync(viewModel, owner, item.Kind, diagnosticSource);
            menu.Items.Add(checkItem);
        }
        if (viewModel.RequiresSetupDependencyManualImport(item.Kind)
            && item.State == ReadinessState.Ready
            && (!item.IsPrimaryActionVisible || item.IsPrimaryActionManualReleaseLink))
        {
            var reimportItem = new MenuFlyoutItem
            {
                Text = texts.Pick("重新导入", "Re-import"),
                IsEnabled = !item.IsBusy && !item.IsCheckingUpdate,
                Icon = new FontIcon { Glyph = "\uE8B5" }
            };
            reimportItem.Click += async (_, _) => await InstallSetupDependencyAsync(viewModel, owner, item.Kind, diagnosticSource);
            menu.Items.Add(reimportItem);
        }
        if (item.IsManualSelectVisible)
        {
            var pinItem = new MenuFlyoutItem
            {
                Text = texts.PinExternalToolButton,
                IsEnabled = item.ManualSelectEnabled,
                Icon = new FontIcon { Glyph = "\uE8E5" }
            };
            pinItem.Click += async (_, _) => await ManualSelectSetupDependencyAsync(viewModel, owner, item.Kind, diagnosticSource);
            menu.Items.Add(pinItem);
        }
        if (item.IsManualPinned)
        {
            var unpinItem = new MenuFlyoutItem
            {
                Text = texts.ClearManualPinButton,
                IsEnabled = item.ClearManualPinEnabled,
                Icon = new FontIcon { Glyph = "\uE77A" }
            };
            unpinItem.Click += async (_, _) => await ClearManualPinnedSetupDependencyAsync(viewModel, owner, item.Kind, diagnosticSource);
            menu.Items.Add(unpinItem);
        }
        if (!string.IsNullOrWhiteSpace(item.ReleaseUrl))
        {
            if (menu.Items.Count > 0) menu.Items.Add(new MenuFlyoutSeparator());
            var guideItem = new MenuFlyoutItem
            {
                Text = texts.ToolGuidePageButton,
                Icon = new FontIcon { Glyph = "\uE71B" }
            };
            guideItem.Click += (_, _) => OpenUrl(item.ReleaseUrl);
            menu.Items.Add(guideItem);
        }
        if (item.IsUninstallVisible)
        {
            if (menu.Items.Count > 0) menu.Items.Add(new MenuFlyoutSeparator());
            var uninstallItem = new MenuFlyoutItem
            {
                Text = texts.UninstallButton,
                IsEnabled = item.UninstallActionEnabled,
                Icon = new FontIcon { Glyph = "\uE74D" }
            };
            ToolTipService.SetToolTip(uninstallItem, item.UninstallToolTip);
            uninstallItem.Click += async (_, _) => await UninstallSetupDependencyAsync(viewModel, owner, item.Kind, diagnosticSource);
            menu.Items.Add(uninstallItem);
        }
        if (menu.Items.Count > 0) menu.ShowAt(button);
    }

    public static async Task CheckSingleDependencyUpdateAsync(
        ISetupDependencyModuleViewModel viewModel,
        FrameworkElement owner,
        SetupDependencyKind kind,
        string diagnosticSource)
    {
        await RunGuardedAsync(
            viewModel,
            owner,
            diagnosticSource,
            $"Check update for setup dependency '{kind}'",
            viewModel.Texts.ErrorUpdateCheckFailedTitle,
            () => viewModel.CheckSingleDependencyUpdateAsync(kind));
    }

    public static async Task RunGuardedAsync(
        ISetupDependencyModuleViewModel viewModel,
        FrameworkElement owner,
        string diagnosticSource,
        string diagnosticAction,
        string errorTitle,
        Func<Task> action)
    {
        await UiActionGuard.RunAsync(
            owner,
            diagnosticSource,
            diagnosticAction,
            errorTitle,
            viewModel.Texts.OkButton,
            action);
    }

    public static async Task InstallSetupDependencyAsync(
        ISetupDependencyModuleViewModel viewModel,
        FrameworkElement owner,
        SetupDependencyKind kind,
        string diagnosticSource)
    {
        try
        {
            string? error;
            if (viewModel.RequiresSetupDependencyManualImport(kind))
            {
                var sourcePath = await PickManualImportPathAsync(viewModel, owner, kind, diagnosticSource);
                if (string.IsNullOrWhiteSpace(sourcePath))
                {
                    return;
                }

                error = await viewModel.ImportSetupDependencyAsync(kind, sourcePath);
            }
            else
            {
                if (kind != SetupDependencyKind.Python312 && viewModel.HasManualPinnedSetupDependency(kind))
                {
                    var dependencyLabel = viewModel.GetSetupDependencyDisplayName(kind);
                    var confirmed = await ShowConfirmationAsync(
                        viewModel,
                        owner,
                        viewModel.Texts.ManualToolUpdateOverrideTitle,
                        viewModel.Texts.ManualToolUpdateOverrideMessage(dependencyLabel),
                        viewModel.Texts.UpdateButton,
                        viewModel.Texts.CancelButton,
                        ContentDialogButton.Close);
                    if (!confirmed)
                    {
                        return;
                    }

                    error = await viewModel.ClearManualPinnedSetupDependencyAsync(kind, refreshAfterClear: false);
                    if (!string.IsNullOrWhiteSpace(error))
                    {
                        await ShowMessageAsync(viewModel, owner, viewModel.Texts.ErrorInstallFailedTitle, error);
                        return;
                    }
                }

                error = await viewModel.InstallSetupDependencyAsync(kind);
            }

            if (!string.IsNullOrWhiteSpace(error))
            {
                await ShowMessageAsync(viewModel, owner, viewModel.Texts.ErrorInstallFailedTitle, error);
            }
        }
        catch (Exception ex)
        {
            TryWriteDiagnostic(diagnosticSource, $"Failed to install setup dependency '{kind}'. {ex.GetType().Name}: {ex.Message}");
            await ShowMessageAsync(viewModel, owner, viewModel.Texts.ErrorInstallFailedTitle, ex.Message);
        }
    }

    public static async Task ManualSelectSetupDependencyAsync(
        ISetupDependencyModuleViewModel viewModel,
        FrameworkElement owner,
        SetupDependencyKind kind,
        string diagnosticSource)
    {
        try
        {
            var filePath = PickExecutableFilePath(viewModel, kind);
            if (string.IsNullOrWhiteSpace(filePath))
            {
                return;
            }

            var error = await viewModel.PinSetupDependencyBinaryAsync(kind, filePath);
            if (!string.IsNullOrWhiteSpace(error))
            {
                await ShowMessageAsync(viewModel, owner, viewModel.Texts.ErrorSaveSettingsFailedTitle, error);
            }
        }
        catch (Exception ex)
        {
            TryWriteDiagnostic(diagnosticSource, $"Failed to manually pin setup dependency '{kind}'. {ex.GetType().Name}: {ex.Message}");
            await ShowMessageAsync(viewModel, owner, viewModel.Texts.ErrorSaveSettingsFailedTitle, ex.Message);
        }
    }

    public static async Task ClearManualPinnedSetupDependencyAsync(
        ISetupDependencyModuleViewModel viewModel,
        FrameworkElement owner,
        SetupDependencyKind kind,
        string diagnosticSource = nameof(SetupDependencyInteractionHelper))
    {
        await RunGuardedAsync(
            viewModel,
            owner,
            diagnosticSource,
            $"Failed to clear manually pinned setup dependency '{kind}'",
            viewModel.Texts.ErrorSaveSettingsFailedTitle,
            async () =>
            {
                var error = await viewModel.ClearManualPinnedSetupDependencyAsync(kind);
                if (!string.IsNullOrWhiteSpace(error))
                {
                    await ShowMessageAsync(viewModel, owner, viewModel.Texts.ErrorSaveSettingsFailedTitle, error);
                }
            });
    }

    public static async Task UninstallSetupDependencyAsync(
        ISetupDependencyModuleViewModel viewModel,
        FrameworkElement owner,
        SetupDependencyKind kind,
        string diagnosticSource = nameof(SetupDependencyInteractionHelper))
    {
        await RunGuardedAsync(
            viewModel,
            owner,
            diagnosticSource,
            $"Failed to uninstall setup dependency '{kind}'",
            viewModel.Texts.ErrorUninstallFailedTitle,
            async () =>
            {
                var error = await viewModel.UninstallSetupDependencyAsync(kind);
                if (!string.IsNullOrWhiteSpace(error))
                {
                    await ShowMessageAsync(viewModel, owner, viewModel.Texts.ErrorUninstallFailedTitle, error);
                }
            });
    }

    public static Task<bool> ShowConfirmationAsync(
        ISetupDependencyModuleViewModel viewModel,
        FrameworkElement owner,
        string title,
        string message,
        string primaryButtonText,
        string closeButtonText,
        ContentDialogButton defaultButton = ContentDialogButton.Primary)
    {
        return WindowInteractionHelper.ShowConfirmationAsync(
            owner.XamlRoot,
            owner.ActualTheme,
            title,
            message,
            primaryButtonText,
            closeButtonText,
            defaultButton);
    }

    public static Task ShowMessageAsync(
        ISetupDependencyModuleViewModel viewModel,
        FrameworkElement owner,
        string title,
        string message)
    {
        return WindowInteractionHelper.ShowMessageAsync(
            owner.XamlRoot,
            owner.ActualTheme,
            viewModel.Texts.OkButton,
            title,
            message);
    }

    public static void OpenPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        try
        {
            Directory.CreateDirectory(path);
            var explorerPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
            // End the quoted directory in "." so drive roots and paths with commas open reliably.
            var startInfo = new ProcessStartInfo(explorerPath)
            {
                UseShellExecute = true,
                Arguments = $"\"{Path.Combine(path, ".")}\""
            };
            using var process = Process.Start(startInfo);
            if (process is null)
            {
                TryWriteDiagnostic(nameof(SetupDependencyInteractionHelper), $"Explorer process did not start for path '{path}'.");
            }
        }
        catch (Exception ex)
        {
            TryWriteDiagnostic(nameof(SetupDependencyInteractionHelper), $"Failed to open path '{path}'. {ex.GetType().Name}: {ex.Message}");
        }
    }

    public static void OpenUrl(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return;
        }

        try
        {
            using var process = Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            if (process is null)
            {
                TryWriteDiagnostic(nameof(SetupDependencyInteractionHelper), $"URL process did not start for '{url}'.");
            }
        }
        catch (Exception ex)
        {
            TryWriteDiagnostic(nameof(SetupDependencyInteractionHelper), $"Failed to open URL '{url}'. {ex.GetType().Name}: {ex.Message}");
        }
    }

    public static void TryWriteDiagnostic(string source, string message)
    {
        try
        {
            App.GetService<IAppDiagnostics>().Write(source, message);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Failed to write setup dependency diagnostic. {ex}");
        }
    }

    private static async Task<string?> PickManualImportPathAsync(
        ISetupDependencyModuleViewModel viewModel,
        FrameworkElement owner,
        SetupDependencyKind kind,
        string diagnosticSource)
    {
        var texts = viewModel.Texts;
        var name = viewModel.GetSetupDependencyDisplayName(kind);
        var isVshipPlugin = kind == SetupDependencyKind.VshipPlugin;
        var dialog = new ContentDialog
        {
            XamlRoot = owner.XamlRoot,
            RequestedTheme = owner.ActualTheme,
            Title = texts.ImportDependencyDialogTitle(name),
            Content = isVshipPlugin
                ? texts.ImportVshipDialogMessage
                : texts.ImportToolDialogMessage,
            PrimaryButtonText = texts.ChooseFolderButton,
            SecondaryButtonText = isVshipPlugin ? texts.SelectDllButton : texts.SelectExeButton,
            CloseButtonText = texts.CancelButton,
            DefaultButton = ContentDialogButton.Primary
        };
        var result = await WindowInteractionHelper.ShowContentDialogAsync(dialog, diagnosticSource);
        return result switch
        {
            ContentDialogResult.Primary => WindowInteractionHelper.PickFolderPath(
                WindowInteractionHelper.GetMainWindowHandle(),
                texts.SelectDependencyFolderDialogTitle(name),
                viewModel.GetSetupDependencyCurrentPath(kind),
                useSharedRecentDirectory: false),
            ContentDialogResult.Secondary => isVshipPlugin
                ? PickPluginDllFilePath(viewModel, kind)
                : PickExecutableFilePath(viewModel, kind),
            _ => null
        };
    }

    private static string? PickPluginDllFilePath(ISetupDependencyModuleViewModel viewModel, SetupDependencyKind kind)
    {
        try
        {
            var name = viewModel.GetSetupDependencyDisplayName(kind);
            return WindowInteractionHelper.PickOpenFilePath(
                WindowInteractionHelper.GetMainWindowHandle(),
                viewModel.Texts.SelectDependencyDllDialogTitle(name),
                viewModel.GetSetupDependencyCurrentPath(kind),
                false,
                new NativeFileDialogHelper.FileDialogFilter(viewModel.Texts.DllFilesTypeDescription, "*.dll"),
                new NativeFileDialogHelper.FileDialogFilter(viewModel.Texts.AllFilesTypeDescription, "*.*"));
        }
        catch (Exception ex)
        {
            TryWriteDiagnostic(nameof(SetupDependencyInteractionHelper), $"Failed to pick plugin DLL file. {ex.GetType().Name}: {ex.Message}");
            return null;
        }
    }

    private static string? PickExecutableFilePath(ISetupDependencyModuleViewModel viewModel, SetupDependencyKind kind)
    {
        try
        {
            var name = viewModel.GetSetupDependencyDisplayName(kind);
            return WindowInteractionHelper.PickOpenFilePath(
                WindowInteractionHelper.GetMainWindowHandle(),
                viewModel.Texts.SelectDependencyExecutableDialogTitle(name),
                viewModel.GetSetupDependencyCurrentPath(kind),
                false,
                new NativeFileDialogHelper.FileDialogFilter(viewModel.Texts.ExecutableFilesTypeDescription, "*.exe"),
                new NativeFileDialogHelper.FileDialogFilter(viewModel.Texts.AllFilesTypeDescription, "*.*"));
        }
        catch (Exception ex)
        {
            TryWriteDiagnostic(nameof(SetupDependencyInteractionHelper), $"Failed to pick executable file. {ex.GetType().Name}: {ex.Message}");
            return null;
        }
    }
}
