using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using FlowEncode.Application;
using FlowEncode.Domain;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.UI.Xaml;

namespace FlowEncode.ViewModels;

public sealed class VapourSynthPreviewWindowViewModel : ObservableObject
{
    private readonly IAppSettingsService _settingsService;
    private AppText _texts;
    private string _windowTitle;
    private string _statusText;
    private string _currentTimeText;
    private string _totalTimeText;
    private string _resolutionText;
    private string _formatText;
    private string _bitDepthText;
    private string _fpsText;
    private string _frameTypeText;
    private string _framePropsText;
    private double _previewImageWidth;
    private double _previewImageHeight;
    private double _secondaryPreviewImageWidth;
    private double _secondaryPreviewImageHeight;
    private int _currentFrame;
    private int _totalFrames;
    private double _frameSliderMaximum;
    private bool _isFramePropsVisible;
    private bool _isCropPanelVisible;
    private bool _isCropOverlayMode = true;
    private string _cropOddWarningText = string.Empty;
    private bool _silentSnapshotEnabled;
    private double _zoomRatio;
    private double _displayScale = 1.0;
    private double _viewportWidth;
    private double _viewportHeight;
    private int _sourceFrameWidth;
    private int _sourceFrameHeight;
    private int _secondaryFrameWidth;
    private int _secondaryFrameHeight;
    private string _snapshotTemplate;
    private string _scalingAlgorithm;
    private PreviewCompareMode _compareMode = PreviewCompareMode.Single;
    private PreviewDifferenceStyle _differenceStyle = PreviewDifferenceStyle.Absolute;
    private PreviewDifferenceGain _differenceGain = PreviewDifferenceGain.Boost;
    private PreviewCompareSizeAlignment _sizeAlignment = PreviewCompareSizeAlignment.Center1To1;
    private int _secondaryFrameOffset;
    private double _subpixelOffsetX;
    private double _subpixelOffsetY;
    private int _temporalSearchRadius = 120;
    private bool _isAutoAlignBusy;
    private string _alignStatusText = string.Empty;
    private bool _isPipetteEnabled;
    private bool _isPipetteLocked;
    private string _pipetteReadoutText = string.Empty;
    private string _pipetteDetailText = string.Empty;
    private string _activeInspectorTab = "basket";
    private bool _isExportBusy;
    private string _basketStatusText = string.Empty;
    private string _lastSlowPicsUrl = string.Empty;
    private bool _isWorstScanBusy;
    private string _worstScanStatusText = string.Empty;
    private double _worstSkipMinutes = 10.0;
    private int _worstSampleCount = 80;
    private string _worstMetric = "xpsnr";
    private bool _hasCambi;
    private bool _canReturnToBoundScript;
    private string _propsSearchText = string.Empty;
    private bool _propsOnlyDiffs;
    private IReadOnlyList<VapourSynthPreviewFrameProperty> _lastPrimaryProps = [];
    private IReadOnlyList<VapourSynthPreviewFrameProperty> _lastSecondaryProps = [];
    private int _lastPropsPrimaryOutputIndex;
    private int _lastPropsPrimaryFrameNumber;
    private int? _lastPropsSecondaryOutputIndex;
    private int? _lastPropsSecondaryFrameNumber;
    private int? _pendingSceneStartFrame;
    private StringChoiceOption? _selectedWorstSkipOption;
    private StringChoiceOption? _selectedWorstSampleOption;
    private StringChoiceOption? _selectedWorstMetricOption;
    private StringChoiceOption? _selectedTemporalSearchRadiusOption;
    private int _flickerIntervalMs = 500;
    private bool _isShowingSecondaryInFlip;
    private bool _isTemporaryFlipToB;
    private PreviewPlaneMode _planeMode = PreviewPlaneMode.Rgb;
    private PreviewAlphaMode _alphaMode = PreviewAlphaMode.None;
    private bool _isLoupeEnabled;
    private bool _isLoupeDualCompare = true;
    private bool _isLoupePinned;
    private int _loupeZoomFactor = PreviewLoupeGeometry.DefaultZoom;
    private bool _toneMapHdr;
    private double _toneMapTargetNits = 203.0;
    private bool _separateFields;
    private bool _legalRangeAlert;
    private bool _isHdrDetected;
    private string? _hdrTransferName;
    private bool _isHdrBannerDismissed;
    private double _splitRatio = 0.5;
    private string _compareInfoText = string.Empty;
    private string _compareOutputABadgeText = string.Empty;
    private string _compareOutputBBadgeText = string.Empty;
    private bool _showFrameInfoHud = true;
    private bool _includeBasketExportFrameInfo = true;
    private string? _lastPrimaryFrameType;
    private string? _lastSecondaryFrameType;
    private int? _lastPrimaryFrameNumber;
    private int? _lastSecondaryFrameNumber;
    private bool _hasCompareDimensionMismatch;
    private VapourSynthPreviewOutputOption? _selectedOutput;
    private VapourSynthPreviewOutputOption? _selectedSecondaryOutput;
    private PreviewCompareModeOption? _selectedCompareModeOption;
    private PreviewDifferenceStyleOption? _selectedDifferenceStyleOption;
    private PreviewDifferenceGainOption? _selectedDifferenceGainOption;
    private PreviewCompareSizeAlignmentOption? _selectedSizeAlignmentOption;
    private PreviewFlickerIntervalOption? _selectedFlickerIntervalOption;
    private StringChoiceOption? _selectedZoomMode;
    private StringChoiceOption? _selectedTimelineMode;
    private StringChoiceOption? _selectedCropMode;
    private StringChoiceOption? _selectedOutputSyncMode;
    private StringChoiceOption? _selectedScalingAlgorithmMode;

    public VapourSynthPreviewWindowViewModel(IAppSettingsService settingsService)
    {
        _settingsService = settingsService;
        var settings = settingsService.Load();
        _texts = new AppText(settings.Language);
        _scalingAlgorithm = settings.PreviewScalingAlgorithm;
        _windowTitle = _texts.VapourSynthPreviewWindowTitle(_texts.VapourSynthWorkspaceTitle);
        _statusText = _texts.VapourSynthPreviewIdleStatus;
        _currentTimeText = _texts.VapourSynthPreviewUnknownTime;
        _totalTimeText = _texts.VapourSynthPreviewUnknownTime;
        _resolutionText = "-";
        _formatText = "-";
        _bitDepthText = "-";
        _fpsText = "-";
        _frameTypeText = "-";
        _framePropsText = _texts.VapourSynthPreviewFramePropsPlaceholder;
        _zoomRatio = 1.0;
        _snapshotTemplate = "{scriptName}-out{output}-frame{frame}";
        Outputs = [];
        ZoomModes = [];
        TimelineModes = [];
        CropModes = [];
        OutputSyncModes = [];
        RebuildChoiceLists();
    }

    public AppText Texts
    {
        get => _texts;
        private set => SetProperty(ref _texts, value);
    }

    public ObservableCollection<VapourSynthPreviewOutputOption> Outputs { get; }

    public ObservableCollection<PreviewCompareModeOption> CompareModes { get; } = [];

    public ObservableCollection<PreviewDifferenceStyleOption> DifferenceStyles { get; } = [];

    public ObservableCollection<PreviewDifferenceGainOption> DifferenceGains { get; } = [];

    public ObservableCollection<PreviewCompareSizeAlignmentOption> SizeAlignments { get; } = [];

    public ObservableCollection<PreviewFlickerIntervalOption> FlickerIntervals { get; } = [];

    public ObservableCollection<StringChoiceOption> TemporalSearchRadii { get; } = [];

    public ObservableCollection<PreviewBasketFrameItem> BookmarkedFrames { get; } = [];

    public ObservableCollection<PreviewWorstFrameRowItem> WorstFrameResults { get; } = [];

    public ObservableCollection<PreviewSceneRangeItem> SceneRanges { get; } = [];

    public ObservableCollection<StringChoiceOption> WorstSkipOptions { get; } = [];

    public ObservableCollection<StringChoiceOption> WorstSampleOptions { get; } = [];

    public ObservableCollection<StringChoiceOption> WorstMetricOptions { get; } = [];

    public ObservableCollection<StringChoiceOption> ZoomModes { get; }

    public ObservableCollection<StringChoiceOption> TimelineModes { get; }

    public ObservableCollection<StringChoiceOption> CropModes { get; }

    public ObservableCollection<StringChoiceOption> OutputSyncModes { get; }

    public ObservableCollection<StringChoiceOption> ScalingAlgorithmModes { get; } = [];

    public ObservableCollection<VapourSynthPreviewChapterOption> Chapters { get; } = [];

    public string WindowTitle
    {
        get => _windowTitle;
        private set => SetProperty(ref _windowTitle, value);
    }

    public string StatusText
    {
        get => _statusText;
        private set => SetProperty(ref _statusText, value);
    }

    public string CurrentTimeText
    {
        get => _currentTimeText;
        private set
        {
            if (SetProperty(ref _currentTimeText, value))
            {
                OnPropertyChanged(nameof(TimeProgressText));
                RaiseTimelinePropertyChanges();
            }
        }
    }

    public string TotalTimeText
    {
        get => _totalTimeText;
        private set
        {
            if (SetProperty(ref _totalTimeText, value))
            {
                OnPropertyChanged(nameof(TimeProgressText));
                RaiseTimelinePropertyChanges();
            }
        }
    }

    public string ResolutionText
    {
        get => _resolutionText;
        private set => SetProperty(ref _resolutionText, value);
    }

    public string FormatText
    {
        get => _formatText;
        private set => SetProperty(ref _formatText, value);
    }

    public string BitDepthText
    {
        get => _bitDepthText;
        private set => SetProperty(ref _bitDepthText, value);
    }

    public string FpsText
    {
        get => _fpsText;
        private set => SetProperty(ref _fpsText, value);
    }

    public string FrameTypeText
    {
        get => _frameTypeText;
        private set => SetProperty(ref _frameTypeText, value);
    }

    public string FramePropsText
    {
        get => _framePropsText;
        private set => SetProperty(ref _framePropsText, value);
    }

    public double PreviewImageWidth
    {
        get => _previewImageWidth;
        private set => SetProperty(ref _previewImageWidth, value);
    }

    public double PreviewImageHeight
    {
        get => _previewImageHeight;
        private set => SetProperty(ref _previewImageHeight, value);
    }

    public double SecondaryPreviewImageWidth
    {
        get => _secondaryPreviewImageWidth;
        private set => SetProperty(ref _secondaryPreviewImageWidth, value);
    }

    public double SecondaryPreviewImageHeight
    {
        get => _secondaryPreviewImageHeight;
        private set => SetProperty(ref _secondaryPreviewImageHeight, value);
    }

    public int CurrentFrame
    {
        get => _currentFrame;
        private set
        {
            if (SetProperty(ref _currentFrame, value))
            {
                RaiseTimelinePropertyChanges();
            }
        }
    }

    public int TotalFrames
    {
        get => _totalFrames;
        private set
        {
            if (SetProperty(ref _totalFrames, value))
            {
                RaiseTimelinePropertyChanges();
            }
        }
    }

