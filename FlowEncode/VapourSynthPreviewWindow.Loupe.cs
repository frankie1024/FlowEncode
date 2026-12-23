using System;
using System.Numerics;
using FlowEncode.Application;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.UI.Composition;
using Microsoft.Graphics.DirectX;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Input;
using Windows.Foundation;
using Windows.UI;

namespace FlowEncode;

public sealed partial class VapourSynthPreviewWindow
{
    private CompositionDrawingSurface? _loupeDrawingSurface;
    private CompositionSurfaceBrush? _loupeSurfaceBrush;
    private SpriteVisual? _loupeVisual;
    private int _loupeSurfaceWidth;
    private int _loupeSurfaceHeight;

    private bool _isLoupeHoldActive;
    private bool _hasLastLoupePointer;
    private Point _lastLoupeViewportPoint;
    private int _lastLoupeSourceX;
    private int _lastLoupeSourceY;
    private bool _lastLoupeIsSecondaryPane;
    private int _loupePinnedSourceX = -1;
    private int _loupePinnedSourceY = -1;
    private bool _loupePinnedIsSecondaryPane;
    private Point _loupePinnedViewportPoint;

    private bool IsLoupeVisible =>
        (_isLoupeHoldActive || ViewModel.IsLoupeEnabled)
        && !_isPreviewPanActive
        && !_isWipeDividerDragging
        && _cachedBitmapA is not null
        && (ViewModel.IsLoupePinned || _hasLastLoupePointer);

    private void UpdateLoupePointerTracking(ScrollViewer scrollViewer, PointerRoutedEventArgs e)
    {
        if (TryResolveSourcePixelCoordinates(scrollViewer, e, out var px, out var py, out var isSecondaryPane))
        {
            _hasLastLoupePointer = true;
            _lastLoupeViewportPoint = e.GetCurrentPoint(PreviewViewportHost).Position;
            _lastLoupeSourceX = px;
            _lastLoupeSourceY = py;
            _lastLoupeIsSecondaryPane = isSecondaryPane;
            if ((_isLoupeHoldActive || ViewModel.IsLoupeEnabled) && !ViewModel.IsLoupePinned)
            {
                RefreshLoupeOverlay();
            }
        }
        else if (!ViewModel.IsLoupePinned)
        {
            _hasLastLoupePointer = false;
            HideLoupeOverlay();
        }
    }

    private void PreviewScrollViewer_PointerExited(object sender, PointerRoutedEventArgs e)
    {
        _hasLastLoupePointer = false;
        if (!ViewModel.IsLoupePinned)
        {
            HideLoupeOverlay();
        }
    }

    private void StartLoupeHold()
    {
        if (_isLoupeHoldActive)
        {
            return;
        }

        _isLoupeHoldActive = true;
        RefreshLoupeOverlay();
    }

    private void StopLoupeHold()
    {
        if (!_isLoupeHoldActive)
        {
            return;
        }

        _isLoupeHoldActive = false;
        if (!ViewModel.IsLoupeEnabled)
        {
            UnpinLoupe(refresh: false);
            HideLoupeOverlay();
        }
        else
        {
            RefreshLoupeOverlay();
        }
    }

    private void ToggleLoupePersistent()
    {
        var next = !ViewModel.IsLoupeEnabled;
        ViewModel.IsLoupeEnabled = next;
        _isInternalControlUpdate = true;
        try
        {
            LoupeToggleButton.IsChecked = next;
        }
        finally
        {
            _isInternalControlUpdate = false;
        }

        if (!next)
        {
            UnpinLoupe(refresh: false);
        }

        RefreshLoupeOverlay();
    }

    private void LoupeToggleButton_Checked(object sender, RoutedEventArgs e)
    {
        if (_isInternalControlUpdate)
        {
            return;
        }

        ViewModel.IsLoupeEnabled = true;
        RefreshLoupeOverlay();
        RequestPreviewFocus();
    }

    private void LoupeToggleButton_Unchecked(object sender, RoutedEventArgs e)
    {
        if (_isInternalControlUpdate)
        {
            return;
        }

        ViewModel.IsLoupeEnabled = false;
        UnpinLoupe(refresh: false);
        RefreshLoupeOverlay();
        RequestPreviewFocus();
    }

