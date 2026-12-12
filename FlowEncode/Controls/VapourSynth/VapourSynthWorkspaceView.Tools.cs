using System;
using System.Collections.Generic;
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
using Windows.ApplicationModel.DataTransfer;

namespace FlowEncode.Controls.VapourSynth;

public sealed partial class VapourSynthWorkspaceView
{
    private VapourSynthUserLibraryDocument? _userLibrary;
    private (string Content, bool Chinese, ElementTheme Theme)? _lastPipelineInput;
    private string _lastPipelineStripSignature = string.Empty;

    private bool IsAutoReloadPreviewOnSaveEnabled()
    {
        try
        {
            return _settingsService.Load().VapourSynthAutoReloadPreviewOnSave;
        }
        catch
        {
            return true;
        }
    }

    private void SetAutoReloadPreviewOnSave(bool enabled)
    {
        try
        {
            var current = _settingsService.Load();
            if (current.VapourSynthAutoReloadPreviewOnSave != enabled)
            {
                _settingsService.Save(current with { VapourSynthAutoReloadPreviewOnSave = enabled });
            }
        }
        catch
        {
            // Keep UI responsive if settings persistence fails transiently.
        }
    }

    private async Task TryAutoReloadPreviewAfterSaveAsync(VapourSynthWorkspaceTabViewModel tab)
    {
        if (_isDisposed
            || !IsAutoReloadPreviewOnSaveEnabled()
            || _previewWindow is null
            || !ReferenceEquals(_previewLogTab, tab))
        {
            return;
        }

        if (await _previewWindow.ReloadFromEditorAsync() && ViewModel.Tabs.Contains(tab))
        {
            ViewModel.SetWorkspaceStatus(tab, static texts => texts.VapourSynthPreviewAutoReloadedStatus);
        }
    }

    private void RefreshPipelineStrip(bool force = false)
    {
        if (_isDisposed || PipelineStripBorder is null || PipelineNodesPanel is null)
        {
            return;
        }

        var content = ViewModel.ActiveTab?.CurrentContent ?? string.Empty;
        var input = (content, ViewModel.Texts.IsChinese, ActualTheme);
        if (!force && _lastPipelineInput == input)
        {
            return;
        }
        var nodes = VapourSynthSmartScriptEditor.ExtractPipelineNodes(content);
        _lastPipelineInput = input;
        if (nodes.Count == 0)
        {
            if (_lastPipelineStripSignature.Length > 0 || PipelineStripBorder.Visibility != Visibility.Collapsed)
            {
                _lastPipelineStripSignature = string.Empty;
                PipelineNodesPanel.Children.Clear();
                PipelineStripBorder.Visibility = Visibility.Collapsed;
            }
            return;
        }

        var texts = ViewModel.Texts;
        var themeTag = ActualTheme == ElementTheme.Dark ? "dark" : "light";
        var signature = $"{(texts.IsChinese ? "zh" : "en")}|{themeTag}|" + string.Join("|", nodes.Select(static n =>
            $"{n.VariableName}@{n.LineNumber}:{(n.IsOutputTarget ? '1' : '0')}:{n.Summary}"));
        if (!force && string.Equals(signature, _lastPipelineStripSignature, StringComparison.Ordinal))
        {
            PipelineStripBorder.Visibility = Visibility.Visible;
            return;
        }

        _lastPipelineStripSignature = signature;
        PipelineNodesPanel.Children.Clear();

        var subtleBrush = UiTokens.GetThemeBrush(this, "SubtleTextBrush");
        var accentBrush = UiTokens.GetThemeBrush(this, "AccentTextFillColorPrimaryBrush");

        for (var i = 0; i < nodes.Count; i++)
        {
            if (i > 0)
            {
                PipelineNodesPanel.Children.Add(new TextBlock
                {
                    Text = "›",
                    VerticalAlignment = VerticalAlignment.Center,
                    FontSize = 12,
                    Margin = new Thickness(1, 0, 1, 0),
                    Foreground = subtleBrush
                });
            }

            var node = nodes[i];
            var pill = new Button
            {
                Content = new TextBlock
                {
                    Text = node.VariableName,
                    MaxWidth = 160,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    TextWrapping = TextWrapping.NoWrap,
                    MaxLines = 1
                },
                Padding = new Thickness(8, 2, 8, 2),
                MinHeight = 24,
                FontSize = 12,
                FontFamily = (FontFamily)Microsoft.UI.Xaml.Application.Current.Resources["AppMonoFont"],
                FontWeight = node.IsOutputTarget ? FontWeights.SemiBold : FontWeights.Normal
            };
            if (node.IsOutputTarget)
            {
                pill.Foreground = accentBrush;
            }

            ToolTipService.SetToolTip(pill, texts.VapourSynthPipelineNodeTooltip(node.VariableName, node.LineNumber, node.Summary));
            pill.Click += async (_, _) => await RunUiActionAsync(async () =>
            {
                if (TryGetActiveEditorContext(out var pane, out _))
                {
                    await pane.RevealLineAsync(node.LineNumber);
                    await pane.FocusEditorAsync();
                }
            });

            var menu = new MenuFlyout();
            var previewItem = new MenuFlyoutItem { Text = texts.VapourSynthPipelinePreviewNodeItem };
            previewItem.Click += async (_, _) => await RunUiActionAsync(async () =>
            {
                if (TryGetActiveEditorContext(out var pane, out var tab))
                {
                    await PreviewPipelineNodeAsync(pane, tab, node);
                }
            });
            menu.Items.Add(previewItem);

            var compareItem = new MenuFlyoutItem
            {
                Text = texts.VapourSynthPipelineCompareNodeItem,
                IsEnabled = i > 0
            };
            compareItem.Click += async (_, _) => await RunUiActionAsync(async () =>
            {
                if (TryGetActiveEditorContext(out var pane, out var tab))
                {
                    await ComparePipelineNodeAsync(pane, tab, node);
                }
            });
            menu.Items.Add(compareItem);

            var jumpItem = new MenuFlyoutItem { Text = texts.VapourSynthPipelineJumpToLineItem };
            jumpItem.Click += async (_, _) => await RunUiActionAsync(async () =>
            {
                if (TryGetActiveEditorContext(out var pane, out _))
                {
                    await pane.RevealLineAsync(node.LineNumber);
                    await pane.FocusEditorAsync();
                }
            });
            menu.Items.Add(jumpItem);

            var canCompareNode = i > 0;
            menu.Opening += (_, _) =>
            {
                previewItem.IsEnabled = ViewModel.CanRunScriptAction;
                compareItem.IsEnabled = canCompareNode && ViewModel.CanRunScriptAction;
            };
            pill.ContextFlyout = menu;
            PipelineNodesPanel.Children.Add(pill);
        }

        PipelineStripBorder.Visibility = Visibility.Visible;
    }