    internal PreviewStepSize StepSize { get; } = new();

    public double FrameSliderMaximum
    {
        get => _frameSliderMaximum;
        private set => SetProperty(ref _frameSliderMaximum, value);
    }

    private bool _framePropsDirty;

    public bool IsFramePropsVisible
    {
        get => _isFramePropsVisible;
        set
        {
            if (SetProperty(ref _isFramePropsVisible, value))
            {
                if (value && _framePropsDirty)
                {
                    _framePropsDirty = false;
                    RebuildFormattedFrameProps();
                }

                OnPropertyChanged(nameof(FramePropsVisibility));
            }
        }
    }

    public bool IsCropPanelVisible
    {
        get => _isCropPanelVisible;
        set
        {
            if (SetProperty(ref _isCropPanelVisible, value))
            {
                RecomputeImageLayout();
                OnPropertyChanged(nameof(CropPanelVisibility));
                OnPropertyChanged(nameof(CropOddWarningVisibility));
            }
        }
    }

    public bool IsCropOverlayMode
    {
        get => _isCropOverlayMode;
        set => SetProperty(ref _isCropOverlayMode, value);
    }

    public string CropOddWarningText
    {
        get => _cropOddWarningText;
        set
        {
            if (SetProperty(ref _cropOddWarningText, value))
            {
                OnPropertyChanged(nameof(CropOddWarningVisibility));
            }
        }
    }

    public Visibility CropOddWarningVisibility =>
        _isCropPanelVisible && !string.IsNullOrWhiteSpace(_cropOddWarningText)
            ? Visibility.Visible
            : Visibility.Collapsed;

    public bool CanReturnToBoundScript
    {
        get => _canReturnToBoundScript;
        set
        {
            if (SetProperty(ref _canReturnToBoundScript, value))
            {
                OnPropertyChanged(nameof(ReturnToScriptVisibility));
                OnPropertyChanged(nameof(ReturnToScriptCommandBarVisibility));
            }
        }
    }

    public Visibility ReturnToScriptVisibility => _canReturnToBoundScript ? Visibility.Visible : Visibility.Collapsed;

    public Visibility ReturnToScriptCommandBarVisibility => _canReturnToBoundScript && !IsCompareModeActive ? Visibility.Visible : Visibility.Collapsed;

    public string PropsSearchText
    {
        get => _propsSearchText;
        set
        {
            if (SetProperty(ref _propsSearchText, value ?? string.Empty))
            {
                RebuildFormattedFrameProps();
            }
        }
    }

    public bool PropsOnlyDiffs
    {
        get => _propsOnlyDiffs;
        set
        {
            if (SetProperty(ref _propsOnlyDiffs, value))
            {
                RebuildFormattedFrameProps();
            }
        }
    }

    public Visibility PropsOnlyDiffsVisibility => IsCompareModeActive ? Visibility.Visible : Visibility.Collapsed;

    public Visibility FramePropsVisibility => _isFramePropsVisible ? Visibility.Visible : Visibility.Collapsed;

    public Visibility CropPanelVisibility => _isCropPanelVisible ? Visibility.Visible : Visibility.Collapsed;

    public double ZoomRatio
    {
        get => _zoomRatio;
        set
        {
            var normalized = Math.Clamp(value, 0.05, 16.0);
            if (SetProperty(ref _zoomRatio, normalized))
            {
                RecomputeImageLayout();
            }
        }
    }

    public bool SilentSnapshotEnabled
    {
        get => _silentSnapshotEnabled;
        set => SetProperty(ref _silentSnapshotEnabled, value);
    }

    public string SnapshotTemplate
    {
        get => _snapshotTemplate;
        set => SetProperty(ref _snapshotTemplate, value ?? string.Empty);
    }

    public VapourSynthPreviewOutputOption? SelectedOutput
    {
        get => _selectedOutput;
        set
        {
            if (SetProperty(ref _selectedOutput, value))
            {
                UpdateCompareBadges();
                RaiseAlphaAvailabilityPropertyChanges();
            }
        }
    }

    public VapourSynthPreviewOutputOption? SelectedSecondaryOutput
    {
        get => _selectedSecondaryOutput;
        set
        {
            if (SetProperty(ref _selectedSecondaryOutput, value))
            {
                UpdateCompareBadges();
                RaiseAlphaAvailabilityPropertyChanges();
            }
        }
    }

    public PreviewCompareMode CompareMode
    {
        get => _compareMode;
        set
        {
            var normalized = PreviewCompareCoordinator.NormalizeMode(value, Outputs.Count);
            if (SetProperty(ref _compareMode, normalized))
            {
                _selectedCompareModeOption = CompareModes.FirstOrDefault(option => option.Mode == normalized)
                    ?? CompareModes.FirstOrDefault();
                OnPropertyChanged(nameof(SelectedCompareModeOption));
                RaiseCompareStatePropertyChanges();
                RecomputeImageLayout();
            }
        }
    }

    public PreviewCompareModeOption? SelectedCompareModeOption
    {
        get => _selectedCompareModeOption;
        set
        {
            if (value is null)
            {
                return;
            }

            CompareMode = value.Mode;
        }
    }

    public PreviewDifferenceStyle DifferenceStyle
    {
        get => _differenceStyle;
        set
        {
            if (SetProperty(ref _differenceStyle, value))
            {
                _selectedDifferenceStyleOption = DifferenceStyles.FirstOrDefault(option => option.Style == value)
                    ?? DifferenceStyles.FirstOrDefault();
                OnPropertyChanged(nameof(SelectedDifferenceStyleOption));
            }
        }
    }

    public PreviewDifferenceStyleOption? SelectedDifferenceStyleOption
    {
        get => _selectedDifferenceStyleOption;
        set
        {
            if (value is null) return;
            DifferenceStyle = value.Style;
        }
    }

    public int SecondaryFrameOffset
    {
        get => _secondaryFrameOffset;
        set
        {
            var clamped = Math.Clamp(value, -100000, 100000);
            if (SetProperty(ref _secondaryFrameOffset, clamped))
            {
                OnPropertyChanged(nameof(AlignButtonLabel));
        OnPropertyChanged(nameof(CanRunAutoAlign));
        OnPropertyChanged(nameof(CanStartWorstScan));
                OnPropertyChanged(nameof(HasSecondaryFrameOffset));
                UpdateCompareBadges(CurrentFrame);
            }
        }
    }

    public bool HasSecondaryFrameOffset => _secondaryFrameOffset != 0;

    public double SubpixelOffsetX
    {
        get => _subpixelOffsetX;
        set
        {
            var clamped = Math.Round(Math.Clamp(value, -64.0, 64.0), 3);
            if (SetProperty(ref _subpixelOffsetX, clamped))
            {
                OnPropertyChanged(nameof(HasSubpixelOffset));
                OnPropertyChanged(nameof(AlignButtonLabel));
        OnPropertyChanged(nameof(CanRunAutoAlign));
        OnPropertyChanged(nameof(CanStartWorstScan));
                OnPropertyChanged(nameof(SecondaryRenderOptions));
            }
        }
    }

    public double SubpixelOffsetY
    {
        get => _subpixelOffsetY;
        set
        {
            var clamped = Math.Round(Math.Clamp(value, -64.0, 64.0), 3);
            if (SetProperty(ref _subpixelOffsetY, clamped))
            {
                OnPropertyChanged(nameof(HasSubpixelOffset));
                OnPropertyChanged(nameof(AlignButtonLabel));
        OnPropertyChanged(nameof(CanRunAutoAlign));
        OnPropertyChanged(nameof(CanStartWorstScan));
                OnPropertyChanged(nameof(SecondaryRenderOptions));
            }
        }
    }

    public bool HasSubpixelOffset => Math.Abs(_subpixelOffsetX) >= 0.0005 || Math.Abs(_subpixelOffsetY) >= 0.0005;

    public string AlignButtonLabel => Texts.VapourSynthPreviewAlignFlyoutButton(_secondaryFrameOffset, _subpixelOffsetX, _subpixelOffsetY);

    public int TemporalSearchRadius
    {
        get => _temporalSearchRadius;
        set
        {
            var normalized = Math.Clamp(value, 16, 1200);
            if (SetProperty(ref _temporalSearchRadius, normalized))
            {
                _selectedTemporalSearchRadiusOption = TemporalSearchRadii.FirstOrDefault(o => o.Value == normalized.ToString())
                    ?? TemporalSearchRadii.FirstOrDefault();
                OnPropertyChanged(nameof(SelectedTemporalSearchRadiusOption));
            }
        }
    }

    public StringChoiceOption? SelectedTemporalSearchRadiusOption
    {
        get => _selectedTemporalSearchRadiusOption;
        set
        {
            if (value is not null && int.TryParse(value.Value, out var radius))
            {
                TemporalSearchRadius = radius;
            }
        }
    }

    public bool IsAutoAlignBusy
    {
        get => _isAutoAlignBusy;
        set
        {
            if (SetProperty(ref _isAutoAlignBusy, value))
            {
                OnPropertyChanged(nameof(CanRunAutoAlign));
        OnPropertyChanged(nameof(CanStartWorstScan));
            }
        }
    }

    public bool CanRunAutoAlign => !_isAutoAlignBusy && IsCompareModeActive;

    public string AlignStatusText
    {
        get => _alignStatusText;
        set
        {
            if (SetProperty(ref _alignStatusText, value))
            {
                OnPropertyChanged(nameof(AlignStatusVisibility));
            }
        }
    }

    public Visibility AlignStatusVisibility => string.IsNullOrWhiteSpace(_alignStatusText) ? Visibility.Collapsed : Visibility.Visible;

    public bool IsPipetteEnabled
    {
        get => _isPipetteEnabled;
        set
        {
            if (SetProperty(ref _isPipetteEnabled, value))
            {
                if (!value)
                {
                    IsPipetteLocked = false;
                }
                OnPropertyChanged(nameof(PipetteOverlayVisibility));
                OnPropertyChanged(nameof(PipetteDetailVisibility));
            }
        }
    }

    public bool IsPipetteLocked
    {
        get => _isPipetteLocked;
        set => SetProperty(ref _isPipetteLocked, value);
    }

    public string PipetteReadoutText
    {
        get => _pipetteReadoutText;
        set
        {
            if (SetProperty(ref _pipetteReadoutText, value))
            {
                OnPropertyChanged(nameof(PipetteOverlayVisibility));
            }
        }
    }

    public string PipetteDetailText
    {
        get => _pipetteDetailText;
        set
        {
            if (SetProperty(ref _pipetteDetailText, value))
            {
                OnPropertyChanged(nameof(PipetteDetailVisibility));
            }
        }
    }

    public Visibility PipetteOverlayVisibility => _isPipetteEnabled && !string.IsNullOrWhiteSpace(_pipetteReadoutText)
        ? Visibility.Visible
        : Visibility.Collapsed;

    public Visibility PipetteDetailVisibility => _isPipetteEnabled && !string.IsNullOrWhiteSpace(_pipetteDetailText)
        ? Visibility.Visible
        : Visibility.Collapsed;

