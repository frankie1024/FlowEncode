using System;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace FlowEncode.Infrastructure;

internal static class Av1anFfmpegAdapter
{
    internal const string ExecutableVariable = "FLOWENCODE_AV1AN_FFMPEG";

    // Av1an 0.6 passes this output-only option before the first metric input.
    // Leave all non-metric calls and any output queue settings untouched.
    internal static string[] AdjustArguments(string[] args)
    {
        var queue = Array.IndexOf(args, "-thread_queue_size");
        var input = Array.IndexOf(args, "-i");
        var filter = Array.IndexOf(args, "-filter_complex");
        if (queue < 0 || queue + 1 >= input || args[queue + 1] != "1024" ||
            filter <= input || filter + 1 >= args.Length ||
            !(args[filter + 1].Contains("libvmaf=") || args[filter + 1].Contains("xpsnr=")))
        {
            return args;
        }

        return args.Take(queue).Concat(args.Skip(queue + 2)).ToArray();
    }

    private static int Main(string[] args)
    {
        var path = Environment.GetEnvironmentVariable(ExecutableVariable);
        if (string.IsNullOrEmpty(path) || !Path.IsPathRooted(path) || !File.Exists(path) ||
            string.Equals(Path.GetFullPath(path), typeof(Av1anFfmpegAdapter).Assembly.Location, StringComparison.OrdinalIgnoreCase))
        {
            Console.Error.WriteLine("FlowEncode could not resolve the FFmpeg executable for Av1an.");
            return 1;
        }

        // Inherit Av1an's binary pipes directly, without decoding frames as text.
        Environment.SetEnvironmentVariable(ExecutableVariable, null);
        // Inherit the hidden console too. CREATE_NO_WINDOW here breaks pipe inheritance on .NET Framework.
        var start = new ProcessStartInfo(path, string.Join(" ", AdjustArguments(args).Select(CommandLineDisplay.Quote)))
        {
            UseShellExecute = false
        };
        using var child = Process.Start(start);
        if (child == null) return 1;
        child.WaitForExit();
        return child.ExitCode;
    }
}
