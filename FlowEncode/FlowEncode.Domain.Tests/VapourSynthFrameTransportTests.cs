using System.IO.MemoryMappedFiles;
using FlowEncode.Infrastructure;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FlowEncode.Domain.Tests;

[TestClass]
public class VapourSynthFrameTransportTests
{
    [TestMethod]
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    public async Task SharesViewAcrossFramesAndOnlyReusesExactSizedBuffers()
    {
        if (!OperatingSystem.IsWindows()) return;
        using var transport = new SharedMemoryPreviewFrameTransportSession(32);
        using var mapping = MemoryMappedFile.OpenExisting(transport.Descriptor.SharedMemoryName);
        using var writer = mapping.CreateViewAccessor();
        var buffer = new byte[32];
        foreach (var length in new[] { 32, 32, 16, 4, 32 })
        {
            var bytes = new byte[length];
            Random.Shared.NextBytes(bytes);
            writer.WriteArray(0, bytes, 0, length);
            var result = await transport.ReadFrameAsync(length, buffer);
            Assert.AreEqual(length == buffer.Length, ReferenceEquals(result, buffer));
            CollectionAssert.AreEqual(bytes, result);
            buffer = result;
        }
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => transport.ReadFrameAsync(33));
        transport.Dispose();
        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => transport.ReadFrameAsync(4));
    }
}