    public string ActiveInspectorTab
    {
        get => _activeInspectorTab;
        set
        {
            var normalized = value?.Trim().ToLowerInvariant() switch
            {
                "props" => "props",
                "worst" => "worst",
                "scenes" => "scenes",
                _ => "basket"
            };
            if (SetProperty(ref _activeInspectorTab, normalized))
            {
                OnPropertyChanged(nameof(IsPropsTabActive));
                OnPropertyChanged(nameof(IsBasketTabActive));
                OnPropertyChanged(nameof(IsWorstTabActive));
                OnPropertyChanged(nameof(IsScenesTabActive));
                OnPropertyChanged(nameof(InspectorPropsVisibility));
                OnPropertyChanged(nameof(InspectorBasketVisibility));
                OnPropertyChanged(nameof(InspectorWorstVisibility));
                OnPropertyChanged(nameof(InspectorScenesVisibility));
            }
        }
    }

    public bool IsPropsTabActive => string.Equals(_activeInspectorTab, "props", StringComparison.OrdinalIgnoreCase);

    public bool IsBasketTabActive => string.Equals(_activeInspectorTab, "basket", StringComparison.OrdinalIgnoreCase);

    public bool IsWorstTabActive => string.Equals(_activeInspectorTab, "worst", StringComparison.OrdinalIgnoreCase);

    public bool IsScenesTabActive => string.Equals(_activeInspectorTab, "scenes", StringComparison.OrdinalIgnoreCase);

    public Visibility InspectorPropsVisibility => IsPropsTabActive ? Visibility.Visible : Visibility.Collapsed;

    public Visibility InspectorBasketVisibility => IsBasketTabActive ? Visibility.Visible : Visibility.Collapsed;

    public Visibility InspectorWorstVisibility => IsWorstTabActive ? Visibility.Visible : Visibility.Collapsed;

    public Visibility InspectorScenesVisibility => IsScenesTabActive ? Visibility.Visible : Visibility.Collapsed;

    public bool IsWorstScanBusy
    {
        get => _isWorstScanBusy;
        set
        {
            if (SetProperty(ref _isWorstScanBusy, value))
            {
                OnPropertyChanged(nameof(CanStartWorstScan));
                OnPropertyChanged(nameof(WorstScanCancelVisibility));
            }
        }
    }

    public Visibility WorstScanCancelVisibility => _isWorstScanBusy ? Visibility.Visible : Visibility.Collapsed;

    private bool IsSingleOutputCambiSelected =>
        Outputs.Count >= 1 && string.Equals(_worstMetric, "cambi", StringComparison.OrdinalIgnoreCase);

    public bool CanStartWorstScan => !_isWorstScanBusy && (CanCompareOutputs || IsSingleOutputCambiSelected);

    public Visibility WorstNeedsCompareVisibility =>
        !CanCompareOutputs && !IsSingleOutputCambiSelected && WorstFrameResults.Count == 0
            ? Visibility.Visible
            : Visibility.Collapsed;

    public bool HasWorstScanResults => WorstFrameResults.Count > 0;

    public string WorstScanStatusText
    {
        get => _worstScanStatusText;
        set
        {
            if (SetProperty(ref _worstScanStatusText, value))
            {
                OnPropertyChanged(nameof(WorstScanStatusVisibility));
            }
        }
    }

    public Visibility WorstScanStatusVisibility => string.IsNullOrWhiteSpace(_worstScanStatusText) ? Visibility.Collapsed : Visibility.Visible;

    public double WorstSkipMinutes
    {
        get => _worstSkipMinutes;
        set => SetProperty(ref _worstSkipMinutes, Math.Clamp(value, 0.0, 60.0));
    }

    public StringChoiceOption? SelectedWorstSkipOption
    {
        get => _selectedWorstSkipOption;
        set
        {
            if (SetProperty(ref _selectedWorstSkipOption, value) && value is not null && double.TryParse(value.Value, out var mins))
            {
                WorstSkipMinutes = mins;
            }
        }
    }

    public int WorstSampleCount
    {
        get => _worstSampleCount;
        set => SetProperty(ref _worstSampleCount, Math.Clamp(value, 10, 300));
    }

    public StringChoiceOption? SelectedWorstSampleOption
    {
        get => _selectedWorstSampleOption;
        set
        {
            if (SetProperty(ref _selectedWorstSampleOption, value) && value is not null && int.TryParse(value.Value, out var cnt))
            {
                WorstSampleCount = cnt;
            }
        }
    }

    public string WorstMetric
    {
        get => _worstMetric;
        set
        {
            if (SetProperty(ref _worstMetric, string.IsNullOrWhiteSpace(value) ? "xpsnr" : value))
            {
                OnPropertyChanged(nameof(CanStartWorstScan));
                OnPropertyChanged(nameof(WorstNeedsCompareVisibility));
            }
        }
    }

    public StringChoiceOption? SelectedWorstMetricOption
    {
        get => _selectedWorstMetricOption;
        set
        {
            if (SetProperty(ref _selectedWorstMetricOption, value) && value is not null)
            {
                WorstMetric = value.Value;
            }
        }
    }

    public void NotifyWorstScanResultsChanged()
    {
        OnPropertyChanged(nameof(HasWorstScanResults));
        OnPropertyChanged(nameof(WorstNeedsCompareVisibility));
    }

    public int? PendingSceneStartFrame
    {
        get => _pendingSceneStartFrame;
        set
        {
            if (SetProperty(ref _pendingSceneStartFrame, value))
            {
                OnPropertyChanged(nameof(PendingSceneInText));
                OnPropertyChanged(nameof(PendingSceneInVisibility));
            }
        }
    }

    public string PendingSceneInText => _pendingSceneStartFrame is int s
        ? Texts.VapourSynthPreviewScenePendingInText(s)
        : string.Empty;

    public Visibility PendingSceneInVisibility => _pendingSceneStartFrame.HasValue ? Visibility.Visible : Visibility.Collapsed;

    public bool HasSceneRanges => SceneRanges.Count > 0;

    public Visibility ScenesEmptyVisibility => SceneRanges.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

    public void NotifySceneRangesChanged()
    {
        OnPropertyChanged(nameof(HasSceneRanges));
        OnPropertyChanged(nameof(ScenesEmptyVisibility));
    }

    public bool IsExportBusy
    {
        get => _isExportBusy;
        set
        {
            if (SetProperty(ref _isExportBusy, value))
            {
                OnPropertyChanged(nameof(CanExportBasket));
                OnPropertyChanged(nameof(CanSampleBasket));
                OnPropertyChanged(nameof(BasketExportCancelVisibility));
            }
        }
    }

    public Visibility BasketExportCancelVisibility => _isExportBusy ? Visibility.Visible : Visibility.Collapsed;

    public bool CanExportBasket => !_isExportBusy && BookmarkedFrames.Count > 0 && Outputs.Count > 0;

    public bool CanSampleBasket => !_isExportBusy && Outputs.Count > 0;

    public string LastSlowPicsUrl
    {
        get => _lastSlowPicsUrl;
        set
        {
            if (SetProperty(ref _lastSlowPicsUrl, value ?? string.Empty))
            {
                OnPropertyChanged(nameof(SlowPicsResultVisibility));
            }
        }
    }

    public Visibility SlowPicsResultVisibility => string.IsNullOrWhiteSpace(_lastSlowPicsUrl) ? Visibility.Collapsed : Visibility.Visible;

    public bool IncludeBasketExportFrameInfo
    {
        get => _includeBasketExportFrameInfo;
        set => SetProperty(ref _includeBasketExportFrameInfo, value);
    }

    public Visibility BasketEmptyVisibility => BookmarkedFrames.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

    public string BasketModeHintText => BookmarkedFrames.Count == 0
        ? string.Empty
        : Texts.VapourSynthPreviewBasketModeHint(BookmarkedFrames.Count);

    public string BasketStatusText
    {
        get => _basketStatusText;
        set
        {
            if (SetProperty(ref _basketStatusText, value))
            {
                OnPropertyChanged(nameof(BasketStatusVisibility));
            }
        }
    }

    public Visibility BasketStatusVisibility => string.IsNullOrWhiteSpace(_basketStatusText) ? Visibility.Collapsed : Visibility.Visible;

    public void NotifyBasketChanged()
    {
        OnPropertyChanged(nameof(CanExportBasket));
        OnPropertyChanged(nameof(CanSampleBasket));
        OnPropertyChanged(nameof(BasketEmptyVisibility));
        OnPropertyChanged(nameof(BasketModeHintText));
    }

    public int FlickerIntervalMs
    {
        get => _flickerIntervalMs;
        set
        {
            var normalized = Math.Clamp(value, 100, 5000);
            if (SetProperty(ref _flickerIntervalMs, normalized))
            {
                _selectedFlickerIntervalOption = FlickerIntervals.FirstOrDefault(option => option.Milliseconds == normalized)
                    ?? FlickerIntervals.FirstOrDefault();
                OnPropertyChanged(nameof(SelectedFlickerIntervalOption));
            }
        }
    }

    public PreviewFlickerIntervalOption? SelectedFlickerIntervalOption
    {
        get => _selectedFlickerIntervalOption;
        set
        {
            if (value is null) return;
            FlickerIntervalMs = value.Milliseconds;
        }
    }

    public bool IsShowingSecondaryInFlip
    {
        get => _isShowingSecondaryInFlip;
        set
        {
            if (SetProperty(ref _isShowingSecondaryInFlip, value))
            {
                OnPropertyChanged(nameof(IsActiveFlipShowingB));
                OnPropertyChanged(nameof(ActiveFlipBadgeBorderBrush));
                OnPropertyChanged(nameof(ActiveFlipBadgeText));
                OnPropertyChanged(nameof(ActiveFlipBadgeVisibility));
            }
        }
    }

    public bool IsTemporaryFlipToB
    {
        get => _isTemporaryFlipToB;
        set
        {
            if (SetProperty(ref _isTemporaryFlipToB, value))
            {
                OnPropertyChanged(nameof(SingleViewportVisibility));
                OnPropertyChanged(nameof(SideBySideViewportVisibility));
                OnPropertyChanged(nameof(WipeOverlayVisibility));
                OnPropertyChanged(nameof(CompareHudVisibility));
                OnPropertyChanged(nameof(IsActiveFlipShowingB));
                OnPropertyChanged(nameof(ActiveFlipBadgeBorderBrush));
                OnPropertyChanged(nameof(ActiveFlipBadgeText));
                OnPropertyChanged(nameof(ActiveFlipBadgeVisibility));
            }
        }
    }

    public PreviewPlaneMode PlaneMode
    {
        get => _planeMode;
        set => SetProperty(ref _planeMode, value);
    }

    public PreviewAlphaMode AlphaMode
    {
        get => _alphaMode;
        set
        {
            if (SetProperty(ref _alphaMode, value))
            {
                OnPropertyChanged(nameof(IsAlphaModeNone));
                OnPropertyChanged(nameof(IsAlphaModeMaskTint));
                OnPropertyChanged(nameof(IsAlphaModeCheckerboard));
                OnPropertyChanged(nameof(IsAlphaModePlane));
                OnPropertyChanged(nameof(CurrentRenderOptions));
                OnPropertyChanged(nameof(SecondaryRenderOptions));
            }
        }
    }

