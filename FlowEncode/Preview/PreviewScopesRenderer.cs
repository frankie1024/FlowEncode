using System;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Geometry;
using Microsoft.Graphics.Canvas.Text;
using Windows.Foundation;
using Windows.Graphics.DirectX;
using Windows.UI;

namespace FlowEncode;

internal enum PreviewScopeKind
{
    Histogram,
    Waveform,
    Vectorscope
}

internal readonly record struct PreviewScopeCropRect(int Left, int Top, int Width, int Height);

internal static class PreviewScopesRenderer
{
    private static readonly CanvasTextFormat AxisLabelFormat = new()
    {
        FontSize = 11f,
        FontFamily = "Cascadia Code, Consolas, Segoe UI"
    };

    public static void Render(
        CanvasDrawingSession session,
        float width,
        float height,
        PreviewScopeKind kind,
        byte[]? bgraPixels,
        int frameWidth,
        int frameHeight,
        PreviewScopeCropRect? cropRect = null,
        int matrixCode = 1)
    {
        session.Clear(Color.FromArgb(255, 16, 18, 22));
        if (width < 20 || height < 20 || bgraPixels is null || frameWidth <= 0 || frameHeight <= 0)
        {
            return;
        }

        if (bgraPixels.Length < checked(frameWidth * frameHeight * 4))
        {
            return;
        }

        var region = NormalizeRegion(frameWidth, frameHeight, cropRect);
        if (region.Width <= 0 || region.Height <= 0)
        {
            return;
        }

        var (kr, kg, kb, matrixLabel) = ResolveMatrixCoefficients(matrixCode);

        switch (kind)
        {
            case PreviewScopeKind.Histogram:
                RenderHistogram(session, width, height, bgraPixels, frameWidth, region, kr, kg, kb);
                break;
            case PreviewScopeKind.Waveform:
                RenderWaveform(session, width, height, bgraPixels, frameWidth, region, kr, kg, kb, matrixLabel);
                break;
            case PreviewScopeKind.Vectorscope:
                RenderVectorscope(session, width, height, bgraPixels, frameWidth, region, kr, kg, kb, matrixLabel);
                break;
        }
    }

    private static PreviewScopeCropRect NormalizeRegion(int frameWidth, int frameHeight, PreviewScopeCropRect? cropRect)
    {
        if (cropRect is null)
        {
            return new PreviewScopeCropRect(0, 0, frameWidth, frameHeight);
        }

        var left = Math.Clamp(cropRect.Value.Left, 0, Math.Max(0, frameWidth - 1));
        var top = Math.Clamp(cropRect.Value.Top, 0, Math.Max(0, frameHeight - 1));
        var right = Math.Clamp(left + cropRect.Value.Width, left + 1, frameWidth);
        var bottom = Math.Clamp(top + cropRect.Value.Height, top + 1, frameHeight);
        return new PreviewScopeCropRect(left, top, right - left, bottom - top);
    }

    private static (double Kr, double Kg, double Kb, string Label) ResolveMatrixCoefficients(int matrixCode)
    {
        return matrixCode switch
        {
            5 or 6 => (0.2990, 0.5870, 0.1140, "BT.601"),
            9 or 10 => (0.2627, 0.6780, 0.0593, "BT.2020"),
            _ => (0.2126, 0.7152, 0.0722, "BT.709")
        };
    }

