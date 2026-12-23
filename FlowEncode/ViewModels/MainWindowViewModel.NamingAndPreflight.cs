using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using FlowEncode.Application;
using FlowEncode.Domain;
using FlowEncode.Infrastructure;
using Microsoft.UI.Xaml;

namespace FlowEncode.ViewModels;

public partial class MainWindowViewModel
{
    private static readonly TimeSpan PreflightDebounceDelay = TimeSpan.FromMilliseconds(150);

    private string _outputNamingTemplate = string.Empty;
    private EncodePreflightOptions _encodePreflightOptions = EncodePreflightOptions.Default;

    private SourceVideoMetadataSnapshot? _lastNotifiedDraftMetadata;
    private string _lastNotifiedDraftMetadataPath = string.Empty;

    private CancellationTokenSource? _draftMetadataProbeCts;
    private CancellationTokenSource? _autoMetadataProbeCts;
    private CancellationTokenSource? _videoPreflightDebounceCts;
    private CancellationTokenSource? _autoPreflightDebounceCts;

    private EncodePreflightReport _videoPreflightReport = EncodePreflightReport.Empty;
    private EncodePreflightReport _autoPreflightReport = EncodePreflightReport.Empty;
    private bool _isVideoPreflightExpanded = true;
    private bool _isAutoPreflightExpanded = true;

    internal ObservableCollection<EncodePreflightIssueItemViewModel> VideoPreflightIssues { get; } = [];

    internal ObservableCollection<EncodePreflightIssueItemViewModel> AutoPreflightIssues { get; } = [];

    internal string OutputNamingTemplateText
    {
        get => _outputNamingTemplate;
        set
        {
            var normalized = value?.Trim() ?? string.Empty;
            if (!SetProperty(ref _outputNamingTemplate, normalized))
            {
                return;
            }

            InvalidateDraftOutputPreviewCache();
            OnPropertyChanged(nameof(OutputNamingDisplayText));
            OnPropertyChanged(nameof(DraftOutputPreviewText));
            OnPropertyChanged(nameof(SuggestedOutputFileName));
            OnPropertyChanged(nameof(AutoCompressionOutputPreviewText));
            OnPropertyChanged(nameof(AutoCompressionSuggestedOutputFileName));
            RefreshAutoCompressionCommandPreview();

            if (OutputNamingTemplate.UsesSourceProbeVariables(EffectiveOutputNamingTemplate))
            {
                ScheduleDraftSourceMetadataProbe();
                ScheduleAutoSourceMetadataProbe();
            }
        }
    }

    internal string EffectiveOutputNamingTemplate =>
        string.IsNullOrWhiteSpace(_outputNamingTemplate)
            ? OutputNamingTemplate.CompactPreset
            : _outputNamingTemplate;

    internal string OutputNamingDisplayText => EffectiveOutputNamingTemplate;

    internal EncodePreflightOptions CurrentEncodePreflightOptions => _encodePreflightOptions;

    internal bool EncodePreflightEnabled
    {
        get => _encodePreflightOptions.Enabled;
        set
        {
            if (_encodePreflightOptions.Enabled == value)
            {
                return;
            }

            _encodePreflightOptions = _encodePreflightOptions with { Enabled = value };
            OnPropertyChanged();
            OnPropertyChanged(nameof(CurrentEncodePreflightOptions));
            RefreshVideoPreflightNow();
            RefreshAutoPreflightNow();
            if (value)
            {
                ScheduleDraftSourceMetadataProbe();
                ScheduleAutoSourceMetadataProbe();
            }
        }
    }

    internal EncodePreflightReport VideoPreflightReport => _videoPreflightReport;

    internal Visibility VideoPreflightVisibility =>
        _videoPreflightReport.HasIssues ? Visibility.Visible : Visibility.Collapsed;

    internal string VideoPreflightSummaryText => _videoPreflightReport.HasIssues
        ? Texts.PreflightSummary(_videoPreflightReport.HighRiskCount, _videoPreflightReport.WarningCount)
        : string.Empty;

    internal Visibility VideoPreflightFixAllVisibility =>
        _videoPreflightReport.AutoFixableCount > 1 ? Visibility.Visible : Visibility.Collapsed;