    private async void PreviewNodeAtCursorButton_Click(object sender, RoutedEventArgs e)
    {
        await RunUiActionAsync(PreviewPipelineNodeAtCursorAsync);
    }

    private async Task PreviewPipelineNodeAtCursorAsync()
    {
        if (!TryGetActiveEditorContext(out var pane, out var tab))
        {
            return;
        }

        await PreviewPipelineNodeAtCursorAsync(pane, tab);
    }

    private async Task PreviewPipelineNodeAtCursorAsync(
        VapourSynthEditorPaneView pane,
        VapourSynthWorkspaceTabViewModel tab)
    {
        if (!IsPaneBoundToTab(pane, tab))
        {
            return;
        }

        var snapshot = await pane.CaptureStateAsync();
        if (snapshot is not null)
        {
            ApplyEditorSnapshot(pane, snapshot);
        }

        var cursorLine = Math.Max(1, snapshot?.Line ?? 1);
        var node = VapourSynthSmartScriptEditor.FindPipelineNodeAtOrBeforeLine(tab.CurrentContent ?? string.Empty, cursorLine);
        if (node is null)
        {
            ViewModel.SetWorkspaceStatus(tab, static texts => texts.VapourSynthPipelineNoNodeStatus);
            return;
        }

        await PreviewPipelineNodeAsync(pane, tab, node);
    }

    private async Task PreviewPipelineNodeAsync(
        VapourSynthEditorPaneView pane,
        VapourSynthWorkspaceTabViewModel previewTab,
        SmartScriptPipelineNode node)
    {
        await RunScriptActionAsync(previewTab, preparingEncode: false, async () =>
        {
            await CaptureEditorStateAsync(pane);
            if (!ViewModel.Tabs.Contains(previewTab))
            {
                return;
            }

            _previewLogTab = previewTab;
            var baseRequest = CreatePreviewOpenRequest(previewTab, out var baseDisplayName);
            var targetVariable = node.VariableName;
            var targetLine = node.LineNumber;

            VapourSynthPreviewOpenRequest BuildNodeRequest(VapourSynthPreviewOpenRequest source)
            {
                var nodes = VapourSynthSmartScriptEditor.ExtractPipelineNodes(source.Content);
                var matched = nodes.FirstOrDefault(n =>
                        string.Equals(n.VariableName, targetVariable, StringComparison.Ordinal)
                        && n.LineNumber == targetLine)
                    ?? nodes
                        .Where(n => string.Equals(n.VariableName, targetVariable, StringComparison.Ordinal))
                        .OrderBy(n => Math.Abs(n.LineNumber - targetLine))
                        .FirstOrDefault()
                    ?? VapourSynthSmartScriptEditor.FindPipelineNodeAtOrBeforeLine(source.Content, targetLine);
                if (matched is null)
                {
                    return source;
                }

                var tempScript = VapourSynthSmartScriptEditor.BuildTemporaryNodePreviewScript(
                    source.Content,
                    matched.VariableName,
                    matched.LineNumber);
                return source with
                {
                    DisplayName = $"{source.DisplayName} [{matched.VariableName}]",
                    Content = tempScript
                };
            }

            var request = BuildNodeRequest(baseRequest);
            var previewWindow = GetOrCreatePreviewWindow();
            BindPreviewWindowCallbacks(previewWindow, previewTab, BuildNodeRequest);

            var mainWindowViewModel = App.GetService<MainWindow>().ViewModel;
            var opened = await previewWindow.OpenOrRefreshAsync(
                request,
                mainWindowViewModel.SettingsModule.CurrentLanguagePreference,
                mainWindowViewModel.SettingsModule.CurrentThemePreference);

            if (opened)
            {
                ViewModel.SetWorkspaceStatus(previewTab, texts => texts.VapourSynthPipelineNodePreviewOpenedStatus(node.VariableName, node.LineNumber));
                return;
            }

            LogExpander.IsExpanded = true;
            ViewModel.SetWorkspaceStatus(previewTab, static texts => texts.VapourSynthPreviewEvaluationFailedStatus);
            await FocusEditorIfStillBoundAsync(pane, previewTab);
        });
    }