    private void AdjustLoupeZoom(int delta)
    {
        var next = PreviewLoupeGeometry.StepZoom(ViewModel.LoupeZoomFactor, delta);
        if (next != ViewModel.LoupeZoomFactor)
        {
            ViewModel.LoupeZoomFactor = next;
            RefreshLoupeOverlay();
        }
    }

    private void ToggleLoupeCompareLayout()
    {
        if (!ViewModel.IsCompareModeActive)
        {
            return;
        }

        ViewModel.IsLoupeDualCompare = !ViewModel.IsLoupeDualCompare;
        RefreshLoupeOverlay();
    }

    private void PinLoupeAt(int sourceX, int sourceY, bool isSecondaryPane, Point viewportPoint)
    {
        ViewModel.IsLoupePinned = true;
        _loupePinnedSourceX = sourceX;
        _loupePinnedSourceY = sourceY;
        _loupePinnedIsSecondaryPane = isSecondaryPane;
        _loupePinnedViewportPoint = viewportPoint;
        RefreshLoupeOverlay();
    }

    private void UnpinLoupe(bool refresh = true)
    {
        ViewModel.IsLoupePinned = false;
        _loupePinnedSourceX = -1;
        _loupePinnedSourceY = -1;
        _loupePinnedIsSecondaryPane = false;
        if (refresh)
        {
            RefreshLoupeOverlay();
        }
    }

    private void HideLoupeOverlay()
    {
        if (LoupeOverlayBorder is not null)
        {
            LoupeOverlayBorder.Visibility = Visibility.Collapsed;
        }
    }

    private void DetachLoupeVisual()
    {
        if (LoupeCanvasHost is not null)
        {
            ElementCompositionPreview.SetElementChildVisual(LoupeCanvasHost, null);
        }

        _loupeVisual?.Dispose();
        _loupeVisual = null;
        _loupeSurfaceBrush?.Dispose();
        _loupeSurfaceBrush = null;
        _loupeDrawingSurface?.Dispose();
        _loupeDrawingSurface = null;
        _loupeSurfaceWidth = 0;
        _loupeSurfaceHeight = 0;
    }

    private bool EnsureLoupeSurface(int width, int height)
    {
        if (_previewCanvasDevice is null || _previewGraphicsDevice is null)
        {
            EnsurePreviewImageVisual();
        }

        if (_previewGraphicsDevice is null || LoupeCanvasHost is null)
        {
            return false;
        }

        if (_loupeDrawingSurface is null || _loupeSurfaceWidth != width || _loupeSurfaceHeight != height)
        {
            _loupeDrawingSurface?.Dispose();
            _loupeDrawingSurface = _previewGraphicsDevice.CreateDrawingSurface(
                new Size(width, height),
                DirectXPixelFormat.B8G8R8A8UIntNormalized,
                DirectXAlphaMode.Premultiplied);
            _loupeSurfaceWidth = width;
            _loupeSurfaceHeight = height;

            var compositor = ElementCompositionPreview.GetElementVisual(LoupeCanvasHost).Compositor;
            _loupeSurfaceBrush ??= compositor.CreateSurfaceBrush();
            _loupeSurfaceBrush.Surface = _loupeDrawingSurface;
            _loupeSurfaceBrush.Stretch = CompositionStretch.Fill;
            _loupeSurfaceBrush.BitmapInterpolationMode = CompositionBitmapInterpolationMode.NearestNeighbor;

            if (_loupeVisual is null)
            {
                _loupeVisual = compositor.CreateSpriteVisual();
                _loupeVisual.Brush = _loupeSurfaceBrush;
                ElementCompositionPreview.SetElementChildVisual(LoupeCanvasHost, _loupeVisual);
            }

            _loupeVisual.Size = new Vector2(width, height);
            LoupeCanvasHost.Width = width;
            LoupeCanvasHost.Height = height;
        }

        return true;
    }