    internal bool IsVideoPreflightExpanded
    {
        get => _isVideoPreflightExpanded;
        set
        {
            if (SetProperty(ref _isVideoPreflightExpanded, value))
            {
                OnPropertyChanged(nameof(VideoPreflightItemsVisibility));
                OnPropertyChanged(nameof(VideoPreflightChevronGlyph));
            }
        }
    }

    internal string VideoPreflightChevronGlyph => _isVideoPreflightExpanded ? "\uE70E" : "\uE70D";

    internal Visibility VideoPreflightItemsVisibility =>
        _videoPreflightReport.HasIssues && _isVideoPreflightExpanded ? Visibility.Visible : Visibility.Collapsed;

    internal string AutoConstraintWarningText => GetAutoConstraintWarningText();

    internal Visibility AutoConstraintWarningVisibility =>
        string.IsNullOrWhiteSpace(AutoConstraintWarningText) ? Visibility.Collapsed : Visibility.Visible;

    internal Visibility AutoConstraintActionVisibility =>
        SelectedAutoEncoder is not null
        && !string.IsNullOrWhiteSpace(AutoCompressionSourcePath)
        && string.IsNullOrWhiteSpace(VideoFormatCompatibility.GetAutoCompressionFormatError(
            SelectedAutoEncoder.Value,
            GetAutoSourceMetadata(AutoCompressionSourcePath),
            CurrentLanguagePreference))
        && EncodePreflightAnalyzer.HasAv1anForbiddenRateControlArgs(AutoCompressionVideoParameters)
            ? Visibility.Visible
            : Visibility.Collapsed;

    internal EncodePreflightReport AutoPreflightReport => _autoPreflightReport;

    internal Visibility AutoPreflightVisibility =>
        _autoPreflightReport.HasIssues ? Visibility.Visible : Visibility.Collapsed;

    internal string AutoPreflightSummaryText => _autoPreflightReport.HasIssues
        ? Texts.PreflightSummary(_autoPreflightReport.HighRiskCount, _autoPreflightReport.WarningCount)
        : string.Empty;

    internal Visibility AutoPreflightFixAllVisibility =>
        _autoPreflightReport.AutoFixableCount > 1 ? Visibility.Visible : Visibility.Collapsed;

    internal bool IsAutoPreflightExpanded
    {
        get => _isAutoPreflightExpanded;
        set
        {
            if (SetProperty(ref _isAutoPreflightExpanded, value))
            {
                OnPropertyChanged(nameof(AutoPreflightItemsVisibility));
                OnPropertyChanged(nameof(AutoPreflightChevronGlyph));
            }
        }
    }

    internal string AutoPreflightChevronGlyph => _isAutoPreflightExpanded ? "\uE70E" : "\uE70D";

    internal Visibility AutoPreflightItemsVisibility =>
        _autoPreflightReport.HasIssues && _isAutoPreflightExpanded ? Visibility.Visible : Visibility.Collapsed;

    internal void ApplyOutputNamingTemplateAndSave(string? template)
    {
        var trimmed = template?.Trim() ?? string.Empty;
        if (!string.IsNullOrEmpty(trimmed) && !OutputNamingTemplate.Validate(trimmed).IsValid)
        {
            return;
        }

        OutputNamingTemplateText = trimmed;
        SaveSettings(updateStatusText: false);
    }

    internal void ApplyEncodePreflightOptionsAndSave(EncodePreflightOptions options)
    {
        _encodePreflightOptions = options ?? EncodePreflightOptions.Default;
        OnPropertyChanged(nameof(CurrentEncodePreflightOptions));
        OnPropertyChanged(nameof(EncodePreflightEnabled));
        RefreshVideoPreflightNow();
        RefreshAutoPreflightNow();
        SaveSettings(updateStatusText: false);
    }

    internal void NotifyAutoConstraintChanged()
    {
        OnPropertyChanged(nameof(AutoConstraintWarningText));
        OnPropertyChanged(nameof(AutoConstraintWarningVisibility));
        OnPropertyChanged(nameof(AutoConstraintActionVisibility));
    }

    internal void ApplyAutoStripForbiddenRateControlArgs()
    {
        AutoCompressionVideoParameters = EncodePreflightAnalyzer.RemoveAv1anForbiddenArguments(AutoCompressionVideoParameters);
        NotifyAutoConstraintChanged();
        RefreshAutoPreflightNow();
    }

