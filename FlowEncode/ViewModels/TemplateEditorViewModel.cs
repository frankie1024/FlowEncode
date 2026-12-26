using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FlowEncode.Application;
using FlowEncode.Domain;
using Microsoft.UI.Xaml;

namespace FlowEncode.ViewModels;

public sealed class TemplateEditorViewModel : CommunityToolkit.Mvvm.ComponentModel.ObservableObject, ITemplateDraftEditor, IDisposable
{
    private static readonly TimeSpan PreviewRefreshDebounceDelay = TimeSpan.FromMilliseconds(160);

    private readonly MainWindowViewModel _owner;
    private readonly TemplateLibraryViewModel _library;
    private readonly IProfileLibraryService _profileLibraryService;

    private EncodingProfile? _activeProfile;
    private string _draftProfileName;
    private string _draftProfileDescription;
    private string _draftTemplateName = string.Empty;
    private string _draftTemplateNotes = string.Empty;
    private string _selectedProfileCaption;
    private string _previewCommandLine = string.Empty;
    private EncoderOption? _selectedEncoder;
    private RateControlOption? _selectedRateControl;
    private StringChoiceOption? _selectedPreset;
    private StringChoiceOption? _selectedTune;
    private StringChoiceOption? _selectedProfileOption;
    private StringChoiceOption? _selectedOutputFormat;
    private double _draftQuality = 18;
    private double _draftBitrate = 3500;
    private string _draftAdditionalArguments = string.Empty;
    private string _draftUhdParameters = string.Empty;
    private bool _isSynchronizingDraft;
    private bool _isEditorDisposed;
    private CancellationTokenSource? _previewRefreshCancellationTokenSource;
    private int _previewRefreshVersion;

    public TemplateEditorViewModel(
        MainWindowViewModel owner,
        TemplateLibraryViewModel library,
        IProfileLibraryService profileLibraryService)
    {
        _owner = owner;
        _library = library;
        _profileLibraryService = profileLibraryService;
        _library.PropertyChanged += Library_PropertyChanged;

        _selectedProfileCaption = Texts.NoProfileSelectedCaption;
        _draftProfileName = $"x264 {Texts.DraftSuffix}";
        _draftProfileDescription = Texts.DraftNotReadyNotes;
        ReplaceItems(EncoderOptions, _owner.BuildEncoderOptions());
    }

    public AppText Texts => _owner.Texts;

    public EncodingProfile? ActiveProfile => _activeProfile;

    public string PreviewCommandLine
    {
        get => _previewCommandLine;
        private set => SetProperty(ref _previewCommandLine, value);
    }

    public string SelectedProfileCaption
    {
        get => _selectedProfileCaption;
        private set => SetProperty(ref _selectedProfileCaption, value);
    }

    public string DraftTemplateName
    {
        get => _draftTemplateName;
        set
        {
            if (SetProperty(ref _draftTemplateName, value) && !_isSynchronizingDraft)
            {
                _library.NotifyDraftChanged();
                RefreshSelectedProfileCaption();
            }
        }
    }

    public string DraftTemplateNotes
    {
        get => _draftTemplateNotes;
        set
        {
            if (SetProperty(ref _draftTemplateNotes, value) && !_isSynchronizingDraft)
            {
                _library.NotifyDraftChanged();
                RefreshSelectedProfileCaption();
            }
        }
    }

    public ObservableCollection<EncoderOption> EncoderOptions { get; } = [];

    public ObservableCollection<RateControlOption> AvailableRateControlModes { get; } = [];

    public ObservableCollection<StringChoiceOption> AvailablePresets { get; } = [];

    public ObservableCollection<StringChoiceOption> AvailableTunes { get; } = [];

    public ObservableCollection<StringChoiceOption> AvailableProfiles { get; } = [];

    public ObservableCollection<StringChoiceOption> AvailableOutputFormats { get; } = [];

    public EncoderOption? SelectedEncoder
    {
        get => _selectedEncoder;
        set
        {
            if (value is null && !_isSynchronizingDraft)
            {
                return;
            }

            if (SetProperty(ref _selectedEncoder, value) && !_isSynchronizingDraft)
            {
                ApplyCapabilityDefaults();
                FinalizeDraftChange(markAsCustomized: true);
            }
        }
    }