    private void RefreshLoupeOverlay()
    {
        if (!IsLoupeVisible || _cachedBitmapA is null || _isClosed)
        {
            HideLoupeOverlay();
            return;
        }

        var sourceX = ViewModel.IsLoupePinned ? _loupePinnedSourceX : _lastLoupeSourceX;
        var sourceY = ViewModel.IsLoupePinned ? _loupePinnedSourceY : _lastLoupeSourceY;
        var isSecondaryPane = ViewModel.IsLoupePinned ? _loupePinnedIsSecondaryPane : _lastLoupeIsSecondaryPane;
        var anchorPoint = ViewModel.IsLoupePinned ? _loupePinnedViewportPoint : _lastLoupeViewportPoint;

        MapPipetteCoordinatesAcrossOutputs(sourceX, sourceY, isSecondaryPane, out var ax, out var ay, out var bx, out var by);
        var cropOffsetA = ResolveDisplayedCropOrigin(isSecondary: false);
        var cropOffsetB = ResolveDisplayedCropOrigin(isSecondary: true);
        var dispAx = Math.Clamp(ax - cropOffsetA.X, 0, Math.Max(0, _displayedFrameWidth - 1));
        var dispAy = Math.Clamp(ay - cropOffsetA.Y, 0, Math.Max(0, _displayedFrameHeight - 1));
        var dispBx = Math.Clamp(bx - cropOffsetB.X, 0, Math.Max(0, _secondaryDisplayedFrameWidth - 1));
        var dispBy = Math.Clamp(by - cropOffsetB.Y, 0, Math.Max(0, _secondaryDisplayedFrameHeight - 1));

        var hasSecondaryBitmap = ViewModel.IsCompareModeActive && _cachedBitmapB is not null;
        var useDualPane = hasSecondaryBitmap && ViewModel.IsLoupeDualCompare;
        const int paneSize = PreviewLoupeGeometry.PaneSize;
        var surfaceWidth = useDualPane
            ? paneSize * 2 + PreviewLoupeGeometry.DualDividerWidth
            : paneSize;
        var surfaceHeight = paneSize;

        try
        {
            if (!EnsureLoupeSurface(surfaceWidth, surfaceHeight) || _loupeDrawingSurface is null)
            {
                HideLoupeOverlay();
                return;
            }

            var zoom = ViewModel.LoupeZoomFactor;
            var subWA = _selectedOutputInfo?.SubsamplingW ?? 0;
            var subHA = _selectedOutputInfo?.SubsamplingH ?? 0;
            var subWB = _secondaryOutputInfo?.SubsamplingW ?? 0;
            var subHB = _secondaryOutputInfo?.SubsamplingH ?? 0;

            var showSecondarySingle = false;
            using (var ds = CanvasComposition.CreateDrawingSession(_loupeDrawingSurface))
            {
                ds.Clear(Color.FromArgb(255, 16, 20, 26));
                if (useDualPane)
                {
                    var rectA = PreviewLoupeGeometry.ComputeSampleRect(
                        dispAx, dispAy, _displayedFrameWidth, _displayedFrameHeight, zoom, paneSize);
                    var rectB = PreviewLoupeGeometry.ComputeSampleRect(
                        dispBx, dispBy, _secondaryDisplayedFrameWidth, _secondaryDisplayedFrameHeight, zoom, paneSize);

                    PreviewDisplayFilters.DrawLoupePane(
                        ds,
                        _cachedBitmapA,
                        _previewFilter,
                        _lastFrameData?.Properties,
                        rectA,
                        paneOffsetX: 0f,
                        paneSize,
                        dispAx,
                        dispAy,
                        subWA,
                        subHA,
                        badgeText: "A",
                        badgeAccentColor: Color.FromArgb(255, 79, 195, 247));

                    ds.FillRectangle(
                        paneSize,
                        0,
                        PreviewLoupeGeometry.DualDividerWidth,
                        paneSize,
                        Color.FromArgb(255, 72, 82, 96));

                    PreviewDisplayFilters.DrawLoupePane(
                        ds,
                        _cachedBitmapB,
                        _previewFilter,
                        _secondaryLastFrameData?.Properties,
                        rectB,
                        paneOffsetX: paneSize + PreviewLoupeGeometry.DualDividerWidth,
                        paneSize,
                        dispBx,
                        dispBy,
                        subWB,
                        subHB,
                        badgeText: "B",
                        badgeAccentColor: Color.FromArgb(255, 255, 183, 77));
                }
                else if (hasSecondaryBitmap && ViewModel.IsDifferenceMode && !ViewModel.IsTemporaryFlipToB)
                {
                    var layout = PreviewCompareCoordinator.ComputeAlignedCanvasLayout(
                        _displayedFrameWidth,
                        _displayedFrameHeight,
                        _secondaryDisplayedFrameWidth,
                        _secondaryDisplayedFrameHeight,
                        ViewModel.SizeAlignment);
                    var canvasX = Math.Clamp((int)Math.Round(layout.RectA.X + dispAx * (layout.RectA.Width / Math.Max(1, _displayedFrameWidth))), 0, Math.Max(0, layout.CanvasWidth - 1));
                    var canvasY = Math.Clamp((int)Math.Round(layout.RectA.Y + dispAy * (layout.RectA.Height / Math.Max(1, _displayedFrameHeight))), 0, Math.Max(0, layout.CanvasHeight - 1));
                    var diffRect = PreviewLoupeGeometry.ComputeSampleRect(
                        canvasX, canvasY, layout.CanvasWidth, layout.CanvasHeight, zoom, paneSize);

                    PreviewDisplayFilters.DrawLoupeDifferencePane(
                        ds,
                        _cachedBitmapA,
                        _cachedBitmapB!,
                        _previewFilter,
                        ViewModel.DifferenceGain,
                        ViewModel.SizeAlignment,
                        GetCanvasImageInterpolation(),
                        _lastFrameData?.Properties,
                        _secondaryLastFrameData?.Properties,
                        ViewModel.DifferenceStyle,
                        diffRect,
                        paneOffsetX: 0f,
                        paneSize,
                        canvasX,
                        canvasY,
                        badgeText: "Δ",
                        badgeAccentColor: Color.FromArgb(255, 255, 138, 128));
                }
                else
                {
                    var wipeDividerViewportX = PreviewCompareCoordinator.ComputeViewportDividerX(
                        ViewModel.SplitRatio,
                        GetSinglePreviewImageLeftInViewport(),
                        PreviewScrollViewer.HorizontalOffset,
                        ViewModel.PreviewImageWidth);
                    showSecondarySingle = hasSecondaryBitmap
                        && (isSecondaryPane
                            || ViewModel.IsActiveFlipShowingB
                            || (ViewModel.IsWipeMode
                                && !ViewModel.IsTemporaryFlipToB
                                && anchorPoint.X > wipeDividerViewportX));
                    var activeBitmap = showSecondarySingle ? _cachedBitmapB : _cachedBitmapA;
                    var activeProps = showSecondarySingle ? _secondaryLastFrameData?.Properties : _lastFrameData?.Properties;
                    var activeW = showSecondarySingle ? _secondaryDisplayedFrameWidth : _displayedFrameWidth;
                    var activeH = showSecondarySingle ? _secondaryDisplayedFrameHeight : _displayedFrameHeight;
                    var activeCx = showSecondarySingle ? dispBx : dispAx;
                    var activeCy = showSecondarySingle ? dispBy : dispAy;
                    var activeSubW = showSecondarySingle ? subWB : subWA;
                    var activeSubH = showSecondarySingle ? subHB : subHA;
                    var rect = PreviewLoupeGeometry.ComputeSampleRect(
                        activeCx, activeCy, activeW, activeH, zoom, paneSize);

                    PreviewDisplayFilters.DrawLoupePane(
                        ds,
                        activeBitmap,
                        _previewFilter,
                        activeProps,
                        rect,
                        paneOffsetX: 0f,
                        paneSize,
                        activeCx,
                        activeCy,
                        activeSubW,
                        activeSubH,
                        badgeText: hasSecondaryBitmap ? (showSecondarySingle ? "B" : "A") : null,
                        badgeAccentColor: showSecondarySingle
                            ? Color.FromArgb(255, 255, 183, 77)
                            : Color.FromArgb(255, 79, 195, 247));
                }
            }

            LoupeHudTextBlock.Text = BuildLoupeHudText(ax, ay, bx, by, useDualPane, showSecondarySingle);
        }
        catch (Exception ex) when (_previewCanvasDevice is not null && _previewCanvasDevice.IsDeviceLost(ex.HResult))
        {
            RecreatePreviewSurfaces();
            return;
        }

        var overlayWidth = surfaceWidth + 2.0;
        var overlayHeight = surfaceHeight + 28.0;
        LoupeOverlayBorder.Width = overlayWidth;
        var viewportW = PreviewViewportHost.ActualWidth;
        var viewportH = PreviewViewportHost.ActualHeight;
        var placement = PreviewLoupeGeometry.ComputeOverlayPosition(
            anchorPoint.X,
            anchorPoint.Y,
            overlayWidth,
            overlayHeight,
            viewportW,
            viewportH);

        LoupeOverlayTransform.X = placement.Left;
        LoupeOverlayTransform.Y = placement.Top;
        LoupeOverlayBorder.Visibility = Visibility.Visible;
    }

