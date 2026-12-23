using System;

namespace FlowEncode.Application;

public readonly record struct PreviewLoupeRenderRect(
    int SourceX,
    int SourceY,
    int SourceWidth,
    int SourceHeight,
    double DestX,
    double DestY,
    double DestWidth,
    double DestHeight,
    double CenterCellLeft,
    double CenterCellTop,
    int ZoomFactor);

public readonly record struct PreviewLoupePlacement(
    double Left,
    double Top);

public static class PreviewLoupeGeometry
{
    public const int DefaultZoom = 8;
    public const int PaneSize = 224;
    public const int DualDividerWidth = 2;
    public const int PointerMargin = 20;
    public const int ViewportPadding = 10;

    public static readonly int[] ZoomSteps = [2, 4, 6, 8, 12, 16];

    public static int ClampZoom(int zoom) => Math.Clamp(zoom, ZoomSteps[0], ZoomSteps[^1]);

    public static int StepZoom(int currentZoom, int delta)
    {
        if (delta == 0)
        {
            return ClampZoom(currentZoom);
        }

        if (delta > 0)
        {
            foreach (var step in ZoomSteps)
            {
                if (step > currentZoom)
                {
                    return step;
                }
            }

            return ZoomSteps[^1];
        }

        for (var i = ZoomSteps.Length - 1; i >= 0; i--)
        {
            if (ZoomSteps[i] < currentZoom)
            {
                return ZoomSteps[i];
            }
        }

        return ZoomSteps[0];
    }

    public static bool ShouldShowPixelGrid(int zoomFactor) => zoomFactor >= 6;

    public static bool ShouldShowChromaBlockGrid(int zoomFactor, int subsamplingW, int subsamplingH) =>
        zoomFactor >= 8 && subsamplingW == 1 && subsamplingH == 1;

    public static PreviewLoupeRenderRect ComputeSampleRect(
        int centerX,
        int centerY,
        int frameWidth,
        int frameHeight,
        int zoomFactor,
        int paneSize = PaneSize)
    {
        var safeZoom = ClampZoom(zoomFactor);
        var safePane = Math.Max(safeZoom, paneSize);
        var centerCellLeft = Math.Floor((safePane - safeZoom) / 2.0);
        var centerCellTop = Math.Floor((safePane - safeZoom) / 2.0);

        if (frameWidth <= 0 || frameHeight <= 0)
        {
            return new PreviewLoupeRenderRect(
                0, 0, 0, 0,
                centerCellLeft, centerCellTop, 0, 0,
                centerCellLeft, centerCellTop, safeZoom);
        }

        var pixelsLeft = (int)Math.Ceiling(centerCellLeft / safeZoom);
        var pixelsRight = (int)Math.Ceiling((safePane - (centerCellLeft + safeZoom)) / safeZoom);
        var pixelsTop = (int)Math.Ceiling(centerCellTop / safeZoom);
        var pixelsBottom = (int)Math.Ceiling((safePane - (centerCellTop + safeZoom)) / safeZoom);

        var minSrcX = Math.Clamp(centerX - pixelsLeft, 0, frameWidth);
        var maxSrcX = Math.Clamp(centerX + pixelsRight + 1, 0, frameWidth);
        var minSrcY = Math.Clamp(centerY - pixelsTop, 0, frameHeight);
        var maxSrcY = Math.Clamp(centerY + pixelsBottom + 1, 0, frameHeight);

        var srcW = Math.Max(0, maxSrcX - minSrcX);
        var srcH = Math.Max(0, maxSrcY - minSrcY);

        var destX = centerCellLeft + (minSrcX - centerX) * safeZoom;
        var destY = centerCellTop + (minSrcY - centerY) * safeZoom;
        var destW = srcW * safeZoom;
        var destH = srcH * safeZoom;

        return new PreviewLoupeRenderRect(
            minSrcX, minSrcY, srcW, srcH,
            destX, destY, destW, destH,
            centerCellLeft, centerCellTop, safeZoom);
    }

    public static PreviewLoupePlacement ComputeOverlayPosition(
        double pointerX,
        double pointerY,
        double overlayWidth,
        double overlayHeight,
        double viewportWidth,
        double viewportHeight,
        double pointerMargin = PointerMargin,
        double viewportPadding = ViewportPadding)
    {
        var left = pointerX + pointerMargin;
        var top = pointerY + pointerMargin;

        if (left + overlayWidth + viewportPadding > viewportWidth)
        {
            left = pointerX - pointerMargin - overlayWidth;
        }

        if (top + overlayHeight + viewportPadding > viewportHeight)
        {
            top = pointerY - pointerMargin - overlayHeight;
        }

        var maxLeft = Math.Max(viewportPadding, viewportWidth - overlayWidth - viewportPadding);
        var maxTop = Math.Max(viewportPadding, viewportHeight - overlayHeight - viewportPadding);

        left = Math.Clamp(left, viewportPadding, maxLeft);
        top = Math.Clamp(top, viewportPadding, maxTop);
        return new PreviewLoupePlacement(Math.Round(left), Math.Round(top));
    }
}
