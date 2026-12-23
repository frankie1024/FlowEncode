using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FlowEncode.Application;
using FlowEncode.Controls.Shared;
using FlowEncode.Domain;
using FlowEncode.Infrastructure;
using FlowEncode.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.ApplicationModel.DataTransfer;
using Windows.System;

namespace FlowEncode.Controls.Overview;

public sealed partial class OverviewView : UserControl
{
    private bool _interactionsInitialized;
    private bool _isLoaded;
    private bool _selectionSyncInProgress;
    private bool _hasAppliedLayout;
    private bool _lastStackedWorkspace;
    private bool _compactForms;
    private bool _isGpuQualitySpotCheckRunning;
    private OverviewQueueViewModel? _subscribedQueueViewModel;
    private VapourSynthWorkspaceViewModel? _subscribedWorkspaceViewModel;

    internal IOverviewViewHost? Host { get; set; }

    private OverviewViewModel? ViewModel => DataContext as OverviewViewModel;
    private OverviewComposerViewModel? ComposerViewModel => ViewModel?.Composer;
    private OverviewQueueViewModel? QueueViewModel => ViewModel?.Queue;

    public OverviewView()
    {
        InitializeComponent();
        DataContextChanged += OverviewView_DataContextChanged;
        Loaded += OverviewView_Loaded;
        Unloaded += OverviewView_Unloaded;
        OverviewScrollViewer.SizeChanged += OverviewScrollViewer_SizeChanged;
        DraftAv1anParallelWorkersNumberBox.RegisterPropertyChangedCallback(VisibilityProperty, (_, _) => UpdateAdvancedModeGrid());
    }

    public void ApplyLayout(bool stackedWorkspace, bool compactForms, bool stackRateValue, Thickness contentPadding)
    {
        _hasAppliedLayout = true;
        _lastStackedWorkspace = stackedWorkspace;
        _compactForms = compactForms;

        OverviewContentStack.Padding = contentPadding;
        OverviewWorkspaceGrid.ColumnSpacing = stackedWorkspace ? 0 : UiTokens.SpacingL;
        OverviewWorkspaceGrid.RowSpacing = stackedWorkspace ? UiTokens.SpacingL : 0;
        OverviewPrimaryColumn.Width = stackedWorkspace
            ? new GridLength(1, GridUnitType.Star)
            : new GridLength(52, GridUnitType.Star);
        OverviewSecondaryColumn.Width = stackedWorkspace
            ? new GridLength(0)
            : new GridLength(48, GridUnitType.Star);
        OverviewWorkspacePrimaryRow.Height = stackedWorkspace ? GridLength.Auto : new GridLength(1, GridUnitType.Star);
        OverviewWorkspaceSecondaryRow.Height = stackedWorkspace ? GridLength.Auto : new GridLength(0);

        Grid.SetRow(OverviewComposerPanel, 0);
        Grid.SetColumn(OverviewComposerPanel, 0);
        Grid.SetColumnSpan(OverviewComposerPanel, 1);
        Grid.SetRow(OverviewQueuePanel, stackedWorkspace ? 1 : 0);
        Grid.SetColumn(OverviewQueuePanel, stackedWorkspace ? 0 : 1);
        Grid.SetColumnSpan(OverviewQueuePanel, stackedWorkspace ? 2 : 1);

        OverviewComposerScrollViewer.VerticalScrollBarVisibility = stackedWorkspace
            ? ScrollBarVisibility.Disabled
            : ScrollBarVisibility.Auto;

        UpdateOverviewWorkspaceHeight(stackedWorkspace);

        QueueActionBar.IsStacked = compactForms;
        ConfigureThreeItemGrid(DraftEncoderRatePresetGrid, DraftRateColumn, DraftPresetColumn, DraftRateControlComboBox, DraftPresetComboBox, compactForms);
        ConfigureTwoItemGrid(DraftTuneProfileGrid, DraftProfileColumn, DraftProfileComboBox, compactForms, new GridLength(1, GridUnitType.Star));
        DraftTuneProfileGrid.RowSpacing = compactForms ? UiTokens.SpacingS : 0;
        ConfigureTwoItemGrid(DraftRateValueGrid, DraftRateValueInputColumn, DraftRateValueEditorHost, compactForms, new GridLength(188));
        DraftRateValueGrid.RowSpacing = compactForms ? UiTokens.SpacingS : 0;
        ConfigureTwoItemGrid(OverviewTemplateActionGrid, OverviewTemplateActionSecondaryColumn, SaveCurrentConfigurationButton, compactForms, GridLength.Auto);
        OverviewTemplateActionGrid.RowSpacing = compactForms ? UiTokens.SpacingS : 0;
        UpdateAdvancedModeGrid();
    }

    private void UpdateAdvancedModeGrid()
    {
        var showWorkers = DraftAv1anParallelWorkersNumberBox.Visibility == Visibility.Visible;
        if (_compactForms)
        {
            DraftEncodingModeGrid.ColumnSpacing = 0;
            DraftEncodingModeGrid.RowSpacing = UiTokens.SpacingS;
            DraftOutputFormatColumn.Width = new GridLength(1, GridUnitType.Star);
            DraftEncodingModeColumn.Width = new GridLength(0);
            DraftParallelWorkersColumn.Width = new GridLength(0);
            Grid.SetRow(DraftOutputFormatComboBox, 0);
            Grid.SetColumn(DraftOutputFormatComboBox, 0);
            Grid.SetRow(DraftVideoEncodingModeComboBox, 1);
            Grid.SetColumn(DraftVideoEncodingModeComboBox, 0);
            Grid.SetRow(DraftAv1anParallelWorkersNumberBox, 2);
            Grid.SetColumn(DraftAv1anParallelWorkersNumberBox, 0);
            return;
        }

        DraftEncodingModeGrid.ColumnSpacing = UiTokens.SpacingS;
        DraftEncodingModeGrid.RowSpacing = 0;
        DraftOutputFormatColumn.Width = new GridLength(1, GridUnitType.Star);
        DraftEncodingModeColumn.Width = new GridLength(1, GridUnitType.Star);
        DraftParallelWorkersColumn.Width = showWorkers ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        Grid.SetRow(DraftOutputFormatComboBox, 0);
        Grid.SetColumn(DraftOutputFormatComboBox, 0);
        Grid.SetRow(DraftVideoEncodingModeComboBox, 0);
        Grid.SetColumn(DraftVideoEncodingModeComboBox, 1);
        Grid.SetRow(DraftAv1anParallelWorkersNumberBox, 0);
        Grid.SetColumn(DraftAv1anParallelWorkersNumberBox, showWorkers ? 2 : 0);
    }

    private void OverviewView_Loaded(object sender, RoutedEventArgs e)
    {
        if (!_interactionsInitialized)
        {
            _interactionsInitialized = true;
            SourcePathTextBox.AddHandler(UIElement.DoubleTappedEvent, new DoubleTappedEventHandler(SourcePathTextBox_DoubleTapped), true);
            OutputPathTextBox.AddHandler(UIElement.DoubleTappedEvent, new DoubleTappedEventHandler(OutputPathTextBox_DoubleTapped), true);
            JobsList.AddHandler(UIElement.KeyDownEvent, new KeyEventHandler(JobsList_KeyDown), true);
        }

        _isLoaded = true;
        AttachQueueViewModel(QueueViewModel);
        AttachWorkspaceViewModel(App.GetService<VapourSynthWorkspaceViewModel>());
        UpdateSelectedJobProgressVisualState();
        if (_hasAppliedLayout)
        {
            ScheduleOverviewWorkspaceHeightRefresh(_lastStackedWorkspace);
        }
    }

    private void OverviewView_Unloaded(object sender, RoutedEventArgs e)
    {
        _isLoaded = false;
        _lastProgressVisualState = null;
        AttachQueueViewModel(null);
        AttachWorkspaceViewModel(null);
    }

