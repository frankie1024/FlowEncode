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
        var rows = new StackPanel { Spacing = 8 };
        var scroll = new ScrollViewer
        {
            MaxHeight = 280,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollMode = ScrollMode.Disabled,
            Content = rows
        };
        var panel = new StackPanel { Spacing = 12 };
        panel.Children.Add(search);
        panel.Children.Add(scroll);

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
                var row = new Grid { ColumnSpacing = 16 };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.Children.Add(new TextBlock { Text = packageLabel, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true });
                var state = new TextBlock { Text = texts.JetpackPackageState(package) };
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
        if (item.IsManualSelectVisible)
        {
            var pinItem = new MenuFlyoutItem
            {
                Text = texts.PinExternalToolButton,
                IsEnabled = item.ManualSelectEnabled,
                Icon = new SymbolIcon(Symbol.OpenFile)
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
                Icon = new SymbolIcon(Symbol.UnPin)
            };
            unpinItem.Click += async (_, _) => await ClearManualPinnedSetupDependencyAsync(viewModel, owner, item.Kind, diagnosticSource);
            menu.Items.Add(unpinItem);
        }
        var hasBaseline = ToolchainBaseline.HasBaseline(item.Kind);
        if (hasBaseline || item.IsUpdateAction)
        {
            var updateItem = new MenuFlyoutItem
            {
                Text = hasBaseline ? item.AdvancedUpdateText : item.PrimaryActionText,
                IsEnabled = hasBaseline ? item.AdvancedUpdateEnabled : item.PrimaryActionEnabled,
                Icon = new SymbolIcon(Symbol.Refresh)
            };
            updateItem.Click += async (_, _) => await InstallSetupDependencyAsync(viewModel, owner, item.Kind, diagnosticSource, updateBeyondBaseline: hasBaseline);
            menu.Items.Add(updateItem);
        }
        if (!string.IsNullOrWhiteSpace(item.ReleaseUrl))
        {
            if (menu.Items.Count > 0) menu.Items.Add(new MenuFlyoutSeparator());
            var guideItem = new MenuFlyoutItem
            {
                Text = texts.ToolGuidePageButton,
                Icon = new SymbolIcon(Symbol.Link)
            };
            guideItem.Click += (_, _) => OpenUrl(item.ReleaseUrl);
            menu.Items.Add(guideItem);
        }
        if (menu.Items.Count > 0) menu.ShowAt(button);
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
        string diagnosticSource,
        bool updateBeyondBaseline = false)
    {
        try
        {
            if (updateBeyondBaseline)
            {
                var confirmed = await ShowConfirmationAsync(viewModel, owner,
                    viewModel.Texts.Pick("不建议更新工具", "Tool updates are not recommended"),
                    viewModel.Texts.Pick(
                        $"当前推荐版本：{ToolchainBaseline.VersionFor(kind)}。更新到其他正式版本也可能引起参数、插件或脚本不兼容，建议保留当前环境。Python 更新只会并排安装，不会自动迁移已有环境。仍要继续更新吗？",
                        $"Recommended version: {ToolchainBaseline.VersionFor(kind)}. Other stable releases can still break parameters, plugins, or scripts. Keep the current environment unless you need a specific fix. Python installs side by side without migrating existing environments. Continue?"),
                    viewModel.Texts.Pick("仍然更新", "Update anyway"),
                    viewModel.Texts.Pick("保留当前环境", "Keep current environment"), ContentDialogButton.Close);
                if (!confirmed) return;
            }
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

                error = await viewModel.InstallSetupDependencyAsync(kind, updateBeyondBaseline);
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
            Title = texts.Pick($"导入 {name}", $"Import {name}"),
            Content = isVshipPlugin
                ? texts.Pick(
                    "NVIDIA 版带有配套 DLL，请选择解压后的完整文件夹；Vulkan 单文件版可直接选择 libvship_VULKAN.dll。",
                    "For the NVIDIA build with companion DLLs, select the full extracted folder. For the standalone Vulkan build, select libvship_VULKAN.dll.")
                : texts.Pick(
                    "工具带有 DLL 或其他配套文件时，请选择完整的解压目录。独立版工具可直接选择 EXE。",
                    "For tools with DLLs or other required files, select the full extracted folder. For standalone tools, select the EXE."),
            PrimaryButtonText = texts.Pick("选择文件夹", "Select folder"),
            SecondaryButtonText = isVshipPlugin ? texts.Pick("选择 DLL", "Select DLL") : texts.Pick("选择 EXE", "Select EXE"),
            CloseButtonText = texts.CancelButton,
            DefaultButton = ContentDialogButton.Primary
        };
        var result = await WindowInteractionHelper.ShowContentDialogAsync(dialog, diagnosticSource);
        return result switch
        {
            ContentDialogResult.Primary => WindowInteractionHelper.PickFolderPath(
                WindowInteractionHelper.GetMainWindowHandle(),
                texts.Pick($"选择解压后的 {name} 文件夹", $"Select the extracted {name} folder"),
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
            return WindowInteractionHelper.PickOpenFilePath(
                WindowInteractionHelper.GetMainWindowHandle(),
                viewModel.GetSetupDependencyDisplayName(kind),
                viewModel.GetSetupDependencyCurrentPath(kind),
                false,
                new NativeFileDialogHelper.FileDialogFilter("DLL (*.dll)", "*.dll"));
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
            return WindowInteractionHelper.PickOpenFilePath(
                WindowInteractionHelper.GetMainWindowHandle(),
                viewModel.GetSetupDependencyDisplayName(kind),
                viewModel.GetSetupDependencyCurrentPath(kind),
                false,
                new NativeFileDialogHelper.FileDialogFilter(viewModel.Texts.AllFilesTypeDescription, "*.exe"));
        }
        catch (Exception ex)
        {
            TryWriteDiagnostic(nameof(SetupDependencyInteractionHelper), $"Failed to pick executable file. {ex.GetType().Name}: {ex.Message}");
            return null;
        }
    }
}