    private string GetAutoConstraintWarningText()
    {
        if (SelectedAutoEncoder is null || string.IsNullOrWhiteSpace(AutoCompressionSourcePath))
        {
            return string.Empty;
        }

        var formatError = VideoFormatCompatibility.GetAutoCompressionFormatError(
            SelectedAutoEncoder.Value,
            GetAutoSourceMetadata(AutoCompressionSourcePath),
            CurrentLanguagePreference);
        if (!string.IsNullOrWhiteSpace(formatError))
        {
            return formatError;
        }

        if (EncodePreflightAnalyzer.HasAv1anForbiddenRateControlArgs(AutoCompressionVideoParameters))
        {
            return Texts.AutoConstraintForbiddenRateControlError;
        }

        if (!string.IsNullOrWhiteSpace(AutoCompressionOutputPath)
            && !TryCreateAutoCompressionRequest(requireSourceExists: false, out _, out var validationError)
            && !string.IsNullOrWhiteSpace(validationError))
        {
            return validationError;
        }

        return string.Empty;
    }

    internal SourceVideoMetadataSnapshot? GetDraftSourceMetadata(string? sourcePath)
    {
        return string.IsNullOrWhiteSpace(sourcePath)
            ? null
            : _sourceMetadataService.TryGetCached(sourcePath);
    }

    internal SourceVideoMetadataSnapshot? GetAutoSourceMetadata(string? sourcePath)
    {
        return string.IsNullOrWhiteSpace(sourcePath)
            ? null
            : _sourceMetadataService.TryGetCached(sourcePath);
    }

    private void ScheduleDraftSourceMetadataProbe()
    {
        CancelDraftMetadataProbe();
        var sourcePath = SourcePath?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(sourcePath))
        {
            _lastNotifiedDraftMetadata = null;
            _lastNotifiedDraftMetadataPath = string.Empty;
            OnPropertyChanged(nameof(DraftConstraintWarningText));
            OnPropertyChanged(nameof(DraftConstraintWarningVisibility));
            return;
        }

        if (RefreshDraftMetadataFromCacheIfAvailable())
        {
            return;
        }

        _lastNotifiedDraftMetadata = null;
        _lastNotifiedDraftMetadataPath = sourcePath;
        OnPropertyChanged(nameof(DraftConstraintWarningText));
        OnPropertyChanged(nameof(DraftConstraintWarningVisibility));

