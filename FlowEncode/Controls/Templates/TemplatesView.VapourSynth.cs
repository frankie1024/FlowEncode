using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using FlowEncode.Application;
using FlowEncode.Controls.Shared;
using FlowEncode.Infrastructure;
using FlowEncode.ViewModels;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace FlowEncode.Controls.Templates;

public sealed partial class TemplatesView
{
    private enum TemplatesCategory
    {
        EncodingProfiles,
        VsScriptTemplates,
        VsUserSnippets
    }

    private TemplatesCategory _activeCategory = TemplatesCategory.EncodingProfiles;
    private VapourSynthUserLibraryDocument _vsLibrary = VapourSynthUserLibraryDocument.Empty;
    private string? _selectedVsScriptTemplateId;
    private string? _selectedVsSnippetId;
    private bool _isUpdatingVsDraftFields;
    private bool _compactForms;

    private string VsUserLibraryPath => App.GetService<LocalAppPaths>().VapourSynthUserLibraryPath;

    public void SelectEncodingProfilesSection()
    {
        SelectCategory(TemplatesCategory.EncodingProfiles);
    }

    public void SelectVapourSynthSection(bool showSnippetsTab)
    {
        SelectCategory(showSnippetsTab ? TemplatesCategory.VsUserSnippets : TemplatesCategory.VsScriptTemplates);
    }

    public void RefreshVapourSynthUserLibrary()
    {
        _vsLibrary = VapourSynthUserLibraryStore.Load(VsUserLibraryPath);
        UpdateVsSegmentCounts();
        if (_activeCategory != TemplatesCategory.EncodingProfiles)
        {
            RenderVsLibraryView();
        }
    }

    private void EncodingProfilesSegmentButton_Click(object sender, RoutedEventArgs e)
    {
        SelectCategory(TemplatesCategory.EncodingProfiles);
    }

    private void VsScriptTemplatesSegmentButton_Click(object sender, RoutedEventArgs e)
    {
        SelectCategory(TemplatesCategory.VsScriptTemplates);
    }

    private void VsUserSnippetsSegmentButton_Click(object sender, RoutedEventArgs e)
    {
        SelectCategory(TemplatesCategory.VsUserSnippets);
    }

    private void SelectCategory(TemplatesCategory category)
    {
        _activeCategory = category;
        ApplyCategoryVisibility();
        UpdateCategorySegmentVisuals();
        if (_activeCategory != TemplatesCategory.EncodingProfiles)
        {
            if (VsLibrarySearchBox is not null)
            {
                VsLibrarySearchBox.Text = string.Empty;
            }
            SetVsLibraryStatus(null);
            RefreshVapourSynthUserLibrary();
        }
    }

