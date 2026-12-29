using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using FlowEncode.Domain;
using FlowEncode.ViewModels;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace FlowEncode.Controls.Shared;

internal enum PreflightConfirmChoice
{
    Cancel,
    FixAndProceed,
    IgnoreAndProceed
}

internal static class NamingAndPreflightDialogs
{
    private static readonly char[] Separators = ['.', ' ', '_', '-'];

    public static Flyout BuildQuickNamingFlyout(
        AppText texts,
        string currentDisplayTemplate,
        Action<string> applyTemplate,
        Func<Task> openFullEditorAsync)
    {
        var flyout = new Flyout();
        var panel = new StackPanel
        {
            Spacing = UiTokens.SpacingS,
            MinWidth = 280,
            MaxWidth = 360
        };

        var headerGrid = new Grid { ColumnSpacing = UiTokens.SpacingS };
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        headerGrid.Children.Add(new TextBlock
        {
            Text = texts.OutputNamingQuickMenuTitle,
            FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center
        });

        var editLink = new HyperlinkButton
        {
            Content = texts.OutputNamingEditRuleLink,
            Padding = new Thickness(4, 2, 4, 2),
            VerticalAlignment = VerticalAlignment.Center
        };
        editLink.Click += async (_, _) =>
        {
            flyout.Hide();
            try
            {
                await openFullEditorAsync();
            }
            catch
            {
            }
        };
        Grid.SetColumn(editLink, 1);
        headerGrid.Children.Add(editLink);
        panel.Children.Add(headerGrid);

        var monoFont = ResolveMonoFont();
        var currentText = new TextBlock
        {
            Text = currentDisplayTemplate,
            FontFamily = monoFont,
            FontSize = UiTokens.CaptionFontSize,
            Foreground = ResolveThemeBrush(ElementTheme.Default, "SubtleTextBrush"),
            TextWrapping = TextWrapping.Wrap
        };
        flyout.Opened += (_, _) => currentText.Foreground = ResolveThemeBrush(panel.ActualTheme, "SubtleTextBrush");
        panel.Children.Add(currentText);

        var standardButtonStyle = ResolveStyle("StandardButtonStyle");
        var compactBtn = new Button
        {
            Style = standardButtonStyle,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Left,
            Content = $"{texts.OutputNamingCompactPresetButton} · {OutputNamingTemplate.CompactPreset}"
        };
        compactBtn.Click += (_, _) =>
        {
            applyTemplate(OutputNamingTemplate.CompactPreset);
            flyout.Hide();
        };
        panel.Children.Add(compactBtn);

        var standardBtn = new Button
        {
            Style = standardButtonStyle,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Left,
            Content = $"{texts.OutputNamingStandardPresetButton} · {OutputNamingTemplate.StandardPreset}"
        };
        standardBtn.Click += (_, _) =>
        {
            applyTemplate(OutputNamingTemplate.StandardPreset);
            flyout.Hide();
        };
        panel.Children.Add(standardBtn);

        flyout.Content = panel;
        return flyout;
    }

    public static async Task<string?> ShowOutputNamingDialogAsync(
        XamlRoot xamlRoot,
        ElementTheme theme,
        AppText texts,
        string currentTemplate,
        string ownerName)
    {
        var monoFont = ResolveMonoFont();
        var inputBox = new TextBox
        {
            Text = string.IsNullOrWhiteSpace(currentTemplate) ? OutputNamingTemplate.CompactPreset : currentTemplate.Trim(),
            FontFamily = monoFont,
            PlaceholderText = OutputNamingTemplate.CompactPreset
        };

        var errorText = new TextBlock
        {
            FontSize = UiTokens.CaptionFontSize,
            TextWrapping = TextWrapping.Wrap,
            Visibility = Visibility.Collapsed,
            Foreground = ResolveThemeBrush(theme, "AppErrorBrush")
        };

        var previewStack = new StackPanel { Spacing = UiTokens.SpacingXS };
        var previewBorder = new Border
        {
            Padding = UiTokens.CalloutPadding,
            CornerRadius = UiTokens.ControlCornerRadius,
            BorderThickness = UiTokens.CardBorderThickness,
            Background = ResolveThemeBrush(theme, "CardAltBrush"),
            BorderBrush = ResolveThemeBrush(theme, "CardBorderBrush"),
            Child = previewStack
        };

        var standardButtonStyle = ResolveStyle("StandardButtonStyle");
        var presetRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = UiTokens.SpacingS };
        var compactPresetBtn = new Button { Content = texts.OutputNamingCompactPresetButton, Style = standardButtonStyle };
        var standardPresetBtn = new Button { Content = texts.OutputNamingStandardPresetButton, Style = standardButtonStyle };
        presetRow.Children.Add(compactPresetBtn);
        presetRow.Children.Add(standardPresetBtn);