    public RateControlOption? SelectedRateControl
    {
        get => _selectedRateControl;
        set
        {
            if (value is null && !_isSynchronizingDraft)
            {
                return;
            }

            if (SetProperty(ref _selectedRateControl, value) && !_isSynchronizingDraft)
            {
                OnPropertyChanged(nameof(IsQualityControlVisible));
                OnPropertyChanged(nameof(IsBitrateControlVisible));
                OnPropertyChanged(nameof(DraftQualityVisibility));
                OnPropertyChanged(nameof(DraftBitrateVisibility));
                OnPropertyChanged(nameof(QualityInputLabel));
                OnPropertyChanged(nameof(BitrateInputLabel));
                FinalizeDraftChange(markAsCustomized: true);
            }
        }
    }

    public StringChoiceOption? SelectedPreset
    {
        get => _selectedPreset;
        set
        {
            if (value is null && !_isSynchronizingDraft)
            {
                return;
            }

            if (SetProperty(ref _selectedPreset, value) && !_isSynchronizingDraft)
            {
                FinalizeDraftChange(markAsCustomized: true);
            }
        }
    }

    public StringChoiceOption? SelectedTune
    {
        get => _selectedTune;
        set
        {
            if (value is null && !_isSynchronizingDraft)
            {
                return;
            }

            if (SetProperty(ref _selectedTune, value) && !_isSynchronizingDraft)
            {
                FinalizeDraftChange(markAsCustomized: true);
            }
        }
    }

    public StringChoiceOption? SelectedProfileOption
    {
        get => _selectedProfileOption;
        set
        {
            if (value is null && !_isSynchronizingDraft)
            {
                return;
            }

            if (SetProperty(ref _selectedProfileOption, value) && !_isSynchronizingDraft)
            {
                FinalizeDraftChange(markAsCustomized: true);
            }
        }
    }

    public StringChoiceOption? SelectedOutputFormat
    {
        get => _selectedOutputFormat;
        set
        {
            if (value is null && !_isSynchronizingDraft)
            {
                return;
            }

            if (SetProperty(ref _selectedOutputFormat, value) && !_isSynchronizingDraft)
            {
                FinalizeDraftChange(markAsCustomized: true);
            }
        }
    }

    public double DraftQuality
    {
        get => _draftQuality;
        set
        {
            var normalized = MainWindowViewModel.NormalizeBoundedDouble(value, 0, double.MaxValue);
            if (SetProperty(ref _draftQuality, normalized) && !_isSynchronizingDraft)
            {
                FinalizeDraftChange(markAsCustomized: true);
            }
        }
    }

    public double DraftBitrate
    {
        get => _draftBitrate;
        set
        {
            var normalized = MainWindowViewModel.NormalizeBoundedDouble(value, 1, int.MaxValue);
            if (SetProperty(ref _draftBitrate, normalized) && !_isSynchronizingDraft)
            {
                FinalizeDraftChange(markAsCustomized: true);
            }
        }
    }

    public string DraftAdditionalArguments
    {
        get => _draftAdditionalArguments;
        set
        {
            if (SetProperty(ref _draftAdditionalArguments, value) && !_isSynchronizingDraft)
            {
                ApplyManualArgumentOverrides(value);
                FinalizeDraftChange(markAsCustomized: true);
            }
        }
    }

    public string DraftUhdParameters
    {
        get => _draftUhdParameters;
        set
        {
            if (SetProperty(ref _draftUhdParameters, value) && !_isSynchronizingDraft)
            {
                FinalizeDraftChange(markAsCustomized: true);
            }
        }
    }

    public string TemplateFilesRootPath => _library.TemplateFilesRootPath;

    public string QualityInputLabel => SelectedRateControl?.Value switch
    {
        RateControlMode.Cq or RateControlMode.Qp => "QP",
        _ => "CRF"
    };

    public string BitrateInputLabel => SelectedRateControl?.Value == RateControlMode.TwoPass
        ? Texts.Pick("目标码率 (2-Pass, kbps)", "Target Bitrate (2-Pass, kbps)")
        : Texts.Pick("目标码率 (kbps)", "Target Bitrate (kbps)");

    public bool IsQualityControlVisible => SelectedRateControl?.Value is RateControlMode.Crf or RateControlMode.Cq or RateControlMode.Qp;

    public bool IsBitrateControlVisible => SelectedRateControl?.Value is RateControlMode.Abr or RateControlMode.Vbr or RateControlMode.TwoPass;

    public Visibility DraftQualityVisibility => IsQualityControlVisible ? Visibility.Visible : Visibility.Collapsed;

    public Visibility DraftBitrateVisibility => IsBitrateControlVisible ? Visibility.Visible : Visibility.Collapsed;

