using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using FlowEncode.Application;
using FlowEncode.Domain;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace FlowEncode;

public sealed partial class VapourSynthPreviewWindow
{
    private const int SlowPicsMaxFrames = 100;

    private PreviewComparisonNamingOptions _comparisonNaming = new();
    private int _sampleNormalCount = 10;
    private int _sampleDarkCount;
    private int _sampleLightCount;
    private bool _sampleFilterByPictureType = true;
    private bool _sampleTypeI;
    private bool _sampleTypeP;
    private bool _sampleTypeB = true;
    private bool _sampleRequireSameType = true;
    private bool _sampleSkipCombed;
    private string _sampleSeed = string.Empty;
    private bool _sampleReplaceBasket;

    private string _slowPicsTmdbId = string.Empty;
    private IReadOnlyList<SlowPicsTag>? _cachedSlowPicsTags;

    private async void BasketSampleFramesButton_Click(object sender, RoutedEventArgs e)
    {
        await RunWindowEventHandlerAsync(nameof(BasketSampleFramesButton_Click), async () =>
        {
            if (_selectedOutputInfo is not { TotalFrames: > 0 } output || _isLoadingSession || _basketTargetKey is null || ViewModel.IsExportBusy)
            {
                return;
            }

            var targetKey = _basketTargetKey;
            var texts = ViewModel.Texts;
            var specs = BuildExportOutputSpecs();
            var hasMultipleOutputs = specs.Count >= 2;
            var (defaultStart, defaultEnd) = PreviewComparisonExportCoordinator.ResolveDefaultSampleFrameRange(output.TotalFrames);

            // Counts + seed
            var normalBox = new NumberBox
            {
                Header = texts.VapourSynthPreviewBasketSampleNormalCount,
                Minimum = 0,
                Maximum = Math.Min(output.TotalFrames, 100),
                Value = Math.Min(_sampleNormalCount, output.TotalFrames),
                SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Hidden
            };
            var darkBox = new NumberBox
            {
                Header = texts.VapourSynthPreviewBasketSampleDarkCount,
                Minimum = 0,
                Maximum = Math.Min(output.TotalFrames, 50),
                Value = Math.Min(_sampleDarkCount, output.TotalFrames),
                SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Hidden
            };
            var lightBox = new NumberBox
            {
                Header = texts.VapourSynthPreviewBasketSampleLightCount,
                Minimum = 0,
                Maximum = Math.Min(output.TotalFrames, 50),
                Value = Math.Min(_sampleLightCount, output.TotalFrames),
                SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Hidden
            };
            var countsGrid = CreateEqualColumnGrid(3, 8);
            Grid.SetColumn(normalBox, 0);
            Grid.SetColumn(darkBox, 1);
            Grid.SetColumn(lightBox, 2);
            countsGrid.Children.Add(normalBox);
            countsGrid.Children.Add(darkBox);
            countsGrid.Children.Add(lightBox);

            var seedBox = new TextBox
            {
                Header = texts.VapourSynthPreviewBasketSampleSeed,
                PlaceholderText = texts.VapourSynthPreviewBasketSampleSeedPlaceholder,
                Text = _sampleSeed
            };
            var countsCard = CreateDialogSectionCard(
                texts.VapourSynthPreviewBasketSampleCountsSection,
                countsGrid,
                seedBox);

            // Picture types & combed
            var filterPictureTypeCheck = new CheckBox
            {
                Content = texts.VapourSynthPreviewBasketSampleFilterByPictureType,
                IsChecked = _sampleFilterByPictureType
            };
            var typeICheck = new CheckBox { Content = texts.VapourSynthPreviewBasketSampleTypeI, IsChecked = _sampleTypeI, MinWidth = 0 };
            var typePCheck = new CheckBox { Content = texts.VapourSynthPreviewBasketSampleTypeP, IsChecked = _sampleTypeP, MinWidth = 0 };
            var typeBCheck = new CheckBox { Content = texts.VapourSynthPreviewBasketSampleTypeB, IsChecked = _sampleTypeB, MinWidth = 0 };
            var typeRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 18,
                Children = { typeICheck, typePCheck, typeBCheck }
            };
            var sameTypeCheck = new CheckBox
            {
                Content = texts.VapourSynthPreviewBasketSampleRequireSameType,
                IsChecked = _sampleRequireSameType,
                Visibility = hasMultipleOutputs ? Visibility.Visible : Visibility.Collapsed
            };
            var skipCombedCheck = new CheckBox
            {
                Content = texts.VapourSynthPreviewBasketSampleSkipCombed,
                IsChecked = _sampleSkipCombed
            };
            var pictureTypesCard = CreateDialogSectionCard(
                texts.VapourSynthPreviewBasketSamplePictureTypesSection,
                filterPictureTypeCheck,
                typeRow,
                sameTypeCheck,
                skipCombedCheck,
                CreateBasketHelpText(texts.VapourSynthPreviewBasketSamplePictureTypesHint));

            // Smart mode: frame range + quick presets
            var maxFrame = Math.Max(0, output.TotalFrames - 1);
            var startBox = new NumberBox
            {
                Header = texts.VapourSynthPreviewBasketSampleStartFrame,
                Minimum = 0,
                Maximum = maxFrame,
                Value = defaultStart,
                SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Hidden
            };
            var endBox = new NumberBox
            {
                Header = texts.VapourSynthPreviewBasketSampleEndFrame,
                Minimum = 0,
                Maximum = maxFrame,
                Value = defaultEnd,
                SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Hidden
            };
            var rangeGrid = CreateEqualColumnGrid(2, 8);
            Grid.SetColumn(startBox, 0);
            Grid.SetColumn(endBox, 1);
            rangeGrid.Children.Add(startBox);
            rangeGrid.Children.Add(endBox);

            var preset5000Btn = new Button
            {
                Content = texts.VapourSynthPreviewBasketSamplePresetSkip5000,
                Padding = new Thickness(8, 3, 8, 3),
                IsEnabled = output.TotalFrames > 10100
            };
            var preset8PctBtn = new Button { Content = texts.VapourSynthPreviewBasketSamplePresetSkip8Pct, Padding = new Thickness(8, 3, 8, 3) };
            var presetFullBtn = new Button { Content = texts.VapourSynthPreviewBasketSamplePresetFull, Padding = new Thickness(8, 3, 8, 3) };
            preset5000Btn.Click += (_, _) =>
            {
                var (s, e2) = PreviewComparisonExportCoordinator.ResolveDefaultSampleFrameRange(output.TotalFrames, 5000, 0.08);
                startBox.Value = s;
                endBox.Value = e2;
            };
            preset8PctBtn.Click += (_, _) =>
            {
                var (s, e2) = PreviewComparisonExportCoordinator.ResolveDefaultSampleFrameRange(output.TotalFrames, 0, 0.08);
                startBox.Value = s;
                endBox.Value = e2;
            };
            presetFullBtn.Click += (_, _) =>
            {
                startBox.Value = 0;
                endBox.Value = maxFrame;
            };
            var presetRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                Children = { preset5000Btn, preset8PctBtn, presetFullBtn }
            };
            var rangeCard = CreateDialogSectionCard(
                texts.VapourSynthPreviewBasketSampleRangeSection,
                rangeGrid,
                presetRow,
                CreateBasketHelpText(texts.VapourSynthPreviewBasketSampleRangeHint(output.TotalFrames)));

            // Smart mode: outputs participating in picture-type matching
            var outputChecks = new List<(PreviewExportOutputSpec Spec, CheckBox Check)>();
            UIElement? outputsCard = null;
            if (hasMultipleOutputs)
            {
                var outputStack = new StackPanel { Spacing = 4 };
                foreach (var spec in specs)
                {
                    var label = spec.FrameOffset == 0
                        ? $"#{spec.OutputIndex} {spec.DisplayName}"
                        : $"#{spec.OutputIndex} {spec.DisplayName} (offset {spec.FrameOffset:+#;-#;0})";
                    var cb = new CheckBox { Content = label, IsChecked = true };
                    outputChecks.Add((spec, cb));
                    outputStack.Children.Add(cb);
                }

                outputsCard = CreateDialogSectionCard(
                    texts.VapourSynthPreviewBasketSampleOutputsSection,
                    outputStack);
            }

            var replaceCheck = new CheckBox
            {
                Content = texts.VapourSynthPreviewBasketSampleReplaceBasket,
                IsChecked = _sampleReplaceBasket
            };

            var contentStack = new StackPanel
            {
                Spacing = 12,
                MinWidth = 440,
                Children = { countsCard, pictureTypesCard, rangeCard }
            };
            if (outputsCard is not null)
            {
                contentStack.Children.Add(outputsCard);
            }
            contentStack.Children.Add(replaceCheck);

            var dialog = new ContentDialog
            {
                Title = texts.VapourSynthPreviewBasketSampleTitle,
                XamlRoot = RootLayout.XamlRoot,
                RequestedTheme = RootLayout.ActualTheme,
                PrimaryButtonText = texts.VapourSynthPreviewBasketSampleConfirm,
                CloseButtonText = texts.CancelButton,
                DefaultButton = ContentDialogButton.Primary,
                Content = new ScrollViewer
                {
                    MaxHeight = 560,
                    Padding = new Thickness(0, 0, 12, 0),
                    Content = contentStack
                }
            };

            void UpdateDialogState()
            {
                var filterByType = filterPictureTypeCheck.IsChecked == true;
                var needsOutputCheck = filterByType || skipCombedCheck.IsChecked == true;
                typeICheck.IsEnabled = filterByType;
                typePCheck.IsEnabled = filterByType;
                typeBCheck.IsEnabled = filterByType;
                sameTypeCheck.IsEnabled = filterByType;
                if (outputsCard is not null)
                {
                    outputsCard.Visibility = needsOutputCheck ? Visibility.Visible : Visibility.Collapsed;
                }

                var countsValid = double.IsInteger(normalBox.Value)
                    && double.IsInteger(darkBox.Value)
                    && double.IsInteger(lightBox.Value)
                    && (normalBox.Value + darkBox.Value + lightBox.Value) >= 1;
                var typesValid = !filterByType || typeICheck.IsChecked == true || typePCheck.IsChecked == true || typeBCheck.IsChecked == true;
                var rangeValid = double.IsInteger(startBox.Value)
                    && double.IsInteger(endBox.Value)
                    && startBox.Value >= 0
                    && endBox.Value <= maxFrame
                    && startBox.Value <= endBox.Value;
                var outputsValid = !hasMultipleOutputs || !needsOutputCheck || outputChecks.Any(item => item.Check.IsChecked == true);
                dialog.IsPrimaryButtonEnabled = countsValid && typesValid && rangeValid && outputsValid;
            }

            normalBox.ValueChanged += (_, _) => UpdateDialogState();
            darkBox.ValueChanged += (_, _) => UpdateDialogState();
            lightBox.ValueChanged += (_, _) => UpdateDialogState();
            startBox.ValueChanged += (_, _) => UpdateDialogState();
            endBox.ValueChanged += (_, _) => UpdateDialogState();
            filterPictureTypeCheck.Checked += (_, _) => UpdateDialogState();
            filterPictureTypeCheck.Unchecked += (_, _) => UpdateDialogState();
            skipCombedCheck.Checked += (_, _) => UpdateDialogState();
            skipCombedCheck.Unchecked += (_, _) => UpdateDialogState();
            typeICheck.Checked += (_, _) => UpdateDialogState();
            typeICheck.Unchecked += (_, _) => UpdateDialogState();
            typePCheck.Checked += (_, _) => UpdateDialogState();
            typePCheck.Unchecked += (_, _) => UpdateDialogState();
            typeBCheck.Checked += (_, _) => UpdateDialogState();
            typeBCheck.Unchecked += (_, _) => UpdateDialogState();
            foreach (var (_, cb) in outputChecks)
            {
                cb.Checked += (_, _) => UpdateDialogState();
                cb.Unchecked += (_, _) => UpdateDialogState();
            }

            UpdateDialogState();

            var result = await dialog.ShowAsync();
            if (result != ContentDialogResult.Primary || _isLoadingSession
                || _basketTargetKey != targetKey || _selectedOutputInfo != output)
            {
                return;
            }

            _sampleReplaceBasket = replaceCheck.IsChecked == true;

            if (!double.IsInteger(normalBox.Value)
                || !double.IsInteger(darkBox.Value)
                || !double.IsInteger(lightBox.Value)
                || !double.IsInteger(startBox.Value)
                || !double.IsInteger(endBox.Value))
            {
                return;
            }

            var normalCount = (int)normalBox.Value;
            var darkCount = (int)darkBox.Value;
            var lightCount = (int)lightBox.Value;
            var startFrame = (int)startBox.Value;
            var endFrame = (int)endBox.Value;
            if (normalCount < 0
                || darkCount < 0
                || lightCount < 0
                || normalCount + darkCount + lightCount < 1
                || startFrame < 0
                || endFrame > maxFrame
                || startFrame > endFrame)
            {
                return;
            }

            var filterByPictureType = filterPictureTypeCheck.IsChecked == true;
            var skipCombed = skipCombedCheck.IsChecked == true;
            var chosenTypes = new List<string>(3);
            if (filterByPictureType)
            {
                if (typeICheck.IsChecked == true) chosenTypes.Add("I");
                if (typePCheck.IsChecked == true) chosenTypes.Add("P");
                if (typeBCheck.IsChecked == true) chosenTypes.Add("B");
                if (chosenTypes.Count == 0)
                {
                    return;
                }
            }
            else
            {
                chosenTypes.Add("I");
                chosenTypes.Add("P");
                chosenTypes.Add("B");
            }

            var needsOutputSelection = hasMultipleOutputs && (filterByPictureType || skipCombed);
            var selectedTargets = needsOutputSelection
                ? outputChecks.Where(item => item.Check.IsChecked == true)
                    .Select(item => new PreviewComparisonFrameTarget(item.Spec.OutputIndex, item.Spec.FrameOffset))
                    .ToArray()
                : specs.Select(static s => new PreviewComparisonFrameTarget(s.OutputIndex, s.FrameOffset)).ToArray();
            if (selectedTargets.Length == 0)
            {
                return;
            }

            _sampleNormalCount = normalCount;
            _sampleDarkCount = darkCount;
            _sampleLightCount = lightCount;
            _sampleFilterByPictureType = filterByPictureType;
            _sampleTypeI = typeICheck.IsChecked == true;
            _sampleTypeP = typePCheck.IsChecked == true;
            _sampleTypeB = typeBCheck.IsChecked == true;
            _sampleRequireSameType = sameTypeCheck.IsChecked == true;
            _sampleSkipCombed = skipCombed;
            _sampleSeed = seedBox.Text?.Trim() ?? string.Empty;

            var syncMode = ResolvePreviewComparisonSyncMode();
            var excludeFrames = _sampleReplaceBasket
                ? Array.Empty<int>()
                : ViewModel.BookmarkedFrames.Select(static item => item.FrameNumber).ToArray();

            var selectionRequest = new PreviewComparisonFrameSelectionRequest(
                PrimaryOutputIndex: output.Index,
                Targets: selectedTargets,
                StartFrame: startFrame,
                EndFrame: endFrame,
                NormalCount: _sampleNormalCount,
                DarkCount: _sampleDarkCount,
                LightCount: _sampleLightCount,
                PictureTypes: chosenTypes,
                RequireSamePictureType: filterByPictureType && hasMultipleOutputs && _sampleRequireSameType,
                SkipCombed: _sampleSkipCombed,
                SyncMode: syncMode,
                Seed: string.IsNullOrWhiteSpace(_sampleSeed) ? null : _sampleSeed,
                ExcludeFrames: excludeFrames);

            StopPlayback();
            ViewModel.IsExportBusy = true;
            _basketExportCts?.Cancel();
            _basketExportCts?.Dispose();
            _basketExportCts = CancellationTokenSource.CreateLinkedTokenSource(_previewLifetimeToken);
            var sampleToken = _basketExportCts.Token;
            try
            {
                SetBasketExportStatus(texts.VapourSynthPreviewBasketSamplingStatus);
                var selectionResult = await _previewService.SelectComparisonFramesAsync(selectionRequest, sampleToken);
                if (_isLoadingSession || _basketTargetKey != targetKey || _selectedOutputInfo != output)
                {
                    return;
                }

                if (selectionResult.NoPictureTypeMetadata && selectionResult.SelectedCount == 0)
                {
                    SetBasketExportStatus(texts.VapourSynthPreviewBasketSmartSampleNoPictTypeStatus);
                    return;
                }

                if (_sampleReplaceBasket && selectionResult.Frames.Count > 0)
                {
                    ViewModel.BookmarkedFrames.Clear();
                }

                var addedCount = InsertBasketFrames(
                    output,
                    selectionResult.Frames.Select(static f => (
                        f.FrameNumber,
                        (PreviewBasketFrameMetadata?)new PreviewBasketFrameMetadata(f.PrimaryPictureType, f.Category))));
                SaveBasket();

                var status = selectionResult.SelectedCount < selectionResult.RequestedCount
                    ? texts.VapourSynthPreviewBasketSmartSamplePartialStatus(
                        selectionResult.SelectedCount,
                        selectionResult.RequestedCount,
                        selectionResult.ProbedCount,
                        addedCount)
                    : selectionResult.ProbedCount == 0
                        ? texts.VapourSynthPreviewBasketSampleStatus(selectionResult.SelectedCount, addedCount)
                        : texts.VapourSynthPreviewBasketSmartSampleStatus(
                            selectionResult.SelectedCount,
                            selectionResult.ProbedCount,
                            selectionResult.ElapsedMs,
                            addedCount);
                if (filterByPictureType
                    && selectionResult.OutputsMissingPictureType.Count > 0
                    && (chosenTypes.Count < 3 || (selectionRequest.RequireSamePictureType && selectedTargets.Length > 1)))
                {
                    var missingLabels = selectionResult.OutputsMissingPictureType
                        .Select(idx =>
                        {
                            var spec = specs.FirstOrDefault(s => s.OutputIndex == idx);
                            return spec is null || string.IsNullOrWhiteSpace(spec.DisplayName)
                                ? $"#{idx}"
                                : $"#{idx} ({spec.DisplayName})";
                        });
                    status = $"{status}\n{texts.VapourSynthPreviewBasketSmartSampleMissingOutputsNote(string.Join(", ", missingLabels))}";
                }
                SetBasketExportStatus(status);
            }
            catch (OperationCanceledException) when (!_previewLifetimeToken.IsCancellationRequested)
            {
                if (!_previewService.HasActiveSession && !_isClosed)
                {
                    await LoadSessionAsync(preserveCurrentFrame: true);
                }

                SetBasketExportStatus(texts.VapourSynthPreviewCancelledStatus);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogWindowOperationFailure(nameof(BasketSampleFramesButton_Click), ex);
                SetBasketExportStatus(texts.VapourSynthPreviewBasketSampleFailedStatus(GetWindowOperationErrorDetail(ex)));
            }
            finally
            {
                ViewModel.IsExportBusy = false;
            }
        });
    }

    private async void UploadSlowPicsButton_Click(object sender, RoutedEventArgs e)
    {
        await RunWindowEventHandlerAsync(nameof(UploadSlowPicsButton_Click), async () =>
        {
            if (!ViewModel.CanExportBasket || _selectedOutputInfo is null || _isLoadingSession)
            {
                return;
            }

            var texts = ViewModel.Texts;
            if (ViewModel.BookmarkedFrames.Count > SlowPicsMaxFrames)
            {
                SetBasketExportStatus(texts.VapourSynthPreviewSlowPicsMaxFramesWarning);
                return;
            }

            var persistedPrefs = _settingsService.Load().EffectiveSlowPicsPreferences;
            var initialPublic = persistedPrefs.PublicByDefault;
            var initialNsfw = persistedPrefs.NsfwByDefault;
            var initialAppendPictType = persistedPrefs.AppendPictureTypeToImageName;
            var initialRemoveAfterDays = persistedPrefs.RemoveAfterDays;
            var initialTmdbTypeIndex = string.Equals(persistedPrefs.DefaultTmdbType, "Movie", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
            var initialTagsText = persistedPrefs.DefaultTags;
            var persistedBrowserId = string.IsNullOrWhiteSpace(persistedPrefs.BrowserId) ? null : persistedPrefs.BrowserId;

            var specs = BuildExportOutputSpecs();
            var defaultLabels = PreviewComparisonExportCoordinator.ResolveFrameInfoLabels(specs);
            var baseDocName = PreviewComparisonExportCoordinator.ResolveComparisonExportBaseName(
                specs,
                _currentRequest?.SourceFilePath,
                ViewModel.WindowTitleDocumentName);
            var defaultCollectionName = BuildDefaultSlowPicsCollectionName(baseDocName, defaultLabels);

            // Account card (inline DPAPI sign-in / sign-out — avoids nested ContentDialogs)
            var accountStatus = _slowPicsUploadService.GetAccountStatus();
            var accountSummaryText = new TextBlock
            {
                FontSize = 12.5,
                TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center
            };
            var accountToggleLoginBtn = new Button { Padding = new Thickness(10, 4, 10, 4) };
            var accountSignOutBtn = new Button
            {
                Content = texts.VapourSynthPreviewSlowPicsSignOutButton,
                Padding = new Thickness(10, 4, 10, 4)
            };
            var accountHeaderGrid = new Grid { ColumnSpacing = 8 };
            accountHeaderGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            accountHeaderGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(accountSummaryText, 0);
            Grid.SetColumn(accountToggleLoginBtn, 1);
            Grid.SetColumn(accountSignOutBtn, 1);
            accountHeaderGrid.Children.Add(accountSummaryText);
            accountHeaderGrid.Children.Add(accountToggleLoginBtn);
            accountHeaderGrid.Children.Add(accountSignOutBtn);

            var usernameBox = new TextBox
            {
                Header = texts.VapourSynthPreviewSlowPicsUsername,
                Text = accountStatus.Username ?? string.Empty
            };
            var passwordBox = new PasswordBox
            {
                Header = texts.VapourSynthPreviewSlowPicsPassword
            };
            var rememberCheck = new CheckBox
            {
                Content = texts.VapourSynthPreviewSlowPicsRememberCredentials,
                IsChecked = true
            };
            var signInSubmitBtn = new Button
            {
                Content = texts.VapourSynthPreviewSlowPicsSignInConfirm,
                HorizontalAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(14, 5, 14, 5)
            };
            if (Microsoft.UI.Xaml.Application.Current?.Resources.TryGetValue("AccentButtonStyle", out var accentStyleObj) == true
                && accentStyleObj is Style accentStyle)
            {
                signInSubmitBtn.Style = accentStyle;
            }

            var accountFeedbackText = CreateBasketHelpText(string.Empty);
            accountFeedbackText.Visibility = Visibility.Collapsed;

            var loginFormPanel = new StackPanel
            {
                Spacing = 8,
                Visibility = Visibility.Collapsed,
                Children = { usernameBox, passwordBox, rememberCheck, signInSubmitBtn }
            };

            using var dialogCts = CancellationTokenSource.CreateLinkedTokenSource(_previewLifetimeToken);
            var dialogToken = dialogCts.Token;
            var isLoginFormExpanded = false;
            var isSigningIn = false;
            var isLoadingTags = false;
            Action? notifyUploadDialogStateChanged = null;

            void RefreshAccountCardUi()
            {
                var signedIn = accountStatus.IsSignedIn && !string.IsNullOrWhiteSpace(accountStatus.Username);
                accountSummaryText.Text = signedIn
                    ? texts.VapourSynthPreviewSlowPicsAccountSignedIn(accountStatus.Username!, accountStatus.HasSavedCredentials)
                    : texts.VapourSynthPreviewSlowPicsAccountAnonymous;
                accountSignOutBtn.Visibility = signedIn ? Visibility.Visible : Visibility.Collapsed;
                accountSignOutBtn.IsEnabled = !isSigningIn;
                accountToggleLoginBtn.Visibility = signedIn ? Visibility.Collapsed : Visibility.Visible;
                accountToggleLoginBtn.Content = isLoginFormExpanded
                    ? texts.VapourSynthPreviewSlowPicsHideLogin
                    : texts.VapourSynthPreviewSlowPicsSignInToggle;
                accountToggleLoginBtn.IsEnabled = !isSigningIn;
                loginFormPanel.Visibility = !signedIn && isLoginFormExpanded ? Visibility.Visible : Visibility.Collapsed;
                usernameBox.IsEnabled = !isSigningIn;
                passwordBox.IsEnabled = !isSigningIn;
                rememberCheck.IsEnabled = !isSigningIn;
                signInSubmitBtn.IsEnabled = !isSigningIn
                    && !string.IsNullOrWhiteSpace(usernameBox.Text)
                    && !string.IsNullOrEmpty(passwordBox.Password);
                notifyUploadDialogStateChanged?.Invoke();
            }

            accountToggleLoginBtn.Click += (_, _) =>
            {
                isLoginFormExpanded = !isLoginFormExpanded;
                RefreshAccountCardUi();
            };
            usernameBox.TextChanged += (_, _) => RefreshAccountCardUi();
            passwordBox.PasswordChanged += (_, _) => RefreshAccountCardUi();

            signInSubmitBtn.Click += async (_, _) =>
            {
                if (isSigningIn)
                {
                    return;
                }

                isSigningIn = true;
                accountFeedbackText.Text = texts.VapourSynthPreviewSlowPicsSigningInStatus;
                accountFeedbackText.Visibility = Visibility.Visible;
                RefreshAccountCardUi();
                try
                {
                    accountStatus = await _slowPicsUploadService.SignInAsync(
                        usernameBox.Text,
                        passwordBox.Password,
                        rememberCheck.IsChecked == true,
                        dialogToken);
                    if (dialogToken.IsCancellationRequested)
                    {
                        return;
                    }

                    passwordBox.Password = string.Empty;
                    isLoginFormExpanded = false;
                    accountFeedbackText.Text = texts.VapourSynthPreviewSlowPicsSignedInStatus(accountStatus.Username ?? usernameBox.Text.Trim());
                    accountFeedbackText.Visibility = Visibility.Visible;
                }
                catch (OperationCanceledException)
                {
                    return;
                }
                catch (Exception ex)
                {
                    if (!dialogToken.IsCancellationRequested)
                    {
                        accountFeedbackText.Text = texts.VapourSynthPreviewSlowPicsSignInFailedStatus(GetWindowOperationErrorDetail(ex));
                        accountFeedbackText.Visibility = Visibility.Visible;
                    }
                }
                finally
                {
                    isSigningIn = false;
                    if (!dialogToken.IsCancellationRequested)
                    {
                        RefreshAccountCardUi();
                    }
                }
            };

            accountSignOutBtn.Click += async (_, _) =>
            {
                if (isSigningIn)
                {
                    return;
                }

                try
                {
                    await _slowPicsUploadService.SignOutAsync(dialogToken);
                    if (dialogToken.IsCancellationRequested)
                    {
                        return;
                    }

                    accountStatus = SlowPicsAccountStatus.Anonymous;
                    isLoginFormExpanded = false;
                    accountFeedbackText.Text = texts.VapourSynthPreviewSlowPicsSignedOutStatus;
                    accountFeedbackText.Visibility = Visibility.Visible;
                    RefreshAccountCardUi();
                }
                catch (OperationCanceledException)
                {
                }
                catch (Exception ex)
                {
                    if (!dialogToken.IsCancellationRequested)
                    {
                        accountFeedbackText.Text = texts.VapourSynthPreviewSlowPicsSignInFailedStatus(GetWindowOperationErrorDetail(ex));
                        accountFeedbackText.Visibility = Visibility.Visible;
                    }
                }
            };

            RefreshAccountCardUi();
            var accountCard = CreateDialogSectionCard(
                texts.VapourSynthPreviewSlowPicsAccountSection,
                accountHeaderGrid,
                loginFormPanel,
                accountFeedbackText);

            var collectionNameBox = new TextBox
            {
                Header = texts.VapourSynthPreviewSlowPicsCollectionName,
                PlaceholderText = texts.VapourSynthPreviewSlowPicsCollectionPlaceholder,
                Text = defaultCollectionName
            };

            // Editable outputs list (matching VSView outputs dropdown)
            var outputRows = new List<(PreviewExportOutputSpec Spec, string DefaultLabel, CheckBox Check, TextBox NameBox)>();
            var outputsStack = new StackPanel { Spacing = 6 };
            for (var i = 0; i < specs.Count; i++)
            {
                var spec = specs[i];
                var defaultLabel = i < defaultLabels.Count ? defaultLabels[i] : spec.DisplayName;
                var cb = new CheckBox
                {
                    IsChecked = true,
                    MinWidth = 0,
                    VerticalAlignment = VerticalAlignment.Center,
                    Content = $"#{spec.OutputIndex}"
                };
                var nameBox = new TextBox
                {
                    Text = defaultLabel,
                    PlaceholderText = spec.DisplayName,
                    HorizontalAlignment = HorizontalAlignment.Stretch
                };
                cb.Checked += (_, _) => nameBox.IsEnabled = true;
                cb.Unchecked += (_, _) => nameBox.IsEnabled = false;

                var rowGrid = new Grid { ColumnSpacing = 8 };
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                Grid.SetColumn(cb, 0);
                Grid.SetColumn(nameBox, 1);
                rowGrid.Children.Add(cb);
                rowGrid.Children.Add(nameBox);

                outputRows.Add((spec, defaultLabel, cb, nameBox));
                outputsStack.Children.Add(rowGrid);
            }

            var outputsCard = CreateDialogSectionCard(
                texts.VapourSynthPreviewSlowPicsOutputsSection,
                outputsStack);

            // Visibility & metadata card
            var publicCheck = new CheckBox { Content = texts.VapourSynthPreviewSlowPicsPublic, IsChecked = initialPublic };
            var nsfwCheck = new CheckBox { Content = texts.VapourSynthPreviewSlowPicsNsfw, IsChecked = initialNsfw };
            var appendPictTypeCheck = new CheckBox { Content = texts.VapourSynthPreviewSlowPicsAppendPictType, IsChecked = initialAppendPictType };

            var removeAfterBox = new NumberBox
            {
                Header = texts.VapourSynthPreviewSlowPicsRemoveAfter,
                Minimum = 0,
                Maximum = 365,
                Value = initialRemoveAfterDays,
                SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Hidden
            };

            var tmdbBox = new TextBox
            {
                Header = texts.VapourSynthPreviewSlowPicsTmdbId,
                PlaceholderText = texts.VapourSynthPreviewSlowPicsTmdbPlaceholder,
                Text = _slowPicsTmdbId
            };
            var tmdbTypeCombo = new ComboBox
            {
                Header = texts.VapourSynthPreviewSlowPicsTmdbType,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Items = { "TV", "Movie" },
                SelectedIndex = initialTmdbTypeIndex
            };
            var tmdbGrid = new Grid { ColumnSpacing = 8 };
            tmdbGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });
            tmdbGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Grid.SetColumn(tmdbBox, 0);
            Grid.SetColumn(tmdbTypeCombo, 1);
            tmdbGrid.Children.Add(tmdbBox);
            tmdbGrid.Children.Add(tmdbTypeCombo);

            var tagsBox = new TextBox
            {
                Header = texts.VapourSynthPreviewSlowPicsTags,
                Text = initialTagsText,
                IsEnabled = initialPublic
            };
            var loadTagsButton = new Button
            {
                Content = texts.VapourSynthPreviewSlowPicsLoadTags,
                Padding = new Thickness(10, 4, 10, 4),
                IsEnabled = initialPublic
            };
            var tagPickerCombo = new ComboBox
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Visibility = Visibility.Collapsed,
                IsEnabled = initialPublic
            };
            var tagsStatusText = CreateBasketHelpText(string.Empty);
            tagsStatusText.Visibility = Visibility.Collapsed;

            void PopulateTagPicker(IReadOnlyList<SlowPicsTag> tags)
            {
                tagPickerCombo.Items.Clear();
                foreach (var tag in tags)
                {
                    tagPickerCombo.Items.Add(new ComboBoxItem { Content = tag.Label, Tag = tag.Value });
                }

                tagPickerCombo.Visibility = tags.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            }

            if (_cachedSlowPicsTags is { Count: > 0 } cachedTags)
            {
                PopulateTagPicker(cachedTags);
            }

            loadTagsButton.Click += async (_, _) =>
            {
                if (isLoadingTags)
                {
                    return;
                }

                isLoadingTags = true;
                loadTagsButton.IsEnabled = false;
                try
                {
                    var tags = await _slowPicsUploadService.GetTagsAsync(dialogToken);
                    if (dialogToken.IsCancellationRequested)
                    {
                        return;
                    }

                    _cachedSlowPicsTags = tags;
                    PopulateTagPicker(tags);
                    tagsStatusText.Text = texts.VapourSynthPreviewSlowPicsTagsLoaded(tags.Count);
                    tagsStatusText.Visibility = Visibility.Visible;
                }
                catch (OperationCanceledException)
                {
                    return;
                }
                catch (Exception ex)
                {
                    if (!dialogToken.IsCancellationRequested)
                    {
                        tagsStatusText.Text = texts.VapourSynthPreviewSlowPicsTagsFailed(GetWindowOperationErrorDetail(ex));
                        tagsStatusText.Visibility = Visibility.Visible;
                    }
                }
                finally
                {
                    isLoadingTags = false;
                    if (!dialogToken.IsCancellationRequested)
                    {
                        loadTagsButton.IsEnabled = publicCheck.IsChecked == true;
                    }
                }
            };

            tagPickerCombo.SelectionChanged += (_, _) =>
            {
                if (tagPickerCombo.SelectedItem is ComboBoxItem { Tag: string tagValue } && !string.IsNullOrWhiteSpace(tagValue))
                {
                    var existing = ParseSlowPicsTags(tagsBox.Text);
                    if (!existing.Contains(tagValue, StringComparer.OrdinalIgnoreCase))
                    {
                        existing.Add(tagValue);
                        tagsBox.Text = string.Join(", ", existing);
                    }

                    tagPickerCombo.SelectedIndex = -1;
                }
            };

            var tagsRow = new Grid { ColumnSpacing = 8 };
            tagsRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            tagsRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Grid.SetColumn(loadTagsButton, 0);
            Grid.SetColumn(tagPickerCombo, 1);
            tagsRow.Children.Add(loadTagsButton);
            tagsRow.Children.Add(tagPickerCombo);

            var optionsCard = CreateDialogSectionCard(
                texts.VapourSynthPreviewSlowPicsOptionsSection,
                publicCheck,
                nsfwCheck,
                appendPictTypeCheck,
                removeAfterBox,
                tmdbGrid,
                tagsBox,
                tagsRow,
                tagsStatusText);

            var dialog = new ContentDialog
            {
                Title = texts.VapourSynthPreviewSlowPicsDialogTitle,
                XamlRoot = RootLayout.XamlRoot,
                RequestedTheme = RootLayout.ActualTheme,
                PrimaryButtonText = texts.VapourSynthPreviewSlowPicsConfirm,
                CloseButtonText = texts.CancelButton,
                DefaultButton = ContentDialogButton.Primary,
                Content = new ScrollViewer
                {
                    MaxHeight = 560,
                    Padding = new Thickness(0, 0, 12, 0),
                    Content = new StackPanel
                    {
                        Spacing = 12,
                        MinWidth = 440,
                        Children = { accountCard, collectionNameBox, outputsCard, optionsCard }
                    }
                }
            };

            void UpdateUploadDialogState()
            {
                var isPub = publicCheck.IsChecked == true;
                tagsBox.IsEnabled = isPub;
                loadTagsButton.IsEnabled = isPub && !isLoadingTags;
                tagPickerCombo.IsEnabled = isPub;

                var hasOutput = outputRows.Any(r => r.Check.IsChecked == true);
                var removeDaysValid = double.IsInteger(removeAfterBox.Value) && removeAfterBox.Value >= 0;
                dialog.IsPrimaryButtonEnabled = !isSigningIn && hasOutput && removeDaysValid;
            }

            notifyUploadDialogStateChanged = UpdateUploadDialogState;
            publicCheck.Checked += (_, _) => UpdateUploadDialogState();
            publicCheck.Unchecked += (_, _) => UpdateUploadDialogState();
            removeAfterBox.ValueChanged += (_, _) => UpdateUploadDialogState();
            foreach (var row in outputRows)
            {
                row.Check.Checked += (_, _) => UpdateUploadDialogState();
                row.Check.Unchecked += (_, _) => UpdateUploadDialogState();
            }

            UpdateUploadDialogState();

            var dialogResult = await dialog.ShowAsync();
            dialogCts.Cancel();
            if (dialogResult != ContentDialogResult.Primary || !ViewModel.CanExportBasket || _selectedOutputInfo is null || _isLoadingSession)
            {
                return;
            }

            var slowPicsPublic = publicCheck.IsChecked == true;
            var slowPicsNsfw = nsfwCheck.IsChecked == true;
            var slowPicsAppendPictType = appendPictTypeCheck.IsChecked == true;
            var slowPicsRemoveAfterDays = double.IsInteger(removeAfterBox.Value)
                ? Math.Clamp((int)removeAfterBox.Value, 0, 365)
                : 0;
            _slowPicsTmdbId = tmdbBox.Text?.Trim() ?? string.Empty;
            var slowPicsTmdbType = tmdbTypeCombo.SelectedIndex == 1 ? "Movie" : "TV";
            var slowPicsTagsText = tagsBox.Text?.Trim() ?? string.Empty;

            SaveSlowPicsPreferences(new SlowPicsPreferences(
                PublicByDefault: slowPicsPublic,
                NsfwByDefault: slowPicsNsfw,
                AppendPictureTypeToImageName: slowPicsAppendPictType,
                RemoveAfterDays: slowPicsRemoveAfterDays,
                DefaultTmdbType: slowPicsTmdbType,
                DefaultTags: slowPicsTagsText,
                BrowserId: persistedBrowserId ?? string.Empty));

            var chosenOutputs = outputRows
                .Where(r => r.Check.IsChecked == true)
                .Select(r => (
                    r.Spec,
                    Label: string.IsNullOrWhiteSpace(r.NameBox.Text) ? r.DefaultLabel : r.NameBox.Text.Trim()))
                .ToArray();
            if (chosenOutputs.Length == 0)
            {
                return;
            }

            var collectionName = string.IsNullOrWhiteSpace(collectionNameBox.Text)
                ? defaultCollectionName
                : collectionNameBox.Text.Trim();
            var tmdbFormatted = FormatSlowPicsTmdbId(_slowPicsTmdbId, slowPicsTmdbType == "Movie" ? "MOVIE" : "TV");
            var tags = slowPicsPublic ? ParseSlowPicsTags(slowPicsTagsText) : [];
            var primaryOutput = _selectedOutputInfo;
            var bookmarks = ViewModel.BookmarkedFrames.ToArray();

            StopPlayback();
            ViewModel.IsExportBusy = true;
            _basketExportCts?.Cancel();
            _basketExportCts?.Dispose();
            _basketExportCts = CancellationTokenSource.CreateLinkedTokenSource(_previewLifetimeToken);
            var uploadToken = _basketExportCts.Token;
            var tempDir = Path.Combine(Path.GetTempPath(), "FlowEncode", $"slowpics-{CreateComparisonExportStamp()}");

            try
            {
                Directory.CreateDirectory(tempDir);
                var includeFrameInfo = ViewModel.IncludeBasketExportFrameInfo;
                var exportItems = new List<PreviewExportFrameRequestItem>(bookmarks.Length * chosenOutputs.Length);
                var sourceImageBuilders = chosenOutputs.Select(_ => new List<SlowPicsComparisonImage>(bookmarks.Length)).ToArray();

                for (var frameIdx = 0; frameIdx < bookmarks.Length; frameIdx++)
                {
                    var bookmark = bookmarks[frameIdx];
                    for (var outIdx = 0; outIdx < chosenOutputs.Length; outIdx++)
                    {
                        var (spec, label) = chosenOutputs[outIdx];
                        var outputInfo = ViewModel.Outputs.FirstOrDefault(o => o.Info.Index == spec.OutputIndex)?.Info ?? primaryOutput;
                        var targetFrame = spec.OutputIndex == primaryOutput.Index
                            ? Math.Clamp(bookmark.FrameNumber, 0, Math.Max(0, outputInfo.TotalFrames - 1))
                            : PreviewCompareCoordinator.ResolveSecondaryFrameNumber(
                                primaryOutput,
                                outputInfo,
                                bookmark.FrameNumber,
                                ViewModel.SelectedOutputSyncMode?.Value,
                                ViewModel.IsTimelineTimeMode,
                                spec.FrameOffset);

                        var fileName = $"{frameIdx:000}_{outIdx:00}_{targetFrame:000000}.png";
                        var fullPath = Path.Combine(tempDir, fileName);

                        exportItems.Add(new PreviewExportFrameRequestItem(
                            bookmark.FrameNumber,
                            bookmark.Label,
                            spec.OutputIndex,
                            label,
                            targetFrame,
                            fullPath,
                            spec.SubpixelOffsetX,
                            spec.SubpixelOffsetY,
                            includeFrameInfo ? label : null));
                    }
                }

                SetBasketExportStatus(texts.VapourSynthPreviewBasketExportingStatus(exportItems.Count));
                var exportResult = await _previewService.ExportFramesAsync(exportItems, CreateCleanExportRenderOptions(), uploadToken);

                var itemCursor = 0;
                for (var frameIdx = 0; frameIdx < bookmarks.Length; frameIdx++)
                {
                    var bookmark = bookmarks[frameIdx];
                    var groupLabel = $"{bookmark.Timecode} / {bookmark.FrameNumber}";
                    for (var outIdx = 0; outIdx < chosenOutputs.Length; outIdx++)
                    {
                        var item = exportItems[itemCursor];
                        var exportedType = exportResult.FrameTypes is not null && itemCursor < exportResult.FrameTypes.Count
                            ? exportResult.FrameTypes[itemCursor]
                            : null;
                        var pictType = exportedType ?? (item.OutputIndex == primaryOutput.Index ? bookmark.PictureType : null);
                        sourceImageBuilders[outIdx].Add(new SlowPicsComparisonImage(
                            item.FilePath,
                            item.TargetFrameNumber,
                            bookmark.Timecode,
                            pictType,
                            groupLabel));
                        itemCursor++;
                    }
                }

                var slowPicsSources = chosenOutputs
                    .Select((entry, idx) => new SlowPicsComparisonSource(entry.Label, sourceImageBuilders[idx]))
                    .ToArray();

                var uploadRequest = new SlowPicsUploadRequest(
                    CollectionName: collectionName,
                    Sources: slowPicsSources,
                    IsPublic: slowPicsPublic,
                    IsNsfw: slowPicsNsfw,
                    RemoveAfterDays: slowPicsRemoveAfterDays,
                    TmdbId: tmdbFormatted,
                    Tags: tags,
                    AppendPictureTypeToImageName: slowPicsAppendPictType,
                    BrowserId: persistedBrowserId);

                var progress = new Progress<SlowPicsUploadProgress>(p =>
                {
                    var statusText = p.Stage switch
                    {
                        SlowPicsUploadStage.PreparingSession => texts.VapourSynthPreviewSlowPicsPreparingStatus,
                        SlowPicsUploadStage.HashingImages => texts.VapourSynthPreviewSlowPicsHashingStatus,
                        SlowPicsUploadStage.CreatingComparison => texts.VapourSynthPreviewSlowPicsCreatingStatus,
                        SlowPicsUploadStage.UploadingImages => texts.VapourSynthPreviewSlowPicsUploadingStatus(p.CompletedImages, p.TotalImages),
                        _ => null
                    };
                    if (!string.IsNullOrWhiteSpace(statusText))
                    {
                        SetBasketExportStatus(statusText);
                    }
                });

                var uploadResult = await _slowPicsUploadService.UploadAsync(uploadRequest, progress, uploadToken);
                if (!string.IsNullOrWhiteSpace(uploadResult.BrowserId)
                    && !string.Equals(uploadResult.BrowserId, persistedBrowserId, StringComparison.Ordinal))
                {
                    SaveSlowPicsPreferences(new SlowPicsPreferences(
                        PublicByDefault: slowPicsPublic,
                        NsfwByDefault: slowPicsNsfw,
                        AppendPictureTypeToImageName: slowPicsAppendPictType,
                        RemoveAfterDays: slowPicsRemoveAfterDays,
                        DefaultTmdbType: slowPicsTmdbType,
                        DefaultTags: slowPicsTagsText,
                        BrowserId: uploadResult.BrowserId));
                }

                ViewModel.LastSlowPicsUrl = uploadResult.CollectionUrl;
                var totalUploaded = uploadResult.UploadedImages + uploadResult.SkippedImages;
                var doneStatus = uploadResult.UploadedAsSignedInUser && !string.IsNullOrWhiteSpace(uploadResult.SignedInUsername)
                    ? texts.VapourSynthPreviewSlowPicsUploadedSignedInStatus(uploadResult.SignedInUsername, totalUploaded, uploadResult.CollectionUrl)
                    : texts.VapourSynthPreviewSlowPicsUploadedStatus(totalUploaded, uploadResult.CollectionUrl);
                if (exportResult.SkippedFrameInfoCount > 0)
                {
                    doneStatus = $"{doneStatus}\n{texts.VapourSynthPreviewBasketSkippedFrameInfoNote}";
                }
                SetBasketExportStatus(doneStatus);
            }
            catch (OperationCanceledException) when (!_previewLifetimeToken.IsCancellationRequested)
            {
                if (!_previewService.HasActiveSession && !_isClosed)
                {
                    await LoadSessionAsync(preserveCurrentFrame: true);
                }

                SetBasketExportStatus(texts.VapourSynthPreviewCancelledStatus);
            }
            catch (SlowPicsSessionExpiredException ex)
            {
                LogWindowOperationFailure(nameof(UploadSlowPicsButton_Click), ex);
                SetBasketExportStatus(texts.VapourSynthPreviewSlowPicsSessionExpiredStatus(ex.HadSavedCredentials));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogWindowOperationFailure(nameof(UploadSlowPicsButton_Click), ex);
                SetBasketExportStatus(texts.VapourSynthPreviewSlowPicsFailedStatus(GetWindowOperationErrorDetail(ex)));
            }
            finally
            {
                ViewModel.IsExportBusy = false;
                TryDeleteDirectoryQuietly(tempDir);
            }
        });
    }

    private void SaveSlowPicsPreferences(SlowPicsPreferences preferences)
    {
        try
        {
            var current = _settingsService.Load();
            _settingsService.Save(current with { SlowPicsPreferences = preferences });
        }
        catch (Exception ex)
        {
            LogWindowOperationFailure(nameof(SaveSlowPicsPreferences), ex);
        }
    }

    private void CopySlowPicsUrlButton_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(ViewModel.LastSlowPicsUrl))
        {
            return;
        }

        CopyTextToClipboardWithStatus(ViewModel.LastSlowPicsUrl, ViewModel.Texts.VapourSynthPreviewSlowPicsCopiedStatus);
    }

    private void OpenSlowPicsUrlButton_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(ViewModel.LastSlowPicsUrl))
        {
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo(ViewModel.LastSlowPicsUrl) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            LogWindowOperationFailure(nameof(OpenSlowPicsUrlButton_Click), ex);
            SetBasketExportStatus(ViewModel.Texts.VapourSynthPreviewBasketOpenFailedStatus(GetWindowOperationErrorDetail(ex)));
        }
    }

    private int InsertBasketFrames(
        VapourSynthPreviewOutputInfo output,
        IEnumerable<(int FrameNumber, PreviewBasketFrameMetadata? Metadata)> frames)
    {
        var bookmarks = ViewModel.BookmarkedFrames;
        var addedCount = 0;
        foreach (var (frame, metadata) in frames.OrderBy(static item => item.FrameNumber))
        {
            if (frame < 0 || frame >= output.TotalFrames)
            {
                continue;
            }

            var insertIndex = 0;
            while (insertIndex < bookmarks.Count && bookmarks[insertIndex].FrameNumber < frame)
            {
                insertIndex++;
            }

            if (insertIndex < bookmarks.Count && bookmarks[insertIndex].FrameNumber == frame)
            {
                if (metadata is not null && string.IsNullOrWhiteSpace(bookmarks[insertIndex].BadgeText))
                {
                    bookmarks[insertIndex] = CreateBasketFrameItem(frame, output, metadata);
                }

                continue;
            }

            bookmarks.Insert(insertIndex, CreateBasketFrameItem(frame, output, metadata));
            addedCount++;
        }

        return addedCount;
    }

    private string ResolvePreviewComparisonSyncMode()
    {
        var raw = ViewModel.SelectedOutputSyncMode?.Value;
        if (string.Equals(raw, "frame", StringComparison.OrdinalIgnoreCase))
        {
            return "frame";
        }

        if (string.Equals(raw, "timeline", StringComparison.OrdinalIgnoreCase) && !ViewModel.IsTimelineTimeMode)
        {
            return "frame";
        }

        return "time";
    }

    private static string BuildDefaultSlowPicsCollectionName(string? baseDocumentName, IReadOnlyList<string> labels)
    {
        var vsNames = labels.Count >= 2 ? string.Join(" vs ", labels.Take(4)) : labels.FirstOrDefault() ?? string.Empty;
        var cleanBase = string.IsNullOrWhiteSpace(baseDocumentName) ? string.Empty : Path.GetFileNameWithoutExtension(baseDocumentName.Trim());
        if (!string.IsNullOrWhiteSpace(cleanBase) && !string.IsNullOrWhiteSpace(vsNames))
        {
            return $"{cleanBase} - {vsNames}";
        }

        if (!string.IsNullOrWhiteSpace(cleanBase))
        {
            return cleanBase;
        }

        return string.IsNullOrWhiteSpace(vsNames) ? "Comparison" : vsNames;
    }

    private static string? FormatSlowPicsTmdbId(string? rawId, string mediaType)
    {
        if (string.IsNullOrWhiteSpace(rawId))
        {
            return null;
        }

        var trimmed = rawId.Trim();
        if (trimmed.StartsWith("TV_", StringComparison.OrdinalIgnoreCase)
            || trimmed.StartsWith("MOVIE_", StringComparison.OrdinalIgnoreCase))
        {
            return trimmed.ToUpperInvariant();
        }

        return $"{mediaType.ToUpperInvariant()}_{trimmed}";
    }

    private static List<string> ParseSlowPicsTags(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return [];
        }

        return raw.Split([',', '，', ';', '；'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static void TryDeleteDirectoryQuietly(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch
        {
        }
    }

    private Border CreateDialogSectionCard(string title, params UIElement[] children)
    {
        var stack = new StackPanel { Spacing = 8 };
        if (!string.IsNullOrWhiteSpace(title))
        {
            stack.Children.Add(new TextBlock
            {
                Text = title,
                FontSize = 13,
                FontWeight = FontWeights.SemiBold
            });
        }

        foreach (var child in children)
        {
            stack.Children.Add(child);
        }

        var border = new Border
        {
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(12),
            Child = stack
        };

        if (TryResolveThemeBrush("CardAltBrush") is { } bg)
        {
            border.Background = bg;
        }

        if (TryResolveThemeBrush("CardBorderBrush") is { } stroke)
        {
            border.BorderBrush = stroke;
        }

        return border;
    }

    private Brush? TryResolveThemeBrush(string key)
    {
        var themeKey = RootLayout.ActualTheme == ElementTheme.Dark ? "Dark" : "Light";
        if (Microsoft.UI.Xaml.Application.Current?.Resources is { } appResources)
        {
            foreach (var dict in appResources.MergedDictionaries)
            {
                if (dict.ThemeDictionaries.TryGetValue(themeKey, out var themeObj)
                    && themeObj is ResourceDictionary themeDict
                    && themeDict.TryGetValue(key, out var themedVal)
                    && themedVal is Brush themedBrush)
                {
                    return themedBrush;
                }
            }

            if (appResources.TryGetValue(key, out var appVal) && appVal is Brush appBrush)
            {
                return appBrush;
            }
        }

        if (RootLayout.Resources.TryGetValue(key, out var local) && local is Brush localBrush)
        {
            return localBrush;
        }

        return null;
    }

    private static Grid CreateEqualColumnGrid(int columns, double columnSpacing)
    {
        var grid = new Grid { ColumnSpacing = columnSpacing };
        for (var i = 0; i < columns; i++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        }

        return grid;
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

    private TextBlock CreateBasketHelpText(string text)
    {
        var tb = new TextBlock
        {
            Text = text,
            TextWrapping = TextWrapping.Wrap,
            FontSize = 12
        };
        if (TryResolveThemeBrush("SubtleTextBrush") is { } brush)
        {
            tb.Foreground = brush;
        }

        return tb;
    }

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