    private async Task ComparePipelineNodeAsync(
        VapourSynthEditorPaneView pane,
        VapourSynthWorkspaceTabViewModel previewTab,
        SmartScriptPipelineNode node)
    {
        await RunScriptActionAsync(previewTab, preparingEncode: false, async () =>
        {
            await CaptureEditorStateAsync(pane);
            if (!ViewModel.Tabs.Contains(previewTab))
            {
                return;
            }

            var targetVariable = node.VariableName;
            var targetLine = node.LineNumber;
            var initialNodes = VapourSynthSmartScriptEditor.ExtractPipelineNodes(previewTab.CurrentContent ?? string.Empty);
            var targetOccurrenceIndex = initialNodes
                .Where(n => string.Equals(n.VariableName, targetVariable, StringComparison.Ordinal))
                .TakeWhile(n => n.LineNumber < targetLine)
                .Count();

            TemporaryNodeCompareScriptResult? ResolveCompareScript(string content)
            {
                var nodes = VapourSynthSmartScriptEditor.ExtractPipelineNodes(content);
                var sameVarNodes = nodes
                    .Where(n => string.Equals(n.VariableName, targetVariable, StringComparison.Ordinal))
                    .ToList();

                SmartScriptPipelineNode? matched = null;
                if (targetOccurrenceIndex >= 0 && targetOccurrenceIndex < sameVarNodes.Count)
                {
                    var byOccurrence = sameVarNodes[targetOccurrenceIndex];
                    if (nodes.Count <= 1 || !ReferenceEquals(byOccurrence, nodes[0]))
                    {
                        matched = byOccurrence;
                    }
                }

                matched ??= nodes
                        .Skip(1)
                        .FirstOrDefault(n =>
                            string.Equals(n.VariableName, targetVariable, StringComparison.Ordinal)
                            && n.LineNumber == targetLine)
                    ?? nodes
                        .Skip(1)
                        .Where(n => string.Equals(n.VariableName, targetVariable, StringComparison.Ordinal))
                        .OrderBy(n => Math.Abs(n.LineNumber - targetLine))
                        .FirstOrDefault()
                    ?? VapourSynthSmartScriptEditor.FindPipelineNodeAtOrBeforeLine(content, targetLine);

                return matched is null
                    ? null
                    : VapourSynthSmartScriptEditor.BuildTemporaryNodeCompareScript(
                        content,
                        matched.VariableName,
                        matched.LineNumber);
            }

            var initialCompare = ResolveCompareScript(previewTab.CurrentContent ?? string.Empty);
            if (initialCompare is null)
            {
                ViewModel.SetWorkspaceStatus(previewTab, static texts => texts.VapourSynthPipelineNoCompareTargetStatus);
                return;
            }

            _previewLogTab = previewTab;
            var baseRequest = CreatePreviewOpenRequest(previewTab, out _);

            VapourSynthPreviewOpenRequest BuildCompareRequest(VapourSynthPreviewOpenRequest source)
            {
                var resolved = ResolveCompareScript(source.Content);
                if (resolved is null)
                {
                    return source;
                }

                return source with
                {
                    DisplayName = $"{source.DisplayName} [{resolved.BeforeVariableName} vs {resolved.AfterVariableName}]",
                    Content = resolved.Script
                };
            }

            var request = BuildCompareRequest(baseRequest);
            var previewWindow = GetOrCreatePreviewWindow();
            BindPreviewWindowCallbacks(previewWindow, previewTab, BuildCompareRequest);

            var mainWindowViewModel = App.GetService<MainWindow>().ViewModel;
            var opened = await previewWindow.OpenOrRefreshAsync(
                request,
                mainWindowViewModel.SettingsModule.CurrentLanguagePreference,
                mainWindowViewModel.SettingsModule.CurrentThemePreference,
                initialCompareMode: GetAutoCompareMode(previewWindow));

            if (opened)
            {
                ViewModel.SetWorkspaceStatus(
                    previewTab,
                    texts => texts.VapourSynthPipelineNodeCompareOpenedStatus(
                        initialCompare.BeforeVariableName,
                        initialCompare.AfterVariableName,
                        node.LineNumber));
                return;
            }

            LogExpander.IsExpanded = true;
            ViewModel.SetWorkspaceStatus(previewTab, static texts => texts.VapourSynthPreviewEvaluationFailedStatus);
            await FocusEditorIfStillBoundAsync(pane, previewTab);
        });
    }

    private static PreviewCompareMode GetAutoCompareMode(VapourSynthPreviewWindow? previewWindow) =>
        previewWindow is { ViewModel.IsCompareModeActive: true }
            ? previewWindow.ViewModel.CompareMode
            : PreviewCompareMode.Wipe;