    private (int X, int Y) ResolveDisplayedCropOrigin(bool isSecondary)
    {
        if (!ViewModel.IsCropPanelVisible || ViewModel.IsCropOverlayMode || _selectedOutputInfo is null)
        {
            return (0, 0);
        }

        if (isSecondary && (_secondaryOutputInfo is null || !PreviewCompareCoordinator.AreDimensionsEqual(_selectedOutputInfo, _secondaryOutputInfo)))
        {
            return (0, 0);
        }

        var bounds = ResolveEffectiveCropBounds(_selectedOutputInfo, _sourceFrameWidth, _sourceFrameHeight);
        return (bounds.Left, bounds.Top);
    }

    private string BuildLoupeHudText(int ax, int ay, int bx, int by, bool isDualPane, bool showSecondarySingle)
    {
        var pinTag = ViewModel.IsLoupePinned ? $" [{ViewModel.Texts.VapourSynthPreviewLoupePinnedTag}]" : string.Empty;
        var zoomTag = $"{ViewModel.LoupeZoomFactor}x";
        if (!isDualPane
            && showSecondarySingle
            && _secondarySourceFramePixels is not null
            && _secondarySourceFrameWidth > 0
            && _secondarySourceFrameHeight > 0)
        {
            var idxBOnly = (Math.Clamp(by, 0, _secondarySourceFrameHeight - 1) * _secondarySourceFrameWidth + Math.Clamp(bx, 0, _secondarySourceFrameWidth - 1)) * 4;
            if (idxBOnly + 2 < _secondarySourceFramePixels.Length)
            {
                var bVal = _secondarySourceFramePixels[idxBOnly];
                var gVal = _secondarySourceFramePixels[idxBOnly + 1];
                var rVal = _secondarySourceFramePixels[idxBOnly + 2];
                return $"B({bx},{by}) · {zoomTag}{pinTag} · RGB({rVal},{gVal},{bVal})";
            }
        }

        if (_sourceFramePixels is null || _sourceFrameWidth <= 0 || _sourceFrameHeight <= 0)
        {
            return $"({ax}, {ay}) · {zoomTag}{pinTag}";
        }

        var idxA = (Math.Clamp(ay, 0, _sourceFrameHeight - 1) * _sourceFrameWidth + Math.Clamp(ax, 0, _sourceFrameWidth - 1)) * 4;
        if (idxA + 2 >= _sourceFramePixels.Length)
        {
            return $"({ax}, {ay}) · {zoomTag}{pinTag}";
        }

        var bA = _sourceFramePixels[idxA];
        var gA = _sourceFramePixels[idxA + 1];
        var rA = _sourceFramePixels[idxA + 2];

        if (isDualPane
            && _secondarySourceFramePixels is not null
            && _secondarySourceFrameWidth > 0
            && _secondarySourceFrameHeight > 0)
        {
            var idxB = (Math.Clamp(by, 0, _secondarySourceFrameHeight - 1) * _secondarySourceFrameWidth + Math.Clamp(bx, 0, _secondarySourceFrameWidth - 1)) * 4;
            if (idxB + 2 < _secondarySourceFramePixels.Length)
            {
                var bB = _secondarySourceFramePixels[idxB];
                var gB = _secondarySourceFramePixels[idxB + 1];
                var rB = _secondarySourceFramePixels[idxB + 2];
                return $"({ax},{ay}) · {zoomTag}{pinTag} · A({rA},{gA},{bA}) B({rB},{gB},{bB}) Δ({rB - rA:+0;-0;0},{gB - gA:+0;-0;0},{bB - bA:+0;-0;0})";
            }
        }

        return $"({ax},{ay}) · {zoomTag}{pinTag} · RGB({rA},{gA},{bA})";
    }

