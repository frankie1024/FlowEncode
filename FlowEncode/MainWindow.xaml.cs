using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using FlowEncode.Application;
using FlowEncode.Controls.AutoCompression;
using FlowEncode.Controls.AudioProcessing;
using FlowEncode.Controls.BluRayDemux;
using FlowEncode.Controls.Dashboard;
using FlowEncode.Controls.Overview;
using FlowEncode.Controls.Shared;
using FlowEncode.Controls.Settings;
using FlowEncode.Controls.Templates;
using FlowEncode.Domain;
using FlowEncode.Infrastructure;
using FlowEncode.ViewModels;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;
using Windows.UI.ViewManagement;
using WinRT.Interop;

namespace FlowEncode;

public sealed partial class MainWindow : Window, ISettingsViewHost, IShellNavigationHost, IDashboardViewHost, IOverviewViewHost
{
    private const int WindowMessageSetIcon = 0x0080;
    private const int WindowIconSmall = 0;
    private const int WindowIconLarge = 1;
    private const int WindowClassLongIcon = -14;
    private const int WindowClassLongSmallIcon = -34;
    private const int SystemColorGrayText = 17;
    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaUseImmersiveDarkModeLegacy = 19;
    private const double StackedWorkspaceWidth = 960;
    private const double CompactFormsWidth = 700;
    private const string LaunchVsScopeNavigationTag = "launch-vsscope";
    private readonly AppLaunchActivation _launchActivation;
    private readonly LocalAppSettingsService _localAppSettingsService;
    private readonly IVsScopeBridgeService _vsScopeBridgeService;
    private readonly IAppDiagnostics _diagnostics;
    private readonly SemaphoreSlim _externalVapourSynthOpenLock = new(1, 1);
    private readonly TaskCompletionSource<bool> _windowReadyCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly object _shellNavigationSync = new();
    private readonly Dictionary<string, MainWindowShellSectionDefinition> _shellSectionDefinitions;
    private readonly MainWindowShellSectionController _shellSections;
    private readonly UISettings _uiSettings = new();
    private DataPackageView? _activeDragDataView;
    private DragDropPayloadType? _activeDragPayloadType;
    private string _activeShellSectionTag = MainShellSections.Dashboard;
    private bool _isWindowReady;
    private bool _hasCompletedInitialization;
    private bool _isPersistingSettings;
    private bool _isShellNavigationDrainActive;
    private bool _isCloseConfirmationInProgress;
    private bool _isShutdownConfirmed;
    private bool _closeCleanupCompleted;
    private bool _isDragDropOverlayHiding;
    private int _dragDropOverlayVisibilityVersion;
    private string? _pendingShellSectionTag;
    private Task _shellNavigationDrainTask = Task.CompletedTask;
    private IntPtr _windowLargeIconHandle;
    private IntPtr _windowSmallIconHandle;
    private const int ShowWindowRestore = 9;

    public MainWindowViewModel ViewModel { get; }

    private DashboardView? DashboardPanel => GetShellSectionControl<DashboardView>(MainShellSections.Dashboard);

    private OverviewView? OverviewPanel => GetShellSectionControl<OverviewView>(MainShellSections.Overview);

    private TemplatesView? TemplatesPanel => GetShellSectionControl<TemplatesView>(MainShellSections.Templates);

    private AutoCompressionView? AutoCompressionPanel => GetShellSectionControl<AutoCompressionView>(MainShellSections.AutoCompression);

    private AudioProcessingView? AudioProcessingPanel => GetShellSectionControl<AudioProcessingView>(MainShellSections.AudioProcessing);

    private BluRayDemuxView? BluRayDemuxPanel => GetShellSectionControl<BluRayDemuxView>(MainShellSections.BluRayDemux);

    private SettingsView? SettingsPanel => GetShellSectionControl<SettingsView>(MainShellSections.Settings);

    private SetupGuideOverlayView? _setupGuideOverlay;

    public MainWindow(
        MainWindowViewModel viewModel,
        AppLaunchActivation launchActivation,
        LocalAppSettingsService localAppSettingsService,
        IVsScopeBridgeService vsScopeBridgeService,
        IAppDiagnostics diagnostics)
    {
        ViewModel = viewModel;
        _launchActivation = launchActivation;
        _localAppSettingsService = localAppSettingsService;
        _vsScopeBridgeService = vsScopeBridgeService;
        _diagnostics = diagnostics;
        InitializeComponent();
        _shellSectionDefinitions = BuildShellSectionDefinitions();
        _shellSections = new MainWindowShellSectionController(ShellContentHost, CreateShellSectionControl, OnShellSectionLoaded);
        _vsScopeBridgeService.EncodeScriptReceived += OnVsScopeEncodeScriptReceivedAsync;
        ViewModel.SetupGuideModule.PropertyChanged += SetupGuideModule_PropertyChanged;
        ViewModel.DashboardModule.PropertyChanged += DashboardModule_PropertyChanged;
        ViewModel.Jobs.CollectionChanged += Jobs_CollectionChanged;
        ViewModel.PropertyChanged += ViewModel_SetupGuideHostPropertyChanged;
        if (ViewModel.SetupGuideModule.IsSetupGuideOpen)
        {
            EnsureSetupGuideOverlay();
        }
        UpdateSettingsNavigationItem();
        UpdateNavigationBadges();

        RootLayout.DataContext = ViewModel;
        RootLayout.ActualThemeChanged += RootLayout_ActualThemeChanged;
        RootLayout.SizeChanged += RootLayout_SizeChanged;
        ShellContentHost.SizeChanged += ShellContentHost_SizeChanged;

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        ApplyTheme(_localAppSettingsService.Load().Theme);
        ApplyEmbeddedAppIcon();
        InitializeShellSections();
        _uiSettings.ColorValuesChanged += UiSettings_ColorValuesChanged;

        AppWindow.Closing += AppWindow_Closing;

        Activated += MainWindow_Activated;

        if (_launchActivation.HasRequestedVapourSynthFile)
        {
            SelectNavigationItem(MainShellSections.Overview);
        }
    }

    private async void AppWindow_Closing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        var runningJobCount = ViewModel.Jobs.Count(job => job.State == EncodingJobState.Running);
        var isAutoCompressionRunning = ViewModel.IsAutoCompressionRunning;
        var isAudioProcessingRunning = ViewModel.IsAudioProcessingRunning;
        var isBluRayDemuxRunning = ViewModel.IsBluRayDemuxRunning;
        var hasRunningWork = ViewModel.HasRunningAppWork;

        if (_isShutdownConfirmed)
        {
            PrepareForClose();
            return;
        }

        args.Cancel = true;
        if (_isCloseConfirmationInProgress)
        {
            return;
        }

        _isCloseConfirmationInProgress = true;

