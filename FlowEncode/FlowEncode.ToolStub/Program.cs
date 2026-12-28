using System.Text.Json;
using System.Text.RegularExpressions;

Console.OutputEncoding = new System.Text.UTF8Encoding(false);

// A real child process for lifecycle tests, independent of licensed external tools.
var tool = Path.GetFileNameWithoutExtension(Environment.ProcessPath!);
string? Option(string name) { var i = Array.IndexOf(args, name); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
var businessScenarioPath = Path.Combine(AppContext.BaseDirectory, "business-scenario.txt");
var businessScenario = File.Exists(businessScenarioPath) ? File.ReadAllText(businessScenarioPath).Trim() : null;
if (businessScenario is not null)
{
    await File.AppendAllTextAsync(Path.Combine(AppContext.BaseDirectory, tool + "-calls.log"), string.Join(" ", args) + "\n");
    if (businessScenario == "probe-hang" && tool == "av1an")
    {
        await File.WriteAllTextAsync(Path.Combine(AppContext.BaseDirectory, "probe-pid.txt"), Environment.ProcessId.ToString());
        await Task.Delay(TimeSpan.FromMinutes(1));
        return 0;
    }
}
if (args.Any(arg => arg.EndsWith("introspect_runtime.py")))
{
    Console.WriteLine("""{"isRuntimeReady":true,"runtimeSummary":"test","coreMembers":[],"namespaces":[],"diagnosticsIndex":{}}""");
    return 0;
}
if (args.Contains("--worker") && args.Any(arg => arg.EndsWith("diagnose_script.py")))
{
    long version = -1;
    while (Console.ReadLine() is { } line)
    {
        using var request = JsonDocument.Parse(line);
        var root = request.RootElement;
        if (root.TryGetProperty("type", out var typeElement) && typeElement.GetString() == "clearIndex")
        {
            version = -1;
            Console.WriteLine(JsonSerializer.Serialize(new { cleared = true }));
        }
        else if (root.TryGetProperty("indexVersion", out var indexVersion))
        {
            version = indexVersion.GetInt64();
            Console.WriteLine(JsonSerializer.Serialize(new { indexVersion = version }));
        }
        else
        {
            var requestId = root.GetProperty("requestId").GetInt64();
            Console.WriteLine(version < 0 ? JsonSerializer.Serialize(new { requestId, needsIndex = true })
                : JsonSerializer.Serialize(new { requestId, isRuntimeReady = true, runtimeSummary = version.ToString(), diagnostics = Array.Empty<string>() }));
        }
    }
    return 0;
}
if (tool is "vspipe" or "x264")
    await File.AppendAllTextAsync(Path.Combine(AppContext.BaseDirectory, tool + "-calls.log"), string.Join(" ", args) + "\n");
if (tool == "python" && args.Contains("-c"))
{
    await File.AppendAllTextAsync(Path.Combine(AppContext.BaseDirectory, "python-probes.log"), "probe\n");
    Console.WriteLine($"3.14.10\n{Environment.ProcessPath}\n64\nAMD64\nVS_PRESENT");
    return 0;
}
if (args.Contains("--hold-child")) { await Task.Delay(TimeSpan.FromMinutes(1)); return 0; }
var deewVersionFile = Path.Combine(AppContext.BaseDirectory, "deew-version.txt");
var deewVersion = File.Exists(deewVersionFile) ? File.ReadAllText(deewVersionFile).Trim() : "5.10.0";
if (tool.Equals("ffvship", StringComparison.OrdinalIgnoreCase))
{
    if (args.Contains("--version"))
    {
        Console.WriteLine("FFVship 5.1.2-a");
        Console.WriteLine("Linked against libvship version 5.1.2");
        Console.WriteLine("Vulkan version");
        return 0;
    }

    if (businessScenario == "ffvship-hang")
    {
        await File.WriteAllTextAsync(Path.Combine(AppContext.BaseDirectory, "ffvship-pid.txt"), Environment.ProcessId.ToString());
        Console.WriteLine("10");
        Console.Out.Flush();
        await Task.Delay(TimeSpan.FromMinutes(1));
        return 0;
    }

    if (businessScenario == "ffvship-fail")
    {
        for (var i = 1; i <= 45; i++)
        {
            Console.Error.WriteLine($"[warning] decoder notice #{i}");
        }

        Console.Error.WriteLine("No compatible Vulkan GPU found");
        return 1;
    }

    var metric = Option("-m") ?? "SSIMULACRA2";
    Console.WriteLine("4");
    if (metric.Equals("Butteraugli", StringComparison.OrdinalIgnoreCase))
    {
        // Out-of-order lines: subjectiveIndex NormQ Norm3 NormINF
        Console.WriteLine("2 0.8 1.2 4.9");
        Console.WriteLine("0 0.5 0.9 2.1");
        Console.WriteLine("3 0.6 1.0 2.5");
        Console.WriteLine("1 0.7 1.1 3.2");
    }
    else if (metric.Equals("CVVDP", StringComparison.OrdinalIgnoreCase))
    {
        Console.WriteLine("0 9.6");
        Console.WriteLine("1 9.4");
        Console.WriteLine("2 8.9");
        Console.WriteLine("3 9.2");
    }
    else
    {
        Console.WriteLine("2 71.5");
        Console.WriteLine("0 86.2");
        Console.WriteLine("3 82.0");
        Console.WriteLine("1 78.4");
    }
    return 0;
}
if (businessScenario == "condor-1.0" && tool == "av1an")
{
    if (args.Contains("--version"))
    {
        Console.WriteLine("1.0.0-unstable (rev e74c3e2) (Release)");
        Console.WriteLine("VapourSynth Plugins Installed");
        Console.WriteLine("Encoders Installed");
        Console.WriteLine("Quality Metric Libraries");
        return 0;
    }

    Console.Error.WriteLine("error: unexpected argument found");
    return 2;
}
if (args.Contains("--version") || args.Contains("-version") || args.Contains("--help"))
{
    var deeVersion = businessScenario == "legacy-dee" ? "6.6.0" : "6.7.0+test";
    var toolVersionFile = Path.Combine(AppContext.BaseDirectory, tool + "-version.txt");
    var toolVersion = File.Exists(toolVersionFile) ? File.ReadAllText(toolVersionFile).Trim() : "1.0.0";
    Console.WriteLine(tool.StartsWith("deew") ? $"deew {deewVersion}" : tool.StartsWith("dee_") && tool != "dee_shim" ? $"Dolby Encoding Engine version {deeVersion}" : tool + " version " + toolVersion);
    return 0;
}
if (tool == "vspipe" && args.Contains("--info"))
{
    var scriptText = await File.ReadAllTextAsync(args[^1]);
    var frozenBytes = Regex.Match(scriptText, """source_bytes = base64\.b64decode\("([A-Za-z0-9+/=]*)"\)""");
    if (frozenBytes.Success)
    {
        scriptText = System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(frozenBytes.Groups[1].Value)).TrimStart('\uFEFF');
    }
    using var script = JsonDocument.Parse(scriptText);
    var mediaPath = script.RootElement.GetProperty("source").GetString()!;
    if (!File.Exists(mediaPath))
    {
        Console.Error.WriteLine("Script evaluation failed:");
        Console.Error.WriteLine("Traceback (most recent call last):");
        Console.Error.WriteLine($"FileNotFoundError: Source file does not exist: {mediaPath}");
        return 1;
    }
    var bits = script.RootElement.TryGetProperty("bits", out var bitsElement) ? bitsElement.GetInt32() : 8;
    Console.WriteLine($"Width: 16\nHeight: 16\nFrames: 24\nFormat Name: YUV420P{bits}\nBits: {bits}\nFPS: 24/1");
    return 0;
}
if (tool == "x264") return 0;
if (businessScenario is not null && tool == "ffmpeg" && args.Contains("-thread_queue_size"))
{
    return 0;
}
if (businessScenario is not null && tool == "ffmpeg" && args.Contains("-muxers"))
{
    Console.WriteLine("yuv4mpegpipe");
    return 0;
}
if (businessScenario == "opus-libopus-noduration" && tool == "ffmpeg")
{
    if (args.Contains("-encoders"))
    {
        Console.WriteLine(" A..... libopus              libopus Opus");
        return 0;
    }

    if (args.Contains("-filters"))
    {
        Console.WriteLine(" ... channelmap        A->A       Remap audio channels.");
        return 0;
    }

    var progressPath = Option("-progress");
    var outputPath = args[^1];
    Console.Error.WriteLine("Input #0, truehd, from 'movie.thd':");
    Console.Error.Flush();
    if (!string.IsNullOrWhiteSpace(progressPath))
    {
        await File.WriteAllTextAsync(progressPath, "out_time=00:00:12.000000\nspeed=36.0x\nprogress=continue\n");
        await Task.Delay(350);
    }

    Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);
    await File.WriteAllTextAsync(outputPath, "encoded opus");
    if (!string.IsNullOrWhiteSpace(progressPath))
    {
        await File.AppendAllTextAsync(progressPath, "out_time=00:00:24.000000\nspeed=40.0x\nprogress=end\n");
    }

    return 0;
}
if (businessScenario is not null && tool == "ffmpeg" && (args.Contains("-encoders") || args.Contains("-filters")))
    return 0;
