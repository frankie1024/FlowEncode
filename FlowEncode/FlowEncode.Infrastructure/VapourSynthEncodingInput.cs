using System.Text;
using FlowEncode.Domain;

namespace FlowEncode.Infrastructure;

internal sealed class VapourSynthEncodingInput : IDisposable
{
    private readonly Action<string> _onCleanupFailure;

    private VapourSynthEncodingInput(string scriptPath, VapourSynthScriptSnapshot snapshot, Action<string> onCleanupFailure)
    {
        ScriptPath = scriptPath;
        Snapshot = snapshot;
        _onCleanupFailure = onCleanupFailure;
    }

    public string ScriptPath { get; }

    public VapourSynthScriptSnapshot Snapshot { get; }

    public static VapourSynthEncodingInput? Capture(
        string sourcePath,
        InputPipelineKind pipelineKind,
        Action<string> onCleanupFailure)
    {
        if (pipelineKind != InputPipelineKind.VapourSynth)
        {
            return null;
        }

        var originalPath = Path.GetFullPath(sourcePath);
        var path = Path.Combine(Path.GetTempPath(), $"flowencode-vpy-{Guid.NewGuid():N}.vpy");
        var snapshot = new VapourSynthScriptSnapshot(Convert.ToBase64String(File.ReadAllBytes(originalPath)));
        var originalPathBase64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(originalPath));
        var runner = $$"""
            def _flowencode_run_snapshot():
                import base64
                import io
                import linecache
                import os
                import sys
                import tokenize
                source_path = base64.b64decode("{{originalPathBase64}}").decode("utf-8")
                source_bytes = base64.b64decode("{{snapshot.Base64Content}}")
                code = compile(source_bytes, source_path, "exec")
                encoding = tokenize.detect_encoding(io.BytesIO(source_bytes).readline)[0]
                lines = source_bytes.decode(encoding).splitlines(keepends=True)
                linecache.cache[source_path] = (len(source_bytes), None, lines, source_path)
                source_dir = os.path.dirname(source_path)
                os.chdir(source_dir)
                if not sys.path or sys.path[0] != source_dir:
                    sys.path.insert(0, source_dir)
                context = globals()
                context["__file__"] = source_path
                del context["_flowencode_run_snapshot"]
                exec(code, context)

            _flowencode_run_snapshot()
            """;
        var input = new VapourSynthEncodingInput(path, snapshot, onCleanupFailure);
        try
        {
            File.WriteAllText(path, runner);
            return input;
        }
        catch
        {
            input.Dispose();
            throw;
        }
    }

    public void Dispose() =>
        BestEffortCleanup.DeleteFile(ScriptPath, $"frozen VapourSynth input '{ScriptPath}'", _onCleanupFailure);
}