        var cts = new CancellationTokenSource();
        _draftMetadataProbeCts = cts;
        _ = ProbeDraftSourceMetadataAsync(sourcePath, cts);
    }

    internal bool RefreshDraftMetadataFromCacheIfAvailable()
    {
        var sourcePath = SourcePath?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(sourcePath))
        {
            return false;
        }

        var cached = _sourceMetadataService.TryGetCached(sourcePath);
        if (cached is null)
        {
            return false;
        }

        if (string.Equals(_lastNotifiedDraftMetadataPath, sourcePath, StringComparison.OrdinalIgnoreCase)
            && Equals(_lastNotifiedDraftMetadata, cached))
        {
            return true;
        }

        _lastNotifiedDraftMetadata = cached;
        _lastNotifiedDraftMetadataPath = sourcePath;
        InvalidateDraftOutputPreviewCache();
        OnPropertyChanged(nameof(DraftOutputPreviewText));
        OnPropertyChanged(nameof(SuggestedOutputFileName));
        OnPropertyChanged(nameof(DraftConstraintWarningText));
        OnPropertyChanged(nameof(DraftConstraintWarningVisibility));
        RefreshVideoPreflightNow();
        return true;
    }

    private async Task ProbeDraftSourceMetadataAsync(string sourcePath, CancellationTokenSource cts)
    {
        try
        {
            var snapshot = await _sourceMetadataService.ProbeLightweightAsync(
                sourcePath,
                yieldToActiveWork: HasActiveAppWork(),
                cts.Token);
            if (cts.IsCancellationRequested || !string.Equals(SourcePath?.Trim(), sourcePath, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            _lastNotifiedDraftMetadata = snapshot;
            _lastNotifiedDraftMetadataPath = sourcePath;
            if (snapshot is not null)
            {
                InvalidateDraftOutputPreviewCache();
                OnPropertyChanged(nameof(DraftOutputPreviewText));
                OnPropertyChanged(nameof(SuggestedOutputFileName));
                OnPropertyChanged(nameof(DraftConstraintWarningText));
                OnPropertyChanged(nameof(DraftConstraintWarningVisibility));
                RefreshVideoPreflightNow();
            }
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
        }
        catch
        {
        }
    }

    private void ScheduleAutoSourceMetadataProbe()
    {
        CancelAutoMetadataProbe();
        var sourcePath = AutoCompressionSourcePath?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(sourcePath))
        {
            NotifyAutoConstraintChanged();
            return;
        }

        var cached = _sourceMetadataService.TryGetCached(sourcePath);
        if (cached is not null)
        {
            OnPropertyChanged(nameof(AutoCompressionOutputPreviewText));
            NotifyAutoConstraintChanged();
            RefreshAutoPreflightNow();
            return;
        }

        NotifyAutoConstraintChanged();
        var cts = new CancellationTokenSource();
        _autoMetadataProbeCts = cts;
        _ = ProbeAutoSourceMetadataAsync(sourcePath, cts);
    }

    private async Task ProbeAutoSourceMetadataAsync(string sourcePath, CancellationTokenSource cts)
    {
        try
        {
            var snapshot = await _sourceMetadataService.ProbeLightweightAsync(
                sourcePath,
                yieldToActiveWork: HasActiveAppWork(),
                cts.Token);
            if (cts.IsCancellationRequested || !string.Equals(AutoCompressionSourcePath?.Trim(), sourcePath, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            if (snapshot is not null)
            {
                OnPropertyChanged(nameof(AutoCompressionOutputPreviewText));
                OnPropertyChanged(nameof(AutoCompressionSuggestedOutputFileName));
                NotifyAutoConstraintChanged();
                RefreshAutoCompressionCommandPreview();
                RefreshAutoPreflightNow();
            }
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
        }
        catch
        {
        }
    }

    private void ScheduleVideoPreflightRefresh()
    {
        CancelVideoPreflightDebounce();
        var cts = new CancellationTokenSource();
        _videoPreflightDebounceCts = cts;
        _ = RefreshVideoPreflightDebouncedAsync(cts);
    }

    private async Task RefreshVideoPreflightDebouncedAsync(CancellationTokenSource cts)
    {
        try
        {
            await Task.Delay(PreflightDebounceDelay, cts.Token);
            if (cts.IsCancellationRequested || _isDisposed)
            {
                return;
            }

            RefreshVideoPreflightNow();
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
        }
    }

    internal EncodePreflightReport RefreshVideoPreflightNow()
    {
        CancelVideoPreflightDebounce();

        if (!_encodePreflightOptions.Enabled
            || _activeProfile is null
            || string.IsNullOrWhiteSpace(SourcePath))
        {
            ApplyVideoPreflightReport(EncodePreflightReport.Empty);
            return _videoPreflightReport;
        }

        var sourcePath = SourcePath.Trim();
        var scriptText = _encodePreflightOptions.CheckVapourSynthDebug
            ? _sourceMetadataService.TryReadCachedScriptText(sourcePath)
            : null;
        var metadata = GetDraftSourceMetadata(sourcePath);

        var input = new VideoEncodePreflightInput(
            sourcePath,
            _activeProfile,
            DraftAdditionalArguments ?? string.Empty,
            DraftUhdParameters ?? string.Empty,
            scriptText,
            metadata);

        var report = EncodePreflightAnalyzer.AnalyzeVideoEncode(input, _encodePreflightOptions, CurrentLanguagePreference);
        ApplyVideoPreflightReport(report);
        return report;
    }

    private void ApplyVideoPreflightReport(EncodePreflightReport report)
    {
        var hadIssues = _videoPreflightReport.HasIssues;
        _videoPreflightReport = report;
        if (!hadIssues && report.HasIssues)
        {
            _isVideoPreflightExpanded = true;
        }

        ReplaceItems(VideoPreflightIssues, report.Issues.Select(static issue => new EncodePreflightIssueItemViewModel(issue)));
        OnPropertyChanged(nameof(VideoPreflightReport));
        OnPropertyChanged(nameof(VideoPreflightVisibility));
        OnPropertyChanged(nameof(VideoPreflightSummaryText));
        OnPropertyChanged(nameof(VideoPreflightFixAllVisibility));
        OnPropertyChanged(nameof(IsVideoPreflightExpanded));
        OnPropertyChanged(nameof(VideoPreflightChevronGlyph));
        OnPropertyChanged(nameof(VideoPreflightItemsVisibility));
    }

    private void ScheduleAutoPreflightRefresh()
    {
        CancelAutoPreflightDebounce();
        var cts = new CancellationTokenSource();
        _autoPreflightDebounceCts = cts;
        _ = RefreshAutoPreflightDebouncedAsync(cts);
    }

    private async Task RefreshAutoPreflightDebouncedAsync(CancellationTokenSource cts)
    {
        try
        {
            await Task.Delay(PreflightDebounceDelay, cts.Token);
            if (cts.IsCancellationRequested || _isDisposed)
            {
                return;
            }

            RefreshAutoPreflightNow();
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
        }
    }

    internal EncodePreflightReport RefreshAutoPreflightNow()
    {
        CancelAutoPreflightDebounce();

        if (!_encodePreflightOptions.Enabled
            || SelectedAutoEncoder is null
            || string.IsNullOrWhiteSpace(AutoCompressionSourcePath))
        {
            ApplyAutoPreflightReport(EncodePreflightReport.Empty);
            return _autoPreflightReport;
        }

        var sourcePath = AutoCompressionSourcePath.Trim();
        var scriptText = _encodePreflightOptions.CheckVapourSynthDebug
            ? _sourceMetadataService.TryReadCachedScriptText(sourcePath)
            : null;
        var metadata = GetAutoSourceMetadata(sourcePath);

        var input = new AutoCompressionPreflightInput(
            sourcePath,
            SelectedAutoEncoder.Value,
            AutoCompressionVideoParameters ?? string.Empty,
            AutoCompressionBackendArguments ?? string.Empty,
            AutoCompressionProbeResolution,
            scriptText,
            metadata);

        var report = EncodePreflightAnalyzer.AnalyzeAutoCompression(input, _encodePreflightOptions, CurrentLanguagePreference);
        ApplyAutoPreflightReport(report);
        return report;
    }

    private void ApplyAutoPreflightReport(EncodePreflightReport report)
    {
        var hadIssues = _autoPreflightReport.HasIssues;
        _autoPreflightReport = report;
        if (!hadIssues && report.HasIssues)
        {
            _isAutoPreflightExpanded = true;
        }

        ReplaceItems(AutoPreflightIssues, report.Issues.Select(static issue => new EncodePreflightIssueItemViewModel(issue)));
        OnPropertyChanged(nameof(AutoPreflightReport));
        OnPropertyChanged(nameof(AutoPreflightVisibility));
        OnPropertyChanged(nameof(AutoPreflightSummaryText));
        OnPropertyChanged(nameof(AutoPreflightFixAllVisibility));
        OnPropertyChanged(nameof(IsAutoPreflightExpanded));
        OnPropertyChanged(nameof(AutoPreflightChevronGlyph));
        OnPropertyChanged(nameof(AutoPreflightItemsVisibility));
    }

    internal bool ApplyVideoPreflightFix(EncodePreflightFixKind fixKind)
    {
        var applied = false;
        switch (fixKind)
        {
            case EncodePreflightFixKind.DisableVsDebugSwitches:
                applied = TryDisableVapourSynthDebugSwitchesOnDisk(SourcePath);
                break;
            case EncodePreflightFixKind.SwitchX265ToMain10:
                if (SelectedEncoder?.Value == EncoderKind.X265)
                {
                    var main10 = FindChoiceOption(AvailableProfiles, "main10", fallbackToFirst: false);
                    if (main10 is not null)
                    {
                        SelectedProfileOption = main10;
                        applied = true;
                    }
                }
                break;
            case EncodePreflightFixKind.RemoveConflictingColorArgs:
                DraftAdditionalArguments = EncodePreflightAnalyzer.RemoveConflictingSdrColorArguments(DraftAdditionalArguments);
                DraftUhdParameters = EncodePreflightAnalyzer.RemoveConflictingSdrColorArguments(DraftUhdParameters);
                applied = true;
                break;
            case EncodePreflightFixKind.ClearHdrLeftoverArgs:
                DraftUhdParameters = string.Empty;
                DraftAdditionalArguments = EncodePreflightAnalyzer.RemoveHdrLeftoverArguments(DraftAdditionalArguments);
                applied = true;
                break;
            case EncodePreflightFixKind.RemoveOverriddenPanelArgs:
                DraftAdditionalArguments = EncodePreflightAnalyzer.RemovePanelOverrideArguments(DraftAdditionalArguments);
                applied = true;
                break;
        }

        if (applied)
        {
            RefreshVideoPreflightNow();
        }

        return applied;
    }

    internal void ApplyAllVideoPreflightFixes()
    {
        var fixKinds = _videoPreflightReport.Issues
            .Where(static issue => issue.CanAutoFix)
            .Select(static issue => issue.FixKind)
            .Distinct()
            .ToArray();
        foreach (var kind in fixKinds)
        {
            ApplyVideoPreflightFix(kind);
        }

        RefreshVideoPreflightNow();
    }

    internal bool ApplyAutoPreflightFix(EncodePreflightFixKind fixKind)
    {
        var applied = false;
        switch (fixKind)
        {
            case EncodePreflightFixKind.DisableVsDebugSwitches:
                applied = TryDisableVapourSynthDebugSwitchesOnDisk(AutoCompressionSourcePath);
                break;
            case EncodePreflightFixKind.RemoveConflictingColorArgs:
                AutoCompressionVideoParameters = EncodePreflightAnalyzer.RemoveConflictingSdrColorArguments(AutoCompressionVideoParameters);
                applied = true;
                break;
            case EncodePreflightFixKind.ClearHdrLeftoverArgs:
                AutoCompressionVideoParameters = EncodePreflightAnalyzer.RemoveHdrLeftoverArguments(AutoCompressionVideoParameters);
                applied = true;
                break;
            case EncodePreflightFixKind.ClearAutoProbeResolution:
                AutoCompressionProbeResolution = string.Empty;
                applied = true;
                break;
        }

        if (applied)
        {
            RefreshAutoPreflightNow();
        }

        return applied;
    }

    internal void ApplyAllAutoPreflightFixes()
    {
        var fixKinds = _autoPreflightReport.Issues
            .Where(static issue => issue.CanAutoFix)
            .Select(static issue => issue.FixKind)
            .Distinct()
            .ToArray();
        foreach (var kind in fixKinds)
        {
            ApplyAutoPreflightFix(kind);
        }

        RefreshAutoPreflightNow();
    }

    private bool TryDisableVapourSynthDebugSwitchesOnDisk(string? scriptPath)
    {
        if (string.IsNullOrWhiteSpace(scriptPath))
        {
            return false;
        }

        try
        {
            var fullPath = Path.GetFullPath(scriptPath.Trim());
            if (!File.Exists(fullPath))
            {
                return false;
            }

            var original = File.ReadAllText(fullPath);
            var updated = EncodePreflightAnalyzer.DisableVapourSynthDebugSwitches(original);
            if (string.Equals(original, updated, StringComparison.Ordinal))
            {
                return false;
            }

            PersistentFileWriter.WriteAllText(
                fullPath,
                updated,
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
                WriteDiagnostic);
            _sourceMetadataService.InvalidateScriptCache(fullPath);
            return true;
        }
        catch (Exception ex)
        {
            WriteDiagnostic($"Failed to disable VapourSynth debug switches for '{scriptPath}'. {ex.GetType().Name}: {ex.Message}");
            return false;
        }
    }

    private void CancelDraftMetadataProbe()
    {
        _draftMetadataProbeCts?.Cancel();
        _draftMetadataProbeCts?.Dispose();
        _draftMetadataProbeCts = null;
    }

    private void CancelAutoMetadataProbe()
    {
        _autoMetadataProbeCts?.Cancel();
        _autoMetadataProbeCts?.Dispose();
        _autoMetadataProbeCts = null;
    }

    private void CancelVideoPreflightDebounce()
    {
        _videoPreflightDebounceCts?.Cancel();
        _videoPreflightDebounceCts?.Dispose();
        _videoPreflightDebounceCts = null;
    }

    private void CancelAutoPreflightDebounce()
    {
        _autoPreflightDebounceCts?.Cancel();
        _autoPreflightDebounceCts?.Dispose();
        _autoPreflightDebounceCts = null;
    }

    private void DisposeNamingAndPreflightState()
    {
        CancelDraftMetadataProbe();
        CancelAutoMetadataProbe();
        CancelVideoPreflightDebounce();
        CancelAutoPreflightDebounce();
    }
}
