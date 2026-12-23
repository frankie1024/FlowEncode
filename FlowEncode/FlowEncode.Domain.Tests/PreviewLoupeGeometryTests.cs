using FlowEncode.Application;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FlowEncode.Domain.Tests;

[TestClass]
public sealed class PreviewLoupeGeometryTests
{
    [TestMethod]
    public void StepZoom_WalksDiscreteStepsAndClampsAtBounds()
    {
        Assert.AreEqual(2, PreviewLoupeGeometry.StepZoom(2, -1));
        Assert.AreEqual(4, PreviewLoupeGeometry.StepZoom(2, 1));
        Assert.AreEqual(6, PreviewLoupeGeometry.StepZoom(4, 1));
        Assert.AreEqual(8, PreviewLoupeGeometry.StepZoom(6, 1));
        Assert.AreEqual(12, PreviewLoupeGeometry.StepZoom(8, 1));
        Assert.AreEqual(16, PreviewLoupeGeometry.StepZoom(12, 1));
        Assert.AreEqual(16, PreviewLoupeGeometry.StepZoom(16, 1));
        Assert.AreEqual(12, PreviewLoupeGeometry.StepZoom(16, -1));
        Assert.AreEqual(8, PreviewLoupeGeometry.StepZoom(9, -1));
    }

    [TestMethod]
    public void GridThresholds_MatchZoomAndSubsamplingRules()
    {
        Assert.IsFalse(PreviewLoupeGeometry.ShouldShowPixelGrid(4));
        Assert.IsTrue(PreviewLoupeGeometry.ShouldShowPixelGrid(6));
        Assert.IsTrue(PreviewLoupeGeometry.ShouldShowPixelGrid(16));

        Assert.IsFalse(PreviewLoupeGeometry.ShouldShowChromaBlockGrid(6, 1, 1));
        Assert.IsTrue(PreviewLoupeGeometry.ShouldShowChromaBlockGrid(8, 1, 1));
        Assert.IsFalse(PreviewLoupeGeometry.ShouldShowChromaBlockGrid(8, 1, 0));
        Assert.IsFalse(PreviewLoupeGeometry.ShouldShowChromaBlockGrid(16, 0, 0));
    }

    [TestMethod]
    public void ComputeSampleRect_CentersTargetPixelAndClampsAtFrameCorner()
    {
        // Corner (0, 0): negative source pixels are clamped away, while center cell stays centered in the pane.
        var corner = PreviewLoupeGeometry.ComputeSampleRect(
            centerX: 0,
            centerY: 0,
            frameWidth: 1920,
            frameHeight: 1080,
            zoomFactor: 8,
            paneSize: 224);

        Assert.AreEqual(0, corner.SourceX);
        Assert.AreEqual(0, corner.SourceY);
        Assert.AreEqual(108.0, corner.CenterCellLeft);
        Assert.AreEqual(108.0, corner.CenterCellTop);
        Assert.AreEqual(corner.CenterCellLeft, corner.DestX);
        Assert.AreEqual(corner.CenterCellTop, corner.DestY);
        Assert.AreEqual(corner.SourceWidth * 8.0, corner.DestWidth);
        Assert.AreEqual(corner.SourceHeight * 8.0, corner.DestHeight);

        // Interior pixel (500, 300): full pane covered around center.
        var interior = PreviewLoupeGeometry.ComputeSampleRect(
            centerX: 500,
            centerY: 300,
            frameWidth: 1920,
            frameHeight: 1080,
            zoomFactor: 8,
            paneSize: 224);

        Assert.IsTrue(interior.SourceX < 500);
        Assert.IsTrue(interior.SourceX + interior.SourceWidth > 500);
        Assert.AreEqual(interior.CenterCellLeft, interior.DestX + (500 - interior.SourceX) * 8.0, 0.001);
        Assert.AreEqual(interior.CenterCellTop, interior.DestY + (300 - interior.SourceY) * 8.0, 0.001);
    }

    [TestMethod]
    public void ComputeOverlayPosition_FlipsAwayFromRightAndBottomEdges()
    {
        // Plenty of room -> bottom-right of pointer.
        var normal = PreviewLoupeGeometry.ComputeOverlayPosition(
            pointerX: 100,
            pointerY: 120,
            overlayWidth: 226,
            overlayHeight: 252,
            viewportWidth: 1280,
            viewportHeight: 720);
        Assert.AreEqual(120.0, normal.Left);
        Assert.AreEqual(140.0, normal.Top);

        // Near bottom-right corner -> flips to top-left of pointer.
        var flipped = PreviewLoupeGeometry.ComputeOverlayPosition(
            pointerX: 1200,
            pointerY: 680,
            overlayWidth: 226,
            overlayHeight: 252,
            viewportWidth: 1280,
            viewportHeight: 720);
        Assert.AreEqual(1200 - 20 - 226, flipped.Left);
        Assert.AreEqual(680 - 20 - 252, flipped.Top);
    }
}