    private void UpdateVsSegmentCounts()
    {
        if (VsScriptTemplatesCountText is not null)
        {
            VsScriptTemplatesCountText.Text = _vsLibrary.ScriptTemplates.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        if (VsUserSnippetsCountText is not null)
        {
            VsUserSnippetsCountText.Text = _vsLibrary.Snippets.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
    }

    private void UpdateCategorySegmentVisuals()
    {
        if (EncodingProfilesSegmentButton is null
            || VsScriptTemplatesSegmentButton is null
            || VsUserSnippetsSegmentButton is null)
        {
            return;
        }

        var activeBg = UiTokens.GetThemeBrush(this, "CardBrush");
        var activeBorder = UiTokens.GetThemeBrush(this, "CardStrokeColorDefaultBrush");
        var activeFg = UiTokens.GetThemeBrush(this, "AccentTextFillColorPrimaryBrush");
        var inactiveBg = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        var inactiveBorder = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        var inactiveFg = UiTokens.GetThemeBrush(this, "TextFillColorSecondaryBrush");

        void StyleSegment(Button button, SymbolIcon icon, TextBlock text, bool isSelected)
        {
            button.Background = isSelected ? activeBg : inactiveBg;
            button.BorderBrush = isSelected ? activeBorder : inactiveBorder;
            text.FontWeight = isSelected ? FontWeights.SemiBold : FontWeights.Normal;
            text.Foreground = isSelected ? activeFg : inactiveFg;
            icon.Foreground = isSelected ? activeFg : inactiveFg;
        }

        StyleSegment(EncodingProfilesSegmentButton, EncodingProfilesSegmentIcon, EncodingProfilesSegmentText, _activeCategory == TemplatesCategory.EncodingProfiles);
        StyleSegment(VsScriptTemplatesSegmentButton, VsScriptTemplatesSegmentIcon, VsScriptTemplatesSegmentText, _activeCategory == TemplatesCategory.VsScriptTemplates);
        StyleSegment(VsUserSnippetsSegmentButton, VsUserSnippetsSegmentIcon, VsUserSnippetsSegmentText, _activeCategory == TemplatesCategory.VsUserSnippets);
    }

    private void ApplyCategoryVisibility()
    {
        var isEncoding = _activeCategory == TemplatesCategory.EncodingProfiles;
        TemplatesWorkspaceGrid.Visibility = isEncoding ? Visibility.Visible : Visibility.Collapsed;
        VsLibraryWorkspaceGrid.Visibility = isEncoding ? Visibility.Collapsed : Visibility.Visible;
        ApplyVsEditorFormLayout();
        UpdateWorkspaceHeight();
    }

    private void ApplyVsEditorFormLayout()
    {
        if (VsSnippetNameOutputGrid is null || VsDraftOutputVarTextBox is null || VsDraftImportLineTextBox is null)
        {
            return;
        }

        var isSnippet = _activeCategory == TemplatesCategory.VsUserSnippets;
        VsDraftOutputVarTextBox.Visibility = isSnippet ? Visibility.Visible : Visibility.Collapsed;
        VsDraftImportLineTextBox.Visibility = isSnippet ? Visibility.Visible : Visibility.Collapsed;
        VsLibraryImportVpyButton.Visibility = isSnippet ? Visibility.Collapsed : Visibility.Visible;
        VsLibraryExportVpyButton.Visibility = isSnippet ? Visibility.Collapsed : Visibility.Visible;

        if (!isSnippet)
        {
            VsSnippetOutputColumn.Width = new GridLength(0);
            VsSnippetNameOutputGrid.ColumnSpacing = 0;
            VsSnippetNameOutputGrid.RowSpacing = 0;
        }
        else
        {
            ConfigureTwoItemGrid(
                VsSnippetNameOutputGrid,
                VsSnippetOutputColumn,
                VsDraftOutputVarTextBox,
                _compactForms,
                new GridLength(1, GridUnitType.Star));
        }

        ConfigureTwoItemGrid(
            VsEditorHeaderGrid,
            VsEditorActionsColumn,
            VsLibraryEditorCommandBar,
            _compactForms,
            GridLength.Auto);
    }

    private void RenderVsLibraryView()
    {
        var texts = ViewModel?.Texts;
        if (texts is null)
        {
            return;
        }

        UpdateVsSegmentCounts();

        var isSnippets = _activeCategory == TemplatesCategory.VsUserSnippets;
        VsLibraryListTitleText.Text = isSnippets
            ? texts.TemplatesCategoryVsUserSnippets
            : texts.TemplatesCategoryVsScriptTemplates;
        VsLibraryEditorTitleText.Text = isSnippets
            ? texts.TemplatesVsSnippetEditorTitle
            : texts.TemplatesVsScriptEditorTitle;
        VsLibrarySearchBox.PlaceholderText = isSnippets
            ? texts.TemplatesVsSnippetsSearchPlaceholder
            : texts.TemplatesVsScriptsSearchPlaceholder;
        VsLibraryApplyToEditorButton.Label = isSnippets
            ? texts.TemplatesVsInsertToEditorButton
            : texts.TemplatesVsOpenInEditorButton;
        VsDraftCodeTextBox.Header = isSnippets
            ? texts.VapourSynthLibraryCodeHeader
            : texts.VapourSynthLibraryScriptContentHeader;

        ApplyVsEditorFormLayout();

        var query = (VsLibrarySearchBox.Text ?? string.Empty).Trim();
        _isUpdatingVsDraftFields = true;
        try
        {
            VsLibraryListView.Items.Clear();

            if (isSnippets)
            {
                var filtered = _vsLibrary.Snippets
                    .Where(s => string.IsNullOrEmpty(query)
                        || s.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
                        || (s.OutputVariable?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false)
                        || s.Code.Contains(query, StringComparison.OrdinalIgnoreCase))
                    .ToArray();

                if (filtered.Length > 0 && !filtered.Any(s => string.Equals(s.Id, _selectedVsSnippetId, StringComparison.Ordinal)))
                {
                    _selectedVsSnippetId = filtered[0].Id;
                }
                else if (filtered.Length == 0 && _vsLibrary.Snippets.Count == 0)
                {
                    _selectedVsSnippetId = null;
                }

                ListViewItem? selectedContainer = null;
                foreach (var snippet in filtered)
                {
                    var preview = CollapseToSingleLine(snippet.Code);
                    var card = BuildVsLibraryCard(
                        title: snippet.Name,
                        badgeText: snippet.OutputVariable,
                        previewText: preview,
                        isPinned: snippet.IsPinned,
                        texts: texts,
                        onTogglePin: () => ToggleVsSnippetPinAsync(snippet.Id),
                        onDelete: () => DeleteVsSnippetAsync(snippet));
                    var item = new ListViewItem { Content = card, Tag = snippet };
                    VsLibraryListView.Items.Add(item);
                    if (string.Equals(snippet.Id, _selectedVsSnippetId, StringComparison.Ordinal))
                    {
                        selectedContainer = item;
                    }
                }

                VsLibraryListView.SelectedItem = selectedContainer;
                UpdateVsEmptyState(filtered.Length == 0, _vsLibrary.Snippets.Count == 0, isSnippets, texts);
                PopulateVsSnippetDraft(_vsLibrary.Snippets.FirstOrDefault(s => string.Equals(s.Id, _selectedVsSnippetId, StringComparison.Ordinal)));
            }
            else
            {
                var filtered = _vsLibrary.ScriptTemplates
                    .Where(t => string.IsNullOrEmpty(query)
                        || t.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
                        || t.Content.Contains(query, StringComparison.OrdinalIgnoreCase))
                    .ToArray();

                if (filtered.Length > 0 && !filtered.Any(t => string.Equals(t.Id, _selectedVsScriptTemplateId, StringComparison.Ordinal)))
                {
                    _selectedVsScriptTemplateId = filtered[0].Id;
                }
                else if (filtered.Length == 0 && _vsLibrary.ScriptTemplates.Count == 0)
                {
                    _selectedVsScriptTemplateId = null;
                }

                ListViewItem? selectedContainer = null;
                foreach (var template in filtered)
                {
                    var lines = VapourSynthUserLibraryStore.NormalizeLineEndings(template.Content).Split('\n');
                    var previewLine = lines.FirstOrDefault(static l =>
                        !string.IsNullOrWhiteSpace(l)
                        && !l.TrimStart().StartsWith("import ", StringComparison.Ordinal)
                        && !l.TrimStart().StartsWith("from ", StringComparison.Ordinal)
                        && !l.TrimStart().StartsWith('#'))
                        ?? lines.FirstOrDefault(static l => !string.IsNullOrWhiteSpace(l))
                        ?? string.Empty;
                    var card = BuildVsLibraryCard(
                        title: template.Name,
                        badgeText: texts.TemplatesVsLineCountBadge(lines.Length),
                        previewText: previewLine.Trim(),
                        isPinned: template.IsPinned,
                        texts: texts,
                        onTogglePin: () => ToggleVsScriptTemplatePinAsync(template.Id),
                        onDelete: () => DeleteVsScriptTemplateAsync(template));
                    var item = new ListViewItem { Content = card, Tag = template };
                    VsLibraryListView.Items.Add(item);
                    if (string.Equals(template.Id, _selectedVsScriptTemplateId, StringComparison.Ordinal))
                    {
                        selectedContainer = item;
                    }
                }

                VsLibraryListView.SelectedItem = selectedContainer;
                UpdateVsEmptyState(filtered.Length == 0, _vsLibrary.ScriptTemplates.Count == 0, isSnippets, texts);
                PopulateVsScriptTemplateDraft(_vsLibrary.ScriptTemplates.FirstOrDefault(t => string.Equals(t.Id, _selectedVsScriptTemplateId, StringComparison.Ordinal)));
            }
        }
        finally
        {
            _isUpdatingVsDraftFields = false;
        }

        UpdateVsActionButtonsEnabled();
    }

    private Border BuildVsLibraryCard(
        string title,
        string? badgeText,
        string previewText,
        bool isPinned,
        AppText texts,
        Func<Task> onTogglePin,
        Func<Task> onDelete)
    {
        var resources = Microsoft.UI.Xaml.Application.Current.Resources;
        var cardBorder = new Border
        {
            Margin = new Thickness(0, 0, 0, 8),
            Padding = (Thickness)resources["AppInsetPanelPadding"],
            Background = UiTokens.GetThemeBrush(this, "CardAltBrush"),
            BorderBrush = UiTokens.GetThemeBrush(this, "CardStrokeColorDefaultBrush"),
            BorderThickness = (Thickness)resources["AppCardBorderThickness"],
            CornerRadius = (CornerRadius)resources["AppCardCornerRadius"],
            HorizontalAlignment = HorizontalAlignment.Stretch
        };

        var rootGrid = new Grid { ColumnSpacing = 8 };
        rootGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 0 });
        rootGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var contentStack = new StackPanel { Spacing = 4, MinWidth = 0 };

        var headerGrid = new Grid { ColumnSpacing = 6 };
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 0 });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var titleText = new TextBlock
        {
            Text = title,
            FontFamily = (FontFamily)resources["AppDisplayFont"],
            FontSize = (double)resources["AppBodyLargeFontSize"],
            FontWeight = FontWeights.SemiBold,
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextWrapping = TextWrapping.NoWrap,
            MaxLines = 1,
            VerticalAlignment = VerticalAlignment.Center
        };
        ToolTipService.SetToolTip(titleText, title);
        Grid.SetColumn(titleText, 0);
        headerGrid.Children.Add(titleText);

        var badgesPanel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 4,
            VerticalAlignment = VerticalAlignment.Center
        };
        if (isPinned)
        {
            badgesPanel.Children.Add(new Border
            {
                Padding = new Thickness(6, 2, 6, 2),
                Background = UiTokens.GetThemeBrush(this, "SubtleFillColorSecondaryBrush"),
                CornerRadius = (CornerRadius)resources["AppControlCornerRadius"],
                Child = new TextBlock
                {
                    Text = texts.TemplatesVsPinnedBadge,
                    FontSize = (double)resources["AppSmallFontSize"],
                    FontWeight = FontWeights.SemiBold,
                    Foreground = UiTokens.GetThemeBrush(this, "AccentTextFillColorPrimaryBrush"),
                    TextWrapping = TextWrapping.NoWrap,
                    MaxLines = 1
                }
            });
        }

        if (!string.IsNullOrWhiteSpace(badgeText))
        {
            var badgeLabel = new TextBlock
            {
                Text = badgeText,
                FontSize = (double)resources["AppSmallFontSize"],
                FontWeight = FontWeights.SemiBold,
                Foreground = UiTokens.GetThemeBrush(this, "TextFillColorSecondaryBrush"),
                TextTrimming = TextTrimming.CharacterEllipsis,
                TextWrapping = TextWrapping.NoWrap,
                MaxLines = 1,
                MaxWidth = 104
            };
            ToolTipService.SetToolTip(badgeLabel, badgeText);
            badgesPanel.Children.Add(new Border
            {
                Padding = new Thickness(8, 2, 8, 2),
                Background = UiTokens.GetThemeBrush(this, "SubtleFillColorSecondaryBrush"),
                CornerRadius = (CornerRadius)resources["AppControlCornerRadius"],
                Child = badgeLabel
            });
        }

        Grid.SetColumn(badgesPanel, 1);
        headerGrid.Children.Add(badgesPanel);
        contentStack.Children.Add(headerGrid);

        if (!string.IsNullOrWhiteSpace(previewText))
        {
            var previewBlock = new TextBlock
            {
                Text = previewText,
                FontFamily = (FontFamily)resources["AppMonoFont"],
                FontSize = 12,
                Foreground = UiTokens.GetThemeBrush(this, "SubtleTextBrush"),
                TextTrimming = TextTrimming.CharacterEllipsis,
                TextWrapping = TextWrapping.NoWrap,
                MaxLines = 1
            };
            ToolTipService.SetToolTip(previewBlock, previewText);
            contentStack.Children.Add(previewBlock);
        }

        Grid.SetColumn(contentStack, 0);
        rootGrid.Children.Add(contentStack);

        var actionsPanel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 4,
            VerticalAlignment = VerticalAlignment.Top
        };

        var pinLabel = isPinned ? texts.TemplatesVsUnpinButton : texts.TemplatesVsPinButton;
        var pinButton = new Button
        {
            Style = (Style)resources["IconButtonStyle"],
            VerticalAlignment = VerticalAlignment.Top,
            Content = new SymbolIcon(isPinned ? Symbol.UnPin : Symbol.Pin)
        };
        ToolTipService.SetToolTip(pinButton, pinLabel);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(pinButton, pinLabel);
        pinButton.Click += async (_, _) => await RunGuardedAsync(nameof(onTogglePin), onTogglePin);
        actionsPanel.Children.Add(pinButton);

        var deleteButton = new Button
        {
            Style = (Style)resources["IconButtonStyle"],
            VerticalAlignment = VerticalAlignment.Top,
            Content = new SymbolIcon(Symbol.Delete)
        };
        ToolTipService.SetToolTip(deleteButton, texts.VapourSynthDeleteButton);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(deleteButton, texts.VapourSynthDeleteButton);
        deleteButton.Click += async (_, _) => await RunGuardedAsync(nameof(onDelete), onDelete);
        actionsPanel.Children.Add(deleteButton);

        Grid.SetColumn(actionsPanel, 1);
        rootGrid.Children.Add(actionsPanel);

        cardBorder.Child = rootGrid;
        return cardBorder;
    }

    private void UpdateVsEmptyState(bool isEmpty, bool isLibraryEmpty, bool isSnippets, AppText texts)
    {
        VsLibraryEmptyStatePanel.Visibility = isEmpty ? Visibility.Visible : Visibility.Collapsed;
        if (!isEmpty)
        {
            return;
        }

        if (isLibraryEmpty)
        {
            VsLibraryEmptyTitleText.Text = isSnippets
                ? texts.VapourSynthUserSnippetEmptyHint
                : texts.VapourSynthScriptTemplateEmptyHint;
            VsLibraryEmptyDescriptionText.Text = isSnippets
                ? texts.TemplatesVsEmptySnippetsDescription
                : texts.TemplatesVsEmptyScriptsDescription;
            VsLibraryEmptyActionButton.Visibility = Visibility.Visible;
        }
        else
        {
            VsLibraryEmptyTitleText.Text = texts.TemplateSearchEmptyTitle;
            VsLibraryEmptyDescriptionText.Text = texts.TemplatesVsSearchEmptyDescription;
            VsLibraryEmptyActionButton.Visibility = Visibility.Collapsed;
        }
    }

    private void PopulateVsScriptTemplateDraft(VapourSynthUserScriptTemplate? template)
    {
        VsDraftNameTextBox.Text = template?.Name ?? string.Empty;
        VsDraftOutputVarTextBox.Text = string.Empty;
        VsDraftImportLineTextBox.Text = string.Empty;
        VsDraftCodeTextBox.Text = template?.Content ?? string.Empty;
    }

    private void PopulateVsSnippetDraft(VapourSynthUserSnippet? snippet)
    {
        VsDraftNameTextBox.Text = snippet?.Name ?? string.Empty;
        VsDraftOutputVarTextBox.Text = snippet?.OutputVariable ?? string.Empty;
        VsDraftImportLineTextBox.Text = snippet?.ImportLine ?? string.Empty;
        VsDraftCodeTextBox.Text = snippet?.Code ?? string.Empty;
    }

    private void UpdateVsActionButtonsEnabled()
    {
        var hasDraft = !string.IsNullOrWhiteSpace(VsDraftNameTextBox.Text)
            && !string.IsNullOrWhiteSpace(VsDraftCodeTextBox.Text);
        VsLibrarySaveButton.IsEnabled = hasDraft;
        VsLibraryApplyToEditorButton.IsEnabled = !string.IsNullOrWhiteSpace(VsDraftCodeTextBox.Text);
        VsLibraryExportVpyButton.IsEnabled = _activeCategory == TemplatesCategory.VsScriptTemplates
            && !string.IsNullOrWhiteSpace(VsDraftCodeTextBox.Text);
    }

    private void SetVsLibraryStatus(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            VsLibraryStatusText.Text = string.Empty;
            VsLibraryStatusText.Visibility = Visibility.Collapsed;
        }
        else
        {
            VsLibraryStatusText.Text = text;
            VsLibraryStatusText.Visibility = Visibility.Visible;
        }
    }

    private void VsLibrarySearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_activeCategory != TemplatesCategory.EncodingProfiles)
        {
            RenderVsLibraryView();
        }
    }

    private void VsLibraryListView_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isUpdatingVsDraftFields)
        {
            return;
        }

        if (VsLibraryListView.SelectedItem is not ListViewItem item)
        {
            return;
        }

        _isUpdatingVsDraftFields = true;
        try
        {
            if (item.Tag is VapourSynthUserScriptTemplate template)
            {
                _selectedVsScriptTemplateId = template.Id;
                PopulateVsScriptTemplateDraft(template);
            }
            else if (item.Tag is VapourSynthUserSnippet snippet)
            {
                _selectedVsSnippetId = snippet.Id;
                PopulateVsSnippetDraft(snippet);
            }
        }
        finally
        {
            _isUpdatingVsDraftFields = false;
        }

        UpdateVsActionButtonsEnabled();
    }

    private void VsDraftFields_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!_isUpdatingVsDraftFields)
        {
            UpdateVsActionButtonsEnabled();
        }
    }

    private void VsLibraryNewButton_Click(object sender, RoutedEventArgs e)
    {
        _isUpdatingVsDraftFields = true;
        try
        {
            VsLibraryListView.SelectedItem = null;
            if (_activeCategory == TemplatesCategory.VsUserSnippets)
            {
                _selectedVsSnippetId = null;
                VsDraftNameTextBox.Text = string.Empty;
                VsDraftOutputVarTextBox.Text = string.Empty;
                VsDraftImportLineTextBox.Text = string.Empty;
                VsDraftCodeTextBox.Text = string.Empty;
            }
            else
            {
                _selectedVsScriptTemplateId = null;
                VsDraftNameTextBox.Text = string.Empty;
                VsDraftOutputVarTextBox.Text = string.Empty;
                VsDraftImportLineTextBox.Text = string.Empty;
                VsDraftCodeTextBox.Text = "from vstools import core\n\nfile = R\"source.mkv\"\nsrc = core.lsmas.LWLibavSource(file)\nsrc.set_output()";
            }
        }
        finally
        {
            _isUpdatingVsDraftFields = false;
        }

        SetVsLibraryStatus(null);
        UpdateVsActionButtonsEnabled();
        VsDraftNameTextBox.Focus(FocusState.Programmatic);
    }

    private async void VsLibrarySaveButton_Click(object sender, RoutedEventArgs e)
    {
        await RunGuardedAsync(nameof(VsLibrarySaveButton_Click), async () =>
        {
            var texts = ViewModel?.Texts;
            var name = VsDraftNameTextBox.Text.Trim();
            var code = VsDraftCodeTextBox.Text;
            if (texts is null || string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(code))
            {
                return;
            }

            if (_activeCategory == TemplatesCategory.VsUserSnippets)
            {
                var priorId = _selectedVsSnippetId;
                _vsLibrary = VapourSynthUserLibraryStore.AddOrUpdateSnippet(
                    VsUserLibraryPath,
                    name,
                    code,
                    VsDraftOutputVarTextBox.Text,
                    VsDraftImportLineTextBox.Text,
                    existingId: priorId);
                var saved = (!string.IsNullOrWhiteSpace(priorId)
                        ? _vsLibrary.Snippets.FirstOrDefault(s => string.Equals(s.Id, priorId, StringComparison.Ordinal))
                        : null)
                    ?? _vsLibrary.Snippets.FirstOrDefault(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase));
                _selectedVsSnippetId = saved?.Id;
                if (!string.IsNullOrWhiteSpace(VsLibrarySearchBox.Text) && saved is not null)
                {
                    var query = VsLibrarySearchBox.Text.Trim();
                    if (!saved.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
                        && !(saved.OutputVariable?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false)
                        && !saved.Code.Contains(query, StringComparison.OrdinalIgnoreCase))
                    {
                        VsLibrarySearchBox.Text = string.Empty;
                    }
                }
                SetVsLibraryStatus(texts.VapourSynthSnippetSavedStatus(name));
            }
            else
            {
                var priorId = _selectedVsScriptTemplateId;
                _vsLibrary = VapourSynthUserLibraryStore.AddOrUpdateScriptTemplate(
                    VsUserLibraryPath,
                    name,
                    code,
                    existingId: priorId);
                var saved = (!string.IsNullOrWhiteSpace(priorId)
                        ? _vsLibrary.ScriptTemplates.FirstOrDefault(t => string.Equals(t.Id, priorId, StringComparison.Ordinal))
                        : null)
                    ?? _vsLibrary.ScriptTemplates.FirstOrDefault(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase));
                _selectedVsScriptTemplateId = saved?.Id;
                if (!string.IsNullOrWhiteSpace(VsLibrarySearchBox.Text) && saved is not null)
                {
                    var query = VsLibrarySearchBox.Text.Trim();
                    if (!saved.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
                        && !saved.Content.Contains(query, StringComparison.OrdinalIgnoreCase))
                    {
                        VsLibrarySearchBox.Text = string.Empty;
                    }
                }
                SetVsLibraryStatus(texts.VapourSynthTemplateSavedStatus(name));
            }

            RenderVsLibraryView();
            if (Host is not null)
            {
                await Host.NotifyVapourSynthUserLibraryChangedAsync();
            }
        });
    }

    private async void VsLibraryApplyToEditorButton_Click(object sender, RoutedEventArgs e)
    {
        await RunGuardedAsync(nameof(VsLibraryApplyToEditorButton_Click), async () =>
        {
            if (Host is null || string.IsNullOrWhiteSpace(VsDraftCodeTextBox.Text))
            {
                return;
            }

            var name = string.IsNullOrWhiteSpace(VsDraftNameTextBox.Text) ? "untitled" : VsDraftNameTextBox.Text.Trim();
            var normalizedCode = VapourSynthUserLibraryStore.NormalizeLineEndings(VsDraftCodeTextBox.Text);
            if (_activeCategory == TemplatesCategory.VsUserSnippets)
            {
                var snippet = new VapourSynthUserSnippet(
                    _selectedVsSnippetId ?? Guid.NewGuid().ToString("N"),
                    name,
                    normalizedCode,
                    string.IsNullOrWhiteSpace(VsDraftOutputVarTextBox.Text) ? null : VsDraftOutputVarTextBox.Text.Trim(),
                    string.IsNullOrWhiteSpace(VsDraftImportLineTextBox.Text) ? null : VsDraftImportLineTextBox.Text.Trim());
                await Host.InsertVapourSynthUserSnippetAsync(snippet);
            }
            else
            {
                var template = new VapourSynthUserScriptTemplate(
                    _selectedVsScriptTemplateId ?? Guid.NewGuid().ToString("N"),
                    name,
                    normalizedCode);
                await Host.OpenVapourSynthScriptTemplateAsync(template);
            }
        });
    }

    private async void VsLibraryImportVpyButton_Click(object sender, RoutedEventArgs e)
    {
        await RunGuardedAsync(nameof(VsLibraryImportVpyButton_Click), async () =>
        {
            var texts = ViewModel?.Texts;
            if (texts is null)
            {
                return;
            }

            var filePath = WindowInteractionHelper.PickOpenFilePath(
                WindowInteractionHelper.GetMainWindowHandle(),
                texts.TemplatesVsImportVpyButton,
                EnsureTemplateFilesRootPath(),
                new NativeFileDialogHelper.FileDialogFilter(texts.VapourSynthFileTypeDescription, "*.vpy;*.py"));
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            {
                return;
            }

            var content = await File.ReadAllTextAsync(filePath);
            if (string.IsNullOrWhiteSpace(content))
            {
                return;
            }

            var name = Path.GetFileNameWithoutExtension(filePath);
            _vsLibrary = VapourSynthUserLibraryStore.AddOrUpdateScriptTemplate(VsUserLibraryPath, name, content);
            _selectedVsScriptTemplateId = _vsLibrary.ScriptTemplates
                .FirstOrDefault(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase))?.Id;
            SetVsLibraryStatus(texts.TemplatesVsScriptImportedStatus(name));
            RenderVsLibraryView();
            if (Host is not null)
            {
                await Host.NotifyVapourSynthUserLibraryChangedAsync();
            }
        });
    }

    private async void VsLibraryExportVpyButton_Click(object sender, RoutedEventArgs e)
    {
        await RunGuardedAsync(nameof(VsLibraryExportVpyButton_Click), async () =>
        {
            var texts = ViewModel?.Texts;
            var content = VsDraftCodeTextBox.Text;
            if (texts is null || string.IsNullOrWhiteSpace(content))
            {
                return;
            }

            var suggestedName = SanitizeFileName(string.IsNullOrWhiteSpace(VsDraftNameTextBox.Text) ? "script-template" : VsDraftNameTextBox.Text.Trim());
            var result = WindowInteractionHelper.PickSaveFilePath(
                WindowInteractionHelper.GetMainWindowHandle(),
                texts.TemplatesVsExportVpyButton,
                EnsureTemplateFilesRootPath(),
                suggestedName,
                ".vpy",
                false,
                new NativeFileDialogHelper.FileDialogFilter(texts.VapourSynthFileTypeDescription, "*.vpy"));
            if (result is null || string.IsNullOrWhiteSpace(result.Value.Path))
            {
                return;
            }

            var outputPath = Path.ChangeExtension(result.Value.Path, ".vpy");
            await File.WriteAllTextAsync(outputPath, VapourSynthUserLibraryStore.NormalizeLineEndings(content));
            SetVsLibraryStatus(texts.TemplatesVsScriptExportedStatus(outputPath));
        });
    }

    private async Task ToggleVsSnippetPinAsync(string id)
    {
        _vsLibrary = VapourSynthUserLibraryStore.ToggleSnippetPin(VsUserLibraryPath, id);
        RenderVsLibraryView();
        if (Host is not null)
        {
            await Host.NotifyVapourSynthUserLibraryChangedAsync();
        }
    }

    private async Task ToggleVsScriptTemplatePinAsync(string id)
    {
        _vsLibrary = VapourSynthUserLibraryStore.ToggleScriptTemplatePin(VsUserLibraryPath, id);
        RenderVsLibraryView();
        if (Host is not null)
        {
            await Host.NotifyVapourSynthUserLibraryChangedAsync();
        }
    }

    private async Task DeleteVsSnippetAsync(VapourSynthUserSnippet snippet)
    {
        var texts = ViewModel?.Texts;
        if (texts is null)
        {
            return;
        }

        _vsLibrary = VapourSynthUserLibraryStore.RemoveSnippet(VsUserLibraryPath, snippet.Id);
        if (string.Equals(_selectedVsSnippetId, snippet.Id, StringComparison.Ordinal))
        {
            _selectedVsSnippetId = _vsLibrary.Snippets.FirstOrDefault()?.Id;
        }

        SetVsLibraryStatus(texts.TemplatesVsItemDeletedStatus(snippet.Name));
        RenderVsLibraryView();
        if (Host is not null)
        {
            await Host.NotifyVapourSynthUserLibraryChangedAsync();
        }
    }

    private async Task DeleteVsScriptTemplateAsync(VapourSynthUserScriptTemplate template)
    {
        var texts = ViewModel?.Texts;
        if (texts is null)
        {
            return;
        }

        _vsLibrary = VapourSynthUserLibraryStore.RemoveScriptTemplate(VsUserLibraryPath, template.Id);
        if (string.Equals(_selectedVsScriptTemplateId, template.Id, StringComparison.Ordinal))
        {
            _selectedVsScriptTemplateId = _vsLibrary.ScriptTemplates.FirstOrDefault()?.Id;
        }

        SetVsLibraryStatus(texts.TemplatesVsItemDeletedStatus(template.Name));
        RenderVsLibraryView();
        if (Host is not null)
        {
            await Host.NotifyVapourSynthUserLibraryChangedAsync();
        }
    }

    private static string CollapseToSingleLine(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        return string.Join(" ", VapourSynthUserLibraryStore.NormalizeLineEndings(text)
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
    }
}