    private static void RenderHistogram(
        CanvasDrawingSession session,
        float width,
        float height,
        byte[] bgra,
        int frameStrideWidth,
        PreviewScopeCropRect region,
        double kr,
        double kg,
        double kb)
    {
        var histR = new int[256];
        var histG = new int[256];
        var histB = new int[256];
        var histY = new int[256];

        var stepX = Math.Max(1, region.Width / 400);
        var stepY = Math.Max(1, region.Height / 225);
        var endY = region.Top + region.Height;
        var endX = region.Left + region.Width;

        for (var y = region.Top; y < endY; y += stepY)
        {
            var rowOffset = y * frameStrideWidth * 4;
            for (var x = region.Left; x < endX; x += stepX)
            {
                var i = rowOffset + x * 4;
                var b = bgra[i];
                var g = bgra[i + 1];
                var r = bgra[i + 2];
                var luma = (int)Math.Clamp(Math.Round(kr * r + kg * g + kb * b), 0, 255);
                histR[r]++;
                histG[g]++;
                histB[b]++;
                histY[luma]++;
            }
        }

        // Ignore extreme 0/255 clipping spikes when scaling chart height so midtones remain legible.
        var peak = 1;
        for (var i = 2; i < 254; i++)
        {
            peak = Math.Max(peak, histY[i]);
            peak = Math.Max(peak, histR[i]);
            peak = Math.Max(peak, histG[i]);
            peak = Math.Max(peak, histB[i]);
        }

        var padLeft = 14f;
        var padRight = 14f;
        var padTop = 14f;
        var padBottom = 24f;
        var plotW = Math.Max(1f, width - padLeft - padRight);
        var plotH = Math.Max(1f, height - padTop - padBottom);

        // Background frame and 25% / 50% / 75% grid lines (full-range RGB 0..255)
        session.DrawRectangle(padLeft, padTop, plotW, plotH, Color.FromArgb(45, 255, 255, 255), 1f);
        for (var g = 1; g <= 3; g++)
        {
            var gy = padTop + plotH * (g / 4f);
            session.DrawLine(padLeft, gy, padLeft + plotW, gy, Color.FromArgb(28, 255, 255, 255), 1f);
            var gx = padLeft + plotW * (g / 4f);
            session.DrawLine(gx, padTop, gx, padTop + plotH, Color.FromArgb(g == 2 ? (byte)55 : (byte)30, 255, 255, 255), 1f);
        }

        DrawHistogramCurve(session, histB, peak, padLeft, padTop, plotW, plotH, Color.FromArgb(170, 80, 160, 255), fill: false);
        DrawHistogramCurve(session, histG, peak, padLeft, padTop, plotW, plotH, Color.FromArgb(170, 80, 230, 135), fill: false);
        DrawHistogramCurve(session, histR, peak, padLeft, padTop, plotW, plotH, Color.FromArgb(170, 255, 95, 95), fill: false);
        DrawHistogramCurve(session, histY, peak, padLeft, padTop, plotW, plotH, Color.FromArgb(205, 240, 244, 250), fill: true);

        var labelY = padTop + plotH + 4f;
        var labelColor = Color.FromArgb(165, 210, 220, 235);
        session.DrawText("0", padLeft, labelY, labelColor, AxisLabelFormat);
        session.DrawText("64", padLeft + plotW * 0.25f - 7f, labelY, labelColor, AxisLabelFormat);
        session.DrawText("128", padLeft + plotW * 0.50f - 10f, labelY, labelColor, AxisLabelFormat);
        session.DrawText("192", padLeft + plotW * 0.75f - 10f, labelY, labelColor, AxisLabelFormat);
        session.DrawText("255", padLeft + plotW - 22f, labelY, labelColor, AxisLabelFormat);
    }

    private static void DrawHistogramCurve(
        CanvasDrawingSession session,
        int[] bins,
        int peak,
        float padX,
        float padY,
        float plotW,
        float plotH,
        Color color,
        bool fill)
    {
        using var builder = new CanvasPathBuilder(session.Device);
        var bottomY = padY + plotH;
        builder.BeginFigure(padX, bottomY);
        for (var i = 0; i < 256; i++)
        {
            var x = padX + (i / 255f) * plotW;
            var norm = Math.Min(1.0, Math.Log(1.0 + bins[i]) / Math.Log(1.0 + peak));
            var y = bottomY - (float)(norm * plotH);
            builder.AddLine(x, y);
        }

        if (fill)
        {
            builder.AddLine(padX + plotW, bottomY);
            builder.EndFigure(CanvasFigureLoop.Closed);
            using var geometry = CanvasGeometry.CreatePath(builder);
            session.FillGeometry(geometry, Color.FromArgb(58, color.R, color.G, color.B));
            session.DrawGeometry(geometry, color, 1.5f);
        }
        else
        {
            builder.EndFigure(CanvasFigureLoop.Open);
            using var geometry = CanvasGeometry.CreatePath(builder);
            session.DrawGeometry(geometry, color, 1.35f);
        }
    }