    public Visibility X265UhdVisibility => SelectedEncoder?.Value == EncoderKind.X265 ? Visibility.Visible : Visibility.Collapsed;

    public string DraftConstraintWarningText => _owner.GetProfileConstraintError(_activeProfile) ?? string.Empty;

    public Visibility DraftConstraintWarningVisibility =>
        string.IsNullOrWhiteSpace(DraftConstraintWarningText) ? Visibility.Collapsed : Visibility.Visible;

    public string? EditingUserTemplateId => _library.EditingUserTemplateId;

    public bool CanEditTemplateDraft => _library.CanEditTemplateDraft;

    public bool HasUnsavedTemplateChanges => _library.HasUnsavedTemplateChanges;

    public void BeginNewTemplateDraft()
    {
        var targetKind = SelectedEncoder?.Value ?? _activeProfile?.Kind ?? EncoderKind.X264;

        _isSynchronizingDraft = true;

        try
        {
            SelectedEncoder = EncoderOptions.FirstOrDefault(option => option.Value == targetKind)
                ?? EncoderOptions.FirstOrDefault();
            ApplyCapabilityDefaults();
            DraftTemplateName = string.Empty;
            DraftTemplateNotes = string.Empty;
        }
        finally
        {
            _isSynchronizingDraft = false;
        }

        FinalizeDraftChange(markAsCustomized: false, notifyLibrary: false);
        SelectedProfileCaption = Texts.NewTemplateCaption;
        _library.CaptureTemplateEditingBaseline(
            null,
            null,
            DraftTemplateName,
            DraftTemplateNotes,
            _activeProfile);
    }

    public void ApplyUserTemplateToDraft(SavedTemplate template)
    {
        ApplyProfileToDraft(
            template.Profile,
            Texts.UserCaption(template.Name),
            template.Name,
            template.Notes,
            notifyLibrary: false);
    }

    public void ApplySavedTemplateToDraft(SavedTemplate savedTemplate)
    {
        ApplyProfileToDraft(
            savedTemplate.Profile,
            Texts.UserCaption(savedTemplate.Name),
            savedTemplate.Name,
            savedTemplate.Notes,
            notifyLibrary: false);
    }

    public Task<SavedTemplate?> SaveCurrentTemplateAsync()
    {
        return _library.SaveCurrentTemplateAsync();
    }

    public Task ExportCurrentTemplateAsync(string filePath)
    {
        return _library.ExportCurrentTemplateAsync(filePath);
    }

    public async Task RefreshActiveProfilePreviewAsync()
    {
        if (_activeProfile is null)
        {
            CancelPendingPreviewRefresh();
            PreviewCommandLine = string.Empty;
            return;
        }

        CancelPendingPreviewRefresh();
        var requestVersion = Interlocked.Increment(ref _previewRefreshVersion);
        await UpdatePreviewAsync(_activeProfile, requestVersion, CancellationToken.None);
    }

    internal void RefreshEncoderCatalog()
    {
        var currentKind = SelectedEncoder?.Value ?? _activeProfile?.Kind ?? EncoderKind.X264;

        _isSynchronizingDraft = true;
        try
        {
            ReplaceItems(EncoderOptions, _owner.BuildEncoderOptions());
            SelectedEncoder = EncoderOptions.FirstOrDefault(option => option.Value == currentKind)
                ?? EncoderOptions.FirstOrDefault();
        }
        finally
        {
            _isSynchronizingDraft = false;
        }

        if (_activeProfile is null)
        {
            BeginNewTemplateDraft();
        }
        else
        {
            ApplyProfileToDraft(_activeProfile, SelectedProfileCaption, DraftTemplateName, DraftTemplateNotes);
        }
    }

    internal void ApplyLanguageState()
    {
        OnPropertyChanged(nameof(Texts));

        var capability = GetSelectedCapability();
        if (capability is not null)
        {
            var currentTune = SelectedTune?.Value;
            var currentProfile = SelectedProfileOption?.Value;
            _isSynchronizingDraft = true;
            try
            {
                ReplaceItems(AvailableTunes, BuildChoiceOptions(capability.Tunes, Texts.Pick("不指定", "None")));
                ReplaceItems(AvailableProfiles, BuildChoiceOptions(capability.Profiles, Texts.Pick("自动", "Auto")));
                SelectedTune = FindChoiceOption(AvailableTunes, currentTune, fallbackToFirst: true);
                SelectedProfileOption = FindChoiceOption(AvailableProfiles, currentProfile, fallbackToFirst: true);
            }
            finally
            {
                _isSynchronizingDraft = false;
            }
        }

        RefreshSelectedProfileCaption();
        RaiseDerivedPropertyChanges();
    }