    private void BindPreviewWindowCallbacks(
        VapourSynthPreviewWindow previewWindow,
        VapourSynthWorkspaceTabViewModel previewTab,
        Func<VapourSynthPreviewOpenRequest, VapourSynthPreviewOpenRequest>? requestTransform = null)
    {
        previewWindow.SmartEditScriptAsync = async rewriter =>
        {
            if (_isDisposed || !ViewModel.Tabs.Contains(previewTab))
            {
                return null;
            }

            VapourSynthEditorPaneView? targetPane = IsPaneBoundToTab(LeftEditorPane, previewTab)
                ? LeftEditorPane
                : (IsPaneBoundToTab(RightEditorPane, previewTab) ? RightEditorPane : null);

            if (targetPane is not null)
            {
                await CaptureEditorStateAsync(targetPane);
            }

            if (_isDisposed || !ViewModel.Tabs.Contains(previewTab))
            {
                return null;
            }

            var currentText = previewTab.CurrentContent ?? string.Empty;
            var editResult = rewriter(currentText);
            if (string.Equals(editResult.UpdatedScript, currentText, StringComparison.Ordinal))
            {
                return editResult;
            }

            if (targetPane is not null && IsPaneBoundToTab(targetPane, previewTab))
            {
                var applied = await targetPane.ApplySmartDocumentEditAsync(editResult.UpdatedScript, editResult.TargetLineNumber);
                if (applied)
                {
                    await CaptureEditorStateAsync(targetPane);
                    ScheduleDiagnostics(targetPane);
                    RefreshPipelineStrip();
                    return editResult;
                }

                return null;
            }

            var updatedScript = editResult.UpdatedScript;
            var lineCount = Math.Max(1, updatedScript.Count(static ch => ch == '\n') + 1);
            previewTab.ApplyEditorBuffer(updatedScript, Math.Clamp(editResult.TargetLineNumber, 1, lineCount), 1, lineCount, updatedScript.Length);
            RefreshPipelineStrip();
            return editResult;
        };

        previewWindow.RefreshRequestAsync = async () =>
        {
            if (_isDisposed || !ViewModel.Tabs.Contains(previewTab))
            {
                return null;
            }

            VapourSynthEditorPaneView? targetPane = IsPaneBoundToTab(LeftEditorPane, previewTab)
                ? LeftEditorPane
                : (IsPaneBoundToTab(RightEditorPane, previewTab) ? RightEditorPane : null);
            if (targetPane is not null)
            {
                await CaptureEditorStateAsync(targetPane);
            }

            if (_isDisposed || !ViewModel.Tabs.Contains(previewTab))
            {
                return null;
            }

            var request = CreatePreviewOpenRequest(previewTab, out _);
            return requestTransform is not null ? requestTransform(request) : request;
        };

        previewWindow.InsertTextAtCursorAsync = async text =>
        {
            if (_isDisposed || !ViewModel.Tabs.Contains(previewTab))
            {
                return false;
            }

            VapourSynthEditorPaneView? targetPane = IsPaneBoundToTab(LeftEditorPane, previewTab)
                ? LeftEditorPane
                : (IsPaneBoundToTab(RightEditorPane, previewTab) ? RightEditorPane : null);
            if (targetPane is null || !IsPaneBoundToTab(targetPane, previewTab))
            {
                return false;
            }

            var inserted = await targetPane.InsertTextAsync(text, onNewLine: false);
            if (inserted)
            {
                await CaptureEditorStateAsync(targetPane);
            }

            return inserted;
        };
    }

    // -------------------------------------------------------------------------
    // Installed Plugins & Functions Browser
    // -------------------------------------------------------------------------

    private sealed record PluginBrowserEntry(
        string NamespaceName,
        string PluginDisplayName,
        string PluginIdentifier,
        VapourSynthPluginFunctionDescriptor Function)
    {
        public string QualifiedName => Function.QualifiedName;
        public string Signature => Function.SignatureLabel;
    }