    private static void RenderWaveform(
        CanvasDrawingSession session,
        float width,
        float height,
        byte[] bgra,
        int frameStrideWidth,
        PreviewScopeCropRect region,
        double kr,
        double kg,
        double kb,
        string matrixLabel)
    {
        var padLeft = 34f;
        var padRight = 12f;
        var padTop = 14f;
        var padBottom = 14f;
        var plotW = Math.Max(1f, width - padLeft - padRight);
        var plotH = Math.Max(1f, height - padTop - padBottom);

        const int cols = 256;
        const int rows = 180;
        var density = new int[cols * rows];
        var stepX = Math.Max(1, region.Width / cols);
        var stepY = Math.Max(1, region.Height / 240);
        var endY = region.Top + region.Height;
        var endX = region.Left + region.Width;
        var maxDensity = 1;

        for (var y = region.Top; y < endY; y += stepY)
        {
            var rowOffset = y * frameStrideWidth * 4;
            for (var x = region.Left; x < endX; x += stepX)
            {
                var i = rowOffset + x * 4;
                var luma = kr * bgra[i + 2] + kg * bgra[i + 1] + kb * bgra[i];
                var cx = Math.Clamp((int)((long)(x - region.Left) * cols / region.Width), 0, cols - 1);
                var ry = Math.Clamp((int)(luma / 255.0 * (rows - 1)), 0, rows - 1);
                var idx = ry * cols + cx;
                var count = ++density[idx];
                if (count > maxDensity)
                {
                    maxDensity = count;
                }
            }
        }

        // Border and 0% / 25% / 50% / 75% / 100% IRE guides (full-range RGB)
        session.DrawRectangle(padLeft, padTop, plotW, plotH, Color.FromArgb(45, 255, 255, 255), 1f);
        var y75 = padTop + plotH * 0.25f;
        var y50 = padTop + plotH * 0.50f;
        var y25 = padTop + plotH * 0.75f;
        session.DrawLine(padLeft, y75, padLeft + plotW, y75, Color.FromArgb(30, 255, 255, 255), 1f);
        session.DrawLine(padLeft, y50, padLeft + plotW, y50, Color.FromArgb(52, 255, 255, 255), 1f);
        session.DrawLine(padLeft, y25, padLeft + plotW, y25, Color.FromArgb(30, 255, 255, 255), 1f);

        var labelColor = Color.FromArgb(155, 200, 210, 225);
        session.DrawText("100", 4f, padTop - 5f, labelColor, AxisLabelFormat);
        session.DrawText("75", 8f, y75 - 7f, labelColor, AxisLabelFormat);
        session.DrawText("50", 8f, y50 - 7f, labelColor, AxisLabelFormat);
        session.DrawText("25", 8f, y25 - 7f, labelColor, AxisLabelFormat);
        session.DrawText("0", 12f, padTop + plotH - 10f, labelColor, AxisLabelFormat);

        var pixels = new byte[cols * rows * 4];
        var logMax = Math.Log(1.0 + maxDensity);
        for (var ry = 0; ry < rows; ry++)
        {
            var bmpRow = (rows - 1 - ry) * cols * 4;
            var rowBase = ry * cols;
            for (var cx = 0; cx < cols; cx++)
            {
                var count = density[rowBase + cx];
                if (count == 0)
                {
                    continue;
                }

                var intensity = Math.Clamp(Math.Log(1.0 + count) / logMax, 0.22, 1.0);
                var alpha = (byte)(intensity * 245);
                var p = bmpRow + cx * 4;
                // Premultiplied BGRA for CanvasBitmap
                pixels[p] = (byte)(175 * alpha / 255);
                pixels[p + 1] = (byte)(238 * alpha / 255);
                pixels[p + 2] = (byte)(110 * alpha / 255);
                pixels[p + 3] = alpha;
            }
        }

        using var bitmap = CanvasBitmap.CreateFromBytes(
            session.Device,
            pixels,
            cols,
            rows,
            DirectXPixelFormat.B8G8R8A8UIntNormalized);
        session.DrawImage(bitmap, new Rect(padLeft, padTop, plotW, plotH));
        session.DrawText(matrixLabel, padLeft + plotW - 44f, padTop + 2f, Color.FromArgb(135, 190, 205, 225), AxisLabelFormat);
    }