    public void Dispose()
    {
        if (!_isEditorDisposed)
        {
            _isEditorDisposed = true;
            _library.PropertyChanged -= Library_PropertyChanged;
            CancelPendingPreviewRefresh();
        }
    }

    private void ApplyProfileToDraft(
        EncodingProfile profile,
        string sourceCaption,
        string templateName,
        string templateNotes,
        bool notifyLibrary = true)
    {
        _isSynchronizingDraft = true;

        try
        {
            _draftProfileName = profile.Name;
            _draftProfileDescription = profile.Description;
            DraftTemplateName = templateName;
            DraftTemplateNotes = templateNotes;
            SelectedProfileCaption = sourceCaption;
            SelectedEncoder = EncoderOptions.FirstOrDefault(option => option.Value == profile.Kind)
                ?? EncoderOptions.FirstOrDefault();
            ApplyCapabilityDefaults(profile);
        }
        finally
        {
            _isSynchronizingDraft = false;
        }

        FinalizeDraftChange(markAsCustomized: false, notifyLibrary: notifyLibrary);
    }

    private void ApplyCapabilityDefaults(EncodingProfile? preferredProfile = null)
    {
        var capability = GetSelectedCapability();
        if (capability is null)
        {
            _activeProfile = preferredProfile;
            RaiseDerivedPropertyChanges();
            return;
        }

        var wasSynchronizingDraft = _isSynchronizingDraft;
        var baselineProfile = preferredProfile
            ?? DefaultEncodingProfiles.GetDefault(capability.Kind, _owner.CurrentLanguagePreference);
        _isSynchronizingDraft = true;

        try
        {
            _draftProfileName = baselineProfile.Name;
            _draftProfileDescription = baselineProfile.Description;

            ReplaceItems(
                AvailableRateControlModes,
                capability.RateControlModes.Select(mode => new RateControlOption(mode, mode.ToDisplayLabel())));
            ReplaceItems(
                AvailablePresets,
                capability.Presets.Select(preset => new StringChoiceOption(preset, preset)));
            ReplaceItems(AvailableTunes, BuildChoiceOptions(capability.Tunes, Texts.Pick("不指定", "None")));
            ReplaceItems(AvailableProfiles, BuildChoiceOptions(capability.Profiles, Texts.Pick("自动", "Auto")));
            ReplaceItems(
                AvailableOutputFormats,
                capability.OutputFormats.Select(format => new StringChoiceOption(format, $".{format}")));

            SelectedRateControl = AvailableRateControlModes.FirstOrDefault(option => option.Value == baselineProfile.RateControl)
                ?? AvailableRateControlModes.FirstOrDefault();
            SelectedPreset = FindChoiceOption(AvailablePresets, baselineProfile.Preset, fallbackToFirst: true);
            SelectedTune = FindChoiceOption(AvailableTunes, baselineProfile.Tune, fallbackToFirst: true);
            SelectedProfileOption = FindChoiceOption(AvailableProfiles, baselineProfile.Profile, fallbackToFirst: true);
            SelectedOutputFormat = FindChoiceOption(AvailableOutputFormats, baselineProfile.OutputContainer, fallbackToFirst: true);
            DraftQuality = baselineProfile.Quality;
            DraftBitrate = baselineProfile.Bitrate ?? 3500;
            DraftAdditionalArguments = baselineProfile.AdditionalArguments;
            DraftUhdParameters = baselineProfile.UhdParameters;
        }
        finally
        {
            _isSynchronizingDraft = wasSynchronizingDraft;
        }
    }

