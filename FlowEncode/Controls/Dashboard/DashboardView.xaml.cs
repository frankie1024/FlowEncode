using System;
using System.Buffers;
using System.ComponentModel;
using System.Linq;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading;
using System.Threading.Tasks;
using FlowEncode.Controls.Shared;
using FlowEncode.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;

namespace FlowEncode.Controls.Dashboard;

public sealed partial class DashboardView : UserControl
{
    private const int DashboardCardCount = 6;
    private static readonly TimeSpan HeroBackdropResizeDelay = TimeSpan.FromMilliseconds(60);
    private double _lastWidth;
    private DashboardViewModel? _subscribedViewModel;
    private ElementTheme? _renderedGlowTheme;
    private int _renderedGlowWidth;
    private int _renderedGlowHeight;
    private double _renderedGlowScale;
    private ElementTheme? _pendingGlowTheme;
    private int _pendingGlowWidth;
    private int _pendingGlowHeight;
    private double _pendingGlowScale;
    private int _glowRenderVersion;
    private bool _isMotionPolicySubscribed;
    private DispatcherTimer? _heroResizeTimer;
    private XamlRoot? _subscribedXamlRoot;

    internal IDashboardViewHost? Host { get; set; }

    public DashboardView()
    {
        InitializeComponent();
        SizeChanged += DashboardView_SizeChanged;
        DashboardScroller.SizeChanged += DashboardScroller_SizeChanged;
        DashboardCardGrid.SizeChanged += (_, _) => UpdateCardDensity();
        DashboardRootGrid.SizeChanged += DashboardRootGrid_SizeChanged;
        DataContextChanged += DashboardView_DataContextChanged;
        ActualThemeChanged += (_, _) => UpdateHeroSunriseGlow(forceExact: true);
        Loaded += DashboardView_Loaded;
        Unloaded += DashboardView_Unloaded;
    }

    private void DashboardView_Loaded(object sender, RoutedEventArgs e)
    {
        AttachViewModel(DataContext as DashboardViewModel);
        AttachXamlRoot(XamlRoot);
        if (!_isMotionPolicySubscribed)
        {
            UiMotionPolicy.SettingsChanged += UiMotionPolicy_SettingsChanged;
            _isMotionPolicySubscribed = true;
        }
        UpdateStatusVisualStates();
        UpdateHeroSunriseGlow(forceExact: true);
    }

    private void DashboardView_Unloaded(object sender, RoutedEventArgs e)
    {
        Interlocked.Increment(ref _glowRenderVersion);
        ClearPendingGlowSpec();
        if (_isMotionPolicySubscribed)
        {
            UiMotionPolicy.SettingsChanged -= UiMotionPolicy_SettingsChanged;
            _isMotionPolicySubscribed = false;
        }
        AttachViewModel(null);
        AttachXamlRoot(null);
        StopHeroResizeTimer();
    }

    private void ClearPendingGlowSpec()
    {
        _pendingGlowTheme = null;
        _pendingGlowWidth = 0;
        _pendingGlowHeight = 0;
        _pendingGlowScale = 0;
    }

    private void UiMotionPolicy_SettingsChanged(object? sender, EventArgs e)
    {
        _ = DispatcherQueue.TryEnqueue(() => UpdateHeroSunriseGlow(forceExact: true));
    }

    private void AttachXamlRoot(XamlRoot? root)
    {
        if (ReferenceEquals(_subscribedXamlRoot, root))
        {
            return;
        }

        if (_subscribedXamlRoot is not null)
        {
            _subscribedXamlRoot.Changed -= XamlRoot_Changed;
        }

        _subscribedXamlRoot = root;
        if (_subscribedXamlRoot is not null)
        {
            _subscribedXamlRoot.Changed += XamlRoot_Changed;
        }
    }

    private void XamlRoot_Changed(XamlRoot sender, XamlRootChangedEventArgs args)
    {
        var scale = sender.RasterizationScale;
        if (Math.Abs(_renderedGlowScale - scale) > 0.001)
        {
            UpdateHeroSunriseGlow(forceExact: true);
        }
    }