        try
        {
            if (hasRunningWork)
            {
                var confirmed = await ShowConfirmationAsync(
                    ViewModel.Texts.CloseRunningJobsTitle,
                    ViewModel.Texts.CloseRunningWorkMessage(runningJobCount, isAutoCompressionRunning, isAudioProcessingRunning, isBluRayDemuxRunning),
                    ViewModel.Texts.CloseRunningJobsButton,
                    ViewModel.Texts.CancelButton,
                    ContentDialogButton.Close);

                if (!confirmed)
                {
                    return;
                }

                await ViewModel.CancelRunningJobsForShutdownAsync();
            }

            _isShutdownConfirmed = true;
            PrepareForClose();
            Close();
        }
        catch (Exception ex)
        {
            await ReportNonFatalWindowExceptionAsync("Failed to close main window", ViewModel.Texts.CloseRunningJobsTitle, ex);
        }
        finally
        {
            _isCloseConfirmationInProgress = false;
        }
    }

    private async void MainWindow_Activated(object sender, WindowActivatedEventArgs args)
    {
        Activated -= MainWindow_Activated;
        ApplyEmbeddedAppIcon();
        _isWindowReady = true;
        try
        {
            UpdateAdaptiveLayout(RootLayout.ActualWidth);
            await Task.Yield();
            await ViewModel.InitializeAsync();
            UpdateSettingsNavigationItem();
            await ShowRecoveredSettingsNoticeIfNeededAsync();
            await ShowRecoveredWorkspaceNoticeIfNeededAsync();
            ApplyTheme(ViewModel.SettingsModule.CurrentThemePreference);
            if (_launchActivation.HasRequestedVapourSynthFile
                && _launchActivation.RequestedVapourSynthFilePath is { } requestedScriptPath)
            {
                NavigateToEncodingPage(requestedScriptPath);
            }

            InitializeTemplateLibrarySelectionIfLoaded();
            _hasCompletedInitialization = true;
        }
        catch (Exception ex)
        {
            await ReportNonFatalWindowExceptionAsync("Failed to initialize main window", ViewModel.Texts.ErrorInitializationFailedTitle, ex);
        }
        finally
        {
            _windowReadyCompletionSource.TrySetResult(true);
        }

        ViewModel.StartStartupUpdateCheckIfEnabled();
    }

    private void InitializeShellSections()
    {
        EnsureShellSectionControl(_activeShellSectionTag);
        ShowShellSection(_activeShellSectionTag);
    }

    private T? GetShellSectionControl<T>(string tag) where T : UserControl
    {
        return _shellSections.GetControl<T>(tag);
    }

    private UserControl EnsureShellSectionControl(string tag)
    {
        var normalizedTag = MainShellSections.Normalize(tag);
        var control = _shellSections.EnsureControl(normalizedTag);
        var contentWidth = ResolveShellContentWidth(RootLayout.ActualWidth);
        ApplyAdaptiveLayoutToSection(
            normalizedTag,
            contentWidth,
            CreateShellContentPadding(contentWidth),
            contentWidth < StackedWorkspaceWidth,
            contentWidth < CompactFormsWidth);
        return control;
    }

    private UserControl CreateShellSectionControl(string tag)
    {
        var normalizedTag = MainShellSections.Normalize(tag);
        if (_shellSectionDefinitions.TryGetValue(normalizedTag, out var definition))
        {
            return definition.CreateControl();
        }

        throw new ArgumentOutOfRangeException(nameof(tag), tag, "Unknown shell section.");
    }

    private Dictionary<string, MainWindowShellSectionDefinition> BuildShellSectionDefinitions()
    {
        return new Dictionary<string, MainWindowShellSectionDefinition>(StringComparer.Ordinal)
        {
            [MainShellSections.Dashboard] = new(
                ShellSectionLifetime.Sticky,
                () => CreateSectionView<DashboardView>(ViewModel.DashboardModule, view => view.Host = this),
                static (control, width, contentPadding, _, _) => ((DashboardView)control).ApplyLayout(width, contentPadding)),
            [MainShellSections.BluRayDemux] = new(
                ShellSectionLifetime.Sticky,
                () => CreateSectionView<BluRayDemuxView>(ViewModel.BluRayDemuxModule),
                static (control, _, contentPadding, stackedWorkspace, compactForms) => ((BluRayDemuxView)control).ApplyLayout(stackedWorkspace, compactForms, contentPadding)),
            [MainShellSections.Overview] = new(
                ShellSectionLifetime.Sticky,
                () => CreateSectionView<OverviewView>(ViewModel.OverviewModule, view => view.Host = this),
                static (control, width, contentPadding, stackedWorkspace, compactForms) => ((OverviewView)control).ApplyLayout(stackedWorkspace, compactForms, width < OverviewRateValueStackedWidth, contentPadding)),
            [MainShellSections.Templates] = new(
                ShellSectionLifetime.Sticky,
                () => CreateSectionView<TemplatesView>(ViewModel.TemplatesModule),
                static (control, _, contentPadding, stackedWorkspace, compactForms) => ((TemplatesView)control).ApplyLayout(stackedWorkspace, compactForms, contentPadding),
                (_, window) => window.InitializeTemplateLibrarySelectionIfLoaded()),
            [MainShellSections.AudioProcessing] = new(
                ShellSectionLifetime.Sticky,
                () => CreateSectionView<AudioProcessingView>(ViewModel.AudioProcessingModule),
                static (control, width, contentPadding, stackedWorkspace, compactForms) => ((AudioProcessingView)control).ApplyLayout(width, stackedWorkspace, compactForms, contentPadding)),
            [MainShellSections.AutoCompression] = new(
                ShellSectionLifetime.Sticky,
                () => CreateSectionView<AutoCompressionView>(ViewModel.AutoCompressionModule),
                static (control, width, contentPadding, stackedWorkspace, compactForms) => ((AutoCompressionView)control).ApplyLayout(width, stackedWorkspace, compactForms, contentPadding)),
            [MainShellSections.Settings] = new(
                ShellSectionLifetime.Sticky,
                () =>
                {
                    if (ViewModel.SetupGuideModule.SetupGuideCards.Count == 0)
                    {
                        ViewModel.SetupGuideModule.TryRestoreCachedSnapshot();
                    }

                    return CreateSectionView<SettingsView>(ViewModel.SettingsModule, view => view.Host = this);
                },
                static (control, width, contentPadding, _, compactForms) => ((SettingsView)control).ApplyLayout(width, compactForms, contentPadding),
                null,
                static async (_, window) => await window.ViewModel.SetupGuideModule.EnsureCardsAsync())
        };
    }

    private const double OverviewRateValueStackedWidth = 1240;

    private TView CreateSectionView<TView>(object? dataContext = null, Action<TView>? configure = null)
        where TView : UserControl, new()
    {
        var view = new TView
        {
            RequestedTheme = RootLayout.RequestedTheme
        };
        if (dataContext is not null)
        {
            view.DataContext = dataContext;
        }

        configure?.Invoke(view);
        return view;
    }

    private void OnShellSectionLoaded(string tag)
    {
        var normalizedTag = MainShellSections.Normalize(tag);
        if (_shellSectionDefinitions.TryGetValue(normalizedTag, out var definition))
        {
            _diagnostics.TryRun(
                nameof(MainWindow),
                "Run shell section loaded callback",
                () => definition.OnLoaded?.Invoke(normalizedTag, this),
                AppDiagnosticSeverity.Error,
                DiagnosticContext(("section", normalizedTag)));
        }
    }

    private async Task<bool> WaitForShellSectionMaterializedAsync(string tag)
    {
        return await _shellSections.WaitForMaterializedAsync(tag);
    }

    private void ShowShellSection(string tag)
    {
        _activeShellSectionTag = MainShellSections.Normalize(tag);
        _shellSections.Show(_activeShellSectionTag);
    }

    private void ShowShellSection(string tag, MainWindowShellSectionTransitionKind transitionKind)
    {
        _activeShellSectionTag = MainShellSections.Normalize(tag);
        _shellSections.Show(_activeShellSectionTag, transitionKind);
    }

    private void InitializeTemplateLibrarySelectionIfLoaded()
    {
        if (TemplatesPanel is null)
        {
            return;
        }

        TemplatesPanel.InitializeSelectionIfLoaded();
    }

    private async void RootLayout_DragOver(object sender, DragEventArgs e)
    {
        var deferral = e.GetDeferral();
        try
        {
            var payloadType = await ClassifyDragPayloadAsync(e.DataView);
            var accepted = payloadType != DragDropPayloadType.Unsupported;
            e.AcceptedOperation = accepted
                ? DataPackageOperation.Copy
                : DataPackageOperation.None;
            UpdateDragDropOverlay(payloadType);
        }
        catch (Exception ex)
        {
            e.AcceptedOperation = DataPackageOperation.None;
            SetDragDropOverlayVisible(false);
            _diagnostics.WriteException(
                nameof(MainWindow),
                "Inspect drag-over payload",
                ex,
                AppDiagnosticSeverity.Warning);
        }
        finally
        {
            deferral.Complete();
        }
    }

    private async void RootLayout_Drop(object sender, DragEventArgs e)
    {
        try
        {
            ResetActiveDragState();

            if (!e.DataView.Contains(StandardDataFormats.StorageItems))
            {
                return;
            }

            var storageItems = await e.DataView.GetStorageItemsAsync();

            var droppedFiles = storageItems.OfType<StorageFile>().ToList();
            if (droppedFiles.Count == 2 && IsQuickCompareFilePair(droppedFiles[0].Path, droppedFiles[1].Path))
            {
                e.AcceptedOperation = DataPackageOperation.Copy;
                await CompareInVsScopeAsync([droppedFiles[0].Path, droppedFiles[1].Path]);
                return;
            }

            var firstFile = droppedFiles.FirstOrDefault();
            if (firstFile is not null)
            {
                e.AcceptedOperation = DataPackageOperation.Copy;
                if (string.Equals(_activeShellSectionTag, MainShellSections.BluRayDemux, StringComparison.Ordinal)
                    && ViewModel.SelectedBluRayDemuxBackend?.Value == BluRayDemuxBackend.Eac3To
                    && BluRayDemuxSourceSupport.IsMkvSourcePath(firstFile.Path))
                {
                    NavigateToBluRayDemuxPage(firstFile.Path);
                    return;
                }

                var payloadType = ClassifyDroppedFilePath(firstFile.Path);
                switch (payloadType)
                {
                    case DragDropPayloadType.Script:
                    case DragDropPayloadType.Video:
                        NavigateToEncodingPage(firstFile.Path);
                        break;
                    case DragDropPayloadType.Audio:
                        NavigateToAudioProcessingPage(firstFile.Path);
                        break;
                }
                return;
            }

            var firstFolder = storageItems.OfType<StorageFolder>().FirstOrDefault();
            if (firstFolder is not null
                && (AppLaunchActivation.IsBluRayFolder(firstFolder.Path)
                    || (string.Equals(_activeShellSectionTag, MainShellSections.BluRayDemux, StringComparison.Ordinal)
                        && ViewModel.SelectedBluRayDemuxBackend?.Value == BluRayDemuxBackend.Eac3To
                        && BluRayDemuxSourceSupport.FindMkvFilesInDirectory(firstFolder.Path).Count > 0)))
            {
                e.AcceptedOperation = DataPackageOperation.Copy;
                NavigateToBluRayDemuxPage(firstFolder.Path);
            }
        }
        catch (Exception ex)
        {
            await ReportNonFatalWindowExceptionAsync("Failed to handle dropped items", ViewModel.Texts.ErrorSelectionFailedTitle, ex);
        }
    }

    private void RootLayout_DragLeave(object sender, DragEventArgs e)
    {
        ResetActiveDragState();
    }

    private void RootLayout_ActualThemeChanged(FrameworkElement sender, object args)
    {
        ApplyWindowImmersiveDarkMode(sender.ActualTheme);
        ApplyTitleBarColors(sender.ActualTheme);
        UpdateNavigationBadges();
    }

    public async Task LaunchVsScopeAsync()
    {
        try
        {
            var theme = ViewModel.SettingsModule.CurrentThemePreference;
            var result = await _vsScopeBridgeService.LaunchOrFocusAsync(theme);
            await HandleVsScopeLaunchResultAsync(
                result,
                locatedPath => _vsScopeBridgeService.LaunchOrFocusAsync(theme, locatedPath));
        }
        catch (Exception ex)
        {
            await ReportNonFatalWindowExceptionAsync("Failed to launch VSScope", ViewModel.Texts.VsScopeLaunchFailedTitle, ex);
        }
    }

    public async Task OpenInVsScopeAsync(string? filePath, int? frame = null, bool autoPreview = false)
    {
        try
        {
            var theme = ViewModel.SettingsModule.CurrentThemePreference;
            var result = string.IsNullOrWhiteSpace(filePath)
                ? await _vsScopeBridgeService.LaunchOrFocusAsync(theme)
                : await _vsScopeBridgeService.OpenFileAsync(filePath, theme, frame, autoPreview);
            await HandleVsScopeLaunchResultAsync(
                result,
                locatedPath => string.IsNullOrWhiteSpace(filePath)
                    ? _vsScopeBridgeService.LaunchOrFocusAsync(theme, locatedPath)
                    : _vsScopeBridgeService.OpenFileAsync(filePath, theme, frame, autoPreview, locatedPath));
        }
        catch (Exception ex)
        {
            await ReportNonFatalWindowExceptionAsync("Failed to open file in VSScope", ViewModel.Texts.VsScopeLaunchFailedTitle, ex);
        }
    }

    public async Task CompareInVsScopeAsync(IReadOnlyList<string> paths, int? frame = null)
    {
        try
        {
            var theme = ViewModel.SettingsModule.CurrentThemePreference;
            var result = await _vsScopeBridgeService.CompareAsync(paths, theme, frame);
            await HandleVsScopeLaunchResultAsync(
                result,
                locatedPath => _vsScopeBridgeService.CompareAsync(paths, theme, frame, locatedPath));
        }
        catch (Exception ex)
        {
            await ReportNonFatalWindowExceptionAsync("Failed to open VSScope compare", ViewModel.Texts.CompareWithSourceFailedTitle, ex);
        }
    }

    public async Task OpenQuickComparePreviewAsync(
        string sourceAPath,
        string sourceBPath,
        VapourSynthScriptSnapshot? sourceAScriptSnapshot = null,
        int? initialFrameNumber = null)
    {
        var resolvedSourceA = _vsScopeBridgeService.ResolveCompareSourcePath(sourceAPath, sourceAScriptSnapshot);
        if (string.IsNullOrWhiteSpace(resolvedSourceA) || string.IsNullOrWhiteSpace(sourceBPath) || !File.Exists(sourceBPath))
        {
            await ShowMessageAsync(ViewModel.Texts.CompareWithSourceFailedTitle, ViewModel.Texts.CompareWithSourceFailedMessage);
            return;
        }

        await CompareInVsScopeAsync([resolvedSourceA, sourceBPath], initialFrameNumber);
    }

    private async Task HandleVsScopeLaunchResultAsync(
        VsScopeLaunchResult result,
        Func<string, Task<VsScopeLaunchResult>> retryWithPath)
    {
        if (result.Succeeded)
        {
            return;
        }

        if (result.MissingExecutable)
        {
            var texts = ViewModel.Texts;
            var releaseLink = new HyperlinkButton
            {
                Content = texts.VsScopeReleasePageLink,
                Padding = new Thickness(0, 4, 0, 0)
            };
            releaseLink.Click += (_, _) => OpenUrl(IVsScopeBridgeService.ReleaseUrl);

            var contentPanel = new StackPanel { Spacing = UiTokens.SpacingS };
            contentPanel.Children.Add(new TextBlock
            {
                Text = texts.VsScopeNotFoundMessage,
                TextWrapping = TextWrapping.Wrap
            });
            contentPanel.Children.Add(releaseLink);

            var dialog = new ContentDialog
            {
                XamlRoot = RootLayout.XamlRoot,
                RequestedTheme = RootLayout.ActualTheme,
                Title = texts.VsScopeNotFoundTitle,
                Content = contentPanel,
                PrimaryButtonText = texts.VsScopeInstallNowButton,
                SecondaryButtonText = texts.VsScopeLocateButton,
                CloseButtonText = texts.CancelButton,
                DefaultButton = ContentDialogButton.Primary
            };

            var choice = await WindowInteractionHelper.ShowContentDialogAsync(dialog, nameof(MainWindow));
            if (choice == ContentDialogResult.Primary)
            {
                var installedPath = await InstallVsScopeWithProgressDialogAsync();
                if (!string.IsNullOrWhiteSpace(installedPath))
                {
                    var retryInstalled = await retryWithPath(installedPath);
                    if (!retryInstalled.Succeeded)
                    {
                        await ShowMessageAsync(
                            texts.VsScopeLaunchFailedTitle,
                            string.IsNullOrWhiteSpace(retryInstalled.ErrorMessage) ? texts.CompareWithSourceFailedMessage : retryInstalled.ErrorMessage);
                    }
                }

                return;
            }

            if (choice != ContentDialogResult.Secondary)
            {
                return;
            }

            var pickedPath = WindowInteractionHelper.PickOpenFilePath(
                WindowNative.GetWindowHandle(this),
                texts.VsScopePickExecutableTitle,
                string.Empty,
                new NativeFileDialogHelper.FileDialogFilter(
                    texts.VsScopeExecutableFilterDescription,
                    "VSScope.exe"));
            if (string.IsNullOrWhiteSpace(pickedPath))
            {
                return;
            }

            var pinError = await ViewModel.SetupGuideModule.PinSetupDependencyBinaryAsync(SetupDependencyKind.VsScope, pickedPath);
            if (!string.IsNullOrWhiteSpace(pinError))
            {
                await ShowMessageAsync(texts.VsScopeLaunchFailedTitle, pinError);
                return;
            }

            var retryResult = await retryWithPath(pickedPath);
            if (!retryResult.Succeeded)
            {
                await ShowMessageAsync(
                    texts.VsScopeLaunchFailedTitle,
                    string.IsNullOrWhiteSpace(retryResult.ErrorMessage) ? texts.CompareWithSourceFailedMessage : retryResult.ErrorMessage);
            }

            return;
        }

        await ShowMessageAsync(
            ViewModel.Texts.VsScopeLaunchFailedTitle,
            string.IsNullOrWhiteSpace(result.ErrorMessage) ? ViewModel.Texts.CompareWithSourceFailedMessage : result.ErrorMessage);
    }

    private async Task<string?> InstallVsScopeWithProgressDialogAsync()
    {
        var texts = ViewModel.Texts;
        using var cts = new CancellationTokenSource();

        var statusText = new TextBlock
        {
            Text = texts.VsScopePreparingInstallStatus,
            TextWrapping = TextWrapping.Wrap
        };
        var progressBar = new ProgressBar
        {
            Height = 6,
            Minimum = 0,
            Maximum = 100,
            IsIndeterminate = true,
            Foreground = UiTokens.GetThemeBrush(RootLayout, "QueueProgressFillBrush"),
            Background = UiTokens.GetThemeBrush(RootLayout, "QueueProgressSoftBrush")
        };
        var panel = new StackPanel { Spacing = UiTokens.SpacingM, MinWidth = 360 };
        panel.Children.Add(statusText);
        panel.Children.Add(progressBar);

        var progressDialog = new ContentDialog
        {
            XamlRoot = RootLayout.XamlRoot,
            RequestedTheme = RootLayout.ActualTheme,
            Title = texts.VsScopeInstallingTitle,
            Content = panel,
            CloseButtonText = texts.CancelButton
        };

        var dialogClosed = false;
        progressDialog.CloseButtonClick += (_, _) =>
        {
            try { cts.Cancel(); } catch (ObjectDisposedException) { }
        };

        var installTask = ViewModel.SetupGuideModule.InstallVsScopeAsync(
            update =>
            {
                DispatcherQueue.TryEnqueue(() =>
                {
                    if (dialogClosed)
                    {
                        return;
                    }

                    progressBar.IsIndeterminate = update.IsIndeterminate;
                    if (!update.IsIndeterminate)
                    {
                        progressBar.Value = Math.Clamp(update.Percent, 0, 100);
                    }

                    if (!string.IsNullOrWhiteSpace(update.StatusText))
                    {
                        statusText.Text = update.StatusText;
                    }
                });
            },
            cts.Token);

        _ = installTask.ContinueWith(
            _ => DispatcherQueue.TryEnqueue(() =>
            {
                if (!dialogClosed)
                {
                    progressDialog.Hide();
                }
            }),
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);

        try
        {
            if (!installTask.IsCompleted)
            {
                await WindowInteractionHelper.ShowContentDialogAsync(progressDialog, nameof(MainWindow));
            }
        }
        finally
        {
            dialogClosed = true;
            if (!installTask.IsCompleted)
            {
                try { cts.Cancel(); } catch (ObjectDisposedException) { }
            }
        }

        string? installError;
        try
        {
            installError = await installTask;
        }
        catch (OperationCanceledException)
        {
            ViewModel.StatusText = texts.VsScopeInstallCancelledStatus;
            return null;
        }
        catch (Exception ex)
        {
            installError = ex.Message;
        }

        if (!string.IsNullOrWhiteSpace(installError))
        {
            var errorDialog = new ContentDialog
            {
                XamlRoot = RootLayout.XamlRoot,
                RequestedTheme = RootLayout.ActualTheme,
                Title = texts.VsScopeInstallFailedTitle,
                Content = new TextBlock
                {
                    Text = installError,
                    TextWrapping = TextWrapping.Wrap
                },
                PrimaryButtonText = texts.OkButton,
                SecondaryButtonText = texts.VsScopeDownloadButton,
                DefaultButton = ContentDialogButton.Primary
            };

            var errorChoice = await WindowInteractionHelper.ShowContentDialogAsync(errorDialog, nameof(MainWindow));
            if (errorChoice == ContentDialogResult.Secondary)
            {
                OpenUrl(IVsScopeBridgeService.ReleaseUrl);
            }

            return null;
        }

        var detected = _vsScopeBridgeService.DetectExecutable();
        if (!detected.IsAvailable || string.IsNullOrWhiteSpace(detected.ExecutablePath))
        {
            await ShowMessageAsync(texts.VsScopeInstallFailedTitle, texts.CompareWithSourceFailedMessage);
            return null;
        }

        return detected.ExecutablePath;
    }

    private Task<string?> OnVsScopeEncodeScriptReceivedAsync(VsScopeEncodeScriptRequest request)
    {
        var tcs = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var fileName = Path.GetFileName(request.OriginalScriptPath ?? request.ResolvedScriptPath);

        if (!DispatcherQueue.TryEnqueue(() =>
            {
                try
                {
                    NavigateToEncodingPage(request.ResolvedScriptPath);
                    ViewModel.StatusText = ViewModel.Texts.VsScopeBridgeLoadedStatus(fileName);
                    tcs.TrySetResult(ViewModel.Texts.VsScopeBridgeLoadedReply(fileName));
                }
                catch (Exception ex)
                {
                    _diagnostics.WriteException(
                        nameof(MainWindow),
                        "Handle VSScope encode script bridge request",
                        ex,
                        AppDiagnosticSeverity.Error);
                    tcs.TrySetResult(ex.Message);
                }
            }))
        {
            tcs.TrySetResult(ViewModel.Texts.VsScopeBridgeUiUnavailableReply);
        }

        return tcs.Task;
    }

    private static bool IsQuickCompareFilePair(string pathA, string pathB)
    {
        var typeA = AppLaunchActivation.ClassifyFilePath(pathA);
        var typeB = AppLaunchActivation.ClassifyFilePath(pathB);
        var isVideoA = typeA == DragDropPayloadType.Video;
        var isVideoB = typeB == DragDropPayloadType.Video;
        var validA = isVideoA || typeA == DragDropPayloadType.Script;
        var validB = isVideoB || typeB == DragDropPayloadType.Script;
        return validA && validB && (isVideoA || isVideoB);
    }

    public async Task HandleExternalVapourSynthOpenAsync(string filePath)
    {
        var normalizedPath = AppLaunchActivation.NormalizeSupportedScriptPath(filePath);
        if (string.IsNullOrWhiteSpace(normalizedPath))
        {
            return;
        }

        await _externalVapourSynthOpenLock.WaitAsync();

        try
        {
            await _windowReadyCompletionSource.Task;
            NavigateToEncodingPage(normalizedPath);
        }
        catch (Exception ex)
        {
            await ReportNonFatalWindowExceptionAsync("Failed to open external VapourSynth script", ViewModel.Texts.ErrorSelectionFailedTitle, ex);
        }
        finally
        {
            _externalVapourSynthOpenLock.Release();
        }
    }

    public void NavigateToEncodingPage(string sourcePath)
    {
        ViewModel.SourcePath = sourcePath;
        SelectNavigationItem(MainShellSections.Overview);
        ActivateAndBringToFront();
    }

    private async void ShellNavigationView_ItemInvoked(NavigationView sender, NavigationViewItemInvokedEventArgs args)
    {
        if (ReferenceEquals(args.InvokedItemContainer, VsScopeNavItem)
            || string.Equals(args.InvokedItemContainer?.Tag?.ToString(), LaunchVsScopeNavigationTag, StringComparison.Ordinal))
        {
            await LaunchVsScopeAsync();
        }
    }

    private async void ShellNavigationView_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        try
        {
            var tag = args.IsSettingsSelected
                ? MainShellSections.Settings
                : args.SelectedItemContainer?.Tag?.ToString()
                ?? (ShellNavigationView.SelectedItem as NavigationViewItem)?.Tag?.ToString()
                ?? MainShellSections.Dashboard;
            if (string.Equals(tag, LaunchVsScopeNavigationTag, StringComparison.Ordinal))
            {
                return;
            }

            await NavigateToShellSectionAsync(tag);
            if (string.Equals(MainShellSections.Normalize(tag), MainShellSections.Templates, StringComparison.Ordinal))
            {
                TemplatesPanel?.RestoreCurrentTemplateSelection();
            }
        }
        catch (Exception ex)
        {
            await ReportNonFatalWindowExceptionAsync("Failed to navigate shell section", ViewModel.Texts.ErrorSelectionFailedTitle, ex);
        }
    }

    private void RootLayout_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        UpdateAdaptiveLayout(e.NewSize.Width);
    }

    private void ShellContentHost_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        UpdateAdaptiveLayout(e.NewSize.Width);
    }

    private void UpdateAdaptiveLayout(double fallbackWidth)
    {
        var width = ResolveShellContentWidth(fallbackWidth);
        if (width <= 0)
        {
            return;
        }

        var stackedWorkspace = width < StackedWorkspaceWidth;
        var compactForms = width < CompactFormsWidth;
        var contentPadding = CreateShellContentPadding(width);

        foreach (var sectionTag in _shellSections.GetSectionTagsSnapshot())
        {
            ApplyAdaptiveLayoutToSection(sectionTag, width, contentPadding, stackedWorkspace, compactForms);
        }

        _setupGuideOverlay?.RefreshLayout();
    }

    private double ResolveShellContentWidth(double fallbackWidth)
    {
        return ShellContentHost.ActualWidth > 0
            ? ShellContentHost.ActualWidth
            : fallbackWidth;
    }

    private static Thickness CreateShellContentPadding(double width)
    {
        if (width < CompactFormsWidth)
        {
            return new Thickness(UiTokens.SpacingM, UiTokens.SpacingM, UiTokens.SpacingM, UiTokens.SpacingL);
        }

        if (width < StackedWorkspaceWidth)
        {
            return new Thickness(UiTokens.SpacingL, UiTokens.SpacingL, UiTokens.SpacingL, UiTokens.SpacingXL);
        }

        return UiTokens.PagePadding;
    }

    private MainWindowShellSectionTransitionKind ResolveShellSectionTransition(string previousTag, string nextTag)
    {
        if (!AreShellTransitionsEnabled()
            || string.Equals(previousTag, nextTag, StringComparison.Ordinal))
        {
            return MainWindowShellSectionTransitionKind.None;
        }

        if (string.Equals(previousTag, MainShellSections.Dashboard, StringComparison.Ordinal)
            && !string.Equals(nextTag, MainShellSections.Dashboard, StringComparison.Ordinal))
        {
            return MainWindowShellSectionTransitionKind.DashboardForward;
        }

        if (!string.Equals(previousTag, MainShellSections.Dashboard, StringComparison.Ordinal)
            && string.Equals(nextTag, MainShellSections.Dashboard, StringComparison.Ordinal))
        {
            return MainWindowShellSectionTransitionKind.DashboardBackward;
        }

        return MainWindowShellSectionTransitionKind.Entrance;
    }

    private bool AreShellTransitionsEnabled()
    {
        return UiMotionPolicy.ArePlatformTransitionsEnabled();
    }

    private void ApplyAdaptiveLayoutToSection(
        string tag,
        double width,
        Thickness contentPadding,
        bool stackedWorkspace,
        bool compactForms)
    {
        var normalizedTag = MainShellSections.Normalize(tag);
        if (!_shellSectionDefinitions.TryGetValue(normalizedTag, out var definition)
            || definition.ApplyLayout is null)
        {
            return;
        }

        var control = _shellSections.GetControl(normalizedTag);
        if (control is null)
        {
            return;
        }

        definition.ApplyLayout(control, width, contentPadding, stackedWorkspace, compactForms);
    }

    private async Task HandleAppUpdateAsync()
    {
        var settings = ViewModel.SettingsModule;
        if (settings.IsAppUpdateAvailable)
        {
            if (!settings.CanDownloadAppUpdateInstaller)
            {
                OpenUrl(settings.AppUpdateReleaseUrl);
                return;
            }

            var installerPath = await settings.DownloadLatestAppInstallerAsync();
            if (string.IsNullOrWhiteSpace(installerPath))
            {
                if (settings.HasAppUpdateError)
                {
                    await ShowMessageAsync(settings.Texts.AppUpdateSectionTitle, settings.AppUpdateStatusText);
                }

                return;
            }

            var installNow = await ShowConfirmationAsync(
                settings.Texts.AppUpdateReadyTitle,
                settings.Texts.AppUpdateReadyMessage,
                settings.Texts.InstallNowButton,
                settings.Texts.LaterButton);

            if (!installNow)
            {
                return;
            }

            if (ViewModel.HasRunningJobs
                || ViewModel.IsAutoCompressionRunning
                || ViewModel.IsAudioProcessingRunning
                || ViewModel.IsBluRayDemuxRunning)
            {
                await ShowMessageAsync(settings.Texts.AppUpdateReadyTitle, settings.Texts.AppUpdateInstallRequiresIdleMessage);
                return;
            }

            try
            {
                using var process = Process.Start(new ProcessStartInfo(installerPath)
                {
                    UseShellExecute = true,
                    WorkingDirectory = Path.GetDirectoryName(installerPath)
                });
                if (process is null)
                {
                    _diagnostics.Write(
                        nameof(MainWindow),
                        "Installer process did not start.",
                        AppDiagnosticSeverity.Warning,
                        DiagnosticContext(("installerPath", installerPath)));
                    await ShowMessageAsync(settings.Texts.ErrorInstallFailedTitle, settings.AppUpdateStatusText);
                    return;
                }

                Close();
            }
            catch (Exception ex)
            {
                _diagnostics.WriteException(
                    nameof(MainWindow),
                    "Launch downloaded installer",
                    ex,
                    AppDiagnosticSeverity.Error,
                    DiagnosticContext(("installerPath", installerPath)));
                await ShowMessageAsync(settings.Texts.ErrorInstallFailedTitle, ex.Message);
            }

            return;
        }

        var result = await settings.RefreshAvailableUpdatesAsync();
        if (result is null)
        {
            if (settings.HasAppUpdateError)
            {
                await ShowMessageAsync(settings.Texts.AppUpdateSectionTitle, settings.AppUpdateStatusText);
            }

            return;
        }

        if (!result.UpdateAvailable)
        {
            await ShowMessageAsync(settings.Texts.AppUpdateSectionTitle, settings.AppUpdateStatusText);
        }
    }

    private void SelectNavigationItem(string tag)
    {
        var navigationItem = FindNavigationItem(MainShellSections.Normalize(tag));
        if (navigationItem is null)
        {
            _diagnostics.Write(
                nameof(MainWindow),
                "Navigation item was not found.",
                AppDiagnosticSeverity.Warning,
                DiagnosticContext(("requestedSection", tag)));
            return;
        }

        ShellNavigationView.SelectedItem = navigationItem;
    }

    private async Task NavigateToShellSectionAsync(string tag)
    {
        var normalizedTag = MainShellSections.Normalize(tag);
        Task navigationTask;

        lock (_shellNavigationSync)
        {
            _pendingShellSectionTag = normalizedTag;
            if (_isShellNavigationDrainActive)
            {
                navigationTask = _shellNavigationDrainTask;
            }
            else
            {
                _isShellNavigationDrainActive = true;
                _shellNavigationDrainTask = DrainShellNavigationAsync();
                navigationTask = _shellNavigationDrainTask;
            }
        }

        await navigationTask;
    }

    private async Task DrainShellNavigationAsync()
    {
        try
        {
            while (true)
            {
                string? nextTag;
                lock (_shellNavigationSync)
                {
                    nextTag = _pendingShellSectionTag;
                    _pendingShellSectionTag = null;
                    if (string.IsNullOrWhiteSpace(nextTag))
                    {
                        return;
                    }
                }

                await NavigateToShellSectionCoreAsync(nextTag);
            }
        }
        finally
        {
            lock (_shellNavigationSync)
            {
                _pendingShellSectionTag = null;
                _isShellNavigationDrainActive = false;
                _shellNavigationDrainTask = Task.CompletedTask;
            }
        }
    }

    private async Task NavigateToShellSectionCoreAsync(string normalizedTag)
    {
        var previousTag = _activeShellSectionTag;
        var wasMaterialized = _shellSections.IsMaterialized(normalizedTag);
        var transitionKind = ResolveShellSectionTransition(previousTag, normalizedTag);
        ReleaseRecreatableSectionsExcept(normalizedTag);
        EnsureShellSectionControl(normalizedTag);
        ShowShellSection(normalizedTag, transitionKind);

        if (_shellSectionDefinitions.TryGetValue(normalizedTag, out var definition) && definition.OnActivated is not null)
        {
            await definition.OnActivated(normalizedTag, this);
        }

        if (HasPendingShellNavigationOverride(normalizedTag))
        {
            return;
        }

        if (!wasMaterialized || !_shellSections.IsMaterialized(normalizedTag))
        {
            var materialized = await WaitForShellSectionMaterializedAsync(normalizedTag);
            if (!materialized || !string.Equals(_activeShellSectionTag, normalizedTag, StringComparison.Ordinal))
            {
                return;
            }

            if (!HasPendingShellNavigationOverride(normalizedTag))
            {
                var contentWidth = ResolveShellContentWidth(RootLayout.ActualWidth);
                if (contentWidth > 0)
                {
                    ApplyAdaptiveLayoutToSection(
                        normalizedTag,
                        contentWidth,
                        CreateShellContentPadding(contentWidth),
                        contentWidth < StackedWorkspaceWidth,
                        contentWidth < CompactFormsWidth);
                }
            }
        }
    }

    private bool HasPendingShellNavigationOverride(string normalizedTag)
    {
        lock (_shellNavigationSync)
        {
            return !string.IsNullOrWhiteSpace(_pendingShellSectionTag)
                && !string.Equals(_pendingShellSectionTag, normalizedTag, StringComparison.Ordinal);
        }
    }

    private NavigationViewItem? FindNavigationItem(string tag)
    {
        if (string.Equals(tag, MainShellSections.Settings, StringComparison.Ordinal))
        {
            return ShellNavigationView.SettingsItem as NavigationViewItem;
        }

        return ShellNavigationView.MenuItems
            .OfType<NavigationViewItem>()
            .FirstOrDefault(item => string.Equals(item.Tag?.ToString(), tag, StringComparison.Ordinal));
    }

    private void UpdateSettingsNavigationItem()
    {
        if (ShellNavigationView.SettingsItem is not NavigationViewItem settingsItem)
        {
            return;
        }

        settingsItem.Content = ViewModel.Texts.NavSettings;
        settingsItem.Tag = MainShellSections.Settings;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(settingsItem, ViewModel.Texts.NavSettings);
    }

    private void ReleaseRecreatableSectionsExcept(string activeTag)
    {
        foreach (var sectionTag in _shellSections.GetSectionTagsSnapshot())
        {
            if (string.Equals(sectionTag, activeTag, StringComparison.Ordinal))
            {
                continue;
            }

            if (_shellSectionDefinitions.TryGetValue(sectionTag, out var definition)
                && definition.Lifetime == ShellSectionLifetime.Recreatable)
            {
                _shellSections.Release(sectionTag);
            }
        }
    }

    private SetupGuideOverlayView EnsureSetupGuideOverlay()
    {
        if (_setupGuideOverlay is null)
        {
            var overlay = new SetupGuideOverlayView
            {
                Host = this,
                DataContext = ViewModel.SetupGuideModule,
                IsEnabled = ViewModel.IsWorkspaceRootChangeIdle,
                Visibility = ViewModel.SetupGuideModule.SetupGuideVisibility
            };
            Grid.SetRow(overlay, 1);
            Canvas.SetZIndex(overlay, 20);
            RootLayout.Children.Add(overlay);
            _setupGuideOverlay = overlay;
        }

        SyncSetupGuideOverlayState();
        return _setupGuideOverlay;
    }

    private void SyncSetupGuideOverlayState()
    {
        if (_setupGuideOverlay is null)
        {
            return;
        }

        _setupGuideOverlay.IsEnabled = ViewModel.IsWorkspaceRootChangeIdle;
        _setupGuideOverlay.Visibility = ViewModel.SetupGuideModule.SetupGuideVisibility;
    }

    private void SetupGuideModule_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName)
            || e.PropertyName == nameof(SetupGuideViewModel.IsSetupGuideOpen)
            || e.PropertyName == nameof(SetupGuideViewModel.SetupGuideVisibility))
        {
            if (ViewModel.SetupGuideModule.IsSetupGuideOpen)
            {
                var overlay = EnsureSetupGuideOverlay();
                overlay.RefreshLayout();
            }
            else
            {
                SyncSetupGuideOverlayState();
            }
        }
    }

    private void ViewModel_SetupGuideHostPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName)
            || e.PropertyName == nameof(MainWindowViewModel.IsWorkspaceRootChangeIdle))
        {
            SyncSetupGuideOverlayState();
        }
    }

    private async Task OpenSetupGuideAsync()
    {
        var overlay = EnsureSetupGuideOverlay();
        await ViewModel.SetupGuideModule.OpenAsync();
        await Task.Yield();
        overlay.RefreshLayout();
    }

    private async Task<bool> ShowConfirmationAsync(
        string title,
        string message,
        string primaryButtonText,
        string closeButtonText,
        ContentDialogButton defaultButton = ContentDialogButton.Primary)
    {
        return await WindowInteractionHelper.ShowConfirmationAsync(
            RootLayout.XamlRoot,
            RootLayout.ActualTheme,
            title,
            message,
            primaryButtonText,
            closeButtonText,
            defaultButton);
    }

    private async Task ShowMessageAsync(string title, string message)
    {
        await WindowInteractionHelper.ShowMessageAsync(
            RootLayout.XamlRoot,
            RootLayout.ActualTheme,
            ViewModel.Texts.OkButton,
            title,
            message);
    }

    private async Task ShowRecoveredSettingsNoticeIfNeededAsync()
    {
        var recoveryInfo = _localAppSettingsService.ConsumeLastLoadRecoveryInfo();
        if (recoveryInfo is null)
        {
            return;
        }

        await ShowMessageAsync(
            ViewModel.Texts.SettingsRecoveredTitle,
            ViewModel.Texts.SettingsRecoveredMessage(
                recoveryInfo.BackupPath,
                recoveryInfo.LoadError,
                recoveryInfo.BackupError));
    }

    private async Task ShowRecoveredWorkspaceNoticeIfNeededAsync()
    {
        WorkspaceRootRecoveryInfo? recoveryInfo;

        try
        {
            recoveryInfo = App.GetService<LocalAppPaths>().ConsumeStartupWorkspaceRecoveryInfo();
        }
        catch (Exception ex)
        {
            _diagnostics.WriteException(
                nameof(MainWindow),
                "Read startup workspace recovery info",
                ex,
                AppDiagnosticSeverity.Warning);
            return;
        }

        if (recoveryInfo is null)
        {
            return;
        }

        if (!string.IsNullOrWhiteSpace(recoveryInfo.FailureReason))
        {
            TryWriteWindowDiagnostic(
                $"Workspace root fallback. {recoveryInfo.FailureReason}",
                AppDiagnosticSeverity.Warning,
                DiagnosticContext(
                    ("configuredPath", recoveryInfo.ConfiguredPath),
                    ("activePath", recoveryInfo.ActivePath)));
        }

        await ShowMessageAsync(
            ViewModel.Texts.WorkspaceRecoveredTitle,
            ViewModel.Texts.WorkspaceRecoveredMessage(
                recoveryInfo.ConfiguredPath,
                recoveryInfo.ActivePath));
    }

    private async Task ReportNonFatalWindowExceptionAsync(string operationName, string errorTitle, Exception ex)
    {
        _diagnostics.WriteException(nameof(MainWindow), operationName, ex, AppDiagnosticSeverity.Error);
        try
        {
            await ShowMessageAsync(errorTitle, ex.Message);
        }
        catch (Exception dialogException)
        {
            _diagnostics.WriteException(
                nameof(MainWindow),
                "Show non-fatal error dialog",
                dialogException,
                AppDiagnosticSeverity.Warning,
                DiagnosticContext(("sourceOperation", operationName)));
        }
    }

    private static void OpenPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        try
        {
            Directory.CreateDirectory(path);
            using var process = Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
            if (process is null)
            {
                TryWriteWindowDiagnostic(
                    "Explorer process did not start.",
                    AppDiagnosticSeverity.Warning,
                    DiagnosticContext(("path", path)));
            }
        }
        catch (Exception ex)
        {
            TryWriteWindowException(
                "Open path in Explorer",
                ex,
                AppDiagnosticSeverity.Warning,
                DiagnosticContext(("path", path)));
        }
    }

    private static void OpenUrl(string url)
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
                TryWriteWindowDiagnostic(
                    "URL process did not start.",
                    AppDiagnosticSeverity.Warning,
                    DiagnosticContext(("url", url)));
            }
        }
        catch (Exception ex)
        {
            TryWriteWindowException(
                "Open URL",
                ex,
                AppDiagnosticSeverity.Warning,
                DiagnosticContext(("url", url)));
        }
    }

    private void ActivateAndBringToFront()
    {
        Activate();

        var windowHandle = WindowNative.GetWindowHandle(this);
        if (windowHandle == IntPtr.Zero)
        {
            return;
        }

        if (IsIconic(windowHandle))
        {
            ShowWindow(windowHandle, ShowWindowRestore);
        }

        SetForegroundWindow(windowHandle);
    }

    public void BringToFront()
    {
        ActivateAndBringToFront();
    }

    public void CloseWithoutPrompt()
    {
        _isShutdownConfirmed = true;
        Close();
    }

    private void ApplyTitleBarColors(ElementTheme actualTheme)
    {
        var titleBar = AppWindow.TitleBar;
        var highContrast = IsHighContrast();
        var foregroundColor = ResolveTitleBarForegroundColor(actualTheme);
        var inactiveForegroundColor = ResolveTitleBarInactiveForegroundColor(actualTheme);

        titleBar.PreferredTheme = highContrast
            ? TitleBarTheme.UseDefaultAppMode
            : actualTheme == ElementTheme.Light
                ? TitleBarTheme.Light
                : TitleBarTheme.Dark;
        titleBar.BackgroundColor = Colors.Transparent;
        titleBar.InactiveBackgroundColor = Colors.Transparent;
        titleBar.ButtonBackgroundColor = Colors.Transparent;
        titleBar.ButtonInactiveBackgroundColor = Colors.Transparent;
        titleBar.ButtonHoverBackgroundColor = null;
        titleBar.ButtonPressedBackgroundColor = null;
        titleBar.ForegroundColor = foregroundColor;
        titleBar.InactiveForegroundColor = inactiveForegroundColor;
        titleBar.ButtonForegroundColor = foregroundColor;
        titleBar.ButtonHoverForegroundColor = foregroundColor;
        titleBar.ButtonPressedForegroundColor = foregroundColor;
        titleBar.ButtonInactiveForegroundColor = inactiveForegroundColor;
    }

    private static Windows.UI.Color ResolveTitleBarForegroundColor(ElementTheme actualTheme)
    {
        if (IsHighContrast())
        {
            return TryGetSystemColor(UIColorType.Foreground, actualTheme == ElementTheme.Light ? Colors.Black : Colors.White);
        }

        return actualTheme == ElementTheme.Light ? Colors.Black : Colors.White;
    }

    private static Windows.UI.Color ResolveTitleBarInactiveForegroundColor(ElementTheme actualTheme)
    {
        if (IsHighContrast())
        {
            return GetSystemColor(SystemColorGrayText);
        }

        return actualTheme == ElementTheme.Light
            ? Windows.UI.Color.FromArgb(0x99, 0x00, 0x00, 0x00)
            : Windows.UI.Color.FromArgb(0x99, 0xFF, 0xFF, 0xFF);
    }

    private static bool IsHighContrast()
    {
        try
        {
            return new AccessibilitySettings().HighContrast;
        }
        catch (Exception ex)
        {
            TryWriteWindowException("Inspect HighContrast state", ex, AppDiagnosticSeverity.Warning);
            return false;
        }
    }

    private static Windows.UI.Color TryGetSystemColor(UIColorType colorType, Windows.UI.Color fallback)
    {
        try
        {
            return new UISettings().GetColorValue(colorType);
        }
        catch (Exception ex)
        {
            TryWriteWindowException("Resolve system color", ex, AppDiagnosticSeverity.Warning);
            return fallback;
        }
    }

    private static Windows.UI.Color GetSystemColor(int colorIndex)
    {
        var colorRef = GetSysColor(colorIndex);
        return Windows.UI.Color.FromArgb(
            0xFF,
            (byte)(colorRef & 0xFF),
            (byte)((colorRef >> 8) & 0xFF),
            (byte)((colorRef >> 16) & 0xFF));
    }

    private void UiSettings_ColorValuesChanged(UISettings sender, object args)
    {
        if (!DispatcherQueue.TryEnqueue(() =>
        {
            try
            {
                if (ViewModel.SettingsModule.CurrentThemePreference == AppThemePreference.Default)
                {
                    ApplyTheme(AppThemePreference.Default);
                }
                else
                {
                    ApplyTitleBarColors(RootLayout.ActualTheme);
                }

                ViewModel.RefreshTemplateLibraryView();
            }
            catch (Exception ex)
            {
                _diagnostics.WriteException(
                    nameof(MainWindow),
                    "Apply system color change",
                    ex,
                    AppDiagnosticSeverity.Warning);
            }
        }))
        {
            _diagnostics.Write(
                nameof(MainWindow),
                "Failed to enqueue system color change handling.",
                AppDiagnosticSeverity.Warning);
        }
    }

    private void ApplyTheme(AppThemePreference preference)
    {
        var requestedTheme = ResolveRequestedElementTheme(preference);
        RootLayout.RequestedTheme = requestedTheme;
        if (_shellSections is not null)
        {
            foreach (var sectionTag in _shellSections.GetSectionTagsSnapshot())
            {
                if (_shellSections.GetControl(sectionTag) is { } sectionControl)
                {
                    sectionControl.RequestedTheme = requestedTheme;
                }
            }
        }

        var effectiveTheme = requestedTheme == ElementTheme.Default
            ? RootLayout.ActualTheme
            : requestedTheme;
        ApplyWindowImmersiveDarkMode(effectiveTheme);
        ApplyTitleBarColors(effectiveTheme);
        UpdateNavigationBadges();
    }

    private void DashboardModule_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName)
            || e.PropertyName is nameof(DashboardViewModel.DashboardBluRayDemuxPresentationState)
                or nameof(DashboardViewModel.DashboardOverviewPresentationState)
                or nameof(DashboardViewModel.DashboardAudioProcessingPresentationState)
                or nameof(DashboardViewModel.DashboardAutoCompressionPresentationState))
        {
            UpdateNavigationBadges();
        }
    }

    private void Jobs_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        UpdateNavigationBadges();
    }

    private void UpdateNavigationBadges()
    {
        var hasActiveOverviewJob = ViewModel.Jobs.Any(
            static job => job.State is EncodingJobState.Running or EncodingJobState.Queued);
        var overviewState = hasActiveOverviewJob
            ? TaskPresentationState.Running
            : ViewModel.DashboardModule.DashboardOverviewPresentationState;

        ApplyNavigationBadge(BluRayDemuxNavBadge, ViewModel.DashboardModule.DashboardBluRayDemuxPresentationState);
        ApplyNavigationBadge(OverviewNavBadge, overviewState);
        ApplyNavigationBadge(AudioNavBadge, ViewModel.DashboardModule.DashboardAudioProcessingPresentationState);
        ApplyNavigationBadge(AutoCompressionNavBadge, ViewModel.DashboardModule.DashboardAutoCompressionPresentationState);
    }

    private void ApplyNavigationBadge(InfoBadge badge, TaskPresentationState state)
    {
        if (state is TaskPresentationState.Running or TaskPresentationState.Canceling or TaskPresentationState.Queued)
        {
            badge.Background = UiTokens.GetThemeBrush(RootLayout, "QueueProgressFillBrush");
            badge.Visibility = Visibility.Visible;
            return;
        }

        if (state == TaskPresentationState.Failed)
        {
            badge.Background = UiTokens.GetThemeBrush(RootLayout, "AppErrorBrush");
            badge.Visibility = Visibility.Visible;
            return;
        }

        badge.Visibility = Visibility.Collapsed;
    }

    private ElementTheme ResolveRequestedElementTheme(AppThemePreference preference)
    {
        if (preference == AppThemePreference.Light)
        {
            return ElementTheme.Light;
        }

        if (preference == AppThemePreference.Dark)
        {
            return ElementTheme.Dark;
        }

        if (IsHighContrast())
        {
            return ElementTheme.Default;
        }

        // Resolve the live OS theme explicitly so switching back to "System" at runtime still
        // overrides an Application.RequestedTheme that was pinned to Light/Dark at cold startup.
        var background = TryGetSystemColor(UIColorType.Background, Colors.Black);
        var luma = (background.R * 299 + background.G * 587 + background.B * 114) / 1000;
        return luma >= 128 ? ElementTheme.Light : ElementTheme.Dark;
    }

    private void ApplyWindowImmersiveDarkMode(ElementTheme effectiveTheme)
    {
        if (IsHighContrast())
        {
            return;
        }

        try
        {
            var hwnd = WindowNative.GetWindowHandle(this);
            if (hwnd == IntPtr.Zero)
            {
                return;
            }

            var useDarkMode = effectiveTheme == ElementTheme.Dark ? 1 : 0;
            if (DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkMode, ref useDarkMode, sizeof(int)) != 0)
            {
                _ = DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkModeLegacy, ref useDarkMode, sizeof(int));
            }
        }
        catch (Exception ex)
        {
            TryWriteWindowException("Apply DWM dark mode attribute", ex, AppDiagnosticSeverity.Warning);
        }
    }

    private async Task<DragDropPayloadType> ClassifyDragPayloadAsync(DataPackageView dataView)
    {
        if (!dataView.Contains(StandardDataFormats.StorageItems))
        {
            return DragDropPayloadType.Unsupported;
        }

        if (ReferenceEquals(_activeDragDataView, dataView) && _activeDragPayloadType.HasValue)
        {
            return _activeDragPayloadType.Value;
        }

        try
        {
            var storageItems = await dataView.GetStorageItemsAsync().AsTask();

            var droppedFiles = storageItems
                .OfType<StorageFile>()
                .ToList();
            if (droppedFiles.Count == 2 && IsQuickCompareFilePair(droppedFiles[0].Path, droppedFiles[1].Path))
            {
                _activeDragDataView = dataView;
                _activeDragPayloadType = DragDropPayloadType.CompareVideos;
                return DragDropPayloadType.CompareVideos;
            }

            var firstFile = droppedFiles.FirstOrDefault();
            if (firstFile is not null)
            {
                var fileType = string.Equals(_activeShellSectionTag, MainShellSections.BluRayDemux, StringComparison.Ordinal)
                    && ViewModel.SelectedBluRayDemuxBackend?.Value == BluRayDemuxBackend.Eac3To
                    && BluRayDemuxSourceSupport.IsMkvSourcePath(firstFile.Path)
                    ? DragDropPayloadType.DemuxMkv
                    : ClassifyDroppedFilePath(firstFile.Path);
                _activeDragDataView = dataView;
                _activeDragPayloadType = fileType;
                return fileType;
            }

            var firstFolder = storageItems
                .OfType<StorageFolder>()
                .FirstOrDefault();
            if (firstFolder is not null)
            {
                if (AppLaunchActivation.IsBluRayFolder(firstFolder.Path))
                {
                    _activeDragDataView = dataView;
                    _activeDragPayloadType = DragDropPayloadType.BluRayFolder;
                    return DragDropPayloadType.BluRayFolder;
                }

                if (string.Equals(_activeShellSectionTag, MainShellSections.BluRayDemux, StringComparison.Ordinal)
                    && ViewModel.SelectedBluRayDemuxBackend?.Value == BluRayDemuxBackend.Eac3To
                    && BluRayDemuxSourceSupport.FindMkvFilesInDirectory(firstFolder.Path).Count > 0)
                {
                    _activeDragDataView = dataView;
                    _activeDragPayloadType = DragDropPayloadType.DemuxMkv;
                    return DragDropPayloadType.DemuxMkv;
                }
            }

            _activeDragDataView = dataView;
            _activeDragPayloadType = DragDropPayloadType.Unsupported;
            return DragDropPayloadType.Unsupported;
        }
        catch (Exception ex)
        {
            _activeDragDataView = dataView;
            _activeDragPayloadType = DragDropPayloadType.Unsupported;
            _diagnostics.WriteException(
                nameof(MainWindow),
                "Inspect drag-and-drop storage items",
                ex,
                AppDiagnosticSeverity.Warning);
            return DragDropPayloadType.Unsupported;
        }
    }

    private DragDropPayloadType ClassifyDroppedFilePath(string filePath) =>
        AppLaunchActivation.ClassifyFilePath(filePath);

    private void ResetActiveDragState()
    {
        _activeDragDataView = null;
        _activeDragPayloadType = null;
        SetDragDropOverlayVisible(false);
    }

    private void SetDragDropOverlayVisible(bool isVisible)
    {
        if (isVisible)
        {
            ++_dragDropOverlayVisibilityVersion;
            if (DragDropOverlay.Visibility != Visibility.Visible)
            {
                DragDropOverlay.Visibility = Visibility.Visible;
            }
            else if (_isDragDropOverlayHiding)
            {
                UiMotion.PlayEntrance(DragDropOverlay, UiTokens.MotionFieldOffsetY);
            }

            _isDragDropOverlayHiding = false;
            return;
        }

        if (DragDropOverlay.Visibility != Visibility.Visible || _isDragDropOverlayHiding)
        {
            return;
        }

        var visibilityVersion = ++_dragDropOverlayVisibilityVersion;
        _isDragDropOverlayHiding = true;
        if (!UiMotion.PlayExit(DragDropOverlay, UiTokens.MotionFieldOffsetY))
        {
            DragDropOverlay.Visibility = Visibility.Collapsed;
            _isDragDropOverlayHiding = false;
            return;
        }

        _ = HideDragDropOverlayAfterExitAsync(visibilityVersion);
    }

    private async Task HideDragDropOverlayAfterExitAsync(int visibilityVersion)
    {
        await Task.Delay(TimeSpan.FromMilliseconds(UiTokens.MotionFast));

        if (visibilityVersion != _dragDropOverlayVisibilityVersion || DragDropOverlay.Visibility != Visibility.Visible)
        {
            return;
        }

        DragDropOverlay.Visibility = Visibility.Collapsed;
        _isDragDropOverlayHiding = false;
    }

    private void UpdateDragDropOverlay(DragDropPayloadType payloadType)
    {
        if (payloadType == DragDropPayloadType.Unsupported)
        {
            SetDragDropOverlayVisible(false);
            return;
        }

        var texts = ViewModel.Texts;
        (DragDropOverlayTitle.Text, DragDropOverlayHint.Text) = payloadType switch
        {
            DragDropPayloadType.Script => (texts.DragDropScriptOverlayTitle, texts.DragDropScriptOverlayHint),
            DragDropPayloadType.Video => (texts.DragDropVideoOverlayTitle, texts.DragDropVideoOverlayHint),
            DragDropPayloadType.Audio => (texts.DragDropAudioOverlayTitle, texts.DragDropAudioOverlayHint),
            DragDropPayloadType.BluRayFolder => (texts.DragDropBluRayOverlayTitle, texts.DragDropBluRayOverlayHint),
            DragDropPayloadType.DemuxMkv => (texts.DragDropDemuxMkvOverlayTitle, texts.DragDropDemuxMkvOverlayHint),
            DragDropPayloadType.CompareVideos => (texts.DragDropCompareVideoOverlayTitle, texts.DragDropCompareVideoOverlayHint),
            _ => (texts.DragDropScriptOverlayTitle, texts.DragDropScriptOverlayHint)
        };
        SetDragDropOverlayVisible(true);
    }

    private void NavigateToAudioProcessingPage(string sourcePath)
    {
        ViewModel.AudioProcessingSourcePath = sourcePath;
        SelectNavigationItem(MainShellSections.AudioProcessing);
        ActivateAndBringToFront();
    }

    private void NavigateToBluRayDemuxPage(string sourcePath)
    {
        ViewModel.BluRayDemuxSourcePath = sourcePath;
        SelectNavigationItem(MainShellSections.BluRayDemux);
        ActivateAndBringToFront();
    }

    private async Task<bool> PersistSettingsAsync(bool refreshTemplateLibrary)
    {
        if (!_isWindowReady || !_hasCompletedInitialization || _isPersistingSettings)
        {
            return false;
        }

        _isPersistingSettings = true;

        try
        {
            var previousWorkspaceRootPath = ViewModel.AppRootPath;
            var error = ViewModel.SaveSettings();
            if (!string.IsNullOrWhiteSpace(error))
            {
                await ShowMessageAsync(ViewModel.Texts.ErrorSaveSettingsFailedTitle, error);
                return false;
            }

            ApplyTheme(ViewModel.SettingsModule.CurrentThemePreference);
            UpdateSettingsNavigationItem();

            var workspaceRootChanged = !string.Equals(
                previousWorkspaceRootPath,
                ViewModel.AppRootPath,
                StringComparison.OrdinalIgnoreCase);
            if (workspaceRootChanged)
            {
                await ViewModel.RefreshAsync(
                    ViewModel.Texts.WorkspaceDirectorySavedStatus,
                    includeUpdates: false);
                TemplatesPanel?.RestoreCurrentTemplateSelection();
            }
            else if (refreshTemplateLibrary)
            {
                ViewModel.RefreshTemplateLibraryView();
                TemplatesPanel?.RestoreCurrentTemplateSelection();
            }

            return true;
        }
        finally
        {
            _isPersistingSettings = false;
        }
    }

    Task<bool> ISettingsViewHost.PersistSettingsAsync(bool refreshTemplateLibrary)
    {
        return PersistSettingsAsync(refreshTemplateLibrary);
    }

    Task<bool> IOverviewViewHost.PersistSettingsAsync(bool refreshTemplateLibrary)
    {
        return PersistSettingsAsync(refreshTemplateLibrary);
    }

    Task ISettingsViewHost.HandleAppUpdateAsync()
    {
        return HandleAppUpdateAsync();
    }

    Task ISettingsViewHost.OpenSetupGuideAsync()
    {
        return OpenSetupGuideAsync();
    }

    Task IOverviewViewHost.OpenInVsScopeAsync(string? filePath, int? frame, bool autoPreview)
    {
        return OpenInVsScopeAsync(filePath, frame, autoPreview);
    }

    void IShellNavigationHost.NavigateToShellSection(string tag)
    {
        SelectNavigationItem(tag);
    }

    void IDashboardViewHost.NavigateToShellSection(string tag)
    {
        SelectNavigationItem(tag);
    }

    Task IDashboardViewHost.LaunchVsScopeAsync()
    {
        return LaunchVsScopeAsync();
    }

    private void ApplyEmbeddedAppIcon()
    {
        var processPath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(processPath) || !File.Exists(processPath))
        {
            return;
        }

        var windowHandle = WindowNative.GetWindowHandle(this);
        if (windowHandle == IntPtr.Zero)
        {
            return;
        }

        var largeIcons = new[] { IntPtr.Zero };
        var smallIcons = new[] { IntPtr.Zero };
        var copiedLargeIcon = IntPtr.Zero;
        var copiedSmallIcon = IntPtr.Zero;

        try
        {
            var extractedCount = ExtractIconEx(processPath, 0, largeIcons, smallIcons, 1);
            if (extractedCount == 0 || extractedCount == uint.MaxValue)
            {
                return;
            }

            var iconHandle = smallIcons[0] != IntPtr.Zero
                ? smallIcons[0]
                : largeIcons[0];
            if (iconHandle == IntPtr.Zero)
            {
                return;
            }

            copiedSmallIcon = CopyIcon(smallIcons[0] != IntPtr.Zero ? smallIcons[0] : iconHandle);
            copiedLargeIcon = CopyIcon(largeIcons[0] != IntPtr.Zero ? largeIcons[0] : iconHandle);

            var persistentLargeIcon = copiedLargeIcon != IntPtr.Zero ? copiedLargeIcon : copiedSmallIcon;
            var persistentSmallIcon = copiedSmallIcon != IntPtr.Zero ? copiedSmallIcon : persistentLargeIcon;
            if (persistentLargeIcon == IntPtr.Zero && persistentSmallIcon == IntPtr.Zero)
            {
                return;
            }

            ReleaseWindowIcons();
            _windowLargeIconHandle = persistentLargeIcon;
            _windowSmallIconHandle = persistentSmallIcon;
            copiedLargeIcon = IntPtr.Zero;
            copiedSmallIcon = IntPtr.Zero;

            ApplyWindowIconHandles(windowHandle);
        }
        catch (Exception ex)
        {
            TryWriteWindowException(
                "Apply embedded app icon",
                ex,
                AppDiagnosticSeverity.Warning,
                DiagnosticContext(("processPath", processPath)));
        }
        finally
        {
            DestroyUniqueIconHandles(copiedSmallIcon, copiedLargeIcon, smallIcons[0], largeIcons[0]);
        }
    }

    private void ApplyWindowIconHandles(IntPtr windowHandle)
    {
        var smallIcon = _windowSmallIconHandle != IntPtr.Zero
            ? _windowSmallIconHandle
            : _windowLargeIconHandle;
        var largeIcon = _windowLargeIconHandle != IntPtr.Zero
            ? _windowLargeIconHandle
            : smallIcon;

        if (smallIcon == IntPtr.Zero && largeIcon == IntPtr.Zero)
        {
            return;
        }

        try
        {
            var iconId = Microsoft.UI.Win32Interop.GetIconIdFromIcon(smallIcon != IntPtr.Zero ? smallIcon : largeIcon);
            AppWindow.SetIcon(iconId);
            AppWindow.SetTaskbarIcon(iconId);
        }
        catch (Exception ex)
        {
            TryWriteWindowException("Assign AppWindow icon handles", ex, AppDiagnosticSeverity.Warning);
        }

        if (largeIcon != IntPtr.Zero)
        {
            SendMessage(windowHandle, WindowMessageSetIcon, (IntPtr)WindowIconLarge, largeIcon);
            SetClassLongPtr(windowHandle, WindowClassLongIcon, largeIcon);
        }

        if (smallIcon != IntPtr.Zero)
        {
            SendMessage(windowHandle, WindowMessageSetIcon, (IntPtr)WindowIconSmall, smallIcon);
            SetClassLongPtr(windowHandle, WindowClassLongSmallIcon, smallIcon);
        }
    }

    private void ReleaseWindowIcons()
    {
        DestroyUniqueIconHandles(_windowSmallIconHandle, _windowLargeIconHandle);
        _windowSmallIconHandle = IntPtr.Zero;
        _windowLargeIconHandle = IntPtr.Zero;
    }

    private static void DestroyUniqueIconHandles(params IntPtr[] iconHandles)
    {
        foreach (var iconHandle in iconHandles.Where(handle => handle != IntPtr.Zero).Distinct())
        {
            DestroyIcon(iconHandle);
        }
    }

    private static void TryWriteWindowDiagnostic(
        string message,
        AppDiagnosticSeverity severity = AppDiagnosticSeverity.Information,
        IReadOnlyDictionary<string, string?>? context = null)
    {
        try
        {
            App.GetService<IAppDiagnostics>().Write(nameof(MainWindow), message, severity, context);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Failed to write window diagnostic. {ex}");
        }
    }

    private static void TryWriteWindowException(
        string operationName,
        Exception exception,
        AppDiagnosticSeverity severity = AppDiagnosticSeverity.Error,
        IReadOnlyDictionary<string, string?>? context = null)
    {
        try
        {
            App.GetService<IAppDiagnostics>().WriteException(nameof(MainWindow), operationName, exception, severity, context);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Failed to write window exception diagnostic. {ex}");
        }
    }

    private static IReadOnlyDictionary<string, string?> DiagnosticContext(params (string Key, string? Value)[] fields)
    {
        var context = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var field in fields)
        {
            if (!string.IsNullOrWhiteSpace(field.Key))
            {
                context[field.Key] = field.Value;
            }
        }

        return context;
    }

    [DllImport("Shell32.dll", EntryPoint = "ExtractIconExW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint ExtractIconEx(
        string fileName,
        int iconIndex,
        IntPtr[] largeIcons,
        IntPtr[] smallIcons,
        uint iconCount);

    [DllImport("User32.dll", SetLastError = true)]
    private static extern IntPtr CopyIcon(IntPtr iconHandle);

    [DllImport("User32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessage(IntPtr windowHandle, int message, IntPtr wParam, IntPtr lParam);

    [DllImport("User32.dll", EntryPoint = "SetClassLongPtrW", SetLastError = true)]
    private static extern IntPtr SetClassLongPtr(IntPtr windowHandle, int index, IntPtr newLong);

    [DllImport("User32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr iconHandle);

    [DllImport("User32.dll")]
    private static extern uint GetSysColor(int colorIndex);

    private void PrepareForClose()
    {
        if (_closeCleanupCompleted)
        {
            return;
        }

        _closeCleanupCompleted = true;
        Activated -= MainWindow_Activated;
        _vsScopeBridgeService.EncodeScriptReceived -= OnVsScopeEncodeScriptReceivedAsync;
        ViewModel.SetupGuideModule.PropertyChanged -= SetupGuideModule_PropertyChanged;
        ViewModel.DashboardModule.PropertyChanged -= DashboardModule_PropertyChanged;
        ViewModel.Jobs.CollectionChanged -= Jobs_CollectionChanged;
        ViewModel.PropertyChanged -= ViewModel_SetupGuideHostPropertyChanged;
        RootLayout.ActualThemeChanged -= RootLayout_ActualThemeChanged;
        RootLayout.SizeChanged -= RootLayout_SizeChanged;
        ShellContentHost.SizeChanged -= ShellContentHost_SizeChanged;
        _uiSettings.ColorValuesChanged -= UiSettings_ColorValuesChanged;
        AppWindow.Closing -= AppWindow_Closing;
        ReleaseWindowIcons();
        _shellSections.ReleaseAll();
        _externalVapourSynthOpenLock.Dispose();
        ViewModel.Dispose();
    }

    [DllImport("User32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShowWindow(IntPtr windowHandle, int command);

    [DllImport("User32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsIconic(IntPtr windowHandle);

    [DllImport("User32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr windowHandle);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int dwAttribute, ref int pvAttribute, int cbAttribute);

    private enum ShellSectionLifetime
    {
        Sticky,
        Recreatable
    }

    private sealed record MainWindowShellSectionDefinition(
        ShellSectionLifetime Lifetime,
        Func<UserControl> CreateControl,
        Action<UserControl, double, Thickness, bool, bool>? ApplyLayout,
        Action<string, MainWindow>? OnLoaded = null,
        Func<string, MainWindow, Task>? OnActivated = null)
    {
    }
}
