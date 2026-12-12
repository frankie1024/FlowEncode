using System.Diagnostics;
using FlowEncode.Application;
using FlowEncode.Domain;
using FlowEncode.Infrastructure;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FlowEncode.Domain.Tests;

[TestClass]
public class VapourSynthDiagnosticsWorkerTests
{
    private sealed class Probe : IToolProbeService
    {
        public string Path { get; set; } = "";
        public Task<ToolProbeResult> ProbeAsync(RegisteredToolKind kind, CancellationToken cancellationToken = default)
            => Task.FromResult(new ToolProbeResult(kind, ReadinessState.Ready, default, "", Path, "", "", ""));
        public Task<IReadOnlyList<ToolProbeResult>> ProbeAllAsync(CancellationToken cancellationToken = default)
            => throw new NotSupportedException();
        public void InvalidateCache() { }
    }

    [TestMethod]
    public async Task ReusesWorkerAndRefreshesAfterInvalidationInterpreterSwitchAndExit()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var stub = Path.Combine(AppContext.BaseDirectory, "ToolStub", "FlowEncode.ToolStub.exe");
            var probe = new Probe { Path = stub };
            using var service = new VapourSynthWorkspaceLanguageService(probe, root.FullName);
            var first = await service.DiagnoseScriptAsync(null, "a");
            Assert.IsTrue(first.IsRuntimeReady, first.RuntimeSummary);
            var pid = service.WorkerId;
            Assert.AreSame(first, await service.DiagnoseScriptAsync(null, "a"));
            await service.DiagnoseScriptAsync(null, "b");
            Assert.AreEqual(pid, service.WorkerId);
            await service.GetLanguageFeaturesAsync(forceRefresh: true);
            var refreshed = await service.DiagnoseScriptAsync(null, "b");
            Assert.AreNotEqual(first.RuntimeSummary, refreshed.RuntimeSummary);
            service.InvalidateCaches();
            var changed = await service.DiagnoseScriptAsync(null, "b");
            Assert.AreNotEqual(refreshed.RuntimeSummary, changed.RuntimeSummary);
            Assert.AreEqual(pid, service.WorkerId, "Cache invalidation should clear the worker index in-place without respawning the process.");
            foreach (var file in Directory.GetFiles(Path.GetDirectoryName(stub)!))
            {
                File.Copy(file, Path.Combine(root.FullName, Path.GetFileName(file)));
            }
            probe.Path = Path.Combine(root.FullName, Path.GetFileName(stub));
            var switched = await service.DiagnoseScriptAsync(null, "b");
            Assert.AreNotEqual(changed.RuntimeSummary, switched.RuntimeSummary);
            Assert.AreNotEqual(pid, service.WorkerId);
            using var process = Process.GetProcessById(service.WorkerId!.Value);
            process.Kill();
            await process.WaitForExitAsync();
            Assert.AreEqual(switched.RuntimeSummary, (await service.DiagnoseScriptAsync(null, "c")).RuntimeSummary);
            Assert.AreNotEqual(process.Id, service.WorkerId);
        }
        finally
        {
            root.Delete(true);
        }
    }
}
