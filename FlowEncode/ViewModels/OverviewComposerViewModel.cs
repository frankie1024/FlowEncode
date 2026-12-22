using System.Collections.ObjectModel;
using System.Threading.Tasks;
using FlowEncode.Domain;
using Microsoft.UI.Xaml;

namespace FlowEncode.ViewModels;

public sealed class OverviewComposerViewModel : ModuleViewModelBase
{
    public OverviewComposerViewModel(MainWindowViewModel owner)
        : base(owner)
    {
    }

    public AppText Texts => Owner.Texts;

    public string SourcePath
    {
        get => Owner.SourcePath;
        set => Owner.SourcePath = value;
    }

    public string OutputPath
    {
        get => Owner.OutputPath;
        set => Owner.OutputPath = value;
    }

    public string DraftOutputPreviewText => Owner.DraftOutputPreviewText;

    public bool CanQueueJob => Owner.CanQueueJob;

    public ObservableCollection<EncoderOption> EncoderOptions => Owner.EncoderOptions;

    public ObservableCollection<RateControlOption> AvailableRateControlModes => Owner.AvailableRateControlModes;

    public ObservableCollection<StringChoiceOption> AvailablePresets => Owner.AvailablePresets;

    public ObservableCollection<StringChoiceOption> AvailableTunes => Owner.AvailableTunes;

    public ObservableCollection<StringChoiceOption> AvailableProfiles => Owner.AvailableProfiles;

    public ObservableCollection<StringChoiceOption> AvailableOutputFormats => Owner.AvailableOutputFormats;

    public ObservableCollection<StringChoiceOption> VideoEncodingModeOptions => Owner.VideoEncodingModeOptions;

    public EncoderOption? SelectedEncoder
    {
        get => Owner.SelectedEncoder;
        set => Owner.SelectedEncoder = value;
    }

    public RateControlOption? SelectedRateControl
    {
        get => Owner.SelectedRateControl;
        set => Owner.SelectedRateControl = value;
    }

    public StringChoiceOption? SelectedPreset
    {
        get => Owner.SelectedPreset;
        set => Owner.SelectedPreset = value;
    }

    public StringChoiceOption? SelectedTune
    {
        get => Owner.SelectedTune;
        set => Owner.SelectedTune = value;
    }

    public StringChoiceOption? SelectedProfileOption
    {
        get => Owner.SelectedProfileOption;
        set => Owner.SelectedProfileOption = value;
    }

    public StringChoiceOption? SelectedOutputFormat
    {
        get => Owner.SelectedOutputFormat;
        set => Owner.SelectedOutputFormat = value;
    }

    public StringChoiceOption? SelectedVideoEncodingMode
    {
        get => Owner.SelectedVideoEncodingMode;
        set => Owner.SelectedVideoEncodingMode = value;
    }

    public string QualityInputLabel => Owner.QualityInputLabel;

    public Visibility DraftQualityVisibility => Owner.DraftQualityVisibility;

    public string BitrateInputLabel => Owner.BitrateInputLabel;

    public Visibility DraftBitrateVisibility => Owner.DraftBitrateVisibility;

    public double DraftQuality
    {
        get => Owner.DraftQuality;
        set => Owner.DraftQuality = value;
    }

    public double DraftBitrate
    {
        get => Owner.DraftBitrate;
        set => Owner.DraftBitrate = value;
    }

    public string DraftTemplateName
    {
        get => Owner.DraftTemplateName;
        set => Owner.DraftTemplateName = value;
    }

    public string DraftTemplateNotes
    {
        get => Owner.DraftTemplateNotes;
        set => Owner.DraftTemplateNotes = value;
    }

    public string DraftAdditionalArguments
    {
        get => Owner.DraftAdditionalArguments;
        set => Owner.DraftAdditionalArguments = value;
    }

    public string DraftConstraintWarningText => Owner.DraftConstraintWarningText;

    public Visibility DraftConstraintWarningVisibility => Owner.DraftConstraintWarningVisibility;