    private void AttachWorkspaceViewModel(VapourSynthWorkspaceViewModel? workspaceViewModel)
    {
        if (ReferenceEquals(_subscribedWorkspaceViewModel, workspaceViewModel))
        {
            UpdatePreviewActionBanner();
            return;
        }

        if (_subscribedWorkspaceViewModel is not null)
        {
            _subscribedWorkspaceViewModel.PropertyChanged -= WorkspaceViewModel_PropertyChanged;
        }

        _subscribedWorkspaceViewModel = workspaceViewModel;
        if (_subscribedWorkspaceViewModel is not null)
        {
            _subscribedWorkspaceViewModel.PropertyChanged += WorkspaceViewModel_PropertyChanged;
        }

        UpdatePreviewActionBanner();
    }

    private void WorkspaceViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName)
            || e.PropertyName is nameof(VapourSynthWorkspaceViewModel.IsScriptActionRunning)
                or nameof(VapourSynthWorkspaceViewModel.ScriptActionStatusText))
        {
            DispatcherQueue.TryEnqueue(UpdatePreviewActionBanner);
        }
    }

    private void UpdatePreviewActionBanner()
    {
        var workspace = _subscribedWorkspaceViewModel;
        var isRunning = workspace is { IsScriptActionRunning: true };
        PreviewActionStatusBanner.Visibility = isRunning ? Visibility.Visible : Visibility.Collapsed;
        PreviewActionProgressRing.IsActive = isRunning;
        PreviewActionStatusText.Text = isRunning ? workspace!.ScriptActionStatusText : string.Empty;
    }

    private void OverviewView_DataContextChanged(FrameworkElement sender, DataContextChangedEventArgs args)
    {
        AttachQueueViewModel((args.NewValue as OverviewViewModel)?.Queue);
        UpdateSelectedJobProgressVisualState();
    }

    private void AttachQueueViewModel(OverviewQueueViewModel? queueViewModel)
    {
        if (ReferenceEquals(_subscribedQueueViewModel, queueViewModel))
        {
            return;
        }

        if (_subscribedQueueViewModel is not null)
        {
            _subscribedQueueViewModel.PropertyChanged -= QueueViewModel_PropertyChanged;
        }

        _subscribedQueueViewModel = queueViewModel;
        if (_subscribedQueueViewModel is not null)
        {
            _subscribedQueueViewModel.PropertyChanged += QueueViewModel_PropertyChanged;
        }
    }

    private void QueueViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName)
            || e.PropertyName is nameof(OverviewQueueViewModel.SelectedJobPresentationState)
                or nameof(OverviewQueueViewModel.SelectedJob))
        {
            UpdateSelectedJobProgressVisualState();
        }
    }

    private string? _lastProgressVisualState;

    private void UpdateSelectedJobProgressVisualState()
    {
        var state = _subscribedQueueViewModel?.SelectedJobPresentationState ?? TaskPresentationState.Idle;
        var visualState = state switch
        {
            TaskPresentationState.Running or TaskPresentationState.Canceling => "RunningProgress",
            TaskPresentationState.Completed => "CompletedProgress",
            TaskPresentationState.Failed => "FailedProgress",
            TaskPresentationState.Cancelled => "CancelledProgress",
            _ => "DefaultProgress"
        };
        if (_isLoaded && string.Equals(_lastProgressVisualState, visualState, StringComparison.Ordinal))
        {
            return;
        }

        if (VisualStateManager.GoToState(this, visualState, false) && _isLoaded)
        {
            _lastProgressVisualState = visualState;
        }
    }

    private void OverviewScrollViewer_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (!_isLoaded || !_hasAppliedLayout)
        {
            return;
        }

        ScheduleOverviewWorkspaceHeightRefresh(_lastStackedWorkspace);
    }

    private async void BrowseSourceButton_Click(object sender, RoutedEventArgs e)
    {
        await RunGuardedAsync(nameof(BrowseSourceButton_Click), PickSourceFileAsync);
    }

    private async void SourcePathTextBox_DoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        e.Handled = true;
        await RunGuardedAsync(nameof(SourcePathTextBox_DoubleTapped), PickSourceFileAsync);
    }

    private async Task PickSourceFileAsync()
    {
        var composerViewModel = ComposerViewModel;
        if (composerViewModel is null)
        {
            return;
        }

        var filePath = WindowInteractionHelper.PickFilteredFilePath(
            WindowInteractionHelper.GetMainWindowHandle(),
            composerViewModel.Texts.SourceHeader,
            composerViewModel.SourcePath,
            composerViewModel.Texts.SupportedSourceFileTypeDescription(InputSourceSupport.PreferredPickerPattern),
            InputSourceSupport.PreferredPickerPattern,
            composerViewModel.Texts.AllFilesTypeDescription);

        if (!string.IsNullOrWhiteSpace(filePath))
        {
            await WindowInteractionHelper.ApplyPickedPathAsync(SourcePathTextBox, filePath, path => composerViewModel.SourcePath = path);
        }
    }

    private async void BrowseOutputButton_Click(object sender, RoutedEventArgs e)
    {
        await RunGuardedAsync(nameof(BrowseOutputButton_Click), PickOutputFolderAsync);
    }

    private async void OutputPathTextBox_DoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        e.Handled = true;
        await RunGuardedAsync(nameof(OutputPathTextBox_DoubleTapped), PickOutputFolderAsync);
    }

    private async Task PickOutputFolderAsync()
    {
        var composerViewModel = ComposerViewModel;
        if (composerViewModel is null)
        {
            return;
        }

        var dialogPath = string.IsNullOrWhiteSpace(composerViewModel.OutputPath)
            ? composerViewModel.SourcePath
            : composerViewModel.OutputPath;
        var folderPath = WindowInteractionHelper.PickFolderPath(
            WindowInteractionHelper.GetMainWindowHandle(),
            composerViewModel.Texts.ChooseFolderButton,
            dialogPath);
        if (folderPath is not null)
        {
            await WindowInteractionHelper.ApplyPickedPathAsync(OutputPathTextBox, folderPath, path => composerViewModel.OutputPath = path);
        }
    }

    private async void QueueOnlyButton_Click(object sender, RoutedEventArgs e)
    {
        await RunGuardedAsync(
            nameof(QueueOnlyButton_Click),
            () => QueueCurrentJobWithConfirmationAsync(startImmediately: false),
            ComposerViewModel?.Texts.ErrorCannotQueueTitle);
    }

    private async void QueueJobButton_Click(object sender, RoutedEventArgs e)
    {
        await RunGuardedAsync(
            nameof(QueueJobButton_Click),
            () => QueueCurrentJobWithConfirmationAsync(startImmediately: true),
            ComposerViewModel?.Texts.ErrorCannotQueueTitle);
    }

    private void OutputNamingQuickButton_Click(object sender, RoutedEventArgs e)
    {
        var composerViewModel = ComposerViewModel;
        if (composerViewModel is null || sender is not FrameworkElement anchor)
        {
            return;
        }

        var flyout = NamingAndPreflightDialogs.BuildQuickNamingFlyout(
            composerViewModel.Texts,
            composerViewModel.OutputNamingDisplayText,
            template => composerViewModel.ApplyOutputNamingTemplateAndSave(template),
            async () =>
            {
                var updated = await NamingAndPreflightDialogs.ShowOutputNamingDialogAsync(
                    XamlRoot,
                    ActualTheme,
                    composerViewModel.Texts,
                    composerViewModel.OutputNamingTemplateText,
                    nameof(OverviewView));
                if (updated is not null)
                {
                    composerViewModel.ApplyOutputNamingTemplateAndSave(updated);
                }
            });
        flyout.ShowAt(anchor);
    }

    private void ToggleVideoPreflightButton_Click(object sender, RoutedEventArgs e)
    {
        var composerViewModel = ComposerViewModel;
        if (composerViewModel is null)
        {
            return;
        }

        composerViewModel.IsVideoPreflightExpanded = !composerViewModel.IsVideoPreflightExpanded;
    }

    private void FixVideoPreflightIssueButton_Click(object sender, RoutedEventArgs e)
    {
        if (ComposerViewModel is { } composerViewModel && sender is FrameworkElement { Tag: EncodePreflightFixKind fixKind })
        {
            composerViewModel.ApplyVideoPreflightFix(fixKind);
        }
    }

    private void FixAllVideoPreflightButton_Click(object sender, RoutedEventArgs e)
    {
        ComposerViewModel?.ApplyAllVideoPreflightFixes();
    }

    private async void OverviewTemplatePicker_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        await RunGuardedAsync(
            nameof(OverviewTemplatePicker_SelectionChanged),
            async () =>
            {
                var composerViewModel = ComposerViewModel;
                if (_selectionSyncInProgress || composerViewModel is null)
                {
                    return;
                }

                if (OverviewTemplatePicker.SelectedItem is not SavedTemplate template)
                {
                    return;
                }

                RunWithTemplateSelectionSync(() =>
                {
                    SavedTemplatesQuickSelect.SelectedItem = template;
                });

                await composerViewModel.ApplyUserTemplateToEncodingDraftAsync(template);
            });
    }

    private async void SaveCurrentConfigurationButton_Click(object sender, RoutedEventArgs e)
    {
        await RunGuardedAsync(
            nameof(SaveCurrentConfigurationButton_Click),
            async () =>
            {
                var composerViewModel = ComposerViewModel;
                if (composerViewModel is null)
                {
                    return;
                }

                var nameTextBox = new TextBox
                {
                    Header = composerViewModel.Texts.TemplateNameHeader,
                    Text = composerViewModel.DraftTemplateName ?? string.Empty
                };

                var notesTextBox = new TextBox
                {
                    Header = composerViewModel.Texts.TemplateNotesHeader,
                    AcceptsReturn = true,
                    MinHeight = 96,
                    Text = composerViewModel.DraftTemplateNotes ?? string.Empty,
                    TextWrapping = TextWrapping.Wrap
                };

                var dialog = new ContentDialog
                {
                    Title = composerViewModel.Texts.SaveCurrentConfigurationButton,
                    Content = new StackPanel
                    {
                        Spacing = UiTokens.SpacingM,
                        Children =
                        {
                            nameTextBox,
                            notesTextBox
                        }
                    },
                    PrimaryButtonText = composerViewModel.Texts.SaveButton,
                    CloseButtonText = composerViewModel.Texts.CancelButton,
                    DefaultButton = ContentDialogButton.Primary,
                    XamlRoot = XamlRoot,
                    RequestedTheme = ActualTheme
                };

                if (await WindowInteractionHelper.ShowContentDialogAsync(dialog, nameof(OverviewView)) != ContentDialogResult.Primary)
                {
                    return;
                }

                var normalizedTemplateName = nameTextBox.Text?.Trim() ?? string.Empty;
                if (string.IsNullOrWhiteSpace(normalizedTemplateName))
                {
                    await ShowMessageAsync(composerViewModel.Texts.ErrorCannotSaveTemplateTitle, composerViewModel.Texts.EmptyTemplateNameMessage);
                    return;
                }

                var existingTemplate = composerViewModel.FindUserTemplateByName(normalizedTemplateName);
                if (existingTemplate?.IsPinned == true)
                {
                    await ShowMessageAsync(composerViewModel.Texts.ErrorCannotSaveTemplateTitle, composerViewModel.Texts.PinnedTemplateLockedMessage);
                    return;
                }

                if (existingTemplate is not null)
                {
                    var overwriteConfirmed = await ShowConfirmationAsync(
                        composerViewModel.Texts.OverwriteTemplateTitle,
                        composerViewModel.Texts.OverwriteTemplateMessage(normalizedTemplateName),
                        composerViewModel.Texts.OverwriteButton,
                        composerViewModel.Texts.CancelButton);
                    if (!overwriteConfirmed)
                    {
                        return;
                    }
                }

                try
                {
                    var savedTemplate = await composerViewModel.SaveEncodingDraftAsTemplateAsync(
                        normalizedTemplateName,
                        notesTextBox.Text ?? string.Empty,
                        existingTemplate?.Id);
                    if (savedTemplate is null)
                    {
                        await ShowMessageAsync(composerViewModel.Texts.ErrorCannotSaveTemplateTitle, composerViewModel.Texts.IncompleteTemplateMessage);
                        return;
                    }

                    var refreshedTemplate = composerViewModel.UserTemplates
                        .FirstOrDefault(item => string.Equals(item.Id, savedTemplate.Id, StringComparison.OrdinalIgnoreCase));
                    RunWithTemplateSelectionSync(() =>
                    {
                        OverviewTemplatePicker.SelectedItem = refreshedTemplate;
                        SavedTemplatesQuickSelect.SelectedItem = refreshedTemplate;
                    });
                }
                catch (Exception ex)
                {
                    TryWriteDiagnostic($"Failed to save template from save-as dialog. {ex.GetType().Name}: {ex.Message}");
                    await ShowMessageAsync(composerViewModel.Texts.ErrorSaveFailedTitle, ex.Message);
                }
            },
            ComposerViewModel?.Texts.ErrorSaveFailedTitle);
    }

    private async void ImportHdrButton_Click(object sender, RoutedEventArgs e)
    {
        await RunGuardedAsync(
            nameof(ImportHdrButton_Click),
            async () =>
            {
                var composerViewModel = ComposerViewModel;
                if (composerViewModel is null)
                {
                    return;
                }

                var inputTextBox = new TextBox
                {
                    Header = composerViewModel.Texts.ImportHdrDialogDescription,
                    AcceptsReturn = true,
                    MinHeight = 180,
                    PlaceholderText = composerViewModel.Texts.ImportHdrDialogPlaceholder,
                    TextWrapping = TextWrapping.Wrap
                };

                var dialog = new ContentDialog
                {
                    Title = composerViewModel.Texts.ImportHdrDialogTitle,
                    Content = inputTextBox,
                    PrimaryButtonText = composerViewModel.Texts.ImportButton,
                    CloseButtonText = composerViewModel.Texts.CancelButton,
                    DefaultButton = ContentDialogButton.Primary,
                    XamlRoot = XamlRoot,
                    RequestedTheme = ActualTheme
                };

                if (await WindowInteractionHelper.ShowContentDialogAsync(dialog, nameof(OverviewView)) != ContentDialogResult.Primary)
                {
                    return;
                }

                var error = composerViewModel.ImportHdrParametersFromText(inputTextBox.Text);
                if (!string.IsNullOrWhiteSpace(error))
                {
                    await ShowMessageAsync(composerViewModel.Texts.ErrorImportFailedTitle, error);
                }
            },
            ComposerViewModel?.Texts.ErrorImportFailedTitle);
    }

    private async void SavedTemplatesQuickSelect_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        await RunGuardedAsync(
            nameof(SavedTemplatesQuickSelect_SelectionChanged),
            async () =>
            {
                var composerViewModel = ComposerViewModel;
                if (_selectionSyncInProgress || composerViewModel is null)
                {
                    return;
                }

                if (SavedTemplatesQuickSelect.SelectedItem is not SavedTemplate template)
                {
                    return;
                }

                RunWithTemplateSelectionSync(() => OverviewTemplatePicker.SelectedItem = template);
                await composerViewModel.ApplyUserTemplateToEncodingDraftAsync(template);
            });
    }

    private async void StartQueuedJobMenuItem_Click(object sender, RoutedEventArgs e)
    {
        await RunGuardedAsync(
            nameof(StartQueuedJobMenuItem_Click),
            async () =>
            {
                var queueViewModel = QueueViewModel;
                if (!TryGetJobFromMenu(sender, out var job) || queueViewModel is null)
                {
                    return;
                }

                SelectQueueJobForSingleAction(job);
                var error = queueViewModel.StartJobNow(job);
                if (!string.IsNullOrWhiteSpace(error))
                {
                    await ShowMessageAsync(queueViewModel.Texts.ErrorCannotStartTitle, error);
                }
            },
            QueueViewModel?.Texts.ErrorCannotStartTitle);
    }

    private async void AbortJobMenuItem_Click(object sender, RoutedEventArgs e)
    {
        await RunGuardedAsync(
            nameof(AbortJobMenuItem_Click),
            async () =>
            {
                var queueViewModel = QueueViewModel;
                if (!TryGetJobFromMenu(sender, out var job) || queueViewModel is null || !job.CanCancel)
                {
                    return;
                }

                SelectQueueJobForSingleAction(job);
                var confirmed = await ShowConfirmationAsync(
                    queueViewModel.Texts.ConfirmCancelJobTitle,
                    queueViewModel.Texts.ConfirmCancelJobMessage(job.SourceFileName, job.State),
                    queueViewModel.Texts.ConfirmCancelJobButton,
                    queueViewModel.Texts.CancelButton,
                    ContentDialogButton.Close);

                if (!confirmed)
                {
                    return;
                }

                await queueViewModel.CancelJobAsync(job);
            },
            QueueViewModel?.Texts.ErrorCannotCancelTitle);
    }

    private async void RestartJobMenuItem_Click(object sender, RoutedEventArgs e)
    {
        await RunGuardedAsync(
            nameof(RestartJobMenuItem_Click),
            async () =>
            {
                var queueViewModel = QueueViewModel;
                if (!TryGetJobFromMenu(sender, out var job) || queueViewModel is null)
                {
                    return;
                }

                SelectQueueJobForSingleAction(job);
                var error = await queueViewModel.RestartJobAsync(job);
                if (!string.IsNullOrWhiteSpace(error))
                {
                    await ShowMessageAsync(queueViewModel.Texts.ErrorCannotRestartTitle, error);
                }
            },
            QueueViewModel?.Texts.ErrorCannotRestartTitle);
    }

    private async void DeleteJobMenuItem_Click(object sender, RoutedEventArgs e)
    {
        await RunGuardedAsync(
            nameof(DeleteJobMenuItem_Click),
            async () =>
            {
                var queueViewModel = QueueViewModel;
                if (!TryGetJobFromMenu(sender, out var job) || queueViewModel is null)
                {
                    return;
                }

                SelectQueueJobForSingleAction(job);
                var error = queueViewModel.RemoveJob(job);
                if (!string.IsNullOrWhiteSpace(error))
                {
                    await ShowMessageAsync(queueViewModel.Texts.ErrorCannotDeleteTitle, error);
                    return;
                }

                SyncListSelectionFromViewModel();
            },
            QueueViewModel?.Texts.ErrorCannotDeleteTitle);
    }

    private void ClearQueueSelectionButton_Click(object sender, RoutedEventArgs e)
    {
        JobsList.SelectedItems.Clear();
        JobsList.SelectedItem = null;
        SyncSelectedQueueJobs();
    }

    private void SelectAllQueueJobsButton_Click(object sender, RoutedEventArgs e)
    {
        JobsList.SelectAll();
        SyncSelectedQueueJobs();
    }

    private void InvertQueueSelectionButton_Click(object sender, RoutedEventArgs e)
    {
        var selectedJobs = JobsList.SelectedItems
            .OfType<EncodingJobItemViewModel>()
            .ToHashSet();

        JobsList.SelectedItems.Clear();
        var queueViewModel = QueueViewModel;
        if (queueViewModel is null)
        {
            return;
        }

        foreach (var job in queueViewModel.Jobs)
        {
            if (!selectedJobs.Contains(job))
            {
                JobsList.SelectedItems.Add(job);
            }
        }

        SyncSelectedQueueJobs();
    }

    private async void StartSelectedJobsButton_Click(object sender, RoutedEventArgs e)
    {
        await RunGuardedAsync(
            nameof(StartSelectedJobsButton_Click),
            StartSelectedQueueJobsAsync,
            QueueViewModel?.Texts.ErrorCannotStartTitle);
    }

    private async void CancelSelectedJobsButton_Click(object sender, RoutedEventArgs e)
    {
        await RunGuardedAsync(
            nameof(CancelSelectedJobsButton_Click),
            async () =>
            {
                var queueViewModel = QueueViewModel;
                if (queueViewModel is null)
                {
                    return;
                }

                SyncSelectedQueueJobs();
                if (queueViewModel.SelectedQueueJobCount == 0)
                {
                    await ShowMessageAsync(queueViewModel.Texts.ErrorCannotCancelTitle, queueViewModel.Texts.NoSelectedJobsError);
                    return;
                }

                var confirmed = await ShowConfirmationAsync(
                    queueViewModel.Texts.ConfirmCancelSelectedJobsTitle,
                    queueViewModel.Texts.ConfirmCancelSelectedJobsMessage(
                        queueViewModel.SelectedQueueJobCount,
                        queueViewModel.SelectedCancelableQueueJobCount,
                        queueViewModel.SelectedRunningJobCount,
                        queueViewModel.SelectedQueuedJobCount),
                    queueViewModel.Texts.ConfirmCancelSelectedJobsButton,
                    queueViewModel.Texts.CancelButton,
                    ContentDialogButton.Close);

                if (!confirmed)
                {
                    return;
                }

                var error = queueViewModel.CancelSelectedJobs();
                if (!string.IsNullOrWhiteSpace(error))
                {
                    await ShowMessageAsync(queueViewModel.Texts.ErrorCannotCancelTitle, error);
                }
            },
            QueueViewModel?.Texts.ErrorCannotCancelTitle);
    }

    private async void DeleteSelectedJobsButton_Click(object sender, RoutedEventArgs e)
    {
        await RunGuardedAsync(
            nameof(DeleteSelectedJobsButton_Click),
            DeleteSelectedQueueJobsAsync,
            QueueViewModel?.Texts.ErrorCannotDeleteTitle);
    }

    private async void JobsList_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        await RunGuardedAsync(
            nameof(JobsList_KeyDown),
            async () =>
            {
                if (ShouldIgnoreQueueShortcut())
                {
                    return;
                }

                switch (e.Key)
                {
                    case VirtualKey.Enter:
                        e.Handled = true;
                        if (JobsList.SelectedItems.Count > 1)
                        {
                            await StartSelectedQueueJobsAsync();
                        }
                        else
                        {
                            await StartCurrentQueueJobAsync();
                        }

                        break;
                    case VirtualKey.Delete:
                        e.Handled = true;
                        if (JobsList.SelectedItems.Count > 1)
                        {
                            await DeleteSelectedQueueJobsAsync();
                        }
                        else
                        {
                            await DeleteCurrentQueueJobAsync();
                        }

                        break;
                    case VirtualKey.Escape:
                        if (JobsList.SelectedItems.Count > 1)
                        {
                            e.Handled = true;
                            var first = JobsList.SelectedItems[0];
                            JobsList.SelectedItems.Clear();
                            JobsList.SelectedItem = first;
                            SyncSelectedQueueJobs();
                        }

                        break;
                }
            });
    }

    private async Task StartCurrentQueueJobAsync()
    {
        var queueViewModel = QueueViewModel;
        if (queueViewModel is null)
        {
            return;
        }

        var job = GetCurrentQueueJobSelection();
        if (job is not null)
        {
            SelectQueueJobForSingleAction(job);
        }

        var error = queueViewModel.StartJobNow(job);
        if (!string.IsNullOrWhiteSpace(error))
        {
            await ShowMessageAsync(queueViewModel.Texts.ErrorCannotStartTitle, error);
        }
    }

    private async Task StartSelectedQueueJobsAsync()
    {
        var queueViewModel = QueueViewModel;
        if (queueViewModel is null)
        {
            return;
        }

        SyncSelectedQueueJobs();
        var error = queueViewModel.StartSelectedJobsNow();
        if (!string.IsNullOrWhiteSpace(error))
        {
            await ShowMessageAsync(queueViewModel.Texts.ErrorCannotStartTitle, error);
        }
    }

    private async Task DeleteCurrentQueueJobAsync()
    {
        var queueViewModel = QueueViewModel;
        if (queueViewModel is null)
        {
            return;
        }

        var job = GetCurrentQueueJobSelection();
        if (job is not null)
        {
            SelectQueueJobForSingleAction(job);
        }

        var error = queueViewModel.RemoveJob(job);
        if (!string.IsNullOrWhiteSpace(error))
        {
            await ShowMessageAsync(queueViewModel.Texts.ErrorCannotDeleteTitle, error);
            return;
        }

        SyncListSelectionFromViewModel();
    }

    private async Task DeleteSelectedQueueJobsAsync()
    {
        var queueViewModel = QueueViewModel;
        if (queueViewModel is null)
        {
            return;
        }

        SyncSelectedQueueJobs();
        if (queueViewModel.SelectedQueueJobCount == 0)
        {
            await ShowMessageAsync(queueViewModel.Texts.ErrorCannotDeleteTitle, queueViewModel.Texts.NoSelectedJobsError);
            return;
        }

        var confirmed = await ShowConfirmationAsync(
            queueViewModel.Texts.ConfirmDeleteSelectedJobsTitle,
            queueViewModel.Texts.ConfirmDeleteSelectedJobsMessage(
                queueViewModel.SelectedQueueJobCount,
                queueViewModel.SelectedRemovableQueueJobCount,
                queueViewModel.SelectedRunningJobCount),
            queueViewModel.Texts.ConfirmDeleteSelectedJobsButton,
            queueViewModel.Texts.CancelButton,
            ContentDialogButton.Close);

        if (!confirmed)
        {
            return;
        }

        var error = queueViewModel.RemoveSelectedJobs();
        if (!string.IsNullOrWhiteSpace(error))
        {
            await ShowMessageAsync(queueViewModel.Texts.ErrorCannotDeleteTitle, error);
            return;
        }

        SyncListSelectionFromViewModel();
    }

    private bool ShouldIgnoreQueueShortcut()
    {
        var focusedElement = FocusManager.GetFocusedElement(XamlRoot);
        return focusedElement is TextBox
            or PasswordBox
            or RichEditBox
            or ComboBox
            or NumberBox;
    }

    private void JobsList_ContextRequested(UIElement sender, ContextRequestedEventArgs args)
    {
        var job = FindJobFromSource(args.OriginalSource as DependencyObject) ?? GetCurrentQueueJobSelection();
        if (job is null || ViewModel?.Texts is not { } texts)
        {
            return;
        }

        var flyout = JobsList.SelectedItems.Count > 1
            ? BuildBatchContextMenu(texts)
            : BuildJobContextMenu(job, texts);
        var anchor = ResolveJobContextMenuAnchor(args.OriginalSource as DependencyObject, job);
        if (args.TryGetPosition(anchor, out var position))
        {
            flyout.ShowAt(anchor, new FlyoutShowOptions { Position = position });
        }
        else
        {
            flyout.ShowAt(anchor);
        }

        args.Handled = true;
    }

    private EncodingJobItemViewModel? FindJobFromSource(DependencyObject? source)
    {
        while (source is not null)
        {
            if (source is FrameworkElement { DataContext: EncodingJobItemViewModel job })
            {
                return job;
            }

            if (source is ListViewItem)
            {
                break;
            }

            source = VisualTreeHelper.GetParent(source);
        }

        return null;
    }

    private FrameworkElement ResolveJobContextMenuAnchor(DependencyObject? source, EncodingJobItemViewModel job)
    {
        while (source is not null)
        {
            if (source is FrameworkElement { DataContext: EncodingJobItemViewModel } element)
            {
                return element;
            }

            if (source is ListViewItem item)
            {
                return item;
            }

            source = VisualTreeHelper.GetParent(source);
        }

        return JobsList.ContainerFromItem(job) as FrameworkElement ?? JobsList;
    }

    private MenuFlyout BuildJobContextMenu(EncodingJobItemViewModel job, AppText texts)
    {
        var flyout = new MenuFlyout();

        flyout.Items.Add(CreateMenuItem(texts.JobMenuStart, Symbol.Play, StartQueuedJobMenuItem_Click, job, job.CanStart));
        flyout.Items.Add(new MenuFlyoutSeparator());
        flyout.Items.Add(CreateMenuItem(texts.JobMenuCancel, Symbol.Cancel, AbortJobMenuItem_Click, job, job.CanCancel));
        flyout.Items.Add(new MenuFlyoutSeparator());
        var hasSourceForCompare = !string.IsNullOrWhiteSpace(job.SourcePath)
            && (job.EncodedSourceScriptSnapshot is not null || File.Exists(job.SourcePath));
        var jobCanCompareWithSource = job.State == EncodingJobState.Completed
            && hasSourceForCompare
            && !string.IsNullOrWhiteSpace(job.OutputPath)
            && File.Exists(job.OutputPath);
        var isPreviewBusy = (_subscribedWorkspaceViewModel ?? App.GetService<VapourSynthWorkspaceViewModel>()).IsScriptActionRunning;
        var compareLabel = jobCanCompareWithSource && isPreviewBusy
            ? texts.JobMenuCompareWithSourceBusy
            : texts.JobMenuCompareWithSource;
        var compareMenuItem = CreateMenuItem(
            compareLabel,
            Symbol.View,
            CompareJobWithSourceMenuItem_Click,
            job,
            jobCanCompareWithSource && !isPreviewBusy);
        if (jobCanCompareWithSource && isPreviewBusy)
        {
            ToolTipService.SetToolTip(compareMenuItem, texts.JobMenuCompareWithSourceBusyToolTip);
        }
        flyout.Items.Add(compareMenuItem);
        var jobCanGpuQualityCheck = job.State == EncodingJobState.Completed
            && !string.IsNullOrWhiteSpace(job.SourcePath)
            && File.Exists(job.SourcePath)
            && !string.IsNullOrWhiteSpace(job.OutputPath)
            && File.Exists(job.OutputPath);
        flyout.Items.Add(CreateMenuItem(
            texts.JobMenuGpuQualityCheck,
            Symbol.Scan,
            GpuQualityCheckMenuItem_Click,
            job,
            jobCanGpuQualityCheck));
        flyout.Items.Add(new MenuFlyoutSeparator());
        flyout.Items.Add(CreateMenuItem(texts.JobMenuRestart, Symbol.Refresh, RestartJobMenuItem_Click, job, job.CanRestart));
        flyout.Items.Add(CreateMenuItem(texts.JobMenuDelete, Symbol.Delete, DeleteJobMenuItem_Click, job, job.CanRemove));

        return flyout;
    }

    private async void CompareJobWithSourceMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuFlyoutItem { CommandParameter: EncodingJobItemViewModel job })
        {
            return;
        }

        await OpenJobComparePreviewAsync(job, initialFrameNumber: null);
    }

    private async void SelectedJobGpuQualityCheckButton_Click(object sender, RoutedEventArgs e)
    {
        var job = QueueViewModel?.SelectedJob;
        if (job is null)
        {
            return;
        }

        await RunGuardedAsync(nameof(SelectedJobGpuQualityCheckButton_Click), () => RunGpuQualitySpotCheckAsync(job));
    }

    private async void GpuQualityCheckMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuFlyoutItem { CommandParameter: EncodingJobItemViewModel job })
        {
            return;
        }

        await RunGuardedAsync(nameof(GpuQualityCheckMenuItem_Click), () => RunGpuQualitySpotCheckAsync(job));
    }

    private async Task OpenJobComparePreviewAsync(EncodingJobItemViewModel job, int? initialFrameNumber)
    {
        var hasSourceForCompare = !string.IsNullOrWhiteSpace(job.SourcePath)
            && (job.EncodedSourceScriptSnapshot is not null || File.Exists(job.SourcePath));
        if (!hasSourceForCompare
            || string.IsNullOrWhiteSpace(job.OutputPath)
            || !File.Exists(job.OutputPath))
        {
            return;
        }

        var mainWindow = App.GetService<MainWindow>();
        var texts = ViewModel?.Texts ?? mainWindow.ViewModel.Texts;
        var workspaceViewModel = _subscribedWorkspaceViewModel ?? App.GetService<VapourSynthWorkspaceViewModel>();
        if (workspaceViewModel.IsScriptActionRunning)
        {
            await ShowMessageAsync(texts.JobMenuCompareWithSource, texts.JobMenuCompareWithSourceBusyToolTip);
            return;
        }

        var sourceFileName = Path.GetFileName(job.SourcePath);
        var isVapourSynthSource = job.EncodedSourceScriptSnapshot is not null
            || Path.GetExtension(job.SourcePath).Equals(".vpy", StringComparison.OrdinalIgnoreCase)
            || Path.GetExtension(job.SourcePath).Equals(".py", StringComparison.OrdinalIgnoreCase);
        await mainWindow.OpenQuickComparePreviewAsync(
            job.SourcePath,
            job.OutputPath,
            texts.CompareSourceOutputLabel(sourceFileName),
            texts.CompareEncodedOutputLabel(Path.GetFileName(job.OutputPath)),
            sourceAScriptSnapshot: job.EncodedSourceScriptSnapshot,
            preferredOutputIndexA: 0,
            labelFiltered: isVapourSynthSource ? texts.CompareFilteredOutputLabel(sourceFileName) : null,
            encodingProfile: job.Request.Profile,
            initialFrameNumber: initialFrameNumber);
    }

    private async Task RunGpuQualitySpotCheckAsync(EncodingJobItemViewModel job)
    {
        if (_isGpuQualitySpotCheckRunning)
        {
            return;
        }

        _isGpuQualitySpotCheckRunning = true;
        try
        {
            await RunGpuQualitySpotCheckCoreAsync(job);
        }
        finally
        {
            _isGpuQualitySpotCheckRunning = false;
        }
    }

    private async Task RunGpuQualitySpotCheckCoreAsync(EncodingJobItemViewModel job)
    {
        var texts = ViewModel?.Texts ?? App.GetService<MainWindow>().ViewModel.Texts;
        if (job.State != EncodingJobState.Completed
            || string.IsNullOrWhiteSpace(job.OutputPath)
            || !File.Exists(job.OutputPath))
        {
            return;
        }

        var runner = App.GetService<IGpuQualitySpotCheckRunner>();
        if (runner.GetUnsupportedSourceReason(job.SourcePath, texts.Language) is { } unsupportedReason)
        {
            await ShowMessageAsync(texts.GpuQualityCheckTitle, unsupportedReason);
            return;
        }

        if (!File.Exists(job.SourcePath))
        {
            await ShowMessageAsync(texts.GpuQualityCheckTitle, texts.GpuQualityCheckSourceMissingMessage);
            return;
        }

        if (!runner.IsFfvshipAvailable())
        {
            await ShowMessageAsync(texts.GpuQualityCheckTitle, texts.GpuQualityCheckMissingToolMessage);
            return;
        }

        var metricBox = new ComboBox
        {
            Header = texts.GpuQualityCheckMetricHeader,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            ItemsSource = new[]
            {
                new KeyValuePair<GpuQualityMetric, string>(GpuQualityMetric.Ssimulacra2, texts.Pick("SSIMULACRA2（推荐）", "SSIMULACRA2 (Recommended)")),
                new KeyValuePair<GpuQualityMetric, string>(GpuQualityMetric.Butteraugli, "Butteraugli (INF / 3-Norm)"),
                new KeyValuePair<GpuQualityMetric, string>(GpuQualityMetric.Cvvdp, texts.Pick("CVVDP（时域逐帧）", "CVVDP (Temporal, frame-by-frame)"))
            },
            DisplayMemberPath = "Value",
            SelectedIndex = 0
        };

        var samplingBox = new ComboBox
        {
            Header = texts.GpuQualityCheckSamplingHeader,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            ItemsSource = new[]
            {
                new KeyValuePair<int, string>(12, texts.Pick("每 12 帧（快速抽检）", "Every 12 frames (Fast)")),
                new KeyValuePair<int, string>(24, texts.Pick("每 24 帧（更快）", "Every 24 frames (Faster)")),
                new KeyValuePair<int, string>(4, texts.Pick("每 4 帧（细致）", "Every 4 frames (Detailed)")),
                new KeyValuePair<int, string>(1, texts.Pick("逐帧（全部帧）", "Every frame (Full)"))
            },
            DisplayMemberPath = "Value",
            SelectedIndex = 0
        };

        var cvvdpNote = new TextBlock
        {
            Text = texts.GpuQualityCheckCvvdpNote,
            TextWrapping = TextWrapping.Wrap,
            FontSize = 12,
            Opacity = 0.78,
            Visibility = Visibility.Collapsed
        };

        metricBox.SelectionChanged += (_, _) =>
        {
            var isCvvdp = metricBox.SelectedItem is KeyValuePair<GpuQualityMetric, string> selected
                && selected.Key == GpuQualityMetric.Cvvdp;
            samplingBox.IsEnabled = !isCvvdp;
            if (isCvvdp)
            {
                samplingBox.SelectedIndex = 3;
            }
            cvvdpNote.Visibility = isCvvdp ? Visibility.Visible : Visibility.Collapsed;
        };

        var setupPanel = new StackPanel { Spacing = 12, MinWidth = 340 };
        setupPanel.Children.Add(new TextBlock
        {
            Text = $"{Path.GetFileName(job.SourcePath)} → {Path.GetFileName(job.OutputPath)}",
            TextWrapping = TextWrapping.Wrap,
            Opacity = 0.8
        });
        setupPanel.Children.Add(metricBox);
        setupPanel.Children.Add(samplingBox);
        setupPanel.Children.Add(cvvdpNote);

        var configDialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            RequestedTheme = ActualTheme,
            Title = texts.GpuQualityCheckTitle,
            Content = setupPanel,
            PrimaryButtonText = texts.GpuQualityCheckStartButton,
            CloseButtonText = texts.CancelButton,
            DefaultButton = ContentDialogButton.Primary
        };

        if (await WindowInteractionHelper.ShowContentDialogAsync(configDialog, nameof(OverviewView)) != ContentDialogResult.Primary)
        {
            return;
        }

        var selectedMetric = metricBox.SelectedItem is KeyValuePair<GpuQualityMetric, string> m ? m.Key : GpuQualityMetric.Ssimulacra2;
        var selectedEvery = samplingBox.SelectedItem is KeyValuePair<int, string> s ? s.Key : 12;

        using var cts = new CancellationTokenSource();
        var progressBar = new ProgressBar { IsIndeterminate = true, Minimum = 0, Maximum = 100 };
        var progressText = new TextBlock
        {
            Text = texts.Pick("正在启动 FFVship...", "Starting FFVship..."),
            TextWrapping = TextWrapping.Wrap
        };
        var progressPanel = new StackPanel { Spacing = 10, MinWidth = 340 };
        progressPanel.Children.Add(progressText);
        progressPanel.Children.Add(progressBar);

        var progressDialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            RequestedTheme = ActualTheme,
            Title = texts.GpuQualityCheckRunningTitle,
            Content = progressPanel,
            CloseButtonText = texts.CancelButton
        };
        var isFinishing = false;
        progressDialog.CloseButtonClick += (_, _) =>
        {
            if (!cts.IsCancellationRequested)
            {
                cts.Cancel();
            }
        };
        progressDialog.Closing += (_, _) =>
        {
            if (!isFinishing && !cts.IsCancellationRequested)
            {
                cts.Cancel();
            }
        };

        var dialogTask = WindowInteractionHelper.ShowContentDialogAsync(progressDialog, nameof(OverviewView));
        GpuQualitySpotCheckResult? result = null;
        Exception? failure = null;

        try
        {
            var progress = new Progress<GpuQualitySpotCheckProgress>(update =>
            {
                progressText.Text = update.StatusText;
                if (update.ProgressFraction.HasValue)
                {
                    progressBar.IsIndeterminate = false;
                    progressBar.Value = update.ProgressFraction.Value * 100.0;
                }
            });

            var request = new GpuQualitySpotCheckRequest(
                job.JobId,
                job.SourcePath,
                job.OutputPath,
                selectedMetric,
                selectedEvery);
            result = await runner.RunAsync(request, progress, cts.Token);
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            failure = ex;
        }
        finally
        {
            isFinishing = true;
            try
            {
                progressDialog.Hide();
            }
            catch
            {
            }

            try
            {
                await dialogTask;
            }
            catch
            {
            }
        }

        if (cts.IsCancellationRequested)
        {
            return;
        }

        if (failure is not null)
        {
            await ShowMessageAsync(texts.GpuQualityCheckFailedTitle, failure.Message);
            return;
        }

        if (result is null)
        {
            return;
        }

        var summaryLine = FfvshipQualitySpotCheckRunner.FormatSummaryLine(result, texts.Language);
        job.AppendDiagnosticLine(summaryLine);

        int? frameToCompare = null;
        var resultPanel = new StackPanel { Spacing = 10, MinWidth = 380 };
        resultPanel.Children.Add(new TextBlock
        {
            Text = summaryLine,
            TextWrapping = TextWrapping.Wrap,
            IsTextSelectionEnabled = true
        });
        resultPanel.Children.Add(new TextBlock
        {
            Text = texts.GpuQualityCheckWorstFramesHeader,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            Margin = new Thickness(0, 4, 0, 0)
        });

        ContentDialog? resultDialog = null;
        foreach (var worst in result.WorstFrames)
        {
            var row = new Grid { ColumnSpacing = 12 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var scoreText = result.Metric == GpuQualityMetric.Butteraugli && worst.SecondaryScore.HasValue
                ? string.Create(CultureInfo.InvariantCulture, $"INF {worst.PrimaryScore:0.##} · 3-Norm {worst.SecondaryScore.Value:0.##}")
                : string.Create(CultureInfo.InvariantCulture, $"{worst.PrimaryScore:0.##}");
            var label = texts.Language == AppLanguage.English
                ? $"Frame {worst.FrameIndex}  ({scoreText})"
                : $"帧 {worst.FrameIndex}（{scoreText}）";

            row.Children.Add(new TextBlock
            {
                Text = label,
                VerticalAlignment = VerticalAlignment.Center,
                IsTextSelectionEnabled = true
            });

            var jumpButton = new Button
            {
                Content = texts.GpuQualityCheckCompareFrameButton,
                Padding = new Thickness(10, 4, 10, 4)
            };
            var capturedFrame = worst.FrameIndex;
            jumpButton.Click += (_, _) =>
            {
                frameToCompare = capturedFrame;
                resultDialog?.Hide();
            };
            Grid.SetColumn(jumpButton, 1);
            row.Children.Add(jumpButton);
            resultPanel.Children.Add(row);
        }

        resultDialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            RequestedTheme = ActualTheme,
            Title = texts.GpuQualityCheckResultTitle,
            Content = resultPanel,
            PrimaryButtonText = texts.GpuQualityCheckCompareWorstButton,
            CloseButtonText = texts.OkButton,
            DefaultButton = ContentDialogButton.Primary
        };

        var dialogResult = await WindowInteractionHelper.ShowContentDialogAsync(resultDialog, nameof(OverviewView));
        if (dialogResult == ContentDialogResult.Primary)
        {
            frameToCompare = result.WorstFrameIndex;
        }

        if (frameToCompare is { } targetFrame)
        {
            await OpenJobComparePreviewAsync(job, targetFrame);
        }
    }

    private static MenuFlyoutItem CreateMenuItem(string text, Symbol icon, RoutedEventHandler click, EncodingJobItemViewModel job, bool isEnabled = true)
    {
        var item = new MenuFlyoutItem
        {
            Text = text,
            Icon = new SymbolIcon(icon),
            CommandParameter = job,
            IsEnabled = isEnabled
        };
        item.Click += click;
        return item;
    }

    private static MenuFlyoutItem CreateMenuItem(string text, Symbol icon, RoutedEventHandler click, bool isEnabled = true)
    {
        var item = new MenuFlyoutItem
        {
            Text = text,
            Icon = new SymbolIcon(icon),
            IsEnabled = isEnabled
        };
        item.Click += click;
        return item;
    }

    private MenuFlyout BuildBatchContextMenu(AppText texts)
    {
        var queueViewModel = QueueViewModel;
        var flyout = new MenuFlyout();

        flyout.Items.Add(CreateMenuItem(texts.QueueSelectAllButton, Symbol.SelectAll, SelectAllQueueJobsButton_Click, queueViewModel?.CanSelectAllQueueJobs ?? false));
        flyout.Items.Add(CreateMenuItem(texts.QueueInvertSelectionButton, Symbol.Switch, InvertQueueSelectionButton_Click, queueViewModel?.CanInvertQueueSelection ?? false));
        flyout.Items.Add(CreateMenuItem(texts.QueueClearSelectionButton, Symbol.Clear, ClearQueueSelectionButton_Click));
        flyout.Items.Add(new MenuFlyoutSeparator());
        flyout.Items.Add(CreateMenuItem(texts.QueueBatchStartButton, Symbol.Play, StartSelectedJobsButton_Click, queueViewModel?.CanStartSelectedJobs ?? false));
        flyout.Items.Add(CreateMenuItem(texts.QueueBatchCancelButton, Symbol.Cancel, CancelSelectedJobsButton_Click, queueViewModel?.CanCancelSelectedJobs ?? false));
        flyout.Items.Add(CreateMenuItem(texts.QueueBatchDeleteButton, Symbol.Delete, DeleteSelectedJobsButton_Click, queueViewModel?.CanDeleteSelectedJobs ?? false));

        return flyout;
    }

    private void JobsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var queueViewModel = QueueViewModel;
        if (queueViewModel is null)
        {
            return;
        }

        SyncSelectedQueueJobs();
        var activeJob = e.AddedItems
            .OfType<EncodingJobItemViewModel>()
            .LastOrDefault()
            ?? JobsList.SelectedItem as EncodingJobItemViewModel
            ?? JobsList.SelectedItems
                .OfType<EncodingJobItemViewModel>()
                .LastOrDefault();

        queueViewModel.SelectJob(activeJob);
    }

    private void JobsList_DragItemsStarting(object sender, DragItemsStartingEventArgs e)
    {
        if (e.Items.OfType<EncodingJobItemViewModel>()
            .Any(static j => j.State != EncodingJobState.Queued))
        {
            e.Cancel = true;
        }
    }

    private void JobsList_DragItemsCompleted(ListViewBase sender, DragItemsCompletedEventArgs args)
    {
        if (args.DropResult == DataPackageOperation.None)
        {
            return;
        }

        // 延迟到下一帧修正，避免在 WinUI 内部处理中修改集合导致 Access Violation
        if (!DispatcherQueue.TryEnqueue(() =>
        {
            QueueViewModel?.CorrectQueueOrderAfterDrop();
        }))
        {
            // TryEnqueue 失败（Dispatcher 已关闭），同步执行兜底
            QueueViewModel?.CorrectQueueOrderAfterDrop();
        }
    }

    private async void QueueHeaderComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        await RunGuardedAsync(
            nameof(QueueHeaderComboBox_SelectionChanged),
            async () =>
            {
                if (sender is not ComboBox { SelectedItem: not null } || Host is null)
                {
                    return;
                }

                await Host.PersistSettingsAsync(refreshTemplateLibrary: false);
            },
            ViewModel?.Texts.ErrorSaveSettingsFailedTitle);
    }

    private void SyncSelectedQueueJobs()
    {
        if (QueueViewModel is not null)
        {
            QueueViewModel.UpdateSelectedQueueJobs(GetSelectedQueueJobs());
        }
    }

    private void SelectQueueJobForSingleAction(EncodingJobItemViewModel job)
    {
        if (JobsList.SelectionMode == ListViewSelectionMode.Single)
        {
            JobsList.SelectedItem = job;
        }
        else if (!JobsList.SelectedItems.Contains(job))
        {
            JobsList.SelectedItems.Add(job);
        }

        SyncSelectedQueueJobs();
        QueueViewModel?.SelectJob(job);
    }

    private void SyncListSelectionFromViewModel()
    {
        var queueViewModel = QueueViewModel;
        if (queueViewModel is null)
        {
            return;
        }

        if (JobsList.SelectionMode == ListViewSelectionMode.Single)
        {
            var selectedJob = JobsList.SelectedItem as EncodingJobItemViewModel;
            if (selectedJob is not null && queueViewModel.Jobs.Contains(selectedJob))
            {
                SyncSelectedQueueJobs();
                return;
            }

            SelectQueueJobInList(queueViewModel.SelectedJob is not null && queueViewModel.Jobs.Contains(queueViewModel.SelectedJob)
                ? queueViewModel.SelectedJob
                : null);
            SyncSelectedQueueJobs();
            return;
        }

        var selectedJobs = JobsList.SelectedItems
            .OfType<EncodingJobItemViewModel>()
            .Where(job => queueViewModel.Jobs.Contains(job))
            .ToList();

        if (selectedJobs.Count != JobsList.SelectedItems.Count)
        {
            JobsList.SelectedItems.Clear();
            foreach (var job in selectedJobs)
            {
                JobsList.SelectedItems.Add(job);
            }
        }

        SyncSelectedQueueJobs();
    }


    private EncodingJobItemViewModel? GetCurrentQueueJobSelection()
    {
        var queueViewModel = QueueViewModel;
        var selectedJob = JobsList.SelectedItems
            .OfType<EncodingJobItemViewModel>()
            .LastOrDefault()
            ?? JobsList.SelectedItem as EncodingJobItemViewModel
            ?? queueViewModel?.SelectedJob;

        return selectedJob is not null && queueViewModel?.Jobs.Contains(selectedJob) == true
            ? selectedJob
            : null;
    }

    private void SelectQueueJobInList(EncodingJobItemViewModel? job)
    {
        JobsList.SelectedItems.Clear();
        if (job is not null)
        {
            JobsList.SelectedItems.Add(job);
        }
    }

    private IEnumerable<EncodingJobItemViewModel> GetSelectedQueueJobs()
    {
        foreach (var job in JobsList.SelectedItems.OfType<EncodingJobItemViewModel>())
        {
            yield return job;
        }
    }

    private async Task<bool> ShowConfirmationAsync(
        string title,
        string message,
        string primaryButtonText,
        string closeButtonText,
        ContentDialogButton defaultButton = ContentDialogButton.Primary)
    {
        return await WindowInteractionHelper.ShowConfirmationAsync(
            XamlRoot,
            ActualTheme,
            title,
            message,
            primaryButtonText,
            closeButtonText,
            defaultButton);
    }

    private async Task QueueCurrentJobWithConfirmationAsync(bool startImmediately)
    {
        var composerViewModel = ComposerViewModel;
        var queueViewModel = QueueViewModel;
        if (composerViewModel is null || queueViewModel is null)
        {
            return;
        }

        var preflight = composerViewModel.AnalyzeCurrentJobForQueue();
        if (!string.IsNullOrWhiteSpace(preflight.ValidationError))
        {
            await ShowMessageAsync(composerViewModel.Texts.ErrorCannotQueueTitle, preflight.ValidationError);
            return;
        }

        var preflightReport = composerViewModel.RefreshVideoPreflightNow();
        if (preflightReport.HasIssues)
        {
            var choice = await NamingAndPreflightDialogs.ShowPreflightConfirmationDialogAsync(
                XamlRoot,
                ActualTheme,
                composerViewModel.Texts,
                preflightReport,
                nameof(OverviewView));
            if (choice == PreflightConfirmChoice.Cancel)
            {
                return;
            }

            if (choice == PreflightConfirmChoice.FixAndProceed)
            {
                composerViewModel.ApplyAllVideoPreflightFixes();
                preflight = composerViewModel.AnalyzeCurrentJobForQueue();
                if (!string.IsNullOrWhiteSpace(preflight.ValidationError))
                {
                    await ShowMessageAsync(composerViewModel.Texts.ErrorCannotQueueTitle, preflight.ValidationError);
                    return;
                }
            }
        }

        if (preflight.RunningOutputConflict is not null)
        {
            await ShowMessageAsync(
                composerViewModel.Texts.ErrorCannotQueueTitle,
                composerViewModel.Texts.QueueOutputPathRunningConflictMessage(
                    preflight.RunningOutputConflict.SourceFileName,
                    preflight.BaseOutputPath));
            return;
        }

        if (preflight.DuplicateJob is not null)
        {
            var duplicateConfirmed = await ShowConfirmationAsync(
                composerViewModel.Texts.ConfirmDuplicateQueueJobTitle,
                composerViewModel.Texts.ConfirmDuplicateQueueJobMessage(
                    preflight.DuplicateJob.SourceFileName,
                    preflight.BaseOutputPath,
                    preflight.FinalOutputPath),
                composerViewModel.Texts.ConfirmDuplicateQueueJobButton,
                composerViewModel.Texts.CancelButton,
                ContentDialogButton.Close);

            if (!duplicateConfirmed)
            {
                return;
            }
        }

        var error = await composerViewModel.QueueCurrentJobAsync(startImmediately, preflight);
        if (!string.IsNullOrWhiteSpace(error))
        {
            await ShowMessageAsync(composerViewModel.Texts.ErrorCannotQueueTitle, error);
            return;
        }

        if (queueViewModel.SelectedJob is not null)
        {
            SelectQueueJobInList(queueViewModel.SelectedJob);
        }

        SyncSelectedQueueJobs();
    }

    private async Task ShowMessageAsync(string title, string message)
    {
        var viewModel = ViewModel;
        if (viewModel is null)
        {
            return;
        }

        await WindowInteractionHelper.ShowMessageAsync(
            XamlRoot,
            ActualTheme,
            viewModel.Texts.OkButton,
            title,
            message);
    }

    private Task RunGuardedAsync(string actionName, Func<Task> action, string? errorTitle = null)
    {
        var texts = ViewModel?.Texts;
        return UiActionGuard.RunAsync(
            this,
            nameof(OverviewView),
            actionName,
            errorTitle ?? texts?.ErrorSelectionFailedTitle ?? "选择失败",
            texts?.OkButton ?? "确定",
            action);
    }

    private void RunWithTemplateSelectionSync(Action action)
    {
        _selectionSyncInProgress = true;

        try
        {
            action();
        }
        finally
        {
            _selectionSyncInProgress = false;
        }
    }

    private void ScheduleOverviewWorkspaceHeightRefresh(bool stackedWorkspace)
    {
        DispatcherQueue.TryEnqueue(() => UpdateOverviewWorkspaceHeight(stackedWorkspace));
    }

    private void UpdateOverviewWorkspaceHeight(bool stackedWorkspace)
    {
        OverviewComposerPanel.Height = double.NaN;
        OverviewQueuePanel.Height = double.NaN;
        OverviewComposerPanel.MinHeight = 0;
        OverviewQueuePanel.MinHeight = 0;
        OverviewContentStack.MinHeight = 0;
        OverviewWorkspaceGrid.Height = double.NaN;

        var needsOuterScroll = stackedWorkspace
            || (OverviewScrollViewer.ActualHeight > 0
                && OverviewScrollViewer.ActualHeight
                    - OverviewContentStack.Padding.Top
                    - OverviewContentStack.Padding.Bottom < 460);

        OverviewScrollViewer.VerticalScrollBarVisibility = needsOuterScroll
            ? ScrollBarVisibility.Auto
            : ScrollBarVisibility.Disabled;
        OverviewScrollViewer.VerticalScrollMode = needsOuterScroll
            ? ScrollMode.Auto
            : ScrollMode.Disabled;
    }

    private void ClearOverviewWorkspaceHeight()
    {
        UpdateOverviewWorkspaceHeight(true);
    }

    private void TryWriteDiagnostic(string message)
    {
        try
        {
            App.GetService<IAppDiagnostics>().Write(nameof(OverviewView), message);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Failed to write overview diagnostic. {ex}");
        }
    }

    private static bool TryGetJobFromMenu(object sender, out EncodingJobItemViewModel job)
    {
        job = null!;

        if (sender is MenuFlyoutItem { CommandParameter: EncodingJobItemViewModel parameter })
        {
            job = parameter;
            return true;
        }

        return false;
    }

    private static void ConfigureTwoItemGrid(
        Grid grid,
        ColumnDefinition secondColumn,
        FrameworkElement secondItem,
        bool stacked,
        GridLength expandedSecondColumnWidth)
    {
        grid.ColumnSpacing = stacked ? 0 : UiTokens.SpacingM;
        secondColumn.Width = stacked ? new GridLength(0) : expandedSecondColumnWidth;
        Grid.SetRow(secondItem, stacked ? 1 : 0);
        Grid.SetColumn(secondItem, stacked ? 0 : 1);
    }

    private static void ConfigureThreeItemGrid(
        Grid grid,
        ColumnDefinition secondColumn,
        ColumnDefinition thirdColumn,
        FrameworkElement secondItem,
        FrameworkElement thirdItem,
        bool stacked)
    {
        grid.ColumnSpacing = stacked ? 0 : UiTokens.SpacingM;
        grid.RowSpacing = stacked ? UiTokens.SpacingM : 0;
        secondColumn.Width = stacked ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
        thirdColumn.Width = stacked ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
        Grid.SetRow(secondItem, stacked ? 1 : 0);
        Grid.SetColumn(secondItem, stacked ? 0 : 1);
        Grid.SetRow(thirdItem, stacked ? 2 : 0);
        Grid.SetColumn(thirdItem, stacked ? 0 : 2);
    }
}