    private async void AlphaModeButton_Click(object sender, RoutedEventArgs e)
    {
        await RunWindowEventHandlerAsync(
            nameof(AlphaModeButton_Click),
            async () =>
            {
                if (sender is FrameworkElement { Tag: string tag })
                {
                    var clickedMode = tag switch
                    {
                        "mask_tint" => PreviewAlphaMode.MaskTint,
                        "checkerboard" => PreviewAlphaMode.Checkerboard,
                        "alpha_plane" => PreviewAlphaMode.AlphaPlane,
                        _ => PreviewAlphaMode.None
                    };
                    var targetMode = clickedMode == ViewModel.AlphaMode && clickedMode != PreviewAlphaMode.None
                        ? PreviewAlphaMode.None
                        : clickedMode;
                    await SetAlphaModeAsync(targetMode);
                }

                SyncAlphaModeButtons();
                RequestPreviewFocus();
            });
    }

    private void SyncAlphaModeButtons()
    {
        AlphaModeNoneButton.IsChecked = ViewModel.IsAlphaModeNone;
        AlphaModeMaskTintButton.IsChecked = ViewModel.IsAlphaModeMaskTint;
        AlphaModeCheckerboardButton.IsChecked = ViewModel.IsAlphaModeCheckerboard;
        AlphaModePlaneButton.IsChecked = ViewModel.IsAlphaModePlane;
    }