    public string OutputNamingTemplateText => Owner.OutputNamingTemplateText;

    public string OutputNamingDisplayText => Owner.OutputNamingDisplayText;

    public void ApplyOutputNamingTemplateAndSave(string? template) => Owner.ApplyOutputNamingTemplateAndSave(template);

    public ObservableCollection<EncodePreflightIssueItemViewModel> VideoPreflightIssues => Owner.VideoPreflightIssues;

    public EncodePreflightReport VideoPreflightReport => Owner.VideoPreflightReport;

    public bool HasVideoPreflightIssues => Owner.HasVideoPreflightIssues;

    public Visibility VideoPreflightVisibility => Owner.VideoPreflightVisibility;

    public bool VideoPreflightHasHighRisk => Owner.VideoPreflightHasHighRisk;

    public string VideoPreflightSummaryText => Owner.VideoPreflightSummaryText;

    public Visibility VideoPreflightFixAllVisibility => Owner.VideoPreflightFixAllVisibility;

    public bool IsVideoPreflightExpanded
    {
        get => Owner.IsVideoPreflightExpanded;
        set => Owner.IsVideoPreflightExpanded = value;
    }

    public string VideoPreflightChevronGlyph => Owner.VideoPreflightChevronGlyph;

    public Visibility VideoPreflightItemsVisibility => Owner.VideoPreflightItemsVisibility;

    public EncodePreflightReport RefreshVideoPreflightNow() => Owner.RefreshVideoPreflightNow();

    public bool ApplyVideoPreflightFix(EncodePreflightFixKind fixKind) => Owner.ApplyVideoPreflightFix(fixKind);

    public void ApplyAllVideoPreflightFixes() => Owner.ApplyAllVideoPreflightFixes();

    public string DraftUhdParameters
    {
        get => Owner.DraftUhdParameters;
        set => Owner.DraftUhdParameters = value;
    }

    public Visibility X265UhdVisibility => Owner.X265UhdVisibility;

    public bool UseAv1anParallelVideoEncoding
    {
        get => Owner.UseAv1anParallelVideoEncoding;
        set => Owner.UseAv1anParallelVideoEncoding = value;
    }

    public double Av1anParallelWorkers
    {
        get => Owner.Av1anParallelWorkers;
        set => Owner.Av1anParallelWorkers = value;
    }

    public Visibility Av1anParallelOptionsVisibility => Owner.Av1anParallelOptionsVisibility;

    public ObservableCollection<SavedTemplate> UserTemplates => Owner.TemplatesModule.Library.UserTemplates;

    public SavedTemplate? FindUserTemplateByName(string? templateName)
    {
        return Owner.TemplatesModule.Library.FindUserTemplateByName(templateName);
    }

    public Task<SavedTemplate?> SaveEncodingDraftAsTemplateAsync(
        string templateName,
        string templateNotes,
        string? overwriteTemplateId = null)
    {
        return Owner.SaveEncodingDraftAsTemplateAsync(templateName, templateNotes, overwriteTemplateId);
    }

    public Task ApplyUserTemplateToEncodingDraftAsync(SavedTemplate? template)
    {
        return Owner.ApplyUserTemplateToEncodingDraftAsync(template);
    }

    public QueueJobPreflightResult AnalyzeCurrentJobForQueue(bool requireSourceExists = true, bool ignorePreflightChecks = false)
    {
        return Owner.AnalyzeCurrentJobForQueue(requireSourceExists, ignorePreflightChecks);
    }

    public Task<string?> QueueCurrentJobAsync(
        bool startImmediately = false,
        QueueJobPreflightResult? preflight = null,
        bool ignorePreflightChecks = false)
    {
        return Owner.QueueCurrentJobAsync(startImmediately, preflight, ignorePreflightChecks);
    }

    public string? ImportHdrParametersFromText(string rawText)
    {
        return Owner.ImportHdrParametersFromText(rawText);
    }
}