if (businessScenario == "opus-libopus-noduration" && tool == "ffprobe")
{
    if (args.Contains("-show_packets"))
    {
        Console.WriteLine("{\"packets\":[]}");
        return 0;
    }

    if (Option("-show_entries") == "stream=codec_name,channels,sample_rate")
    {
        Console.WriteLine("{\"streams\":[{\"codec_name\":\"opus\",\"channels\":8,\"sample_rate\":\"48000\"}]}");
        return 0;
    }

    Console.WriteLine("{\"format\":{\"format_name\":\"truehd\"},\"streams\":[{\"codec_name\":\"truehd\",\"channels\":8,\"channel_layout\":\"7.1\",\"sample_rate\":\"48000\",\"bits_per_raw_sample\":\"24\"}]}");
    return 0;
}
if (businessScenario is not null && tool == "ffprobe")
{
    if (args.Contains("-show_chapters"))
    {
        var mode = Path.Combine(AppContext.BaseDirectory, "chapter-probe.txt");
        if (File.Exists(mode))
        {
            if (File.ReadAllText(mode) == "fail") return 1;
            Console.WriteLine("""{"chapters":[]}""");
            return 0;
        }
        Console.WriteLine("{\"chapters\":[{\"id\":1,\"start_time\":\"0.000000\",\"tags\":{\"title\":\"序幕\"}},{\"id\":2,\"start_time\":\"312.345000\",\"tags\":{\"title\":\"第一章\"}}]}");
        return 0;
    }

    if (Option("-show_entries") == "stream=codec_name,pix_fmt,nb_read_packets")
    {
        if (businessScenario == "broken-output") return 1;
        if (Path.GetFileName(args[^1]) == "output.mkv")
        {
            var codec = businessScenario == "wrong-codec" ? "hevc" : "h264";
            var pix_fmt = businessScenario == "wrong-depth" ? "yuv420p10le" : "yuv420p";
            Console.WriteLine(JsonSerializer.Serialize(new { streams = new[] { new { codec_name = codec, pix_fmt, nb_read_packets = "24" } } }));
            return 0;
        }
        Console.WriteLine("{\"streams\":[{\"codec_name\":\"av1\",\"pix_fmt\":\"yuv420p10le\",\"nb_read_packets\":\"1\"}]}");
        return 0;
    }

    var isVideoCheck = Option("-of") == "csv=p=0";
    Console.WriteLine(isVideoCheck ? businessScenario == "broken-output" ? "" : "video"
        : "{\"streams\":[{\"codec_name\":\"pcm_s24le\",\"channels\":2,\"channel_layout\":\"stereo\",\"sample_rate\":\"48000\"}]}");
    return 0;
}
if (businessScenario is not null && tool == "av1an")
{
    void Emit(string type) => Console.WriteLine(JsonSerializer.Serialize(new { type, ts = DateTimeOffset.UtcNow, message = "test backend failure" }));
    if (businessScenario is "failure-then-complete" or "cancel-then-complete")
        Emit(businessScenario == "failure-then-complete" ? "run_failed" : "run_cancelled");
    var outputFile = Option("-o")!;
    if (businessScenario != "no-output")
    {
        Directory.CreateDirectory(Path.GetDirectoryName(outputFile)!);
        await File.WriteAllTextAsync(outputFile, businessScenario == "empty-output" ? "" : "encoded video");
    }
    Emit("run_completed");
    if (businessScenario == "complete-then-failure") Emit("run_failed");
    return 0;
}
if (businessScenario is "disc-scan" or "disc-scan-legacy" && tool == "eac3to")
{
    if (businessScenario == "disc-scan-legacy" && args.Contains("-minDuration=0"))
    {
        Console.Error.WriteLine("Unknown option: -minDuration=0");
        return 1;
    }
    Console.WriteLine(args.Any(arg => arg.EndsWith(')'))
        ? "1: h264/AVC, 1920x1080p24"
        : "1) 00001.mpls, 00001.m2ts, 2:19:03");
    return 0;
}
if (businessScenario is "mkv-demux" or "mkv-demux-no-chapters" && tool == "eac3to")
{
    if (args.Length == 1 && args[0].EndsWith(".mkv", StringComparison.OrdinalIgnoreCase))
    {
        Console.WriteLine("Fast mode enabled");
        Console.WriteLine("Keeping dialnorm");
        Console.WriteLine("analyze: 100%");
        Console.WriteLine("MKV, 1 video track, 1 audio track, 2 subtitle tracks, 0:00:02, 24p");
        if (businessScenario == "mkv-demux")
        {
            Console.WriteLine("1: Chapters, 12 chapters");
            Console.WriteLine("2: h265/HEVC, 1920x1080p24");
            Console.WriteLine("3: FLAC, [jpn], 2.0 channels, 0:00:02, 24 bits, 48kHz");
            Console.WriteLine("   \"Japanese FLAC\"");
            Console.WriteLine("4: Subtitle (SRT), [chi]");
            Console.WriteLine("5: Subtitle (ASS), [eng]");
        }
        else
        {
            Console.WriteLine("1: h265/HEVC, 1920x1080p24");
            Console.WriteLine("2: FLAC, [jpn], 2.0 channels, 0:00:02, 24 bits, 48kHz");
            Console.WriteLine("3: Subtitle (SRT), [chi]");
        }
        return 0;
    }

    foreach (var stagedOutput in args.Where(a => a.Contains(".flowencode-temp", StringComparison.OrdinalIgnoreCase)))
    {
        var materialized = stagedOutput.EndsWith(".*", StringComparison.Ordinal)
            ? stagedOutput.Replace(".*", stagedOutput.Contains("_video", StringComparison.OrdinalIgnoreCase) ? ".h265" : ".flac")
            : stagedOutput;
        Directory.CreateDirectory(Path.GetDirectoryName(materialized)!);
        await File.WriteAllTextAsync(materialized, "extracted mkv track");
    }

    Console.WriteLine("process: 100%");
    Console.WriteLine("Done.");
    return 0;
}
if (tool == "dgdemux" && businessScenario is "dgdemux-named-outputs" or "dgdemux-missing-audio" or "dgdemux-missing-chapters" or "dgdemux-untagged-outputs")
{
    var prefix = Option("-o")!;
    var untagged = businessScenario == "dgdemux-untagged-outputs";
    await File.WriteAllTextAsync(prefix + (untagged ? ".avc" : " PID 4113.avc"), "extracted video");
    await File.WriteAllTextAsync(prefix + ".qp.txt", "chapter keyframes");
    if (businessScenario == "dgdemux-missing-audio")
    {
        await File.WriteAllTextAsync(prefix + " PID 4353 7.1 48 1536 eng DELAY 0ms.dts", "another audio track");
        await File.WriteAllTextAsync(prefix + " PID 4352.txt", "track metadata");
    }
    else
        await File.WriteAllTextAsync(prefix + (untagged ? ".hevc" : " PID 4352 7.1 48 1536 eng DELAY 0ms.dts"), "extracted track");
    if (businessScenario != "dgdemux-missing-chapters")
        await File.WriteAllTextAsync(prefix + ".chapters.txt", "extracted chapters");
    Console.WriteLine("Done!");
    return 0;
}
if (businessScenario is not null && tool is "dgdemux" or "eac3to")
{
    var outputFile = tool == "dgdemux" ? Option("-o") + ".264"
        : args.First(a => a.Contains(".flowencode-temp", StringComparison.OrdinalIgnoreCase)).Replace(".*", ".264");
    if (businessScenario != "no-output")
    {
        Directory.CreateDirectory(Path.GetDirectoryName(outputFile)!);
        await File.WriteAllTextAsync(outputFile, businessScenario == "empty-output" ? "" : "extracted media");
    }
    Console.WriteLine(tool == "dgdemux" ? "Done!" : "Done.");
    return 0;
}
if (tool == "deew" && Version.TryParse(deewVersion, out var parsedDeewVersion) && parsedDeewVersion >= new Version(5, 8, 0) && (args.Contains("--migrate-config") || args.Contains("-gc")))
{
    var configFile = Path.Combine(AppContext.BaseDirectory, "config.toml");
    var templateFile = Path.Combine(AppContext.BaseDirectory, "deew-v2-template.toml");
    string BuildDefaultV2Config()
    {
        var keys = "dd_1_0 dd_2_0 dd_5_1 ddp_1_0 ddp_2_0 ddp_5_1 ddp_7_1_standard ddp_7_1_bluray ddp_atmos_streaming ddp_atmos_standard ddp_atmos_bluray ac4_2_0 ac4_5_1 ac4_atmos ac4_ims aac_2_0".Split(' ');
        return "config_version = 2\nlogo = 1\nsummary_sections = ['deew_info', 'binaries', 'input_info', 'output_info', 'other']\n" +
            "[defaults]\npipe = 'auto'\ntemp_path = ''\nmax_instances = '50%'\noutput_to_input = true\noutput_template = '{stem}'\n" +
            "ddp_mode = 'standard'\nddp_atmos_mode = 'streaming'\nac4_ims_mode = 'general'\n" +
            "surround_phase_shift = true\nlow_pass_filter = true\nsurround_3db_attenuation = false\ntruehdd_warp_mode = ''\ntruehdd_bed_conform = false\ntruehdd_fill_gaps = true\n" +
            "[defaults.bitrates]\n" + string.Join("\n", keys.Select(k => k + " = 256")) + "\n[gui_web]\ntheme = 'system'\n[gui_web.web_users]\n";
    }
    if (!File.Exists(configFile))
    {
        if (args.Contains("-gc"))
        {
            if (File.Exists(templateFile)) File.Copy(templateFile, configFile);
            else await File.WriteAllTextAsync(configFile, BuildDefaultV2Config());
        }
    }
    else if (args.Contains("--migrate-config") && !File.ReadAllText(configFile).Contains("config_version"))
    {
        File.Copy(configFile, Path.Combine(AppContext.BaseDirectory, "config_v1.toml"), true);
        if (File.Exists(templateFile)) File.Copy(templateFile, configFile, true);
        else await File.WriteAllTextAsync(configFile, BuildDefaultV2Config());
    }
    return 0;
}
if (args.Contains("-gc"))
{
    var keys = "dd_1_0 dd_2_0 dd_5_1 ddp_1_0 ddp_2_0 ddp_5_1 ddp_7_1_standard ddp_7_1_bluray ddp_atmos_streaming ddp_atmos_standard ddp_atmos_bluray ac4_2_0 ac4_5_1 ac4_atmos ac4_ims aac_2_0".Split(' ');
    await File.WriteAllTextAsync(Path.Combine(AppContext.BaseDirectory, "config.toml"),
        "surround_phase_shift = true\nlow_pass_filter = true\nsurround_3db_attenuation = false\ntruehdd_warp_mode = ''\ntruehdd_bed_conform = false\npipe = 'auto'\ntemp_path = ''\nlogo = 1\nmax_instances = '50%'\n[output]\nto_input = true\ntemplate = '{stem}'\n[default_bitrates]\n" +
        string.Join("\n", keys.Select(k => k + " = 256")) +
        "\n[default_modes]\nddp = 'standard'\nddp_atmos = 'streaming'\nac4_ims = 'general'\n[summary_sections]\ndeew_info = true\nbinaries = true\ninput_info = true\noutput_info = true\nother = true\n[gui]\nprogress = 'cli'\nscaling = '100%'\nuse_system_font = false\ntheme = 'system'\n");
    return 0;
}
var sourcePath = tool == "ffprobe" ? args[^1] : Option("-i")!;
using var input = JsonDocument.Parse(await File.ReadAllTextAsync(sourcePath));
var data = input.RootElement;
var scenario = data.TryGetProperty("scenario", out var scenarioValue) ? scenarioValue.GetString() ?? "success" : "success";
var channels = data.TryGetProperty("channels", out var channelsValue) ? channelsValue.GetInt32() : 2;
if (tool == "ffprobe")
{
    var track = Option("-select_streams");
    if (track == "a:1") channels = 8;
    var layout = data.TryGetProperty("layout", out var layoutValue) ? layoutValue.GetString()
        : channels switch { 8 => "7.1", 7 => "7.0", 6 => "5.1", 5 => "5.0", _ => "stereo" };
    var codec = data.TryGetProperty("codec", out var codecValue) ? codecValue.GetString() : "pcm_s24le";
    var profile = data.TryGetProperty("profile", out var profileValue) ? profileValue.GetString() : "";
    var rate = data.TryGetProperty("sampleRate", out var rateValue) ? rateValue.GetString() : "48000";
    var tags = new Dictionary<string, string>();
    if (data.TryGetProperty("language", out var langValue) && langValue.GetString() is string lang) tags["language"] = lang;
    if (data.TryGetProperty("title", out var titleValue) && titleValue.GetString() is string title) tags["title"] = title;
    Console.WriteLine(JsonSerializer.Serialize(new { streams = new[] { new { codec_name = codec, profile, channels, channel_layout = layout, sample_rate = rate, bits_per_sample = "24", duration = "60", tags = tags.Count > 0 ? tags : null } } }));
    return 0;
}
if (args.Contains("--probe-json"))
{
    var auro = data.TryGetProperty("auro", out var auroValue) && Option("-ti") == "1" ? new { layout = auroValue.GetString() } : null;
    Console.WriteLine(JsonSerializer.Serialize(new { files = new[] { new { auro } } }));
    return 0;
}
if (args.Contains("-nps") || args.Contains("--no-phase-shift"))
{
    Console.Error.WriteLine("Unrecognized surround phase-shift option.");
    return 2;
}
var configPath = Path.Combine(AppContext.BaseDirectory, "config.toml");
var config = await File.ReadAllTextAsync(configPath);
var configuredTemp = Regex.Match(config, "(?m)^\\s*temp_path\\s*=\\s*(\"[^\r\n]*\"|'[^'\r\n]*')").Groups[1].Value;
var temp = Option("--temp-path") ?? Option("-tp") ??
    (configuredTemp.StartsWith('"') ? JsonSerializer.Deserialize<string>(configuredTemp) : configuredTemp.Trim('\'')) ?? "";