    public bool IsAlphaModeNone => _alphaMode == PreviewAlphaMode.None;
    public bool IsAlphaModeMaskTint => _alphaMode == PreviewAlphaMode.MaskTint;
    public bool IsAlphaModeCheckerboard => _alphaMode == PreviewAlphaMode.Checkerboard;
    public bool IsAlphaModePlane => _alphaMode == PreviewAlphaMode.AlphaPlane;

    public bool HasVisibleAlphaOutput =>
        (_selectedOutput?.Info.HasAlpha ?? false)
        || (IsCompareModeActive && (_selectedSecondaryOutput?.Info.HasAlpha ?? false));

    public Visibility AlphaBannerVisibility => HasVisibleAlphaOutput
        ? Visibility.Visible
        : Visibility.Collapsed;

    public string AlphaModeNoneLabel => Texts.VapourSynthPreviewAlphaModeLabel(PreviewAlphaMode.None);
    public string AlphaModeMaskTintLabel => Texts.VapourSynthPreviewAlphaModeLabel(PreviewAlphaMode.MaskTint);
    public string AlphaModeCheckerboardLabel => Texts.VapourSynthPreviewAlphaModeLabel(PreviewAlphaMode.Checkerboard);
    public string AlphaModePlaneLabel => Texts.VapourSynthPreviewAlphaModeLabel(PreviewAlphaMode.AlphaPlane);

    public bool IsLoupeEnabled
    {
        get => _isLoupeEnabled;
        set => SetProperty(ref _isLoupeEnabled, value);
    }

    public bool IsLoupeDualCompare
    {
        get => _isLoupeDualCompare;
        set => SetProperty(ref _isLoupeDualCompare, value);
    }

    public bool IsLoupePinned
    {
        get => _isLoupePinned;
        set => SetProperty(ref _isLoupePinned, value);
    }

    public int LoupeZoomFactor
    {
        get => _loupeZoomFactor;
        set => SetProperty(ref _loupeZoomFactor, PreviewLoupeGeometry.ClampZoom(value));
    }

    public bool ToneMapHdr
    {
        get => _toneMapHdr;
        set
        {
            if (SetProperty(ref _toneMapHdr, value))
            {
                OnPropertyChanged(nameof(HdrBannerVisibility));
            }
        }
    }

    public double ToneMapTargetNits
    {
        get => _toneMapTargetNits;
        set => SetProperty(ref _toneMapTargetNits, Math.Clamp(value, 50.0, 1000.0));
    }

    public bool SeparateFields
    {
        get => _separateFields;
        set => SetProperty(ref _separateFields, value);
    }

    public bool LegalRangeAlert
    {
        get => _legalRangeAlert;
        set => SetProperty(ref _legalRangeAlert, value);
    }

    public PreviewRenderOptions CurrentRenderOptions => new(
        _planeMode,
        _toneMapHdr && _isHdrDetected,
        _toneMapTargetNits,
        _separateFields,
        _legalRangeAlert,
        AlphaMode: _alphaMode);

    public PreviewRenderOptions SecondaryRenderOptions => new(
        _planeMode,
        _toneMapHdr && _isHdrDetected,
        _toneMapTargetNits,
        _separateFields,
        _legalRangeAlert,
        _subpixelOffsetX,
        _subpixelOffsetY,
        AlphaMode: _alphaMode);

    public bool IsHdrDetected
    {
        get => _isHdrDetected;
        private set
        {
            if (SetProperty(ref _isHdrDetected, value))
            {
                OnPropertyChanged(nameof(HdrBannerVisibility));
                OnPropertyChanged(nameof(HdrBannerText));
            }
        }
    }

    public string? HdrTransferName
    {
        get => _hdrTransferName;
        private set
        {
            if (SetProperty(ref _hdrTransferName, value))
            {
                OnPropertyChanged(nameof(HdrBannerText));
            }
        }
    }

    public bool IsHdrBannerDismissed
    {
        get => _isHdrBannerDismissed;
        set
        {
            if (SetProperty(ref _isHdrBannerDismissed, value))
            {
                OnPropertyChanged(nameof(HdrBannerVisibility));
            }
        }
    }

    public Visibility HdrBannerVisibility => _isHdrDetected && !_toneMapHdr && !_isHdrBannerDismissed
        ? Visibility.Visible
        : Visibility.Collapsed;

    public string HdrBannerText => Texts.VapourSynthPreviewHdrBannerMessage(_hdrTransferName);

    public PreviewDifferenceGain DifferenceGain
    {
        get => _differenceGain;
        set
        {
            if (SetProperty(ref _differenceGain, value))
            {
                _selectedDifferenceGainOption = DifferenceGains.FirstOrDefault(option => option.Gain == value)
                    ?? DifferenceGains.FirstOrDefault();
                OnPropertyChanged(nameof(SelectedDifferenceGainOption));
            }
        }
    }

    public PreviewDifferenceGainOption? SelectedDifferenceGainOption
    {
        get => _selectedDifferenceGainOption;
        set
        {
            if (value is null)
            {
                return;
            }

            DifferenceGain = value.Gain;
        }
    }

    public PreviewCompareSizeAlignment SizeAlignment
    {
        get => _sizeAlignment;
        set
        {
            if (SetProperty(ref _sizeAlignment, value))
            {
                _selectedSizeAlignmentOption = SizeAlignments.FirstOrDefault(option => option.Alignment == value)
                    ?? SizeAlignments.FirstOrDefault();
                OnPropertyChanged(nameof(SelectedSizeAlignmentOption));
                RecomputeImageLayout();
            }
        }
    }

    public PreviewCompareSizeAlignmentOption? SelectedSizeAlignmentOption
    {
        get => _selectedSizeAlignmentOption;
        set
        {
            if (value is null)
            {
                return;
            }

            SizeAlignment = value.Alignment;
        }
    }

    public bool HasCompareDimensionMismatch
    {
        get => _hasCompareDimensionMismatch;
        private set
        {
            if (SetProperty(ref _hasCompareDimensionMismatch, value))
            {
                OnPropertyChanged(nameof(SizeAlignmentVisibility));
            }
        }
    }

    public double SplitRatio
    {
        get => _splitRatio;
        set
        {
            var clamped = PreviewCompareCoordinator.ClampSplitRatio(value);
            if (SetProperty(ref _splitRatio, clamped))
            {
                OnPropertyChanged(nameof(SplitPercentageText));
            }
        }
    }

    public string SplitPercentageText => $"{Math.Round(_splitRatio * 100)}%";

    public string CompareInfoText
    {
        get => _compareInfoText;
        private set => SetProperty(ref _compareInfoText, value);
    }

    public string CompareOutputABadgeText
    {
        get => _compareOutputABadgeText;
        private set => SetProperty(ref _compareOutputABadgeText, value);
    }

    public string CompareOutputBBadgeText
    {
        get => _compareOutputBBadgeText;
        private set => SetProperty(ref _compareOutputBBadgeText, value);
    }

    public bool CanCompareOutputs => PreviewCompareCoordinator.CanCompare(Outputs.Count);

    public bool IsCompareModeActive => CanCompareOutputs && _compareMode != PreviewCompareMode.Single;

    public bool IsWipeMode => CanCompareOutputs && _compareMode == PreviewCompareMode.Wipe;

    public bool IsSideBySideMode => CanCompareOutputs && _compareMode == PreviewCompareMode.SideBySide;

    public bool IsDifferenceMode => CanCompareOutputs && _compareMode == PreviewCompareMode.Difference;

    public bool IsFlickerMode => CanCompareOutputs && _compareMode == PreviewCompareMode.Flicker;

    public Visibility CompareBarVisibility => IsCompareModeActive ? Visibility.Visible : Visibility.Collapsed;

    public Visibility SingleOutputSelectorVisibility => IsCompareModeActive ? Visibility.Collapsed : Visibility.Visible;

    public Visibility SingleViewportVisibility => IsSideBySideMode && !_isTemporaryFlipToB ? Visibility.Collapsed : Visibility.Visible;

    public Visibility SideBySideViewportVisibility => IsSideBySideMode && !_isTemporaryFlipToB ? Visibility.Visible : Visibility.Collapsed;

    public Visibility WipeOverlayVisibility => IsWipeMode && !_isTemporaryFlipToB ? Visibility.Visible : Visibility.Collapsed;

    public Visibility DifferenceGainVisibility => IsDifferenceMode ? Visibility.Visible : Visibility.Collapsed;

    public Visibility FlickerControlsVisibility => IsFlickerMode ? Visibility.Visible : Visibility.Collapsed;

    public bool ShowFrameInfoHud
    {
        get => _showFrameInfoHud;
        set
        {
            if (SetProperty(ref _showFrameInfoHud, value))
            {
                OnPropertyChanged(nameof(CompareHudVisibility));
                OnPropertyChanged(nameof(ActiveFlipBadgeVisibility));
            }
        }
    }

    public Visibility CompareHudVisibility => _showFrameInfoHud && IsCompareModeActive && !_isTemporaryFlipToB
        ? Visibility.Visible
        : Visibility.Collapsed;

    public bool IsActiveFlipShowingB => (IsFlickerMode || _isTemporaryFlipToB) && _isShowingSecondaryInFlip;

    public Microsoft.UI.Xaml.Media.SolidColorBrush ActiveFlipBadgeBorderBrush => new(
        IsActiveFlipShowingB
            ? Windows.UI.Color.FromArgb(255, 255, 183, 77)
            : Windows.UI.Color.FromArgb(255, 79, 195, 247));

    public Visibility ActiveFlipBadgeVisibility => _showFrameInfoHud && ((IsCompareModeActive && IsFlickerMode) || _isTemporaryFlipToB)
        ? Visibility.Visible
        : Visibility.Collapsed;

    public string ActiveFlipBadgeText => IsActiveFlipShowingB
        ? CompareOutputBBadgeText
        : CompareOutputABadgeText;

    public Visibility SizeAlignmentVisibility => (IsWipeMode || IsDifferenceMode || IsFlickerMode) && HasCompareDimensionMismatch
        ? Visibility.Visible
        : Visibility.Collapsed;

    public string CompareButtonTooltip => CanCompareOutputs
        ? Texts.VapourSynthPreviewCompareHint
        : Texts.VapourSynthPreviewCompareNeedsTwoOutputsHint;

    public StringChoiceOption? SelectedZoomMode
    {
        get => _selectedZoomMode;
        set
        {
            if (SetProperty(ref _selectedZoomMode, value))
            {
                RecomputeImageLayout();
                OnPropertyChanged(nameof(IsCustomZoomVisible));
                OnPropertyChanged(nameof(CustomZoomVisibility));
            }
        }
    }

    public StringChoiceOption? SelectedTimelineMode
    {
        get => _selectedTimelineMode;
        set
        {
            if (SetProperty(ref _selectedTimelineMode, value))
            {
                RaiseStepLabelChanges();
                RaiseTimelinePropertyChanges();
            }
        }
    }