    private async System.Threading.Tasks.Task CycleAlphaModeAsync(bool reverse)
    {
        if (!ViewModel.HasVisibleAlphaOutput)
        {
            return;
        }

        PreviewAlphaMode[] cycle =
        [
            PreviewAlphaMode.None,
            PreviewAlphaMode.MaskTint,
            PreviewAlphaMode.Checkerboard,
            PreviewAlphaMode.AlphaPlane
        ];
        var index = Array.IndexOf(cycle, ViewModel.AlphaMode);
        if (index < 0)
        {
            index = 0;
        }

        var nextIndex = (index + (reverse ? -1 : 1) + cycle.Length) % cycle.Length;
        await SetAlphaModeAsync(cycle[nextIndex]);
    }

    private async System.Threading.Tasks.Task SetAlphaModeAsync(PreviewAlphaMode mode)
    {
        if (!ViewModel.HasVisibleAlphaOutput)
        {
            mode = PreviewAlphaMode.None;
        }

        var clearIncompatibleView = mode != PreviewAlphaMode.None
            && (ViewModel.PlaneMode != PreviewPlaneMode.Rgb || ViewModel.LegalRangeAlert);

        if (ViewModel.AlphaMode == mode && !clearIncompatibleView)
        {
            SyncAlphaModeButtons();
            return;
        }

        if (clearIncompatibleView)
        {
            ViewModel.PlaneMode = PreviewPlaneMode.Rgb;
            ViewModel.LegalRangeAlert = false;
            UpdatePreviewFilterSelection();
        }

        ViewModel.AlphaMode = mode;
        SyncAlphaModeButtons();
        SetStatusText(ViewModel.Texts.VapourSynthPreviewAlphaModeStatus(mode));
        if (_selectedOutputInfo is not null)
        {
            await RequestFrameAsync(_selectedOutputInfo, ViewModel.CurrentFrame);
        }
    }
}