if (temp.Length == 0) temp = Path.Combine(AppContext.BaseDirectory, "temp");
else temp = Path.GetFullPath(temp, AppContext.BaseDirectory);
Directory.CreateDirectory(temp);
await File.WriteAllTextAsync(Path.Combine(temp, "intermediate.pcm"), "PCM");
var events = Environment.GetEnvironmentVariable("DEEW_EVENTS_FILE")!;
if (scenario == "cancel")
    await File.WriteAllTextAsync(Path.Combine(temp, "process-id.txt"), Environment.ProcessId.ToString());
async Task Event(object value) => await File.AppendAllTextAsync(events, JsonSerializer.Serialize(value) + "\n");
await Event(new { type = "hello", version = deewVersion });
await Event(new { type = "progress", job = 0, stage = "starting", percent = (double?)null, db = (double?)null });
await Event(new { type = "warning", text = "测试诊断" });
if (scenario == "spatial")
{
    await Event(new { type = "progress", job = 0, stage = "decode", decoder = "harletty", percent = 50 });
    await Task.Delay(350);
}
if (scenario == "live-log")
{
    await Event(new { type = "progress", job = 0, stage = "encode", percent = 50, db = (double?)null });
    for (var line = 0; line < 60; line++) Console.WriteLine($"输入摘要 {line}");
    Console.WriteLine("\u001b[32m实际 stdout 输出\u001b[0m");
    Console.Error.WriteLine("实际 stderr 输出");
    Console.Out.Flush(); Console.Error.Flush();
    await Task.Delay(800);
    Console.Write("末尾未换行"); Console.Out.Flush();
}
if (scenario == "stage-eta")
{
    await Event(new { type = "progress", job = 0, stage = "ffmpeg", percent = 50, db = (double?)null });
    // No more progress events: the host must still update the estimate on its polling timer.
    await Task.Delay(5800);
    await Event(new { type = "progress", job = 0, stage = "measure", percent = 0, db = (double?)null });
    await Task.Delay(300);
    await Event(new { type = "progress", job = 0, stage = "measure", percent = 50, db = -27 });
    await Task.Delay(300);
}
var output = Option("-o")!;
// Deliberately honor the upstream to_input priority to catch a missing lease override.
if (Regex.IsMatch(config, @"(?m)^\s*(?:output_)?to_input\s*=\s*true")) output = Path.GetDirectoryName(sourcePath)!;
Directory.CreateDirectory(output);
if (args.Contains("-kl"))
{
    await File.WriteAllTextAsync(Path.Combine(output, "output.deew-log.html"), "diagnostic");
    await File.WriteAllTextAsync(Path.Combine(output, "output.thd.log.html"), "truehd diagnostic");
}
if (scenario == "cancel")
{
    Console.WriteLine("waiting for cancellation"); Console.Out.Flush();
    await Task.Delay(TimeSpan.FromMinutes(1));
}
if (scenario == "piped-progress")
{
    await Event(new { type = "progress", job = 0, stage = "measure", percent = (double?)null, db = (double?)null });
    await Event(new { type = "progress", job = 0, stage = "measure", percent = 50.0, db = (double?)null });
    await Event(new { type = "progress", job = 0, stage = "measure", percent = 100.0, db = -24.0 });
    await Task.Delay(250);
    // Stage transition pulse (percent: null) after numeric progress must not reset host or TaskCoordinator progress.
    await Event(new { type = "progress", job = 0, stage = "encode", percent = (double?)null, db = -24.0 });
    await Task.Delay(250);
    await Event(new { type = "progress", job = 0, stage = "encode", percent = 40.0, db = -24.0 });
    await Event(new { type = "progress", job = 0, stage = "encode", percent = 99.0, db = -24.0 });
}
var measured = args.Contains("-mo");
if (scenario is "rich-measure" or "quiet-measure")
    await Event(new { type = "progress", job = 0, stage = "measure", percent = 90, db = scenario == "quiet-measure" ? -45 : -27,
        gating = "dialogue", speech = 16, program = -18.9, lra = 13.1, true_peak = -4.9 });
