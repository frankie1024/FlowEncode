using System.Collections.ObjectModel;
using System.Threading.Tasks;
using FlowEncode.Domain;
using Microsoft.UI.Xaml;

namespace FlowEncode.ViewModels;

public sealed class AutoCompressionFormViewModel : ModuleViewModelBase
{
    public AutoCompressionFormViewModel(MainWindowViewModel owner)
        : base(owner)
    {
    }

    public AppText Texts => Owner.Texts;

    public ObservableCollection<EncoderOption> EncoderOptions => Owner.EncoderOptions;

    public string AutoCompressionSourcePath
    {
        get => Owner.AutoCompressionSourcePath;
        set => Owner.AutoCompressionSourcePath = value;
    }

    public string AutoCompressionOutputPath
    {
        get => Owner.AutoCompressionOutputPath;
        set => Owner.AutoCompressionOutputPath = value;
    }

    public EncoderOption? SelectedAutoEncoder
    {
        get => Owner.SelectedAutoEncoder;
        set => Owner.SelectedAutoEncoder = value;
    }

    public ObservableCollection<AutoCompressionMetricOption> AutoCompressionMetricOptions => Owner.AutoCompressionMetricOptions;

    public AutoCompressionMetricOption? SelectedAutoCompressionMetricOption
    {
        get => Owner.SelectedAutoCompressionMetricOption;
        set => Owner.SelectedAutoCompressionMetricOption = value;
    }

    public string AutoCompressionVideoParameters
    {
        get => Owner.AutoCompressionVideoParameters;
        set => Owner.AutoCompressionVideoParameters = value;
    }

    public string AutoCompressionBackendArguments
    {
        get => Owner.AutoCompressionBackendArguments;
        set => Owner.AutoCompressionBackendArguments = value;
    }

    public double AutoCompressionTargetVmaf
    {
        get => Owner.AutoCompressionTargetVmaf;
        set => Owner.AutoCompressionTargetVmaf = value;
    }

    public double AutoCompressionTargetScoreMinimum => Owner.AutoCompressionTargetScoreMinimum;

    public double AutoCompressionTargetScoreMaximum => Owner.AutoCompressionTargetScoreMaximum;

    public double AutoCompressionTargetScoreStep => Owner.AutoCompressionTargetScoreStep;

    public AutoCompressionMetric AutoCompressionMetric
    {
        get => Owner.AutoCompressionMetric;
        set => Owner.AutoCompressionMetric = value;
    }

    public double AutoCompressionProbes
    {
        get => Owner.AutoCompressionProbes;
        set => Owner.AutoCompressionProbes = value;
    }

    public double AutoCompressionWorkers
    {
        get => Owner.AutoCompressionWorkers;
        set => Owner.AutoCompressionWorkers = value;
    }

    public string AutoCompressionWorkersDisplayText => Owner.AutoCompressionWorkersDisplayText;

    public double AutoCompressionProbingRate
    {
        get => Owner.AutoCompressionProbingRate;
        set => Owner.AutoCompressionProbingRate = value;
    }

    public string AutoCompressionProbeResolution
    {
        get => Owner.AutoCompressionProbeResolution;
        set => Owner.AutoCompressionProbeResolution = value;
    }

    public string AutoCompressionQuantizerRange
    {
        get => Owner.AutoCompressionQuantizerRange;
        set => Owner.AutoCompressionQuantizerRange = value;
    }

    public bool AutoCompressionCopyVideoParameters
    {
        get => Owner.AutoCompressionCopyVideoParameters;
        set => Owner.AutoCompressionCopyVideoParameters = value;
    }

    public ObservableCollection<StringChoiceOption> AutoCompressionProbingStatisticOptions => Owner.AutoCompressionProbingStatisticOptions;

    public StringChoiceOption? SelectedAutoCompressionProbingStatisticOption
    {
        get => Owner.SelectedAutoCompressionProbingStatisticOption;
        set => Owner.SelectedAutoCompressionProbingStatisticOption = value;
    }

