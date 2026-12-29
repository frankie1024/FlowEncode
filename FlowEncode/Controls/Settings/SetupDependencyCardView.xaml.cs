using FlowEncode.Domain;
using FlowEncode.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace FlowEncode.Controls.Settings;

public sealed partial class SetupDependencyCardView : UserControl
{
    public static readonly DependencyProperty ModuleProperty = DependencyProperty.Register(
        nameof(Module), typeof(ISetupDependencyModuleViewModel), typeof(SetupDependencyCardView), new PropertyMetadata(null));

    public static readonly DependencyProperty DeewDownloadVisibilityProperty = DependencyProperty.Register(
        nameof(DeewDownloadVisibility), typeof(Visibility), typeof(SetupDependencyCardView), new PropertyMetadata(Visibility.Collapsed));

    public ISetupDependencyModuleViewModel? Module
    {
        get => (ISetupDependencyModuleViewModel?)GetValue(ModuleProperty);
        set => SetValue(ModuleProperty, value);
    }

    public Visibility DeewDownloadVisibility
    {
        get => (Visibility)GetValue(DeewDownloadVisibilityProperty);
        set => SetValue(DeewDownloadVisibilityProperty, value);
    }

    private bool? _isActionsStacked;

    public SetupDependencyCardView()
    {
        InitializeComponent();
        SizeChanged += SetupDependencyCardView_SizeChanged;
    }

    private void SetupDependencyCardView_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        var stackActions = e.NewSize.Width > 0 && e.NewSize.Width < 640;
        if (_isActionsStacked == stackActions)
        {
            return;
        }

        _isActionsStacked = stackActions;
        CardHeaderGrid.ColumnSpacing = stackActions ? 0 : Shared.UiTokens.SpacingL;
        CardHeaderGrid.RowSpacing = stackActions ? Shared.UiTokens.SpacingS : 0;
        CardHeaderActionsColumn.Width = stackActions ? new GridLength(0) : GridLength.Auto;
        Grid.SetRow(CardActionCluster, stackActions ? 1 : 0);
        Grid.SetColumn(CardActionCluster, stackActions ? 0 : 1);
        CardActionCluster.HorizontalAlignment = stackActions ? HorizontalAlignment.Left : HorizontalAlignment.Right;
    }

    private Visibility ResolveDeewDownloadVisibility(Visibility availability, object? dataContext)
        => availability == Visibility.Visible && dataContext is SetupGuideDependencyItemViewModel { Kind: SetupDependencyKind.Deew }
            ? Visibility.Visible : Visibility.Collapsed;

    private void MoreDependencyActionsButton_Click(object sender, RoutedEventArgs e)
    {
        if (Module is { } module && DataContext is SetupGuideDependencyItemViewModel item && sender is FrameworkElement button)
            SetupDependencyInteractionHelper.ShowMoreDependencyActions(module, this, button, item, nameof(SetupDependencyCardView));
    }

    private async void JetpackPackagesButton_Click(object sender, RoutedEventArgs e)
    {
        if (Module is { } module && DataContext is SetupGuideDependencyItemViewModel item)
            await SetupDependencyInteractionHelper.ShowJetpackPackagesAsync(this, module.Texts, item, nameof(SetupDependencyCardView));
    }

    private async void CheckSingleDependencyUpdateButton_Click(object sender, RoutedEventArgs e)
    {
        if (Module is { } module && DataContext is SetupGuideDependencyItemViewModel item)
            await SetupDependencyInteractionHelper.CheckSingleDependencyUpdateAsync(module, this, item.Kind, nameof(SetupDependencyCardView));
    }

    private async void InstallSetupDependencyButton_Click(object sender, RoutedEventArgs e)
    {
        if (Module is not { } module)
            return;

        if (DataContext is SetupGuideDependencyItemViewModel { IsPrimaryActionManualReleaseLink: true, ReleaseUrl.Length: > 0 } releaseItem)
        {
            SetupDependencyInteractionHelper.OpenUrl(releaseItem.ReleaseUrl);
            return;
        }

        if (sender is FrameworkElement { Tag: SetupDependencyKind kind })
            await SetupDependencyInteractionHelper.InstallSetupDependencyAsync(module, this, kind, nameof(SetupDependencyCardView));
    }

    private async void DownloadDeewComponentsButton_Click(object sender, RoutedEventArgs e)
    {
        if (Module is not SettingsDependenciesViewModel { CanModifyDependencies: true } dependencies)
            return;

        await SetupDependencyInteractionHelper.RunGuardedAsync(dependencies, this, nameof(SetupDependencyCardView),
            "Download deew components", dependencies.Texts.DeewComponentsDownloadFailed, async () =>
            {
                var error = await dependencies.DownloadDeewComponentsAsync();
                await SetupDependencyInteractionHelper.ShowMessageAsync(dependencies, this,
                    error is null ? dependencies.Texts.DeewComponentsDownloadButton : dependencies.Texts.DeewComponentsDownloadFailed,
                    error ?? dependencies.Texts.DeewComponentsDownloadComplete);
            });
    }
}
