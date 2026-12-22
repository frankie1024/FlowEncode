using FlowEncode.Domain;
using Microsoft.UI.Xaml;

namespace FlowEncode.ViewModels;

public sealed class EncodePreflightIssueItemViewModel
{
    public EncodePreflightIssueItemViewModel(EncodePreflightIssue issue)
    {
        Issue = issue;
    }

    public EncodePreflightIssue Issue { get; }

    public string Title => Issue.Title;

    public string Detail => Issue.Detail;

    public EncodePreflightFixKind FixKind => Issue.FixKind;

    public string FixLabel => Issue.FixLabel ?? string.Empty;

    public bool IsHighRisk => Issue.Severity == EncodePreflightSeverity.HighRisk;

    public Visibility FixButtonVisibility => Issue.CanAutoFix ? Visibility.Visible : Visibility.Collapsed;
}
