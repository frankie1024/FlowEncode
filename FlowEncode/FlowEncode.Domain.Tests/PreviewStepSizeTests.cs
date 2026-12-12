using FlowEncode.Domain;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FlowEncode.Domain.Tests;

[TestClass]
public sealed class PreviewStepSizeTests
{
    [TestMethod]
    public void SwitchingModesKeepsBothValuesAndUsesCurrentOutputRate()
    {
        var step = new PreviewStepSize();
        step.SetValue(false, 10);
        step.SetValue(true, 0.5);

        Assert.AreEqual(10d, step.GetValue(false));
        Assert.AreEqual(0.5, step.GetValue(true));
        Assert.AreEqual(12, step.FrameCount(true, 24000d / 1001));
        Assert.AreEqual(30, step.FrameCount(true, 60));
        Assert.AreEqual(10, step.FrameCount(false, 60));
    }

    [TestMethod]
    public void FractionalFramesAndShortTimeStepsAlwaysMoveAtLeastOneFrame()
    {
        var step = new PreviewStepSize();
        step.SetValue(false, 2.6);
        Assert.AreEqual(3, step.FrameCount(false, 24));
        step.SetValue(false, 0);
        step.SetValue(true, 0.001);
        Assert.AreEqual(1, step.FrameCount(false, 24));
        Assert.AreEqual(1, step.FrameCount(true, 24));
    }

    [TestMethod]
    public void ClearingAnInputKeepsItsLastValidValueAndLargeStepsAreBounded()
    {
        var step = new PreviewStepSize();
        step.SetValue(false, 5000);
        step.SetValue(true, 5000);
        step.SetValue(false, double.NaN);
        step.SetValue(true, double.NaN);
        Assert.AreEqual(5000d, step.GetValue(false));
        Assert.AreEqual(3600d, step.GetValue(true));
        Assert.AreEqual(int.MaxValue, step.FrameCount(true, int.MaxValue));
    }
}
