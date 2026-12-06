using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using FlowEncode.Application;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace FlowEncode;

public sealed partial class VapourSynthPreviewWindow
{
    private PreviewComparisonNamingOptions _comparisonNaming = new();
    private int _basketSampleCount = 8;

    private async void BasketSampleFramesButton_Click(object sender, RoutedEventArgs e)
    {
        await RunWindowEventHandlerAsync(nameof(BasketSampleFramesButton_Click), async () =>
        {
            if (_selectedOutputInfo is not { TotalFrames: > 0 } output || _isLoadingSession || _basketTargetKey is null)
            {
                return;
            }

            var targetKey = _basketTargetKey;
            var texts = ViewModel.Texts;
            var countBox = new NumberBox
            {
                Header = texts.VapourSynthPreviewBasketSampleCount,
                Minimum = 1,
                Maximum = output.TotalFrames,
                Value = Math.Min(_basketSampleCount, output.TotalFrames),
                SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Inline
            };
            var dialog = new ContentDialog
            {
                Title = texts.VapourSynthPreviewBasketSampleTitle,
                XamlRoot = RootLayout.XamlRoot,
                RequestedTheme = RootLayout.ActualTheme,
                PrimaryButtonText = texts.VapourSynthPreviewBasketSampleConfirm,
                CloseButtonText = texts.CancelButton,
                DefaultButton = ContentDialogButton.Primary,
                Content = new StackPanel
                {
                    Spacing = 8,
                    Children =
                    {
                        countBox,
                        CreateBasketHelpText(texts.VapourSynthPreviewBasketSampleCountHint(output.TotalFrames))
                    }
                }
            };
            countBox.ValueChanged += (_, _) => dialog.IsPrimaryButtonEnabled = double.IsInteger(countBox.Value);

            var result = await dialog.ShowAsync();
            if (result != ContentDialogResult.Primary || !double.IsInteger(countBox.Value) || _isLoadingSession
                || _basketTargetKey != targetKey || _selectedOutputInfo != output)
            {
                return;
            }

            _basketSampleCount = (int)countBox.Value;
            var samples = PreviewComparisonExportCoordinator.BuildUniformSampleFrames(output.TotalFrames, _basketSampleCount);
            var bookmarks = ViewModel.BookmarkedFrames;
            var insertIndex = 0;
            var addedCount = 0;
            foreach (var frame in samples)
            {
                while (insertIndex < bookmarks.Count && bookmarks[insertIndex].FrameNumber < frame)
                {
                    insertIndex++;
                }

                if (insertIndex < bookmarks.Count && bookmarks[insertIndex].FrameNumber == frame)
                {
                    continue;
                }

                bookmarks.Insert(insertIndex++, CreateBasketFrameItem(frame, output));
                addedCount++;
            }

            SaveBasket();
            SetStatusText(texts.VapourSynthPreviewBasketSampleStatus(samples.Count, addedCount));
        });
    }