    private void DashboardRootGrid_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        UpdateHeroSunriseGlow(forceExact: false);
    }

    private void DashboardView_DataContextChanged(FrameworkElement sender, DataContextChangedEventArgs args)
    {
        AttachViewModel(args.NewValue as DashboardViewModel);
        UpdateStatusVisualStates();
    }

    private void AttachViewModel(DashboardViewModel? viewModel)
    {
        if (ReferenceEquals(_subscribedViewModel, viewModel))
        {
            return;
        }

        if (_subscribedViewModel is not null)
        {
            _subscribedViewModel.PropertyChanged -= ViewModel_PropertyChanged;
        }

        _subscribedViewModel = viewModel;
        if (_subscribedViewModel is not null)
        {
            _subscribedViewModel.PropertyChanged += ViewModel_PropertyChanged;
        }
    }

    private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName)
            || e.PropertyName is nameof(DashboardViewModel.DashboardBluRayDemuxPresentationState)
                or nameof(DashboardViewModel.DashboardOverviewPresentationState)
                or nameof(DashboardViewModel.DashboardAudioProcessingPresentationState)
                or nameof(DashboardViewModel.DashboardAutoCompressionPresentationState))
        {
            UpdateStatusVisualStates();
        }
    }

    private void UpdateStatusVisualStates()
    {
        var vm = _subscribedViewModel;
        ApplyCardStatusState("Demux", vm?.DashboardBluRayDemuxPresentationState ?? TaskPresentationState.Idle);
        ApplyCardStatusState("Overview", vm?.DashboardOverviewPresentationState ?? TaskPresentationState.Idle);
        ApplyCardStatusState("Audio", vm?.DashboardAudioProcessingPresentationState ?? TaskPresentationState.Idle);
        ApplyCardStatusState("Auto", vm?.DashboardAutoCompressionPresentationState ?? TaskPresentationState.Idle);
    }

    private void ApplyCardStatusState(string prefix, TaskPresentationState state)
    {
        var suffix = state switch
        {
            TaskPresentationState.Running or TaskPresentationState.Canceling => "Running",
            TaskPresentationState.Completed => "Completed",
            TaskPresentationState.Failed => "Failed",
            TaskPresentationState.Cancelled => "Cancelled",
            _ => "Idle"
        };
        VisualStateManager.GoToState(this, prefix + suffix, false);
    }

    public void ApplyLayout(double width, Thickness contentPadding)
    {
        if (width <= 0)
        {
            return;
        }

        _lastWidth = width;
        DashboardContentStack.Padding = contentPadding;
        DashboardContentStack.RowSpacing = UiTokens.SpacingL;
        DashboardHeroCard.Padding = new Thickness(0);
        DashboardHeroGrid.Padding = width < 1100
            ? new Thickness(20, 16, 20, 16)
            : new Thickness(28, 20, 28, 20);
        DashboardHeroCard.MinHeight = width < 1100 ? 128 : 148;
        DashboardHeaderTitle.FontSize = width < 1100 ? 30 : 38;
        DashboardHeaderPanel.MaxWidth = width < 1100 ? 720 : 960;
        DashboardHeaderPanel.Margin = new Thickness(0);
        DashboardHeroGrid.ColumnSpacing = width < 760
            ? 0
            : width < 1100 ? UiTokens.SpacingL : UiTokens.SpacingXL;

        var dashboardHeroIconSize = width < 1100 ? 96 : 112;
        DashboardHeroIconFrame.Width = dashboardHeroIconSize;
        DashboardHeroIconFrame.Height = dashboardHeroIconSize;
        DashboardHeroIconFrame.Visibility = width < 760 ? Visibility.Collapsed : Visibility.Visible;

        ApplyDashboardCardLayout(width);
    }

    private void DashboardView_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        RefreshCardLayout();
    }

    private void DashboardScroller_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        RefreshCardLayout();
    }

    private void RefreshCardLayout()
    {
        if (_lastWidth > 0)
        {
            ApplyDashboardCardLayout(_lastWidth);
        }
    }

    private void ApplyDashboardCardLayout(double width)
    {
        var columnCount = width >= 960
            ? 3
            : width >= 700
                ? 2
                : 1;
        var rowCount = (int)Math.Ceiling((double)DashboardCardCount / columnCount);
        var rowSpacing = UiTokens.SpacingL;

        DashboardCardGrid.ColumnSpacing = columnCount == 1 ? 0 : rowSpacing;
        DashboardCardGrid.RowSpacing = rowSpacing;
        if (DashboardCardGrid.ColumnDefinitions.Count != columnCount)
        {
            DashboardCardGrid.ColumnDefinitions.Clear();
            DashboardCardGrid.ColumnDefinitions.Add(DashboardPrimaryColumn);
            if (columnCount >= 2) DashboardCardGrid.ColumnDefinitions.Add(DashboardSecondaryColumn);
            if (columnCount >= 3) DashboardCardGrid.ColumnDefinitions.Add(DashboardTertiaryColumn);
        }
        DashboardPrimaryColumn.Width = new GridLength(1, GridUnitType.Star);
        DashboardSecondaryColumn.Width = columnCount >= 2
            ? new GridLength(1, GridUnitType.Star)
            : new GridLength(0);
        DashboardTertiaryColumn.Width = columnCount >= 3
            ? new GridLength(1, GridUnitType.Star)
            : new GridLength(0);

        var cardHeight = columnCount >= 3 ? 176 : 184;
        DashboardDemuxButton.MinHeight = cardHeight;
        DashboardVsScopeButton.MinHeight = cardHeight;
        DashboardVideoEncodeButton.MinHeight = cardHeight;
        DashboardAudioButton.MinHeight = cardHeight;
        DashboardAutoCompressionButton.MinHeight = cardHeight;
        DashboardSettingsButton.MinHeight = cardHeight;

        // Constrain DashboardScroller synchronously in multi-column layouts only when the viewport
        // can comfortably host all rows without squeezing card icons or descriptions.
        var heroMinHeight = width < 1100 ? 128 : 148;
        var verticalPadding = DashboardContentStack.Padding.Top + DashboardContentStack.Padding.Bottom;
        var minViewportHeightForStretch = heroMinHeight
            + rowSpacing
            + rowCount * cardHeight
            + Math.Max(0, rowCount - 1) * rowSpacing
            + verticalPadding;
        var stretchToViewport = columnCount > 1
            && (DashboardScroller.ActualHeight <= 0 || DashboardScroller.ActualHeight >= minViewportHeightForStretch);
        DashboardScroller.VerticalScrollBarVisibility = stretchToViewport
            ? ScrollBarVisibility.Disabled
            : ScrollBarVisibility.Auto;
        DashboardScroller.VerticalScrollMode = stretchToViewport
            ? ScrollMode.Disabled
            : ScrollMode.Auto;
        DashboardContentStack.MinHeight = 0;
        ConfigureDashboardRows(rowCount, stretchToViewport);

        ArrangeDashboardCard(DashboardDemuxButton, 0, columnCount);
        ArrangeDashboardCard(DashboardVsScopeButton, 1, columnCount);
        ArrangeDashboardCard(DashboardVideoEncodeButton, 2, columnCount);
        ArrangeDashboardCard(DashboardAudioButton, 3, columnCount);
        ArrangeDashboardCard(DashboardAutoCompressionButton, 4, columnCount);
        ArrangeDashboardCard(DashboardSettingsButton, 5, columnCount);
        UpdateCardDensity();
    }

    private static void ArrangeDashboardCard(FrameworkElement card, int index, int columnCount)
    {
        Grid.SetRow(card, index / columnCount);
        Grid.SetColumn(card, index % columnCount);
    }

    private void UpdateCardDensity()
    {
        foreach (var card in new[] { DashboardDemuxButton, DashboardVsScopeButton, DashboardVideoEncodeButton,
                     DashboardAudioButton, DashboardAutoCompressionButton, DashboardSettingsButton })
        {
            if (card.Content is not Grid content || card.ActualWidth <= 0 || card.ActualHeight <= 0) continue;

            var scale = Math.Clamp(Math.Min(card.ActualWidth / 360, card.ActualHeight / 220), 1, 1.6);
            var textScale = Math.Sqrt(scale);
            var isCompactHeight = card.ActualHeight < 210;
            var isSpaciousHeight = card.ActualHeight >= 245;
            var badgeSize = 44 * scale;

            card.Padding = isCompactHeight
                ? new Thickness(16, 14, 16, 14)
                : new Thickness(UiTokens.CardPadding.Left * scale);
            content.RowSpacing = isCompactHeight
                ? UiTokens.SpacingS
                : UiTokens.SpacingM * scale;

            // Always guarantee full icon badge height (never clip the top of the badge on compact 2x3 layouts),
            // while still centering the icon+title block vertically on tall spacious cards.
            content.RowDefinitions[0].MinHeight = Math.Ceiling(badgeSize);
            content.RowDefinitions[0].Height = isSpaciousHeight
                ? new GridLength(1, GridUnitType.Star)
                : GridLength.Auto;
            content.RowDefinitions[1].Height = GridLength.Auto;
            content.RowDefinitions[2].MinHeight = 20;
            content.RowDefinitions[2].Height = new GridLength(1, GridUnitType.Star);

            var iconHost = content.Children.OfType<FrameworkElement>().FirstOrDefault(child => Grid.GetRow(child) == 0);
            if (iconHost is not null)
            {
                iconHost.VerticalAlignment = isSpaciousHeight ? VerticalAlignment.Bottom : VerticalAlignment.Top;
                var badge = iconHost as Border ?? (iconHost as Grid)?.Children.OfType<Border>().FirstOrDefault(child => Grid.GetColumn(child) == 0);
                if (badge is not null)
                {
                    badge.Width = badge.Height = badgeSize;
                    badge.CornerRadius = new CornerRadius(Math.Round(10 * scale));
                    if (badge.Child is Viewbox badgeIcon)
                    {
                        badgeIcon.Width = badgeIcon.Height = 22 * scale;
                    }
                }
                else
                {
                    var icon = iconHost as Viewbox ?? (iconHost as Grid)?.Children.OfType<Viewbox>().FirstOrDefault();
                    if (icon is not null) icon.Width = icon.Height = 28 * scale;
                }
            }
            var description = content.Children.OfType<StackPanel>().FirstOrDefault(child => Grid.GetRow(child) == 1);
            if (description is not null)
            {
                description.Spacing = isCompactHeight ? UiTokens.SpacingXS : UiTokens.SpacingS * scale;
                var text = description.Children.OfType<TextBlock>().ToArray();
                if (text.Length > 0) text[0].FontSize = (isCompactHeight ? 20 : 22) * textScale;
                if (text.Length > 1) text[1].FontSize = (isCompactHeight ? 13 : 14) * textScale;
            }
            var footer = content.Children.OfType<FrameworkElement>().FirstOrDefault(child => Grid.GetRow(child) == 2);
            if (footer is not null) footer.VerticalAlignment = VerticalAlignment.Bottom;
        }
    }

    private void ConfigureDashboardRows(int visibleRows, bool stretch)
    {
        var rowHeights = new[]
        {
            DashboardRow0,
            DashboardRow1,
            DashboardRow2,
            DashboardRow3,
            DashboardRow4,
            DashboardRow5
        };

        // Zero-height definitions still contribute Grid.RowSpacing in WinUI.
        if (DashboardCardGrid.RowDefinitions.Count != visibleRows)
        {
            DashboardCardGrid.RowDefinitions.Clear();
            for (var index = 0; index < visibleRows; index++)
            {
                DashboardCardGrid.RowDefinitions.Add(rowHeights[index]);
            }
        }

        for (var index = 0; index < rowHeights.Length; index++)
        {
            rowHeights[index].Height = index < visibleRows
                ? stretch
                    ? new GridLength(1, GridUnitType.Star)
                    : GridLength.Auto
                : new GridLength(0);
        }
    }

    private void UpdateHeroSunriseGlow(bool forceExact)
    {
        if (UiMotionPolicy.IsHighContrastEnabled())
        {
            Interlocked.Increment(ref _glowRenderVersion);
            ClearPendingGlowSpec();
            StopHeroResizeTimer();
            HeroSunriseGlowLayer.Visibility = Visibility.Collapsed;
            HeroSunriseGlowBrush.ImageSource = null;
            _renderedGlowTheme = null;
            _renderedGlowWidth = 0;
            _renderedGlowHeight = 0;
            _renderedGlowScale = 0;
            return;
        }

        var logicalW = DashboardRootGrid.ActualWidth;
        var logicalH = DashboardRootGrid.ActualHeight;
        if (logicalW < 1 || logicalH < 1)
        {
            return;
        }

        var scale = XamlRoot?.RasterizationScale ?? 1.0;
        if (scale <= 0 || !double.IsFinite(scale))
        {
            scale = 1.0;
        }

        var pxW = Math.Clamp((int)Math.Round(logicalW * scale), 1, 4096);
        var pxH = Math.Clamp((int)Math.Round(logicalH * scale), 1, 2560);
        var theme = ActualTheme;

        var matchesRendered = HeroSunriseGlowBrush.ImageSource is not null
            && _renderedGlowWidth == pxW
            && _renderedGlowHeight == pxH
            && _renderedGlowTheme == theme
            && Math.Abs(_renderedGlowScale - scale) <= 0.001;
        var matchesPending = _pendingGlowWidth == pxW
            && _pendingGlowHeight == pxH
            && _pendingGlowTheme == theme
            && Math.Abs(_pendingGlowScale - scale) <= 0.001;

        var mustRebuildNow = HeroSunriseGlowBrush.ImageSource is null
            || forceExact
            || _renderedGlowTheme != theme
            || Math.Abs(_renderedGlowScale - scale) > 0.001;

        if (mustRebuildNow)
        {
            StopHeroResizeTimer();
            if (!matchesRendered && !matchesPending)
            {
                _pendingGlowWidth = pxW;
                _pendingGlowHeight = pxH;
                _pendingGlowScale = scale;
                _pendingGlowTheme = theme;
                StartHeroSunriseGlowRender(pxW, pxH, scale, theme);
            }
        }
        else if (!matchesRendered && !matchesPending)
        {
            // During live window drag-resize, let ImageBrush stretch the cached bitmap at 0 ms cost
            // and snap to an exact 1:1 physical-pixel dithered bitmap 60 ms after resizing settles.
            ScheduleHeroResizeRebuild();
        }
    }

    private void StartHeroSunriseGlowRender(int width, int height, double scale, ElementTheme theme)
    {
        var version = Interlocked.Increment(ref _glowRenderVersion);
        var isLight = theme == ElementTheme.Light;
        var byteLength = width * height * 4;

        _ = Task.Run(() =>
        {
            var pixels = ArrayPool<byte>.Shared.Rent(byteLength);
            var handedOff = false;
            try
            {
                if (Volatile.Read(ref _glowRenderVersion) != version)
                {
                    return;
                }

                RenderHeroSunriseGlowPixels(pixels, width, height, scale, isLight);
                if (Volatile.Read(ref _glowRenderVersion) != version)
                {
                    return;
                }

                handedOff = DispatcherQueue.TryEnqueue(() =>
                {
                    try
                    {
                        if (Volatile.Read(ref _glowRenderVersion) != version || UiMotionPolicy.IsHighContrastEnabled())
                        {
                            return;
                        }

                        var bitmap = new WriteableBitmap(width, height);
                        using (var stream = bitmap.PixelBuffer.AsStream())
                        {
                            stream.Write(pixels, 0, byteLength);
                        }

                        bitmap.Invalidate();
                        HeroSunriseGlowLayer.Visibility = Visibility.Visible;
                        HeroSunriseGlowBrush.ImageSource = bitmap;
                        _renderedGlowWidth = width;
                        _renderedGlowHeight = height;
                        _renderedGlowScale = scale;
                        _renderedGlowTheme = theme;
                        ClearPendingGlowSpec();
                    }
                    finally
                    {
                        ArrayPool<byte>.Shared.Return(pixels);
                    }
                });
            }
            finally
            {
                if (!handedOff)
                {
                    ArrayPool<byte>.Shared.Return(pixels);
                }
            }
        });
    }

    private void ScheduleHeroResizeRebuild()
    {
        if (_heroResizeTimer is null)
        {
            _heroResizeTimer = new DispatcherTimer { Interval = HeroBackdropResizeDelay };
            _heroResizeTimer.Tick += HeroResizeTimer_Tick;
        }

        _heroResizeTimer.Stop();
        _heroResizeTimer.Start();
    }

    private void HeroResizeTimer_Tick(object? sender, object e)
    {
        _heroResizeTimer?.Stop();
        UpdateHeroSunriseGlow(forceExact: true);
    }

    private void StopHeroResizeTimer()
    {
        if (_heroResizeTimer is not null)
        {
            _heroResizeTimer.Stop();
            _heroResizeTimer.Tick -= HeroResizeTimer_Tick;
            _heroResizeTimer = null;
        }
    }

    /// <summary>
    /// Renders an opaque 1:1 physical-pixel full-Dashboard atmospheric backdrop radiating diagonally
    /// from the top-right Hammer sun emblem across the Hero and module cards, using independent per-channel
    /// R/G/B perturbed-threshold serpentine Floyd-Steinberg error diffusion on a background thread
    /// with pooled buffers to avoid LOH allocations and UI-thread stalls.
    /// </summary>
    private static void RenderHeroSunriseGlowPixels(byte[] pixels, int width, int height, double scale, bool isLight)
    {
        float topR, topG, topB;
        float botR, botG, botB;
        float broadR, broadG, broadB, broadAlpha;
        float coreR, coreG, coreB, coreAlpha;

        if (isLight)
        {
            // Warm-paper surface matching VSScope Light: #FBF9F5 -> #F6F3EE with diagonal sunrise warmth
            topR = 0xFB; topG = 0xF9; topB = 0xF5;
            botR = 0xF6; botG = 0xF3; botB = 0xEE;
            broadR = 0xB7; broadG = 0x61; broadB = 0x24; broadAlpha = 0.09f;
            coreR = 0xC9; coreG = 0x6E; coreB = 0x2D; coreAlpha = 0.08f;
        }
        else
        {
            // Deep-slate surface matching VSScope Dark: #182026 -> #14181B with diagonal sunrise radiance
            topR = 0x18; topG = 0x20; topB = 0x26;
            botR = 0x14; botG = 0x18; botB = 0x1B;
            broadR = 0xEF; broadG = 0x84; broadB = 0x51; broadAlpha = 0.11f;
            coreR = 0xF5; coreG = 0x9B; coreB = 0x5E; coreAlpha = 0.10f;
        }

        // Anchor origin right behind the top-right Hammer sun emblem so radiance sweeps diagonally
        // across the Hero and upper/right module cards while leaving the left/bottom-left calm and deep.
        var cx = width - MathF.Min(width * 0.08f, (float)(104.0 * scale));
        var cy = MathF.Min(height * 0.14f, (float)(90.0 * scale));
        var diag = MathF.Sqrt((float)width * width + (float)height * height);
        var radiusBroad = MathF.Max(1.0f, diag * 0.72f);
        var radiusBroad2 = radiusBroad * radiusBroad;
        var invRadiusBroad = 1.0f / radiusBroad;
        var radiusCore = MathF.Max(1.0f, diag * 0.28f);
        var radiusCore2 = radiusCore * radiusCore;
        var invRadiusCore = 1.0f / radiusCore;
        var invH = height > 1 ? 1.0f / (height - 1) : 0.0f;

        var bufLen = width + 2;
        var errR0 = ArrayPool<float>.Shared.Rent(bufLen);
        var errG0 = ArrayPool<float>.Shared.Rent(bufLen);
        var errB0 = ArrayPool<float>.Shared.Rent(bufLen);
        var errR1 = ArrayPool<float>.Shared.Rent(bufLen);
        var errG1 = ArrayPool<float>.Shared.Rent(bufLen);
        var errB1 = ArrayPool<float>.Shared.Rent(bufLen);

        try
        {
            Array.Clear(errR0, 0, bufLen);
            Array.Clear(errG0, 0, bufLen);
            Array.Clear(errB0, 0, bufLen);

            const float JitterScale = 0.25f / 1023.0f;
            const float JitterBias = 0.125f;

            for (var y = 0; y < height; y++)
            {
                Array.Clear(errR1, 0, bufLen);
                Array.Clear(errG1, 0, bufLen);
                Array.Clear(errB1, 0, bufLen);

                var ty = y * invH;
                var baseR = topR + (botR - topR) * ty;
                var baseG = topG + (botG - topG) * ty;
                var baseB = topB + (botB - topB) * ty;
                var dy = y - cy;
                var dy2 = dy * dy;
                var rowInBroad = dy2 < radiusBroad2;
                var rowInCore = dy2 < radiusCore2;
                var rowOffset = y * width * 4;
                var yh = (uint)y * 668265263u;

                var leftToRight = (y & 1) == 0;
                var xStart = leftToRight ? 0 : width - 1;
                var xEnd = leftToRight ? width : -1;
                var xStep = leftToRight ? 1 : -1;

                for (var x = xStart; x != xEnd; x += xStep)
                {
                    var r = baseR;
                    var g = baseG;
                    var b = baseB;

                    if (rowInBroad)
                    {
                        var dx = x - cx;
                        var dist2 = dx * dx + dy2;
                        if (dist2 < radiusBroad2)
                        {
                            var dist = MathF.Sqrt(dist2);
                            var tb = 1.0f - dist * invRadiusBroad;
                            // Smoothstep falloff guarantees C1 zero slope at outer radius (no Mach-band crease)
                            var falloffB = tb * tb * (3.0f - 2.0f * tb);
                            var ab = broadAlpha * falloffB;
                            r += (broadR - r) * ab;
                            g += (broadG - g) * ab;
                            b += (broadB - b) * ab;

                            if (rowInCore && dist2 < radiusCore2)
                            {
                                var tc = 1.0f - dist * invRadiusCore;
                                var falloffC = tc * tc * (3.0f - 2.0f * tc);
                                var ac = coreAlpha * falloffC;
                                r += (coreR - r) * ac;
                                g += (coreG - g) * ac;
                                b += (coreB - b) * ac;
                            }
                        }
                    }

                    // Spatial hash unpacked into 3 independent 10-bit threshold jitters in (-0.125, +0.125) LSB
                    // to break Floyd-Steinberg limit-cycle worms.
                    var h = ((uint)x * 374761393u) ^ yh ^ 0x9E3779B9u;
                    h = (h ^ (h >> 13)) * 1274126177u;
                    h ^= h >> 16;

                    var jr = (h & 0x3FFu) * JitterScale - JitterBias;
                    var jg = ((h >> 10) & 0x3FFu) * JitterScale - JitterBias;
                    var jb = ((h >> 20) & 0x3FFu) * JitterScale - JitterBias;

                    var idx = x + 1;
                    var vr = r + errR0[idx];
                    var vg = g + errG0[idx];
                    var vb = b + errB0[idx];

                    var qr = Math.Clamp((int)MathF.Round(vr + jr), 0, 255);
                    var qg = Math.Clamp((int)MathF.Round(vg + jg), 0, 255);
                    var qb = Math.Clamp((int)MathF.Round(vb + jb), 0, 255);

                    var p = rowOffset + x * 4;
                    pixels[p] = (byte)qb;
                    pixels[p + 1] = (byte)qg;
                    pixels[p + 2] = (byte)qr;
                    pixels[p + 3] = 255;

                    var er = vr - qr;
                    var eg = vg - qg;
                    var eb = vb - qb;

                    var fwd = idx + xStep;
                    var back = idx - xStep;

                    errR0[fwd] += er * (7.0f / 16.0f);
                    errG0[fwd] += eg * (7.0f / 16.0f);
                    errB0[fwd] += eb * (7.0f / 16.0f);

                    errR1[back] += er * (3.0f / 16.0f);
                    errG1[back] += eg * (3.0f / 16.0f);
                    errB1[back] += eb * (3.0f / 16.0f);

                    errR1[idx] += er * (5.0f / 16.0f);
                    errG1[idx] += eg * (5.0f / 16.0f);
                    errB1[idx] += eb * (5.0f / 16.0f);

                    errR1[fwd] += er * (1.0f / 16.0f);
                    errG1[fwd] += eg * (1.0f / 16.0f);
                    errB1[fwd] += eb * (1.0f / 16.0f);
                }

                (errR0, errR1) = (errR1, errR0);
                (errG0, errG1) = (errG1, errG0);
                (errB0, errB1) = (errB1, errB0);
            }
        }
        finally
        {
            ArrayPool<float>.Shared.Return(errR0);
            ArrayPool<float>.Shared.Return(errG0);
            ArrayPool<float>.Shared.Return(errB0);
            ArrayPool<float>.Shared.Return(errR1);
            ArrayPool<float>.Shared.Return(errG1);
            ArrayPool<float>.Shared.Return(errB1);
        }
    }

    private void DashboardCardButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string tag })
        {
            Host?.NavigateToShellSection(tag);
        }
    }

    private async void DashboardVsScopeButton_Click(object sender, RoutedEventArgs e)
    {
        if (Host is not null)
        {
            await Host.LaunchVsScopeAsync();
        }
    }
}