    private void ApplyManualArgumentOverrides(string rawArguments)
    {
        if (SelectedEncoder is null || string.IsNullOrWhiteSpace(rawArguments))
        {
            return;
        }

        var overrides = EncoderArgumentOverrideParser.Parse(SelectedEncoder.Value, rawArguments);
        var wasSynchronizingDraft = _isSynchronizingDraft;
        _isSynchronizingDraft = true;

        try
        {
            if (overrides.RateControl is { } rateControl)
            {
                SelectedRateControl = AvailableRateControlModes.FirstOrDefault(option => option.Value == rateControl) ?? SelectedRateControl;
            }

            if (overrides.Preset is not null)
            {
                SelectedPreset = FindChoiceOption(AvailablePresets, overrides.Preset, fallbackToFirst: false) ?? SelectedPreset;
            }

            if (overrides.Tune is not null)
            {
                SelectedTune = FindChoiceOption(AvailableTunes, overrides.Tune, fallbackToFirst: false) ?? SelectedTune;
            }

            if (overrides.Profile is not null)
            {
                SelectedProfileOption = FindChoiceOption(AvailableProfiles, overrides.Profile, fallbackToFirst: false) ?? SelectedProfileOption;
            }

            if (overrides.Quality is { } quality && quality > 0)
            {
                DraftQuality = quality;
            }

            if (overrides.Bitrate is { } bitrate && bitrate > 0)
            {
                DraftBitrate = bitrate;
            }
        }
        finally
        {
            _isSynchronizingDraft = wasSynchronizingDraft;
        }
    }

    private void FinalizeDraftChange(bool markAsCustomized, bool notifyLibrary = true)
    {
        _activeProfile = BuildCurrentDraftProfile();

        if (_activeProfile is not null)
        {
            _draftProfileName = _activeProfile.Name;
            _draftProfileDescription = _activeProfile.Description;
        }

        if (notifyLibrary)
        {
            _library.NotifyDraftChanged();
        }

        if (markAsCustomized)
        {
            RefreshSelectedProfileCaption();
        }

        RaiseDerivedPropertyChanges();
        SchedulePreviewRefresh();
    }

    private EncodingProfile? BuildCurrentDraftProfile()
    {
        if (SelectedEncoder is null
            || SelectedRateControl is null
            || SelectedPreset is null
            || SelectedOutputFormat is null)
        {
            return null;
        }

        var profile = new EncodingProfile(
            SelectedEncoder.Value,
            _draftProfileName,
            _draftProfileDescription,
            SelectedPreset.Value,
            SelectedTune?.Value ?? string.Empty,
            SelectedProfileOption?.Value ?? string.Empty,
            SelectedRateControl.Value,
            IsQualityControlVisible ? DraftQuality : 0,
            IsBitrateControlVisible ? (int?)Math.Round(DraftBitrate) : null,
            SelectedOutputFormat.Value,
            GetSanitizedAdditionalArguments(),
            GetSanitizedUhdParameters());
        RequestValidation.ValidateEncodingProfile(profile);
        return profile;
    }

    private string GetSanitizedAdditionalArguments()
    {
        if (SelectedEncoder is null)
        {
            return DraftAdditionalArguments.Trim();
        }

        return EncoderArgumentOverrideParser
            .Parse(SelectedEncoder.Value, DraftAdditionalArguments, preserveRawSourceParameters: false)
            .RemainingArguments
            .Trim();
    }

    private string GetSanitizedUhdParameters()
    {
        return SelectedEncoder?.Value == EncoderKind.X265
            ? DraftUhdParameters.Trim()
            : string.Empty;
    }

    private EncoderCapability? GetSelectedCapability()
    {
        if (SelectedEncoder is null)
        {
            return null;
        }

        return _owner.GetEncoderCapability(SelectedEncoder.Value);
    }

    private void RefreshSelectedProfileCaption()
    {
        var selectionKey = _library.CurrentTemplateSelectionKey;
        var editingId = _library.EditingUserTemplateId;
        var hasUnsaved = _library.HasUnsavedTemplateChanges;

        if (selectionKey is not null && hasUnsaved)
        {
            SelectedProfileCaption = Texts.ManualDraftCaption;
            return;
        }

        if (selectionKey is not null && selectionKey.StartsWith("user:", StringComparison.Ordinal))
        {
            var name = string.IsNullOrWhiteSpace(DraftTemplateName) ? _activeProfile?.Name ?? string.Empty : DraftTemplateName;
            SelectedProfileCaption = Texts.UserCaption(name);
            return;
        }

        if (editingId is not null)
        {
            var name = string.IsNullOrWhiteSpace(DraftTemplateName) ? _activeProfile?.Name ?? string.Empty : DraftTemplateName;
            SelectedProfileCaption = Texts.UserCaption(name);
            return;
        }

        if (string.IsNullOrWhiteSpace(DraftTemplateName)
            && string.IsNullOrWhiteSpace(DraftTemplateNotes)
            && selectionKey is null)
        {
            SelectedProfileCaption = Texts.NewTemplateCaption;
            return;
        }

        if (_activeProfile is null)
        {
            SelectedProfileCaption = Texts.NoProfileSelectedCaption;
            return;
        }

        SelectedProfileCaption = Texts.ManualDraftCaption;
    }