        var chipPanel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = UiTokens.SpacingS };
        foreach (var key in OutputNamingTemplate.Placeholders)
        {
            var token = $"{{{key}}}";
            var chip = new Button
            {
                Style = standardButtonStyle,
                Content = token,
                FontFamily = monoFont,
                FontSize = UiTokens.CaptionFontSize,
                MinHeight = 26,
                Padding = new Thickness(8, 2, 8, 2)
            };
            ToolTipService.SetToolTip(chip, texts.OutputNamingPlaceholderTooltip(key));
            chip.Click += (_, _) =>
            {
                var text = inputBox.Text ?? string.Empty;
                var pos = Math.Clamp(inputBox.SelectionStart, 0, text.Length);
                var prefix = pos > 0 && !Separators.Contains(text[pos - 1]) ? "." : string.Empty;
                inputBox.Text = text.Insert(pos, prefix + token);
                inputBox.SelectionStart = pos + prefix.Length + token.Length;
                inputBox.Focus(FocusState.Programmatic);
            };
            chipPanel.Children.Add(chip);
        }

        var dialog = new ContentDialog
        {
            Title = texts.OutputNamingDialogTitle,
            PrimaryButtonText = texts.SaveButton,
            CloseButtonText = texts.CancelButton,
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = xamlRoot,
            RequestedTheme = theme
        };

        void RefreshPreview()
        {
            var candidate = inputBox.Text?.Trim() ?? string.Empty;
            var validation = OutputNamingTemplate.Validate(candidate);
            previewStack.Children.Clear();

            if (!validation.IsValid)
            {
                errorText.Text = texts.DescribeOutputNamingError(validation);
                errorText.Visibility = Visibility.Visible;
                dialog.IsPrimaryButtonEnabled = false;
                return;
            }

            errorText.Visibility = Visibility.Collapsed;
            dialog.IsPrimaryButtonEnabled = true;

            var samples = new (string Label, OutputNamingValues Values)[]
            {
                ("HDR10 · CRF", new OutputNamingValues("Dune.Part.Two", "2160p", "HDR10", "10bit", "x265", "crf17.5")),
                ("SDR · CRF", new OutputNamingValues("Frieren_EP01", "1080p", string.Empty, "10bit", "x265", "crf18")),
                (texts.OutputNamingSampleAutoEncodeLabel, new OutputNamingValues("Frieren_EP01", "1080p", string.Empty, "10bit", "av1", "ssimu2-82"))
            };

            foreach (var (label, values) in samples)
            {
                if (!OutputNamingTemplate.TryRenderFileName(candidate, values, "mkv", out var rendered, out _))
                {
                    continue;
                }

                var row = new Grid { ColumnSpacing = UiTokens.SpacingM };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                var labelBlock = new TextBlock
                {
                    Text = label,
                    FontSize = UiTokens.CaptionFontSize,
                    Foreground = ResolveThemeBrush(theme, "SubtleTextBrush"),
                    VerticalAlignment = VerticalAlignment.Center
                };
                var valueBlock = new TextBlock
                {
                    Text = rendered,
                    FontFamily = monoFont,
                    FontSize = UiTokens.CaptionFontSize,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    VerticalAlignment = VerticalAlignment.Center
                };
                ToolTipService.SetToolTip(valueBlock, rendered);
                Grid.SetColumn(valueBlock, 1);
                row.Children.Add(labelBlock);
                row.Children.Add(valueBlock);
                previewStack.Children.Add(row);
            }
        }

        compactPresetBtn.Click += (_, _) => inputBox.Text = OutputNamingTemplate.CompactPreset;
        standardPresetBtn.Click += (_, _) => inputBox.Text = OutputNamingTemplate.StandardPreset;
        inputBox.TextChanged += (_, _) => RefreshPreview();

        var subtleBrush = ResolveThemeBrush(theme, "SubtleTextBrush");
        var rootPanel = new StackPanel { Spacing = UiTokens.SpacingM, MinWidth = 440 };
        rootPanel.Children.Add(presetRow);
        rootPanel.Children.Add(inputBox);
        rootPanel.Children.Add(errorText);
        rootPanel.Children.Add(new TextBlock { Text = texts.OutputNamingInsertHint, FontSize = UiTokens.CaptionFontSize, Foreground = subtleBrush });
        rootPanel.Children.Add(new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = chipPanel
        });
        rootPanel.Children.Add(new TextBlock
        {
            Text = texts.OutputNamingHdrNote,
            FontSize = UiTokens.CaptionFontSize,
            Foreground = subtleBrush,
            TextWrapping = TextWrapping.Wrap
        });
        rootPanel.Children.Add(new TextBlock { Text = texts.OutputNamingPreviewHeader, FontSize = UiTokens.CaptionFontSize, FontWeight = FontWeights.SemiBold });
        rootPanel.Children.Add(previewBorder);

        dialog.Content = rootPanel;
        RefreshPreview();

        var result = await WindowInteractionHelper.ShowContentDialogAsync(dialog, ownerName);
        if (result != ContentDialogResult.Primary)
        {
            return null;
        }

        var finalTemplate = inputBox.Text?.Trim() ?? string.Empty;
        return finalTemplate;
    }

    public static async Task<EncodePreflightOptions?> ShowPreflightRulesDialogAsync(
        XamlRoot xamlRoot,
        ElementTheme theme,
        AppText texts,
        EncodePreflightOptions current,
        string ownerName)
    {
        var vsToggle = CreateRuleToggle(current.CheckVapourSynthDebug, texts);
        var colorToggle = CreateRuleToggle(current.CheckColorAndHdr, texts);
        var argsToggle = CreateRuleToggle(current.CheckArgumentConflicts, texts);

        var subtleBrush = ResolveThemeBrush(theme, "SubtleTextBrush");
        var content = new StackPanel { Spacing = UiTokens.SpacingM, MinWidth = 380 };
        content.Children.Add(new TextBlock
        {
            Text = texts.EncodePreflightRulesDialogHint,
            FontSize = UiTokens.CaptionFontSize,
            Foreground = subtleBrush,
            TextWrapping = TextWrapping.Wrap
        });
        content.Children.Add(BuildRuleRow(texts.PreflightRuleVsDebugTitle, texts.PreflightRuleVsDebugDetail, vsToggle, theme));
        content.Children.Add(BuildRuleRow(texts.PreflightRuleColorTitle, texts.PreflightRuleColorDetail, colorToggle, theme));
        content.Children.Add(BuildRuleRow(texts.PreflightRuleArgsTitle, texts.PreflightRuleArgsDetail, argsToggle, theme));

        var dialog = new ContentDialog
        {
            Title = texts.EncodePreflightRulesDialogTitle,
            Content = content,
            PrimaryButtonText = texts.SaveButton,
            CloseButtonText = texts.CancelButton,
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = xamlRoot,
            RequestedTheme = theme
        };

        var result = await WindowInteractionHelper.ShowContentDialogAsync(dialog, ownerName);
        if (result != ContentDialogResult.Primary)
        {
            return null;
        }

        return current with
        {
            CheckVapourSynthDebug = vsToggle.IsOn,
            CheckColorAndHdr = colorToggle.IsOn,
            CheckArgumentConflicts = argsToggle.IsOn
        };
    }

    public static async Task<PreflightConfirmChoice> ShowPreflightConfirmationDialogAsync(
        XamlRoot xamlRoot,
        ElementTheme theme,
        AppText texts,
        EncodePreflightReport report,
        string ownerName)
    {
        var subtleBrush = ResolveThemeBrush(theme, "SubtleTextBrush");
        var listPanel = new StackPanel { Spacing = UiTokens.SpacingS };
        foreach (var issue in report.Issues)
        {
            var bgKey = issue.Severity == EncodePreflightSeverity.HighRisk ? "AppErrorSoftBrush" : "AppWarningSoftBrush";
            var bdrKey = issue.Severity == EncodePreflightSeverity.HighRisk ? "AppErrorBorderBrush" : "AppWarningBorderBrush";
            var itemBorder = new Border
            {
                Padding = UiTokens.CalloutPadding,
                CornerRadius = UiTokens.ControlCornerRadius,
                BorderThickness = UiTokens.CardBorderThickness,
                Background = ResolveThemeBrush(theme, bgKey),
                BorderBrush = ResolveThemeBrush(theme, bdrKey)
            };

            var itemStack = new StackPanel { Spacing = 2 };
            itemStack.Children.Add(new TextBlock
            {
                Text = issue.Title,
                FontWeight = FontWeights.SemiBold,
                FontSize = 13,
                TextWrapping = TextWrapping.Wrap
            });
            itemStack.Children.Add(new TextBlock
            {
                Text = issue.Detail,
                FontSize = UiTokens.CaptionFontSize,
                Foreground = subtleBrush,
                TextWrapping = TextWrapping.Wrap
            });
            itemBorder.Child = itemStack;
            listPanel.Children.Add(itemBorder);
        }

        var content = new StackPanel { Spacing = UiTokens.SpacingM, MinWidth = 380 };
        content.Children.Add(new TextBlock
        {
            Text = texts.PreflightConfirmMessage,
            FontSize = UiTokens.CaptionFontSize,
            Foreground = subtleBrush,
            TextWrapping = TextWrapping.Wrap
        });
        content.Children.Add(new ScrollViewer
        {
            MaxHeight = 260,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = listPanel
        });

        var hasAutoFix = report.HasAutoFixableIssues;
        var dialog = new ContentDialog
        {
            Title = texts.PreflightConfirmTitle,
            Content = content,
            PrimaryButtonText = hasAutoFix ? texts.PreflightFixAndProceedButton : texts.PreflightIgnoreAndProceedButton,
            SecondaryButtonText = hasAutoFix ? texts.PreflightIgnoreAndProceedButton : string.Empty,
            CloseButtonText = texts.CancelButton,
            DefaultButton = hasAutoFix ? ContentDialogButton.Primary : ContentDialogButton.Close,
            XamlRoot = xamlRoot,
            RequestedTheme = theme
        };

        var result = await WindowInteractionHelper.ShowContentDialogAsync(dialog, ownerName);
        if (hasAutoFix)
        {
            return result switch
            {
                ContentDialogResult.Primary => PreflightConfirmChoice.FixAndProceed,
                ContentDialogResult.Secondary => PreflightConfirmChoice.IgnoreAndProceed,
                _ => PreflightConfirmChoice.Cancel
            };
        }

        return result == ContentDialogResult.Primary
            ? PreflightConfirmChoice.IgnoreAndProceed
            : PreflightConfirmChoice.Cancel;
    }

    private static ToggleSwitch CreateRuleToggle(bool isOn, AppText texts) => new()
    {
        IsOn = isOn,
        MinWidth = 0,
        OnContent = texts.ToggleOnLabel,
        OffContent = texts.ToggleOffLabel,
        VerticalAlignment = VerticalAlignment.Center
    };

    private static Border BuildRuleRow(string title, string detail, ToggleSwitch toggle, ElementTheme theme)
    {
        var grid = new Grid { ColumnSpacing = UiTokens.SpacingM };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var textStack = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        textStack.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, FontSize = 13, TextWrapping = TextWrapping.Wrap });
        textStack.Children.Add(new TextBlock { Text = detail, FontSize = UiTokens.CaptionFontSize, Foreground = ResolveThemeBrush(theme, "SubtleTextBrush"), TextWrapping = TextWrapping.Wrap });
        grid.Children.Add(textStack);
        Grid.SetColumn(toggle, 1);
        grid.Children.Add(toggle);

        return new Border
        {
            Padding = UiTokens.CalloutPadding,
            CornerRadius = UiTokens.ControlCornerRadius,
            BorderThickness = UiTokens.CardBorderThickness,
            Background = ResolveThemeBrush(theme, "CardAltBrush"),
            BorderBrush = ResolveThemeBrush(theme, "CardBorderBrush"),
            Child = grid
        };
    }

    private static Brush? ResolveThemeBrush(ElementTheme theme, string key)
    {
        var resources = Microsoft.UI.Xaml.Application.Current?.Resources;
        if (resources is null) return null;
        var themeKey = UiMotionPolicy.IsHighContrastEnabled()
            ? "HighContrast"
            : theme switch
            {
                ElementTheme.Dark => "Dark",
                ElementTheme.Light => "Light",
                _ => Microsoft.UI.Xaml.Application.Current?.RequestedTheme == ApplicationTheme.Dark ? "Dark" : "Light"
            };

        foreach (var merged in resources.MergedDictionaries)
        {
            if (merged.ThemeDictionaries.TryGetValue(themeKey, out var dictObj)
                && dictObj is ResourceDictionary themeDict
                && themeDict.TryGetValue(key, out var themedBrushObj)
                && themedBrushObj is Brush themedBrush)
            {
                return themedBrush;
            }
        }

        return resources.TryGetValue(key, out var fallbackObj) && fallbackObj is Brush fallbackBrush
            ? fallbackBrush
            : null;
    }

    private static Style? ResolveStyle(string key) =>
        Microsoft.UI.Xaml.Application.Current?.Resources.TryGetValue(key, out var obj) == true && obj is Style style
            ? style
            : null;

    private static FontFamily ResolveMonoFont()
    {
        if (Microsoft.UI.Xaml.Application.Current?.Resources.TryGetValue("AppMonoFont", out var obj) == true
            && obj is FontFamily fontFamily)
        {
            return fontFamily;
        }

        return new FontFamily("Cascadia Code");
    }
}