    private async Task ShowPluginBrowserDialogAsync()
    {
        if (XamlRoot is null)
        {
            return;
        }

        if (_latestLanguageFeatures is not { IsRuntimeReady: true } && TryGetActiveEditorContext(out var pane, out _))
        {
            await LoadLanguageFeaturesAsync(pane);
        }

        var texts = ViewModel.Texts;
        var snapshot = _latestLanguageFeatures;
        if (snapshot is null || !snapshot.IsRuntimeReady || snapshot.Namespaces.Count == 0)
        {
            var emptyDialog = new ContentDialog
            {
                XamlRoot = XamlRoot,
                RequestedTheme = ActualTheme,
                Title = texts.VapourSynthPluginBrowserTitle,
                Content = new TextBlock
                {
                    Text = texts.VapourSynthPluginBrowserRuntimeLoading,
                    TextWrapping = TextWrapping.Wrap
                },
                CloseButtonText = texts.CloseButton
            };
            await emptyDialog.ShowAsync();
            return;
        }

        var allEntries = snapshot.Namespaces
            .OrderBy(static ns => ns.Name, StringComparer.OrdinalIgnoreCase)
            .SelectMany(static ns => ns.Functions
                .OrderBy(static f => f.Name, StringComparer.OrdinalIgnoreCase)
                .Select(f => new PluginBrowserEntry(ns.Name, ns.DisplayName, ns.Identifier, f)))
            .ToArray();

        var totalPlugins = snapshot.Namespaces.Count;
        var totalFunctions = allEntries.Length;

        var subtleBrush = UiTokens.GetThemeBrush(this, "SubtleTextBrush");
        var cardBorderBrush = UiTokens.GetThemeBrush(this, "CardBorderBrush");
        var cardAltBrush = UiTokens.GetThemeBrush(this, "CardAltBrush");
        var searchBox = new TextBox
        {
            PlaceholderText = texts.VapourSynthPluginBrowserSearchPlaceholder
        };
        var summaryText = new TextBlock
        {
            FontSize = 12,
            Foreground = subtleBrush
        };
        var listView = new ListView
        {
            Height = 250,
            SelectionMode = ListViewSelectionMode.Single
        };
        var detailTitle = new TextBlock
        {
            FontWeight = FontWeights.SemiBold,
            FontFamily = (FontFamily)Microsoft.UI.Xaml.Application.Current.Resources["AppMonoFont"],
            TextWrapping = TextWrapping.Wrap
        };
        var detailSubtitle = new TextBlock
        {
            FontSize = 12,
            Foreground = subtleBrush,
            TextWrapping = TextWrapping.Wrap
        };
        var detailBody = new TextBlock
        {
            FontSize = 12,
            FontFamily = (FontFamily)Microsoft.UI.Xaml.Application.Current.Resources["AppMonoFont"],
            TextWrapping = TextWrapping.Wrap,
            Text = texts.VapourSynthPluginBrowserNoSelection
        };

        var detailScroll = new ScrollViewer
        {
            MaxHeight = 150,
            Content = new StackPanel
            {
                Spacing = 4,
                Children = { detailTitle, detailSubtitle, detailBody }
            }
        };

        var filtered = new List<PluginBrowserEntry>();
        PluginBrowserEntry? selectedEntry = null;

        ContentDialog? dialog = null;

        void UpdateDetail(PluginBrowserEntry? entry)
        {
            selectedEntry = entry;
            if (dialog is not null)
            {
                dialog.IsPrimaryButtonEnabled = entry is not null;
                dialog.IsSecondaryButtonEnabled = entry is not null;
            }

            if (entry is null)
            {
                detailTitle.Text = string.Empty;
                detailSubtitle.Text = string.Empty;
                detailBody.Text = texts.VapourSynthPluginBrowserNoSelection;
                return;
            }

            detailTitle.Text = $"{entry.QualifiedName}({string.Join(", ", entry.Function.Parameters.Select(static p => p.Label))})";
            detailSubtitle.Text = string.IsNullOrWhiteSpace(entry.PluginIdentifier)
                ? entry.PluginDisplayName
                : $"{entry.PluginDisplayName} · {entry.PluginIdentifier}";

            var lines = new List<string>();
            if (!string.IsNullOrWhiteSpace(entry.Function.ReturnType))
            {
                lines.Add($"-> {entry.Function.ReturnType}");
            }
            if (!string.IsNullOrWhiteSpace(entry.Function.Documentation))
            {
                lines.Add(entry.Function.Documentation.Trim());
            }
            if (entry.Function.Parameters.Count > 0)
            {
                lines.Add(string.Empty);
                foreach (var param in entry.Function.Parameters)
                {
                    var docSuffix = string.IsNullOrWhiteSpace(param.Documentation) ? string.Empty : $"  # {param.Documentation.Trim()}";
                    lines.Add($"  {param.Label}{docSuffix}");
                }
            }

            detailBody.Text = string.Join(Environment.NewLine, lines);
        }

        void RefreshList(string query)
        {
            var tokens = (query ?? string.Empty)
                .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            filtered.Clear();
            foreach (var entry in allEntries)
            {
                if (tokens.Length == 0 || tokens.All(token =>
                        entry.QualifiedName.Contains(token, StringComparison.OrdinalIgnoreCase)
                        || entry.PluginDisplayName.Contains(token, StringComparison.OrdinalIgnoreCase)
                        || entry.Function.Documentation.Contains(token, StringComparison.OrdinalIgnoreCase)))
                {
                    filtered.Add(entry);
                    if (filtered.Count >= 250)
                    {
                        break;
                    }
                }
            }

            summaryText.Text = texts.VapourSynthPluginBrowserSummary(totalPlugins, totalFunctions, filtered.Count);
            listView.Items.Clear();
            foreach (var entry in filtered)
            {
                var row = new StackPanel { Spacing = 1, Padding = new Thickness(0, 2, 0, 2) };
                row.Children.Add(new TextBlock
                {
                    Text = entry.QualifiedName,
                    FontFamily = (FontFamily)Microsoft.UI.Xaml.Application.Current.Resources["AppMonoFont"],
                    FontSize = 13
                });
                row.Children.Add(new TextBlock
                {
                    Text = entry.Signature,
                    FontSize = 11.5,
                    Foreground = subtleBrush,
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
                listView.Items.Add(new ListViewItem { Content = row, Tag = entry });
            }

            if (listView.Items.Count > 0)
            {
                listView.SelectedIndex = 0;
            }
            else
            {
                UpdateDetail(null);
            }
        }

        listView.SelectionChanged += (_, _) =>
        {
            var entry = (listView.SelectedItem as ListViewItem)?.Tag as PluginBrowserEntry;
            UpdateDetail(entry);
        };
        searchBox.TextChanged += (_, _) => RefreshList(searchBox.Text);

        var rootPanel = new StackPanel
        {
            Spacing = 8,
            MinWidth = 600,
            Children =
            {
                searchBox,
                summaryText,
                new Border
                {
                    BorderBrush = cardBorderBrush,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(6),
                    Child = listView
                },
                new Border
                {
                    Padding = new Thickness(10, 8, 10, 8),
                    Background = cardAltBrush,
                    CornerRadius = new CornerRadius(6),
                    Child = detailScroll
                }
            }
        };

        dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            RequestedTheme = ActualTheme,
            Title = texts.VapourSynthPluginBrowserTitle,
            Content = rootPanel,
            PrimaryButtonText = texts.VapourSynthPluginBrowserInsertButton,
            SecondaryButtonText = texts.VapourSynthPluginBrowserCopyButton,
            CloseButtonText = texts.CloseButton,
            DefaultButton = ContentDialogButton.Primary,
            IsPrimaryButtonEnabled = false,
            IsSecondaryButtonEnabled = false
        };

        RefreshList(string.Empty);
        var result = await dialog.ShowAsync();
        if (selectedEntry is null)
        {
            return;
        }

        if (result == ContentDialogResult.Secondary)
        {
            var package = new DataPackage();
            package.SetText(selectedEntry.QualifiedName);
            Clipboard.SetContent(package);
            if (TryGetActiveEditorContext(out _, out var tab))
            {
                ViewModel.SetWorkspaceStatus(tab, t => t.VapourSynthPluginBrowserCopiedStatus(selectedEntry.QualifiedName));
            }
            return;
        }

        if (result == ContentDialogResult.Primary)
        {
            await InsertPluginFunctionIntoEditorAsync(selectedEntry);
        }
    }

    private async Task InsertPluginFunctionIntoEditorAsync(PluginBrowserEntry entry)
    {
        var firstParam = entry.Function.Parameters.FirstOrDefault();
        var takesClip = firstParam is not null
            && (string.Equals(firstParam.Name, "clip", StringComparison.OrdinalIgnoreCase)
                || string.Equals(firstParam.Name, "clips", StringComparison.OrdinalIgnoreCase)
                || string.Equals(firstParam.Name, "node", StringComparison.OrdinalIgnoreCase));

        if (takesClip)
        {
            var derivedName = DeriveVariableNameFromFunction(entry.Function.Name);
            await ApplySmartEditorRewriteAsync((script, cursorLine) =>
                VapourSynthSmartScriptEditor.ApplyFilterTemplate(
                    script,
                    outputIndex: 0,
                    expressionTemplateWithPlaceholder: $"{entry.QualifiedName}({{var}})",
                    derivedVariableName: derivedName,
                    insertAtLineNumber: cursorLine));
            return;
        }

        if (TryGetActiveEditorContext(out var pane, out var tab) && IsPaneBoundToTab(pane, tab))
        {
            await pane.InsertTextAsync($"{entry.QualifiedName}()", onNewLine: false);
            await CaptureEditorStateAsync(pane);
            await pane.FocusEditorAsync();
        }
    }

    private static string DeriveVariableNameFromFunction(string functionName)
    {
        var lower = new string(functionName.Where(static c => char.IsLetterOrDigit(c) || c == '_').ToArray()).ToLowerInvariant();
        if (string.IsNullOrEmpty(lower) || char.IsAsciiDigit(lower[0]))
        {
            return "filtered";
        }
        return lower;
    }

    // -------------------------------------------------------------------------
    // Custom Filter Snippets & Script Templates
    // -------------------------------------------------------------------------

    public async Task OpenScriptTemplateAsync(VapourSynthUserScriptTemplate template)
    {
        await RunUiActionAsync(() => CreateTabFromScriptTemplateAsync(template));
    }

    public async Task InsertUserSnippetAsync(VapourSynthUserSnippet snippet)
    {
        await RunUiActionAsync(async () =>
        {
            await EnsureWorkspaceInitializedAsync();
            if (TryGetActiveEditorContext(out var pane, out var tab) && !IsPaneBoundToTab(pane, tab))
            {
                var edited = VapourSynthUserLibraryStore.ApplyUserSnippet(tab.CurrentContent ?? string.Empty, snippet, tab.CaretLine);
                var normalized = VapourSynthUserLibraryStore.NormalizeLineEndings(edited.UpdatedScript);
                var lineCount = Math.Max(1, normalized.Count(static ch => ch == '\n') + 1);
                tab.ApplyEditorBuffer(normalized, Math.Clamp(edited.TargetLineNumber, 1, lineCount), 1, lineCount, normalized.Length);
                ViewModel.SetWorkspaceStatus(tab, texts => texts.VapourSynthSmartEditAppliedStatus(edited.ResolvedVariableName, edited.TargetLineNumber));
                RefreshPipelineStrip(force: true);
                return;
            }

            await ApplySmartEditorRewriteAsync((script, cursorLine) =>
                VapourSynthUserLibraryStore.ApplyUserSnippet(script, snippet, cursorLine));
        });
    }

    public async Task ReloadUserLibraryAsync()
    {
        _userLibrary = VapourSynthUserLibraryStore.Load(_userLibraryPath);
        await SyncUserSnippetsToAllPanesAsync();
    }

    private VapourSynthUserLibraryDocument GetUserLibrary()
    {
        return _userLibrary ??= VapourSynthUserLibraryStore.Load(_userLibraryPath);
    }

    private async Task SyncUserSnippetsToPaneAsync(VapourSynthEditorPaneView pane)
    {
        if (!pane.IsEditorReady)
        {
            return;
        }

        var snippets = GetUserLibrary().Snippets;
        await pane.LoadUserSnippetsAsync(snippets);
    }

    private async Task SyncUserSnippetsToAllPanesAsync()
    {
        await SyncUserSnippetsToPaneAsync(LeftEditorPane);
        await SyncUserSnippetsToPaneAsync(RightEditorPane);
    }

    private void AppendMySnippetsMenu(MenuFlyout targetFlyout)
    {
        var texts = ViewModel.Texts;
        var library = GetUserLibrary();

        targetFlyout.Items.Add(new MenuFlyoutSeparator());

        var myMenu = new MenuFlyoutSubItem { Text = texts.VapourSynthMySnippetsMenu };
        if (library.Snippets.Count == 0)
        {
            myMenu.Items.Add(new MenuFlyoutItem
            {
                Text = texts.VapourSynthUserSnippetEmptyHint,
                IsEnabled = false
            });
        }
        else
        {
            foreach (var snippet in library.Snippets)
            {
                var item = new MenuFlyoutItem
                {
                    Text = snippet.Name,
                    Icon = snippet.IsPinned ? new SymbolIcon(Symbol.Pin) : null
                };
                item.Click += async (_, _) => await RunUiActionAsync(() =>
                    ApplySmartEditorRewriteAsync((script, cursorLine) =>
                        VapourSynthUserLibraryStore.ApplyUserSnippet(script, snippet, cursorLine)));
                myMenu.Items.Add(item);
            }
        }

        myMenu.Items.Add(new MenuFlyoutSeparator());

        var saveSelectionItem = new MenuFlyoutItem { Text = texts.VapourSynthSaveSelectionAsSnippetItem };
        saveSelectionItem.Click += async (_, _) => await RunUiActionAsync(ShowSaveSelectionAsSnippetDialogAsync);
        myMenu.Items.Add(saveSelectionItem);

        var manageItem = new MenuFlyoutItem { Text = texts.VapourSynthManageUserLibraryItem };
        manageItem.Click += async (_, _) => await RunUiActionAsync(() =>
            App.GetService<MainWindow>().OpenTemplatesPageForVapourSynthAsync(showSnippetsTab: true));
        myMenu.Items.Add(manageItem);

        targetFlyout.Items.Add(myMenu);
    }

    private MenuFlyoutSubItem BuildScriptTemplatesSubMenu()
    {
        var texts = ViewModel.Texts;
        var library = GetUserLibrary();

        var menu = new MenuFlyoutSubItem { Text = texts.VapourSynthScriptTemplatesMenu };
        if (library.ScriptTemplates.Count == 0)
        {
            menu.Items.Add(new MenuFlyoutItem
            {
                Text = texts.VapourSynthScriptTemplateEmptyHint,
                IsEnabled = false
            });
        }
        else
        {
            foreach (var template in library.ScriptTemplates)
            {
                var item = new MenuFlyoutItem
                {
                    Text = template.Name,
                    Icon = template.IsPinned ? new SymbolIcon(Symbol.Pin) : null
                };
                item.Click += async (_, _) => await RunUiActionAsync(() => CreateTabFromScriptTemplateAsync(template));
                menu.Items.Add(item);
            }
        }

        menu.Items.Add(new MenuFlyoutSeparator());

        var saveTemplateItem = new MenuFlyoutItem { Text = texts.VapourSynthSaveAsScriptTemplateItem };
        saveTemplateItem.Click += async (_, _) => await RunUiActionAsync(ShowSaveCurrentScriptAsTemplateDialogAsync);
        menu.Items.Add(saveTemplateItem);

        var manageItem = new MenuFlyoutItem { Text = texts.VapourSynthManageUserLibraryItem };
        manageItem.Click += async (_, _) => await RunUiActionAsync(() =>
            App.GetService<MainWindow>().OpenTemplatesPageForVapourSynthAsync(showSnippetsTab: false));
        menu.Items.Add(manageItem);

        return menu;
    }

    private async Task ShowSaveSelectionAsSnippetDialogAsync()
    {
        if (XamlRoot is null || !TryGetActiveEditorContext(out var pane, out var tab))
        {
            return;
        }

        var selectedText = await pane.GetSelectedTextAsync();
        var texts = ViewModel.Texts;

        var nameBox = new TextBox
        {
            Header = texts.VapourSynthLibraryNameHeader,
            PlaceholderText = "my_denoise",
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        var outputVarBox = new TextBox
        {
            Header = texts.VapourSynthLibraryOutputVarHeader,
            PlaceholderText = texts.VapourSynthLibraryOutputVarPlaceholder,
            FontFamily = (FontFamily)Microsoft.UI.Xaml.Application.Current.Resources["AppMonoFont"],
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        var importBox = new TextBox
        {
            Header = texts.VapourSynthLibraryImportHeader,
            PlaceholderText = texts.VapourSynthLibraryImportPlaceholder,
            FontFamily = (FontFamily)Microsoft.UI.Xaml.Application.Current.Resources["AppMonoFont"],
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        var codeBox = new TextBox
        {
            Header = texts.VapourSynthLibraryCodeHeader,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            Height = 140,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            FontFamily = (FontFamily)Microsoft.UI.Xaml.Application.Current.Resources["AppMonoFont"],
            Text = selectedText
        };
        ScrollViewer.SetVerticalScrollBarVisibility(codeBox, ScrollBarVisibility.Auto);
        ScrollViewer.SetHorizontalScrollBarVisibility(codeBox, ScrollBarVisibility.Disabled);

        var panel = new StackPanel
        {
            Spacing = 10,
            MinWidth = 460,
            MaxWidth = 520,
            Children = { nameBox, outputVarBox, importBox, codeBox }
        };

        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            RequestedTheme = ActualTheme,
            Title = texts.VapourSynthSaveSnippetDialogTitle,
            Content = panel,
            PrimaryButtonText = texts.SaveButton,
            CloseButtonText = texts.CancelButton,
            DefaultButton = ContentDialogButton.Primary,
            IsPrimaryButtonEnabled = false
        };

        void UpdateCanSave() => dialog.IsPrimaryButtonEnabled =
            !string.IsNullOrWhiteSpace(nameBox.Text) && !string.IsNullOrWhiteSpace(codeBox.Text);

        nameBox.TextChanged += (_, _) => UpdateCanSave();
        codeBox.TextChanged += (_, _) => UpdateCanSave();
        UpdateCanSave();

        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
        {
            return;
        }

        _userLibrary = VapourSynthUserLibraryStore.AddOrUpdateSnippet(
            _userLibraryPath,
            nameBox.Text,
            codeBox.Text,
            outputVarBox.Text,
            importBox.Text);
        await SyncUserSnippetsToAllPanesAsync();
        App.GetService<MainWindow>().NotifyTemplatesVapourSynthLibraryChanged();
        ViewModel.SetWorkspaceStatus(tab, t => t.VapourSynthSnippetSavedStatus(nameBox.Text.Trim()));
    }

    private async Task ShowSaveCurrentScriptAsTemplateDialogAsync()
    {
        if (XamlRoot is null || !TryGetActiveEditorContext(out var pane, out var tab))
        {
            return;
        }

        await CaptureEditorStateAsync(pane);
        var content = tab.CurrentContent ?? string.Empty;
        if (string.IsNullOrWhiteSpace(content))
        {
            return;
        }

        var texts = ViewModel.Texts;
        var defaultName = Path.GetFileNameWithoutExtension(tab.TabTitle);
        var nameBox = new TextBox
        {
            Header = texts.VapourSynthLibraryNameHeader,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Text = string.Equals(defaultName, "untitled", StringComparison.OrdinalIgnoreCase) ? string.Empty : defaultName
        };

        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            RequestedTheme = ActualTheme,
            Title = texts.VapourSynthSaveTemplateDialogTitle,
            Content = new StackPanel { MinWidth = 420, MaxWidth = 480, Children = { nameBox } },
            PrimaryButtonText = texts.SaveButton,
            CloseButtonText = texts.CancelButton,
            DefaultButton = ContentDialogButton.Primary,
            IsPrimaryButtonEnabled = !string.IsNullOrWhiteSpace(nameBox.Text)
        };
        nameBox.TextChanged += (_, _) => dialog.IsPrimaryButtonEnabled = !string.IsNullOrWhiteSpace(nameBox.Text);

        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
        {
            return;
        }

        _userLibrary = VapourSynthUserLibraryStore.AddOrUpdateScriptTemplate(
            _userLibraryPath,
            nameBox.Text,
            content);
        App.GetService<MainWindow>().NotifyTemplatesVapourSynthLibraryChanged();
        ViewModel.SetWorkspaceStatus(tab, t => t.VapourSynthTemplateSavedStatus(nameBox.Text.Trim()));
    }

    private async Task CreateTabFromScriptTemplateAsync(VapourSynthUserScriptTemplate template)
    {
        await EnsureWorkspaceInitializedAsync();
        await CaptureVisibleEditorStatesAsync();

        await RunWithWorkspaceTabSelectionSuppressedAsync(async () =>
        {
            var tab = ViewModel.ActiveTab is { CurrentFilePath: null, HasUnsavedChanges: false, CurrentContent.Length: 0 } emptyTab
                ? emptyTab
                : await ViewModel.CreateNewTabAsync();
            var content = VapourSynthUserLibraryStore.NormalizeLineEndings(template.Content);
            tab.ApplyEditorBuffer(content, 1, 1, content.Count(static ch => ch == '\n') + 1, content.Length);
            ViewModel.SetWorkspaceStatus(tab, texts => texts.VapourSynthTemplateAppliedStatus(template.Name));
            await RefreshWorkspaceTabsAsync();
            ScheduleDiagnostics(GetActiveEditorPane());
            RefreshPipelineStrip(force: true);
        });
    }
}