    private void RaiseDerivedPropertyChanges()
    {
        OnPropertyChanged(nameof(QualityInputLabel));
        OnPropertyChanged(nameof(BitrateInputLabel));
        OnPropertyChanged(nameof(IsQualityControlVisible));
        OnPropertyChanged(nameof(IsBitrateControlVisible));
        OnPropertyChanged(nameof(DraftQualityVisibility));
        OnPropertyChanged(nameof(DraftBitrateVisibility));
        OnPropertyChanged(nameof(X265UhdVisibility));
        OnPropertyChanged(nameof(DraftConstraintWarningText));
        OnPropertyChanged(nameof(DraftConstraintWarningVisibility));
    }

    private void SchedulePreviewRefresh()
    {
        CancelPendingPreviewRefresh();

        if (_activeProfile is null)
        {
            PreviewCommandLine = string.Empty;
            return;
        }

        var requestVersion = Interlocked.Increment(ref _previewRefreshVersion);
        var cancellationTokenSource = new CancellationTokenSource();
        _previewRefreshCancellationTokenSource = cancellationTokenSource;
        var profile = _activeProfile;

        _ = RefreshPreviewDeferredAsync(profile, requestVersion, cancellationTokenSource.Token);
    }

    private async Task RefreshPreviewDeferredAsync(
        EncodingProfile profile,
        int requestVersion,
        CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(PreviewRefreshDebounceDelay, cancellationToken);
            if (!IsPreviewRequestCurrent(requestVersion, cancellationToken))
            {
                return;
            }

            await UpdatePreviewAsync(profile, requestVersion, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
    }

    private async Task UpdatePreviewAsync(
        EncodingProfile profile,
        int requestVersion,
        CancellationToken cancellationToken)
    {
        var preview = await _profileLibraryService.BuildPreviewAsync(profile, cancellationToken);
        if (!IsPreviewRequestCurrent(requestVersion, cancellationToken))
        {
            return;
        }

        PreviewCommandLine = preview.CommandLine;
    }

    private bool IsPreviewRequestCurrent(int requestVersion, CancellationToken cancellationToken)
    {
        return !_isEditorDisposed
            && !cancellationToken.IsCancellationRequested
            && requestVersion == Volatile.Read(ref _previewRefreshVersion);
    }

    private void CancelPendingPreviewRefresh()
    {
        var existing = _previewRefreshCancellationTokenSource;
        _previewRefreshCancellationTokenSource = null;
        if (existing is not null)
        {
            existing.Cancel();
            existing.Dispose();
        }
    }

    private void Library_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_isEditorDisposed)
        {
            return;
        }

        if (string.IsNullOrEmpty(e.PropertyName))
        {
            OnPropertyChanged(nameof(EditingUserTemplateId));
            OnPropertyChanged(nameof(CanEditTemplateDraft));
            OnPropertyChanged(nameof(HasUnsavedTemplateChanges));
            return;
        }

        if (e.PropertyName is nameof(EditingUserTemplateId)
            or nameof(CanEditTemplateDraft)
            or nameof(HasUnsavedTemplateChanges))
        {
            OnPropertyChanged(e.PropertyName);
        }
    }

    private static List<StringChoiceOption> BuildChoiceOptions(IEnumerable<string> values, string emptyLabel)
    {
        var result = new List<StringChoiceOption>
        {
            new(string.Empty, emptyLabel)
        };

        result.AddRange(values.Select(value => new StringChoiceOption(value, value)));
        return result;
    }

    private static StringChoiceOption? FindChoiceOption(
        IEnumerable<StringChoiceOption> options,
        string? preferredValue,
        bool fallbackToFirst)
    {
        if (!string.IsNullOrWhiteSpace(preferredValue))
        {
            var matched = options.FirstOrDefault(option => string.Equals(option.Value, preferredValue, StringComparison.OrdinalIgnoreCase));
            if (matched is not null)
            {
                return matched;
            }
        }

        if (string.IsNullOrWhiteSpace(preferredValue))
        {
            var empty = options.FirstOrDefault(static option => string.IsNullOrWhiteSpace(option.Value));
            if (empty is not null)
            {
                return empty;
            }
        }

        return fallbackToFirst ? options.FirstOrDefault() : null;
    }

    private static void ReplaceItems<T>(ObservableCollection<T> target, IEnumerable<T> source)
    {
        target.Clear();

        foreach (var item in source)
        {
            target.Add(item);
        }
    }
}