await Event(new { type = "progress", job = 0, stage = measured ? "measure" : "encode", percent = 100,
    db = scenario == "missing-db" ? (double?)null : scenario == "quiet-measure" ? -45.0 : -27.0 });
if (!measured && scenario != "empty" && scenario != "error-tail")
{
    var format = Option("-f");
    var ext = format switch { "dd" => ".ac3", "thd" or "thd-atmos" => ".thd", "ac4" or "ac4-atmos" or "ac4-ims" => ".ac4", "aac" => ".aac", _ => ".ec3" };
    if (format == "ddp" && (channels is 7 or 8 || args.Contains("-ti")) && Option("--ddp-mode") == "bluray") ext = ".eb3";
    var outputNameArg = Option("-on") ?? Option("--output-name") ?? args.FirstOrDefault(a => a.StartsWith("--output-name=", StringComparison.Ordinal))?["--output-name=".Length..];
    var outputTemplateArg = Option("-ot") ?? Option("--output-template") ?? args.FirstOrDefault(a => a.StartsWith("--output-template=", StringComparison.Ordinal))?["--output-template=".Length..];
    if (outputTemplateArg is null)
    {
        var templateMatch = Regex.Match(config, @"(?m)^\s*(?:output_)?template\s*=\s*['""]([^'""]+)['""]");
        if (templateMatch.Success) outputTemplateArg = templateMatch.Groups[1].Value;
    }
    var stem = Regex.Replace(Path.GetFileNameWithoutExtension(sourcePath), @" ?DELAY [-|+]?[0-9]+m?s", "");
    string fileName;
    if (!string.IsNullOrEmpty(outputNameArg))
        fileName = outputNameArg.EndsWith(ext, StringComparison.OrdinalIgnoreCase) ? outputNameArg : outputNameArg + ext;
    else if (!string.IsNullOrEmpty(outputTemplateArg) && outputTemplateArg != "{stem}")
    {
        var lang = data.TryGetProperty("language", out var lv) ? lv.GetString() ?? "" : "";
        var title = data.TryGetProperty("title", out var tv) ? tv.GetString() ?? "" : "";
        var rendered = outputTemplateArg
            .Replace("{stem}", stem)
            .Replace("{name}", Path.GetFileNameWithoutExtension(sourcePath))
            .Replace("{format}", format ?? "ddp")
            .Replace("{lang}", lang)
            .Replace("{title}", title)
            .Replace("{track}", Option("-ti") ?? "0")
            .Trim('.', '_', '-', ' ');
        fileName = rendered.EndsWith(ext, StringComparison.OrdinalIgnoreCase) ? rendered : rendered + ext;
    }
    else fileName = stem + ext;
    await File.WriteAllTextAsync(Path.Combine(output, fileName), "encoded media");
    if (scenario == "collision")
        await File.WriteAllTextAsync(Path.Combine(output, "z-conflict" + ext), "second encoded media");
}
await Event(new { type = "done", job = 0 });
if (scenario == "error-tail") await Event(new { type = "error", text = "error appended after done" });
if (scenario == "partial-tail") await File.AppendAllTextAsync(events, "{\"type\":\"error\",\"text\":\"incomplete");
if (scenario == "exit130") return 130;
return scenario == "failure" ? 1 : 0;