    private static void RenderVectorscope(
        CanvasDrawingSession session,
        float width,
        float height,
        byte[] bgra,
        int frameStrideWidth,
        PreviewScopeCropRect region,
        double kr,
        double kg,
        double kb,
        string matrixLabel)
    {
        var centerX = width / 2f;
        var centerY = height / 2f;
        var radius = Math.Max(16f, Math.Min(width, height) / 2f - 18f);

        var gridColor = Color.FromArgb(75, 255, 255, 255);
        session.DrawCircle(centerX, centerY, radius, gridColor, 1.2f);
        session.DrawCircle(centerX, centerY, radius * 0.75f, Color.FromArgb(38, 255, 255, 255), 1f);
        session.DrawCircle(centerX, centerY, radius * 0.5f, Color.FromArgb(38, 255, 255, 255), 1f);
        session.DrawLine(centerX - radius, centerY, centerX + radius, centerY, gridColor, 1f);
        session.DrawLine(centerX, centerY - radius, centerX, centerY + radius, gridColor, 1f);

        var invCb = 0.5 / (1.0 - kb);
        var invCr = 0.5 / (1.0 - kr);

        // 75% color bar target markers computed dynamically for the active matrix
        DrawVectorTargetForRgb(session, centerX, centerY, radius, 1, 0, 0, kr, kg, kb, invCb, invCr, "R", Color.FromArgb(200, 255, 95, 95));
        DrawVectorTargetForRgb(session, centerX, centerY, radius, 1, 0, 1, kr, kg, kb, invCb, invCr, "Mg", Color.FromArgb(200, 240, 110, 255));
        DrawVectorTargetForRgb(session, centerX, centerY, radius, 0, 0, 1, kr, kg, kb, invCb, invCr, "B", Color.FromArgb(200, 95, 165, 255));
        DrawVectorTargetForRgb(session, centerX, centerY, radius, 0, 1, 1, kr, kg, kb, invCb, invCr, "Cy", Color.FromArgb(200, 85, 235, 245));
        DrawVectorTargetForRgb(session, centerX, centerY, radius, 0, 1, 0, kr, kg, kb, invCb, invCr, "G", Color.FromArgb(200, 90, 235, 130));
        DrawVectorTargetForRgb(session, centerX, centerY, radius, 1, 1, 0, kr, kg, kb, invCb, invCr, "Yl", Color.FromArgb(200, 250, 230, 85));

        const int grid = 160;
        var density = new int[grid * grid];
        var sumR = new int[grid * grid];
        var sumG = new int[grid * grid];
        var sumB = new int[grid * grid];
        var stepX = Math.Max(1, region.Width / 300);
        var stepY = Math.Max(1, region.Height / 200);
        var endY = region.Top + region.Height;
        var endX = region.Left + region.Width;
        var maxDensity = 1;

        for (var y = region.Top; y < endY; y += stepY)
        {
            var rowOffset = y * frameStrideWidth * 4;
            for (var x = region.Left; x < endX; x += stepX)
            {
                var i = rowOffset + x * 4;
                var b = bgra[i];
                var g = bgra[i + 1];
                var r = bgra[i + 2];

                var rf = r / 255.0;
                var gf = g / 255.0;
                var bf = b / 255.0;
                var luma = kr * rf + kg * gf + kb * bf;
                var cb = (bf - luma) * invCb;
                var cr = (rf - luma) * invCr;

                var gx = Math.Clamp((int)((cb + 0.5) * (grid - 1)), 0, grid - 1);
                var gy = Math.Clamp((int)((0.5 - cr) * (grid - 1)), 0, grid - 1);
                var idx = gy * grid + gx;
                var count = ++density[idx];
                sumR[idx] += r;
                sumG[idx] += g;
                sumB[idx] += b;
                if (count > maxDensity)
                {
                    maxDensity = count;
                }
            }
        }

        var pixels = new byte[grid * grid * 4];
        var logMax = Math.Log(1.0 + maxDensity);
        for (var gy = 0; gy < grid; gy++)
        {
            var rowBase = gy * grid;
            for (var gx = 0; gx < grid; gx++)
            {
                var idx = rowBase + gx;
                var count = density[idx];
                if (count == 0)
                {
                    continue;
                }

                var intensity = Math.Clamp(Math.Log(1.0 + count) / logMax, 0.25, 1.0);
                var alpha = (byte)(intensity * 245);
                var avgR = Math.Clamp(sumR[idx] / count + 45, 75, 255);
                var avgG = Math.Clamp(sumG[idx] / count + 45, 75, 255);
                var avgB = Math.Clamp(sumB[idx] / count + 45, 75, 255);
                var p = idx * 4;
                // Premultiplied BGRA for CanvasBitmap
                pixels[p] = (byte)(avgB * alpha / 255);
                pixels[p + 1] = (byte)(avgG * alpha / 255);
                pixels[p + 2] = (byte)(avgR * alpha / 255);
                pixels[p + 3] = alpha;
            }
        }

        using var bitmap = CanvasBitmap.CreateFromBytes(
            session.Device,
            pixels,
            grid,
            grid,
            DirectXPixelFormat.B8G8R8A8UIntNormalized);
        session.DrawImage(bitmap, new Rect(centerX - radius, centerY - radius, radius * 2f, radius * 2f));
        session.DrawText(matrixLabel, 8f, 6f, Color.FromArgb(135, 190, 205, 225), AxisLabelFormat);
    }

    private static void DrawVectorTargetForRgb(
        CanvasDrawingSession session,
        float centerX,
        float centerY,
        float radius,
        double r,
        double g,
        double b,
        double kr,
        double kg,
        double kb,
        double invCb,
        double invCr,
        string label,
        Color color)
    {
        var luma = kr * r + kg * g + kb * b;
        var cb = (b - luma) * invCb;
        var cr = (r - luma) * invCr;
        var tx = centerX + (float)(cb * 1.5 * radius);
        var ty = centerY - (float)(cr * 1.5 * radius);
        session.DrawRectangle(tx - 5f, ty - 5f, 10f, 10f, color, 1.1f);
        session.DrawText(label, tx + 7f, ty - 7f, color, AxisLabelFormat);
    }
}