    public StringChoiceOption? SelectedCropMode
    {
        get => _selectedCropMode;
        set
        {
            if (SetProperty(ref _selectedCropMode, value))
            {
                OnPropertyChanged(nameof(IsAbsoluteCropMode));
            }
        }
    }

    public StringChoiceOption? SelectedOutputSyncMode
    {
        get => _selectedOutputSyncMode;
        set => SetProperty(ref _selectedOutputSyncMode, value);
    }

    public StringChoiceOption? SelectedScalingAlgorithmMode
    {
        get => _selectedScalingAlgorithmMode;
        set
        {
            if (SetProperty(ref _selectedScalingAlgorithmMode, value))
            {
                _scalingAlgorithm = _selectedScalingAlgorithmMode?.Value ?? "nearest";
            }
        }
    }

    public string ScalingAlgorithm => _selectedScalingAlgorithmMode?.Value ?? "nearest";

    public bool IsAbsoluteCropMode => string.Equals(_selectedCropMode?.Value, "absolute", StringComparison.OrdinalIgnoreCase);

    public Visibility CustomZoomVisibility => IsCustomZoomVisible ? Visibility.Visible : Visibility.Collapsed;

    public bool IsCustomZoomVisible => string.Equals(_selectedZoomMode?.Value, "custom", StringComparison.OrdinalIgnoreCase);

    public bool IsTimelineTimeMode => string.Equals(_selectedTimelineMode?.Value, "time", StringComparison.OrdinalIgnoreCase);

    public string TimelineStepHeader => IsTimelineTimeMode ? Texts.VapourSynthPreviewTimeStepHeader : Texts.VapourSynthPreviewStepHeader;
    public string StepBackHint => IsTimelineTimeMode ? Texts.VapourSynthPreviewTimeStepBackButton : Texts.VapourSynthPreviewFrameStepBackButton;
    public string StepForwardHint => IsTimelineTimeMode ? Texts.VapourSynthPreviewTimeStepForwardButton : Texts.VapourSynthPreviewFrameStepForwardButton;

    private void RaiseStepLabelChanges()
    {
        OnPropertyChanged(nameof(TimelineStepHeader));
        OnPropertyChanged(nameof(StepBackHint));
        OnPropertyChanged(nameof(StepForwardHint));
    }

    public string FrameProgressText => _totalFrames <= 0
        ? "0 / 0"
        : $"{_currentFrame} / {Math.Max(0, _totalFrames - 1)}";

    public string TimeProgressText => $"{CurrentTimeText} / {TotalTimeText}";

    public string TimelinePositionText => IsTimelineTimeMode
        ? _currentTimeText
        : _currentFrame.ToString();

    public string TimelineTotalText => IsTimelineTimeMode
        ? _totalTimeText
        : Math.Max(0, _totalFrames - 1).ToString();

    public string TimelineSummaryText => IsTimelineTimeMode
        ? TimeProgressText
        : FrameProgressText;

    public bool HasChapters => Chapters.Count > 0;
    public string ChapterPlaceholder => HasChapters ? Texts.VapourSynthPreviewSelectChapter : Texts.VapourSynthPreviewNoChapters;

    public bool HasCambi
    {
        get => _hasCambi;
        private set => SetProperty(ref _hasCambi, value);
    }

    public void ApplySessionCapabilities(bool hasCambi)
    {
        HasCambi = hasCambi;
        RebuildWorstMetricOptions();
    }

    private void RebuildWorstMetricOptions()
    {
        var previousMetric = _selectedWorstMetricOption?.Value ?? _worstMetric;
        WorstMetricOptions.Clear();
        WorstMetricOptions.Add(new StringChoiceOption("xpsnr", "XPSNR"));
        WorstMetricOptions.Add(new StringChoiceOption("ssimulacra2", "SSIMULACRA2"));
        WorstMetricOptions.Add(new StringChoiceOption("psnr", "PSNR"));
        if (_hasCambi)
        {
            WorstMetricOptions.Add(new StringChoiceOption("cambi", "CAMBI"));
        }

        _selectedWorstMetricOption = WorstMetricOptions.FirstOrDefault(o => o.Value == previousMetric) ?? WorstMetricOptions[0];
        _worstMetric = _selectedWorstMetricOption.Value;
        OnPropertyChanged(nameof(SelectedWorstMetricOption));
    }

    public void ApplyLanguage(AppLanguage language)
    {
        if (Texts.Language == language)
        {
            return;
        }

        Texts = new AppText(language);
        RaiseStepLabelChanges();
        RebuildChoiceLists();
        WindowTitle = Texts.VapourSynthPreviewWindowTitle(WindowTitleDocumentName);

        if (string.IsNullOrWhiteSpace(FramePropsText))
        {
            FramePropsText = Texts.VapourSynthPreviewFramePropsPlaceholder;
        }

        RaiseTimelinePropertyChanges();
        OnPropertyChanged(nameof(IsCustomZoomVisible));
        OnPropertyChanged(nameof(CustomZoomVisibility));
        OnPropertyChanged(nameof(IsAbsoluteCropMode));
        RaiseCompareStatePropertyChanges();
        UpdateCompareBadges();
        RebuildChapterLabels();
        OnPropertyChanged(nameof(ChapterPlaceholder));
        RebuildFormattedFrameProps();
    }

    public string WindowTitleDocumentName { get; private set; } = "VapourSynth";

    public void ResetForSession(string documentName, string statusText, IReadOnlyList<VapourSynthPreviewOutputInfo> outputs)
    {
        var previousSecondaryIndex = SelectedSecondaryOutput?.Info.Index;

        WindowTitleDocumentName = string.IsNullOrWhiteSpace(documentName)
            ? Texts.VapourSynthWorkspaceTitle
            : documentName;
        WindowTitle = Texts.VapourSynthPreviewWindowTitle(WindowTitleDocumentName);
        StatusText = statusText;
        _lastPrimaryFrameNumber = null;
        _lastPrimaryFrameType = null;
        _lastSecondaryFrameNumber = null;
        _lastSecondaryFrameType = null;

        Outputs.Clear();
        foreach (var output in outputs.OrderBy(static item => item.Index))
        {
            Outputs.Add(new VapourSynthPreviewOutputOption(
                output,
                Texts.VapourSynthPreviewOutputLabel(output.Index, output.Name)));
        }

        NotifyBasketChanged();

        SelectedOutput = Outputs.FirstOrDefault();
        var resolvedSecondaryIndex = SelectedOutput is null
            ? null
            : PreviewCompareCoordinator.ResolveSecondaryOutputIndex(
                Outputs.Select(static item => item.Info).ToArray(),
                SelectedOutput.Info.Index,
                previousSecondaryIndex);
        SelectedSecondaryOutput = resolvedSecondaryIndex is int secondaryIndex
            ? Outputs.FirstOrDefault(option => option.Info.Index == secondaryIndex)
            : null;
        if (!CanCompareOutputs && _compareMode != PreviewCompareMode.Single)
        {
            _compareMode = PreviewCompareMode.Single;
            _selectedCompareModeOption = CompareModes.FirstOrDefault(option => option.Mode == PreviewCompareMode.Single);
            OnPropertyChanged(nameof(CompareMode));
            OnPropertyChanged(nameof(SelectedCompareModeOption));
        }

        CurrentFrame = 0;
        TotalFrames = SelectedOutput?.Info.TotalFrames ?? 0;
        FrameSliderMaximum = Math.Max(0, TotalFrames - 1);
        _framePropsDirty = false;
        _lastPrimaryProps = [];
        _lastSecondaryProps = [];
        FramePropsText = Texts.VapourSynthPreviewFramePropsPlaceholder;
        CurrentTimeText = Texts.VapourSynthPreviewUnknownTime;
        TotalTimeText = Texts.VapourSynthPreviewUnknownTime;
        ResolutionText = "-";
        FormatText = "-";
        BitDepthText = "-";
        FpsText = "-";
        FrameTypeText = "-";
        CompareInfoText = string.Empty;
        _isHdrBannerDismissed = false;
        AlphaMode = PreviewAlphaMode.None;
        var hdrOutput = Outputs.FirstOrDefault(static item => item.Info.IsHdr);
        IsHdrDetected = hdrOutput is not null;
        HdrTransferName = hdrOutput?.Info.HdrTransferName;
        OnPropertyChanged(nameof(HdrBannerVisibility));
        OnPropertyChanged(nameof(HdrBannerText));
        RaiseAlphaAvailabilityPropertyChanges();
        OnPropertyChanged(nameof(AlignButtonLabel));
        OnPropertyChanged(nameof(CanRunAutoAlign));
        OnPropertyChanged(nameof(CanStartWorstScan));
        _sourceFrameWidth = 0;
        _sourceFrameHeight = 0;
        _secondaryFrameWidth = 0;
        _secondaryFrameHeight = 0;
        RaiseCompareStatePropertyChanges();
        UpdateCompareBadges();
        RecomputeImageLayout();
        RaiseTimelinePropertyChanges();
    }

    public void ReplaceChapters(IEnumerable<VapourSynthPreviewChapterOption> chapters)
    {
        Chapters.Clear();
        foreach (var chapter in chapters.OrderBy(static item => item.Timecode))
        {
            Chapters.Add(chapter);
        }

        OnPropertyChanged(nameof(HasChapters));
        OnPropertyChanged(nameof(ChapterPlaceholder));
    }

    public void UpdateForOutput(VapourSynthPreviewOutputInfo outputInfo)
    {
        TotalFrames = outputInfo.TotalFrames;
        FrameSliderMaximum = Math.Max(0, outputInfo.TotalFrames - 1);
        ApplyOutputMetadata(outputInfo, $"{outputInfo.Width} x {outputInfo.Height}");
        RaiseTimelinePropertyChanges();
    }

