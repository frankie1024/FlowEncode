using FlowEncode.Application;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FlowEncode.Domain.Tests;

[TestClass]
public sealed class PreviewBasketStoreTests
{
    [TestMethod]
    public void ReopenSameTarget_RestoresSortedFramesAndHonorsRemovalAndClear()
    {
        var store = new PreviewBasketStore();
        var request = new VapourSynthPreviewOpenRequest("clip.vpy", "clip.vpy", "original", ".");
        var key = PreviewBasketStore.GetTargetKey(request);
        var windowFrames = new List<int> { 30, 10, 30, 20 };
        store.Save(key, windowFrames);
        windowFrames.Clear();

        var reopenedKey = PreviewBasketStore.GetTargetKey(request with { Content = "edited" });
        CollectionAssert.AreEqual(new[] { 10, 20, 30 }, store.Load(reopenedKey).ToArray());
        store.Save(reopenedKey, new[] { 10, 30 });
        CollectionAssert.AreEqual(new[] { 10, 30 }, store.Load(key).ToArray());
        store.Save(reopenedKey, []);
        Assert.AreEqual(0, store.Load(key).Count);
    }

    [TestMethod]
    public void EditingShorterOutput_PreservesBookmarksFromLongerOutput()
    {
        var store = new PreviewBasketStore();
        const string key = "tab:1";
        store.Save(key, [17, 49, 90]);

        store.SaveVisibleFrames(key, totalFrames: 50, [17, 21]);

        CollectionAssert.AreEqual(new[] { 17, 21, 90 }, store.Load(key).ToArray());
    }

    [TestMethod]
    public void QuickCompare_UsesFullOrderedPathsInsteadOfDisplayNames()
    {
        var store = new PreviewBasketStore();
        var sourceA = Path.Combine("first", "video.mkv");
        var differentA = Path.Combine("second", "video.mkv");
        var sourceB = Path.Combine("encode", "video.mkv");
        var request = new VapourSynthPreviewOpenRequest(null, "video.mkv vs video.mkv", "", ".")
        {
            PreviewTargetKey = PreviewBasketStore.GetFilePairKey(sourceA, sourceB)
        };
        store.Save(PreviewBasketStore.GetTargetKey(request), [42]);

        var renamed = request with { DisplayName = "Source vs Encode" };
        var differentPair = request with { PreviewTargetKey = PreviewBasketStore.GetFilePairKey(differentA, sourceB) };
        var reversedPair = request with { PreviewTargetKey = PreviewBasketStore.GetFilePairKey(sourceB, sourceA) };
        CollectionAssert.AreEqual(new[] { 42 }, store.Load(PreviewBasketStore.GetTargetKey(renamed)).ToArray());
        Assert.AreEqual(0, store.Load(PreviewBasketStore.GetTargetKey(differentPair)).Count);
        Assert.AreEqual(0, store.Load(PreviewBasketStore.GetTargetKey(reversedPair)).Count);
    }

    [TestMethod]
    public void UnsavedTabs_WithSameDisplayNameKeepSeparateBaskets()
    {
        var store = new PreviewBasketStore();
        var request = new VapourSynthPreviewOpenRequest(null, "Untitled", "", ".") { PreviewTargetKey = "tab:1" };
        var other = request with { PreviewTargetKey = "tab:2" };
        store.Save(PreviewBasketStore.GetTargetKey(request), [17]);
        store.Save(PreviewBasketStore.GetTargetKey(other), [90]);

        CollectionAssert.AreEqual(new[] { 17 }, store.Load(PreviewBasketStore.GetTargetKey(request)).ToArray());
        CollectionAssert.AreEqual(new[] { 90 }, store.Load(PreviewBasketStore.GetTargetKey(other)).ToArray());
    }

    [TestMethod]
    public void SaveMetadata_RetainsActiveFramesAndPrunesRemovedOnes()
    {
        var store = new PreviewBasketStore();
        const string key = "tab:meta";
        store.Save(key, [100, 200]);
        store.SaveMetadata(key, 100, new PreviewBasketFrameMetadata("B", "dark"));
        store.SaveMetadata(key, 200, new PreviewBasketFrameMetadata("P", "light"));

        Assert.AreEqual(new PreviewBasketFrameMetadata("B", "dark"), store.GetMetadata(key, 100));
        store.Save(key, [100]);
        Assert.AreEqual(new PreviewBasketFrameMetadata("B", "dark"), store.GetMetadata(key, 100));
        Assert.IsNull(store.GetMetadata(key, 200));
    }
}