    public ObservableCollection<StringChoiceOption> AutoCompressionInterpolationMethodOptions => Owner.AutoCompressionInterpolationMethodOptions;

    public StringChoiceOption? SelectedAutoCompressionInterpolationMethodOption
    {
        get => Owner.SelectedAutoCompressionInterpolationMethodOption;
        set => Owner.SelectedAutoCompressionInterpolationMethodOption = value;
    }

    public string AutoCompressionOutputPreviewText => Owner.AutoCompressionOutputPreviewText;

    public string OutputNamingTemplateText => Owner.OutputNamingTemplateText;

    public string OutputNamingDisplayText => Owner.OutputNamingDisplayText;

    public void ApplyOutputNamingTemplateAndSave(string? template) => Owner.ApplyOutputNamingTemplateAndSave(template);

    public string AutoConstraintWarningText => Owner.AutoConstraintWarningText;

    public Visibility AutoConstraintWarningVisibility => Owner.AutoConstraintWarningVisibility;

    public Visibility AutoConstraintActionVisibility => Owner.AutoConstraintActionVisibility;

    public void ApplyAutoStripForbiddenRateControlArgs() => Owner.ApplyAutoStripForbiddenRateControlArgs();

    public ObservableCollection<EncodePreflightIssueItemViewModel> AutoPreflightIssues => Owner.AutoPreflightIssues;

    public EncodePreflightReport AutoPreflightReport => Owner.AutoPreflightReport;

    public Visibility AutoPreflightVisibility => Owner.AutoPreflightVisibility;

    public string AutoPreflightSummaryText => Owner.AutoPreflightSummaryText;

    public Visibility AutoPreflightFixAllVisibility => Owner.AutoPreflightFixAllVisibility;

    public bool IsAutoPreflightExpanded
    {
        get => Owner.IsAutoPreflightExpanded;
        set => Owner.IsAutoPreflightExpanded = value;
    }

    public string AutoPreflightChevronGlyph => Owner.AutoPreflightChevronGlyph;

    public Visibility AutoPreflightItemsVisibility => Owner.AutoPreflightItemsVisibility;

    public EncodePreflightReport RefreshAutoPreflightNow() => Owner.RefreshAutoPreflightNow();

    public bool ApplyAutoPreflightFix(EncodePreflightFixKind fixKind) => Owner.ApplyAutoPreflightFix(fixKind);

    public void ApplyAllAutoPreflightFixes() => Owner.ApplyAllAutoPreflightFixes();

    public string AutoCompressionMetricGuidanceText => Owner.AutoCompressionMetricGuidanceText;

    public bool CanStartAutoCompression => Owner.CanStartAutoCompression;

    public bool CanCancelAutoCompression => Owner.CanCancelAutoCompression;

    public bool IsAutoCompressionAdvancedOptionsExpanded
    {
        get => Owner.IsAutoCompressionAdvancedOptionsExpanded;
        set => Owner.IsAutoCompressionAdvancedOptionsExpanded = value;
    }

    public string? ValidateAutoCompressionForStart(out string? existingOutputPath)
    {
        return Owner.ValidateAutoCompressionForStart(out existingOutputPath);
    }

    public string? PrepareAutoCompressionStart(
        out AutoCompressionRequest? preparedRequest,
        out string? existingOutputPath)
    {
        return Owner.PrepareAutoCompressionStart(out preparedRequest, out existingOutputPath);
    }

    public Task<string?> StartAutoCompressionAsync()
    {
        return Owner.StartAutoCompressionAsync();
    }

    public Task<string?> StartAutoCompressionAsync(AutoCompressionRequest preparedRequest)
    {
        return Owner.StartAutoCompressionAsync(preparedRequest);
    }

    public void CancelAutoCompression()
    {
        Owner.CancelAutoCompression();
    }
}