    public void UpdateFrame(
        VapourSynthPreviewOutputInfo outputInfo,
        VapourSynthPreviewFrameData frameData,
        int displayWidth,
        int displayHeight,
        string resolutionText,
        VapourSynthPreviewOutputInfo? secondaryOutputInfo = null,
        VapourSynthPreviewFrameData? secondaryFrameData = null,
        int secondaryDisplayWidth = 0,
        int secondaryDisplayHeight = 0)
    {
        CurrentFrame = frameData.FrameNumber;
        ApplyOutputMetadata(outputInfo, resolutionText);
        if (!IsHdrDetected && (outputInfo.IsHdr || PreviewRenderOptions.IsHdrTransferProperties(frameData.Properties)))
        {
            var transfer = outputInfo.HdrTransferName
                ?? (frameData.Properties.FirstOrDefault(static p => p.Key == "_Transfer")?.Value switch { "16" => "PQ", "18" => "HLG", _ => null });
            HdrTransferName = transfer;
            IsHdrDetected = true;
        }
        CurrentTimeText = FormatTimestamp(frameData.FrameNumber, outputInfo.FpsNumerator, outputInfo.FpsDenominator);
        FrameTypeText = string.IsNullOrWhiteSpace(frameData.FrameType) ? "-" : frameData.FrameType;

        if (IsCompareModeActive && secondaryOutputInfo is not null && secondaryFrameData is not null)
        {
            _lastPrimaryProps = frameData.Properties;
            _lastSecondaryProps = secondaryFrameData.Properties;
            _lastPropsPrimaryOutputIndex = outputInfo.Index;
            _lastPropsPrimaryFrameNumber = frameData.FrameNumber;
            _lastPropsSecondaryOutputIndex = secondaryOutputInfo.Index;
            _lastPropsSecondaryFrameNumber = secondaryFrameData.FrameNumber;
            if (IsFramePropsVisible)
            {
                _framePropsDirty = false;
                RebuildFormattedFrameProps();
            }
            else
            {
                _framePropsDirty = true;
            }

            var frameHint = Texts.VapourSynthPreviewCompareSecondaryFrameHint(secondaryOutputInfo.Index, secondaryFrameData.FrameNumber);
            var secondaryDisplayW = secondaryDisplayWidth > 0 ? secondaryDisplayWidth : secondaryFrameData.Width;
            var secondaryDisplayH = secondaryDisplayHeight > 0 ? secondaryDisplayHeight : secondaryFrameData.Height;
            HasCompareDimensionMismatch = displayWidth != secondaryDisplayW || displayHeight != secondaryDisplayH;
            CompareInfoText = !HasCompareDimensionMismatch
                ? frameHint
                : $"{frameHint} · {Texts.VapourSynthPreviewCompareDimensionMismatchHint(displayWidth, displayHeight, secondaryDisplayW, secondaryDisplayH)}";

            _secondaryFrameWidth = secondaryDisplayW;
            _secondaryFrameHeight = secondaryDisplayH;
        }
        else
        {
            _lastPrimaryProps = frameData.Properties;
            _lastSecondaryProps = [];
            _lastPropsPrimaryOutputIndex = outputInfo.Index;
            _lastPropsPrimaryFrameNumber = frameData.FrameNumber;
            _lastPropsSecondaryOutputIndex = null;
            _lastPropsSecondaryFrameNumber = null;
            if (IsFramePropsVisible)
            {
                _framePropsDirty = false;
                RebuildFormattedFrameProps();
            }
            else
            {
                _framePropsDirty = true;
            }
            HasCompareDimensionMismatch = false;
            CompareInfoText = string.Empty;
            _secondaryFrameWidth = 0;
            _secondaryFrameHeight = 0;
        }

        _sourceFrameWidth = displayWidth;
        _sourceFrameHeight = displayHeight;
        _lastPrimaryFrameNumber = frameData.FrameNumber;
        _lastPrimaryFrameType = frameData.FrameType;
        _lastSecondaryFrameNumber = secondaryFrameData?.FrameNumber;
        _lastSecondaryFrameType = secondaryFrameData?.FrameType;
        UpdateCompareBadges(frameData.FrameNumber, secondaryFrameData?.FrameNumber);
        RecomputeImageLayout();
        RaiseTimelinePropertyChanges();
    }

    private void RebuildFormattedFrameProps()
    {
        var query = _propsSearchText?.Trim() ?? string.Empty;
        var hasSecondary = IsCompareModeActive && _lastPropsSecondaryOutputIndex.HasValue && _lastPropsSecondaryFrameNumber.HasValue;

        if (!hasSecondary)
        {
            FramePropsText = FormatFilteredProperties(_lastPrimaryProps, query);
            return;
        }

        var mapA = _lastPrimaryProps.ToDictionary(static p => p.Key, static p => p.Value, StringComparer.Ordinal);
        var mapB = _lastSecondaryProps.ToDictionary(static p => p.Key, static p => p.Value, StringComparer.Ordinal);
        var allKeys = mapA.Keys.Union(mapB.Keys, StringComparer.Ordinal).OrderBy(static k => k, StringComparer.Ordinal).ToArray();

        var diffLines = new List<string>();
        foreach (var key in allKeys)
        {
            mapA.TryGetValue(key, out var valA);
            mapB.TryGetValue(key, out var valB);
            if (string.Equals(valA, valB, StringComparison.Ordinal))
            {
                continue;
            }

            var dispA = valA is null ? "<none>" : FormatDecodedPropValue(key, valA);
            var dispB = valB is null ? "<none>" : FormatDecodedPropValue(key, valB);
            var line = $"{key}: A={dispA} | B={dispB}";
            if (MatchesPropQuery(key, dispA + " " + dispB, query))
            {
                diffLines.Add(line);
            }
        }

        if (_propsOnlyDiffs)
        {
            if (diffLines.Count == 0)
            {
                FramePropsText = string.IsNullOrEmpty(query)
                    ? Texts.VapourSynthPreviewPropsNoDiffs
                    : Texts.VapourSynthPreviewPropsNoMatches;
            }
            else
            {
                FramePropsText = string.Join(
                    Environment.NewLine,
                    new[] { Texts.VapourSynthPreviewPropsDiffsHeader }.Concat(diffLines));
            }
            return;
        }

        var sections = new List<string>();
        if (diffLines.Count > 0)
        {
            sections.Add(Texts.VapourSynthPreviewPropsDiffsHeader);
            sections.AddRange(diffLines);
            sections.Add(string.Empty);
        }

        sections.Add(Texts.VapourSynthPreviewComparePropsSectionHeader("A", _lastPropsPrimaryOutputIndex, _lastPropsPrimaryFrameNumber));
        sections.Add(FormatFilteredProperties(_lastPrimaryProps, query));
        sections.Add(string.Empty);
        sections.Add(Texts.VapourSynthPreviewComparePropsSectionHeader("B", _lastPropsSecondaryOutputIndex!.Value, _lastPropsSecondaryFrameNumber!.Value));
        sections.Add(FormatFilteredProperties(_lastSecondaryProps, query));
        FramePropsText = string.Join(Environment.NewLine, sections);
    }

    private string FormatFilteredProperties(IReadOnlyList<VapourSynthPreviewFrameProperty> properties, string query)
    {
        if (properties.Count == 0)
        {
            return Texts.VapourSynthPreviewFramePropsEmpty;
        }

        var lines = new List<string>(properties.Count);
        foreach (var property in properties)
        {
            var decoded = FormatDecodedPropValue(property.Key, property.Value);
            if (MatchesPropQuery(property.Key, decoded, query))
            {
                lines.Add($"{property.Key} = {decoded}");
            }
        }

        return lines.Count == 0
            ? Texts.VapourSynthPreviewPropsNoMatches
            : string.Join(Environment.NewLine, lines);
    }

    private static bool MatchesPropQuery(string key, string value, string query)
    {
        if (string.IsNullOrEmpty(query))
        {
            return true;
        }

        return key.Contains(query, StringComparison.OrdinalIgnoreCase)
            || value.Contains(query, StringComparison.OrdinalIgnoreCase);
    }

    public static string FormatDecodedPropValue(string key, string rawValue)
    {
        if (!int.TryParse(rawValue, out var code))
        {
            return rawValue;
        }

        var label = key switch
        {
            "_Matrix" => code switch
            {
                0 => "RGB",
                1 => "BT.709",
                2 => "Unspecified",
                4 => "FCC",
                5 => "BT.470bg / 601",
                6 => "SMPTE 170M / 601",
                7 => "SMPTE 240M",
                8 => "YCgCo",
                9 => "BT.2020 NCL",
                10 => "BT.2020 CL",
                12 => "Chroma NCL",
                13 => "Chroma CL",
                14 => "ICtCp",
                _ => null
            },
            "_Transfer" => code switch
            {
                1 => "BT.709",
                2 => "Unspecified",
                4 => "BT.470m",
                5 => "BT.470bg",
                6 => "SMPTE 170M",
                8 => "Linear",
                13 => "sRGB",
                14 => "BT.2020 10-bit",
                15 => "BT.2020 12-bit",
                16 => "ST 2084 (PQ)",
                18 => "ARIB STD-B67 (HLG)",
                _ => null
            },
            "_Primaries" => code switch
            {
                1 => "BT.709",
                2 => "Unspecified",
                4 => "BT.470m",
                5 => "BT.470bg",
                6 => "SMPTE 170M",
                8 => "Film",
                9 => "BT.2020",
                11 => "DCI-P3",
                12 => "Display P3",
                _ => null
            },
            "_Range" => code switch
            {
                0 => "Limited",
                1 => "Full",
                _ => null
            },
            "_ColorRange" => code switch
            {
                0 => "Full",
                1 => "Limited",
                _ => null
            },
            "_FieldBased" => code switch
            {
                0 => "Progressive",
                1 => "Bottom Field First (BFF)",
                2 => "Top Field First (TFF)",
                _ => null
            },
            "_ChromaLocation" => code switch
            {
                0 => "Left",
                1 => "Center",
                2 => "Top Left",
                3 => "Top",
                4 => "Bottom Left",
                5 => "Bottom",
                _ => null
            },
            _ => null
        };

        return label is null ? rawValue : $"{rawValue} ({label})";
    }

    private void ApplyOutputMetadata(VapourSynthPreviewOutputInfo outputInfo, string resolutionText)
    {
        ResolutionText = resolutionText;
        FormatText = outputInfo.FormatName;
        BitDepthText = FormatBitDepth(outputInfo.BitsPerSample);
        FpsText = FormatFps(outputInfo.FpsNumerator, outputInfo.FpsDenominator);
        // Frame N - 1 starts one frame before the end of an N-frame clip.
        TotalTimeText = outputInfo.TotalFrames > 0
            ? FormatTimestamp(outputInfo.TotalFrames, outputInfo.FpsNumerator, outputInfo.FpsDenominator)
            : Texts.VapourSynthPreviewUnknownTime;
    }