    private async void BasketNamingRuleButton_Click(object sender, RoutedEventArgs e)
    {
        await RunWindowEventHandlerAsync(nameof(BasketNamingRuleButton_Click), async () =>
        {
            if (!ViewModel.CanExportBasket || _selectedOutputInfo is null || _isLoadingSession)
            {
                return;
            }

            var texts = ViewModel.Texts;
            var templateBox = new TextBox
            {
                Header = texts.VapourSynthPreviewBasketNamingTemplate,
                PlaceholderText = PreviewComparisonFileNameRule.DefaultTemplate,
                Text = _comparisonNaming.Template
            };
            var patternBox = new TextBox
            {
                Header = texts.VapourSynthPreviewBasketNamingPattern,
                PlaceholderText = @"(?<params>crf\d+)",
                Text = _comparisonNaming.Pattern
            };
            var parametersBox = new TextBox
            {
                Header = texts.VapourSynthPreviewBasketNamingParameters,
                PlaceholderText = "x265-crf18-slow",
                Text = _comparisonNaming.Parameters
            };
            var previewBox = new TextBox
            {
                Header = texts.VapourSynthPreviewBasketNamingPreview,
                IsReadOnly = true,
                TextWrapping = TextWrapping.Wrap,
                AcceptsReturn = true,
                MaxHeight = 130
            };
            var dialog = new ContentDialog
            {
                Title = texts.VapourSynthPreviewBasketNamingRuleTitle,
                XamlRoot = RootLayout.XamlRoot,
                RequestedTheme = RootLayout.ActualTheme,
                PrimaryButtonText = texts.SaveButton,
                CloseButtonText = texts.CancelButton,
                DefaultButton = ContentDialogButton.Primary,
                Content = new ScrollViewer
                {
                    MaxHeight = 550,
                    Content = new StackPanel
                    {
                        Spacing = 8,
                        Children =
                        {
                            templateBox,
                            CreateBasketHelpText(texts.VapourSynthPreviewBasketNamingTemplateHint),
                            CreateBasketHelpText(texts.VapourSynthPreviewBasketNamingEncodingFields),
                            patternBox,
                            CreateBasketHelpText(texts.VapourSynthPreviewBasketNamingPatternHint),
                            parametersBox,
                            CreateBasketHelpText(texts.VapourSynthPreviewBasketNamingParametersHint),
                            previewBox
                        }
                    }
                }
            };

            PreviewComparisonNamingOptions ReadOptions() => new(templateBox.Text, patternBox.Text, parametersBox.Text);

            void RefreshPreview()
            {
                dialog.IsPrimaryButtonEnabled = false;
                try
                {
                    var (items, _) = BuildComparisonExportPlan("", useRelativePathsForHtml: false, ReadOptions(), previewOnly: true);
                    previewBox.Text = string.Join(Environment.NewLine, items.Select(item => Path.GetFileName(item.FilePath)));
                    dialog.IsPrimaryButtonEnabled = true;
                }
                catch (RegexParseException ex)
                {
                    previewBox.Text = texts.VapourSynthPreviewBasketNamingInvalidRegex(ex.Offset);
                }
                catch (RegexMatchTimeoutException)
                {
                    previewBox.Text = texts.VapourSynthPreviewBasketNamingRegexTimeout;
                }
                catch (FormatException ex)
                {
                    previewBox.Text = string.IsNullOrEmpty(ex.Message)
                        ? texts.VapourSynthPreviewBasketNamingEmptyResult
                        : texts.VapourSynthPreviewBasketNamingInvalidTemplate(ex.Message);
                }
            }

            templateBox.TextChanged += (_, _) => RefreshPreview();
            patternBox.TextChanged += (_, _) => RefreshPreview();
            parametersBox.TextChanged += (_, _) => RefreshPreview();
            RefreshPreview();

            if (await dialog.ShowAsync() == ContentDialogResult.Primary)
            {
                _comparisonNaming = ReadOptions();
            }
        });
    }

    private static TextBlock CreateBasketHelpText(string text) => new()
    {
        Text = text,
        TextWrapping = TextWrapping.Wrap,
        FontSize = 12
    };

    private PreviewComparisonFileNameRule CreateComparisonFileNameRule(
        PreviewComparisonNamingOptions options, IReadOnlyList<PreviewExportOutputSpec> specs,
        IReadOnlyList<string> roleLabels, string? baseDocumentName)
    {
        var media = _currentRequest?.ComparisonMedia;
        var encodedName = media?.EncodedPath;
        if (string.IsNullOrEmpty(encodedName))
        {
            encodedName = specs.Where((_, index) => roleLabels[index] == "Encode")
                .Select(spec => PreviewComparisonExportCoordinator.StripCompareRolePrefix(spec.DisplayName))
                .FirstOrDefault();
        }

        return new PreviewComparisonFileNameRule(
            options, media?.SourcePath ?? baseDocumentName, encodedName, media?.EncodingProfile, baseDocumentName);
    }
}