    public void SaveScalingAlgorithmPreference()
    {
        var currentSettings = _settingsService.Load();
        if (string.Equals(currentSettings.PreviewScalingAlgorithm, ScalingAlgorithm, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        _settingsService.Save(currentSettings with
        {
            PreviewScalingAlgorithm = ScalingAlgorithm
        });
    }

    public void UpdateStatus(string statusText)
    {
        StatusText = statusText;
    }

    public void UpdateViewport(double width, double height)
    {
        _viewportWidth = Math.Max(0, width);
        _viewportHeight = Math.Max(0, height);
        RecomputeImageLayout();
    }

    public void UpdateDisplayScale(double scale)
    {
        var normalized = scale > 0 ? scale : 1.0;
        if (Math.Abs(_displayScale - normalized) < 0.001)
        {
            return;
        }

        _displayScale = normalized;
        RecomputeImageLayout();
    }

    private void RebuildChoiceLists()
    {
        var previousZoomValue = _selectedZoomMode?.Value ?? "fit";
        var previousTimelineValue = _selectedTimelineMode?.Value ?? "frames";
        var previousCropModeValue = _selectedCropMode?.Value ?? "relative";
        var previousOutputSyncValue = _selectedOutputSyncMode?.Value ?? "timeline";

        ZoomModes.Clear();
        ZoomModes.Add(new StringChoiceOption("fit", Texts.VapourSynthPreviewZoomFitLabel));
        ZoomModes.Add(new StringChoiceOption("actual", Texts.VapourSynthPreviewZoomActualLabel));
        ZoomModes.Add(new StringChoiceOption("custom", Texts.VapourSynthPreviewZoomCustomLabel));
        SelectedZoomMode = ZoomModes.FirstOrDefault(option => option.Value == previousZoomValue) ?? ZoomModes[0];

        TimelineModes.Clear();
        TimelineModes.Add(new StringChoiceOption("frames", Texts.VapourSynthPreviewTimelineFramesMode));
        TimelineModes.Add(new StringChoiceOption("time", Texts.VapourSynthPreviewTimelineTimeMode));
        SelectedTimelineMode = TimelineModes.FirstOrDefault(option => option.Value == previousTimelineValue) ?? TimelineModes[0];

        CropModes.Clear();
        CropModes.Add(new StringChoiceOption("relative", Texts.VapourSynthPreviewCropRelativeMode));
        CropModes.Add(new StringChoiceOption("absolute", Texts.VapourSynthPreviewCropAbsoluteMode));
        SelectedCropMode = CropModes.FirstOrDefault(option => option.Value == previousCropModeValue) ?? CropModes[0];

        OutputSyncModes.Clear();
        OutputSyncModes.Add(new StringChoiceOption("remember", Texts.VapourSynthPreviewOutputSyncRemember));
        OutputSyncModes.Add(new StringChoiceOption("frame", Texts.VapourSynthPreviewOutputSyncFrame));
        OutputSyncModes.Add(new StringChoiceOption("time", Texts.VapourSynthPreviewOutputSyncTimestamp));
        OutputSyncModes.Add(new StringChoiceOption("timeline", Texts.VapourSynthPreviewOutputSyncTimeline));
        SelectedOutputSyncMode = OutputSyncModes.FirstOrDefault(option => option.Value == previousOutputSyncValue) ?? OutputSyncModes[0];

        var previousScalingAlgoValue = _selectedScalingAlgorithmMode?.Value ?? _scalingAlgorithm;
        ScalingAlgorithmModes.Clear();
        ScalingAlgorithmModes.Add(new StringChoiceOption("nearest", Texts.VapourSynthPreviewScalingAlgorithmNearest));
        ScalingAlgorithmModes.Add(new StringChoiceOption("bilinear", Texts.VapourSynthPreviewScalingAlgorithmBilinear));
        SelectedScalingAlgorithmMode = ScalingAlgorithmModes.FirstOrDefault(option => option.Value == previousScalingAlgoValue) ?? ScalingAlgorithmModes[0];

        CompareModes.Clear();
        CompareModes.Add(new PreviewCompareModeOption(PreviewCompareMode.Single, Texts.VapourSynthPreviewCompareModeLabel(PreviewCompareMode.Single)));
        CompareModes.Add(new PreviewCompareModeOption(PreviewCompareMode.Wipe, Texts.VapourSynthPreviewCompareModeLabel(PreviewCompareMode.Wipe)));
        CompareModes.Add(new PreviewCompareModeOption(PreviewCompareMode.SideBySide, Texts.VapourSynthPreviewCompareModeLabel(PreviewCompareMode.SideBySide)));
        CompareModes.Add(new PreviewCompareModeOption(PreviewCompareMode.Difference, Texts.VapourSynthPreviewCompareModeLabel(PreviewCompareMode.Difference)));
        CompareModes.Add(new PreviewCompareModeOption(PreviewCompareMode.Flicker, Texts.VapourSynthPreviewCompareModeLabel(PreviewCompareMode.Flicker)));
        _selectedCompareModeOption = CompareModes.FirstOrDefault(option => option.Mode == _compareMode) ?? CompareModes[0];
        OnPropertyChanged(nameof(SelectedCompareModeOption));

        DifferenceStyles.Clear();
        DifferenceStyles.Add(new PreviewDifferenceStyleOption(PreviewDifferenceStyle.Absolute, Texts.VapourSynthPreviewCompareDiffStyleLabel(PreviewDifferenceStyle.Absolute)));
        DifferenceStyles.Add(new PreviewDifferenceStyleOption(PreviewDifferenceStyle.Heatmap, Texts.VapourSynthPreviewCompareDiffStyleLabel(PreviewDifferenceStyle.Heatmap)));
        DifferenceStyles.Add(new PreviewDifferenceStyleOption(PreviewDifferenceStyle.Signed, Texts.VapourSynthPreviewCompareDiffStyleLabel(PreviewDifferenceStyle.Signed)));
        _selectedDifferenceStyleOption = DifferenceStyles.FirstOrDefault(option => option.Style == _differenceStyle) ?? DifferenceStyles[0];
        OnPropertyChanged(nameof(SelectedDifferenceStyleOption));

        FlickerIntervals.Clear();
        FlickerIntervals.Add(new PreviewFlickerIntervalOption(300, Texts.VapourSynthPreviewFlickerIntervalLabel(300)));
        FlickerIntervals.Add(new PreviewFlickerIntervalOption(500, Texts.VapourSynthPreviewFlickerIntervalLabel(500)));
        FlickerIntervals.Add(new PreviewFlickerIntervalOption(1000, Texts.VapourSynthPreviewFlickerIntervalLabel(1000)));
        _selectedFlickerIntervalOption = FlickerIntervals.FirstOrDefault(option => option.Milliseconds == _flickerIntervalMs) ?? FlickerIntervals[1];
        TemporalSearchRadii.Clear();
        TemporalSearchRadii.Add(new StringChoiceOption("120", "±120f"));
        TemporalSearchRadii.Add(new StringChoiceOption("300", "±300f"));
        TemporalSearchRadii.Add(new StringChoiceOption("600", "±600f"));
        _selectedTemporalSearchRadiusOption = TemporalSearchRadii.FirstOrDefault(o => o.Value == _temporalSearchRadius.ToString()) ?? TemporalSearchRadii[0];
        OnPropertyChanged(nameof(SelectedTemporalSearchRadiusOption));
        WorstSkipOptions.Clear();
        WorstSkipOptions.Add(new StringChoiceOption("10", "10 min"));
        WorstSkipOptions.Add(new StringChoiceOption("5", "5 min"));
        WorstSkipOptions.Add(new StringChoiceOption("2", "2 min"));
        WorstSkipOptions.Add(new StringChoiceOption("0", "0 min"));
        _selectedWorstSkipOption = WorstSkipOptions.FirstOrDefault(o => o.Value == ((int)_worstSkipMinutes).ToString()) ?? WorstSkipOptions[0];
        OnPropertyChanged(nameof(SelectedWorstSkipOption));

        WorstSampleOptions.Clear();
        WorstSampleOptions.Add(new StringChoiceOption("40", "40f"));
        WorstSampleOptions.Add(new StringChoiceOption("80", "80f"));
        WorstSampleOptions.Add(new StringChoiceOption("150", "150f"));
        _selectedWorstSampleOption = WorstSampleOptions.FirstOrDefault(o => o.Value == _worstSampleCount.ToString()) ?? WorstSampleOptions[1];
        OnPropertyChanged(nameof(SelectedWorstSampleOption));

        RebuildWorstMetricOptions();
        OnPropertyChanged(nameof(SelectedFlickerIntervalOption));
        OnPropertyChanged(nameof(AlignButtonLabel));
        OnPropertyChanged(nameof(CanRunAutoAlign));
        OnPropertyChanged(nameof(CanStartWorstScan));
        OnPropertyChanged(nameof(HdrBannerText));
        OnPropertyChanged(nameof(AlphaModeNoneLabel));
        OnPropertyChanged(nameof(AlphaModeMaskTintLabel));
        OnPropertyChanged(nameof(AlphaModeCheckerboardLabel));
        OnPropertyChanged(nameof(AlphaModePlaneLabel));

        DifferenceGains.Clear();
        DifferenceGains.Add(new PreviewDifferenceGainOption(PreviewDifferenceGain.X1, Texts.VapourSynthPreviewCompareDiffGainLabel(PreviewDifferenceGain.X1)));
        DifferenceGains.Add(new PreviewDifferenceGainOption(PreviewDifferenceGain.X4, Texts.VapourSynthPreviewCompareDiffGainLabel(PreviewDifferenceGain.X4)));
        DifferenceGains.Add(new PreviewDifferenceGainOption(PreviewDifferenceGain.X16, Texts.VapourSynthPreviewCompareDiffGainLabel(PreviewDifferenceGain.X16)));
        DifferenceGains.Add(new PreviewDifferenceGainOption(PreviewDifferenceGain.Boost, Texts.VapourSynthPreviewCompareDiffGainLabel(PreviewDifferenceGain.Boost)));
        _selectedDifferenceGainOption = DifferenceGains.FirstOrDefault(option => option.Gain == _differenceGain) ?? DifferenceGains[0];
        OnPropertyChanged(nameof(SelectedDifferenceGainOption));

        SizeAlignments.Clear();
        SizeAlignments.Add(new PreviewCompareSizeAlignmentOption(PreviewCompareSizeAlignment.Center1To1, Texts.VapourSynthPreviewCompareSizeAlignmentLabel(PreviewCompareSizeAlignment.Center1To1)));
        SizeAlignments.Add(new PreviewCompareSizeAlignmentOption(PreviewCompareSizeAlignment.UniformFit, Texts.VapourSynthPreviewCompareSizeAlignmentLabel(PreviewCompareSizeAlignment.UniformFit)));
        _selectedSizeAlignmentOption = SizeAlignments.FirstOrDefault(option => option.Alignment == _sizeAlignment) ?? SizeAlignments[0];
        OnPropertyChanged(nameof(SelectedSizeAlignmentOption));

        for (var i = 0; i < Outputs.Count; i++)
        {
            var info = Outputs[i].Info;
            Outputs[i] = new VapourSynthPreviewOutputOption(info, Texts.VapourSynthPreviewOutputLabel(info.Index, info.Name));
        }

        if (_selectedOutput is not null)
        {
            _selectedOutput = Outputs.FirstOrDefault(option => option.Info.Index == _selectedOutput.Info.Index);
            OnPropertyChanged(nameof(SelectedOutput));
        }

        if (_selectedSecondaryOutput is not null)
        {
            _selectedSecondaryOutput = Outputs.FirstOrDefault(option => option.Info.Index == _selectedSecondaryOutput.Info.Index);
            OnPropertyChanged(nameof(SelectedSecondaryOutput));
        }
    }

    private void RaiseCompareStatePropertyChanges()
    {
        OnPropertyChanged(nameof(CanCompareOutputs));
        OnPropertyChanged(nameof(IsCompareModeActive));
        OnPropertyChanged(nameof(IsWipeMode));
        OnPropertyChanged(nameof(IsSideBySideMode));
        OnPropertyChanged(nameof(IsDifferenceMode));
        OnPropertyChanged(nameof(IsFlickerMode));
        OnPropertyChanged(nameof(CompareBarVisibility));
        OnPropertyChanged(nameof(SingleOutputSelectorVisibility));
        OnPropertyChanged(nameof(ReturnToScriptCommandBarVisibility));
        OnPropertyChanged(nameof(SingleViewportVisibility));
        OnPropertyChanged(nameof(SideBySideViewportVisibility));
        OnPropertyChanged(nameof(WipeOverlayVisibility));
        OnPropertyChanged(nameof(DifferenceGainVisibility));
        OnPropertyChanged(nameof(FlickerControlsVisibility));
        OnPropertyChanged(nameof(CompareHudVisibility));
        OnPropertyChanged(nameof(IsActiveFlipShowingB));
        OnPropertyChanged(nameof(ActiveFlipBadgeBorderBrush));
        OnPropertyChanged(nameof(ActiveFlipBadgeVisibility));
        OnPropertyChanged(nameof(ActiveFlipBadgeText));
        OnPropertyChanged(nameof(SizeAlignmentVisibility));
        OnPropertyChanged(nameof(AlignButtonLabel));
        OnPropertyChanged(nameof(CanRunAutoAlign));
        OnPropertyChanged(nameof(CanStartWorstScan));
        OnPropertyChanged(nameof(WorstNeedsCompareVisibility));
        OnPropertyChanged(nameof(CompareButtonTooltip));
        OnPropertyChanged(nameof(PropsOnlyDiffsVisibility));
        RaiseAlphaAvailabilityPropertyChanges();
    }

    private void RaiseAlphaAvailabilityPropertyChanges()
    {
        OnPropertyChanged(nameof(HasVisibleAlphaOutput));
        OnPropertyChanged(nameof(AlphaBannerVisibility));
    }

    private void UpdateCompareBadges(int? primaryFrame = null, int? secondaryFrame = null)
    {
        var frameA = primaryFrame ?? _lastPrimaryFrameNumber;
        var frameB = secondaryFrame ?? _lastSecondaryFrameNumber;
        CompareOutputABadgeText = BuildFrameInfoHudText("A", _selectedOutput, frameA, _lastPrimaryFrameType, frameOffset: 0);
        CompareOutputBBadgeText = BuildFrameInfoHudText("B", _selectedSecondaryOutput, frameB, _lastSecondaryFrameType, _secondaryFrameOffset);
        OnPropertyChanged(nameof(ActiveFlipBadgeText));
        OnPropertyChanged(nameof(ActiveFlipBadgeBorderBrush));
    }

    private string BuildFrameInfoHudText(
        string slotTag,
        VapourSynthPreviewOutputOption? option,
        int? frameNumber,
        string? frameType,
        int frameOffset)
    {
        if (option is null)
        {
            return slotTag;
        }

        var info = option.Info;
        var title = $"{slotTag} · {option.Label}";
        var resolvedFrame = frameNumber ?? CurrentFrame;
        var timeText = FormatTimestamp(resolvedFrame, info.FpsNumerator, info.FpsDenominator);
        var typePart = !string.IsNullOrWhiteSpace(frameType) && frameType != "-"
            ? $" · {frameType}"
            : string.Empty;
        var offsetPart = frameOffset != 0
            ? $" ({(frameOffset > 0 ? "+" : string.Empty)}{frameOffset}f)"
            : string.Empty;
        var line2 = info.TotalFrames > 0
            ? $"#{resolvedFrame} / {info.TotalFrames} ({timeText}){typePart}{offsetPart}"
            : $"#{resolvedFrame} ({timeText}){typePart}{offsetPart}";

        var metaParts = new List<string>(3);
        if (info.Width > 0 && info.Height > 0)
        {
            metaParts.Add($"{info.Width}×{info.Height}");
        }

        if (!string.IsNullOrWhiteSpace(info.FormatName) && !string.Equals(info.FormatName, "Unknown", StringComparison.OrdinalIgnoreCase))
        {
            metaParts.Add(info.BitsPerSample > 0 ? $"{info.FormatName} ({info.BitsPerSample}b)" : info.FormatName);
        }

        if (info.FpsNumerator > 0 && info.FpsDenominator > 0)
        {
            metaParts.Add($"{info.FpsNumerator / (double)info.FpsDenominator:0.###} fps");
        }

        return metaParts.Count > 0
            ? $"{title}\n{line2}\n{string.Join(" · ", metaParts)}"
            : $"{title}\n{line2}";
    }

    private string FormatTimestamp(int frameNumber, int fpsNumerator, int fpsDenominator)
    {
        if (frameNumber < 0 || fpsNumerator <= 0 || fpsDenominator <= 0)
        {
            return Texts.VapourSynthPreviewUnknownTime;
        }

        var seconds = frameNumber / (fpsNumerator / (double)fpsDenominator);
        var time = TimeSpan.FromSeconds(seconds);
        return time.TotalHours >= 1
            ? time.ToString(@"h\:mm\:ss\.fff")
            : time.ToString(@"mm\:ss\.fff");
    }

    private string FormatFps(int fpsNumerator, int fpsDenominator)
    {
        return fpsNumerator > 0 && fpsDenominator > 0
            ? $"{fpsNumerator}/{fpsDenominator} = {(fpsNumerator / (double)fpsDenominator):0.###}"
            : Texts.VapourSynthPreviewUnknownTime;
    }

    private static string FormatBitDepth(int bitsPerSample)
    {
        return bitsPerSample > 0 ? $"{bitsPerSample}-bit" : "-";
    }

    private void RaiseTimelinePropertyChanges()
    {
        OnPropertyChanged(nameof(FrameProgressText));
        OnPropertyChanged(nameof(IsTimelineTimeMode));
        OnPropertyChanged(nameof(TimelinePositionText));
        OnPropertyChanged(nameof(TimelineTotalText));
        OnPropertyChanged(nameof(TimelineSummaryText));
    }

    private void RecomputeImageLayout()
    {
        if (_sourceFrameWidth <= 0 || _sourceFrameHeight <= 0)
        {
            PreviewImageWidth = 0;
            PreviewImageHeight = 0;
            SecondaryPreviewImageWidth = 0;
            SecondaryPreviewImageHeight = 0;
            return;
        }

        var useAlignedCanvas = (IsWipeMode || IsDifferenceMode || IsFlickerMode || _isTemporaryFlipToB)
            && _secondaryFrameWidth > 0
            && _secondaryFrameHeight > 0;
        var primaryCanvasWidth = useAlignedCanvas
            ? Math.Max(_sourceFrameWidth, _secondaryFrameWidth)
            : _sourceFrameWidth;
        var primaryCanvasHeight = useAlignedCanvas
            ? Math.Max(_sourceFrameHeight, _secondaryFrameHeight)
            : _sourceFrameHeight;

        var mode = _selectedZoomMode?.Value ?? "fit";
        var displayScale = _displayScale > 0 ? _displayScale : 1.0;
        var effectiveViewportWidth = PreviewCompareCoordinator.ComputeEffectiveViewportWidth(
            _viewportWidth,
            IsSideBySideMode ? PreviewCompareMode.SideBySide : PreviewCompareMode.Single);
        double ratio;
        if (string.Equals(mode, "actual", StringComparison.OrdinalIgnoreCase))
        {
            ratio = 1.0 / displayScale;
        }
        else if (string.Equals(mode, "custom", StringComparison.OrdinalIgnoreCase))
        {
            ratio = _zoomRatio / displayScale;
        }
        else
        {
            if (effectiveViewportWidth <= 1 || _viewportHeight <= 1)
            {
                ratio = 1.0 / displayScale;
            }
            else
            {
                var scaleX = effectiveViewportWidth / primaryCanvasWidth;
                var scaleY = _viewportHeight / primaryCanvasHeight;
                ratio = Math.Min(scaleX, scaleY);
            }
        }

        if (ratio <= 0 || double.IsNaN(ratio) || double.IsInfinity(ratio))
        {
            ratio = 1.0 / displayScale;
        }

        PreviewImageWidth = Math.Max(1, Math.Round(primaryCanvasWidth * ratio));
        PreviewImageHeight = Math.Max(1, Math.Round(primaryCanvasHeight * ratio));

        if (IsSideBySideMode && _secondaryFrameWidth > 0 && _secondaryFrameHeight > 0)
        {
            double secondaryRatio;
            if (string.Equals(mode, "fit", StringComparison.OrdinalIgnoreCase)
                && effectiveViewportWidth > 1
                && _viewportHeight > 1)
            {
                var scaleX = effectiveViewportWidth / _secondaryFrameWidth;
                var scaleY = _viewportHeight / _secondaryFrameHeight;
                secondaryRatio = Math.Min(scaleX, scaleY);
            }
            else
            {
                secondaryRatio = ratio;
            }

            SecondaryPreviewImageWidth = Math.Max(1, Math.Round(_secondaryFrameWidth * secondaryRatio));
            SecondaryPreviewImageHeight = Math.Max(1, Math.Round(_secondaryFrameHeight * secondaryRatio));
        }
        else
        {
            SecondaryPreviewImageWidth = PreviewImageWidth;
            SecondaryPreviewImageHeight = PreviewImageHeight;
        }
    }

    private void RebuildChapterLabels()
    {
        for (var index = 0; index < Chapters.Count; index++)
        {
            Chapters[index] = Chapters[index] with { Label = FormatChapterLabel(index + 1, Chapters[index].Timecode, Chapters[index].Title) };
        }
    }

    public string FormatChapterLabel(int index, TimeSpan timecode, string title)
    {
        var name = string.IsNullOrWhiteSpace(title)
            ? Texts.VapourSynthPreviewChapterFallbackTitle(index)
            : title.Trim();
        return $"{FormatChapterTimecode(timecode)} · {name}";
    }

    public static string FormatChapterTimecode(TimeSpan timecode)
    {
        return timecode.ToString(@"hh\:mm\:ss\.fff");
    }
}

public sealed record VapourSynthPreviewOutputOption(
    VapourSynthPreviewOutputInfo Info,
    string Label);

public sealed record PreviewCompareModeOption(
    PreviewCompareMode Mode,
    string Label);

public sealed record PreviewDifferenceStyleOption(
    PreviewDifferenceStyle Style,
    string Label);

public sealed record PreviewDifferenceGainOption(
    PreviewDifferenceGain Gain,
    string Label);

public sealed record PreviewFlickerIntervalOption(
    int Milliseconds,
    string Label);

public sealed record PreviewCompareSizeAlignmentOption(
    PreviewCompareSizeAlignment Alignment,
    string Label);

public sealed record VapourSynthPreviewChapterOption(
    TimeSpan Timecode,
    string Title,
    string Label);

public sealed record PreviewBasketFrameItem(
    int FrameNumber,
    string Timecode,
    string Label,
    string BadgeText = "",
    string? PictureType = null,
    string? Category = null)
{
    public Visibility BadgeVisibility => string.IsNullOrWhiteSpace(BadgeText) ? Visibility.Collapsed : Visibility.Visible;
}

public sealed record PreviewWorstFrameRowItem(
    int FrameNumber,
    int SecondaryFrameNumber,
    double Score,
    string ScoreLabel,
    string Timecode);

public sealed record PreviewSceneRangeItem(
    int StartFrame,
    int EndFrame,
    string Label);
