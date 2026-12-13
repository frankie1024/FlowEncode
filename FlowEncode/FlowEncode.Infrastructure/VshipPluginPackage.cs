using System.Diagnostics;
using System.Text.Json;

namespace FlowEncode.Infrastructure;

internal sealed record VshipPluginManifest(string PluginsDirectory, string[] ImportedFiles);

internal static class VshipPluginPackage
{
    internal const string ReleaseUrl = "https://codeberg.org/Line-fr/Vship/releases";
    private const string ManifestFileName = "vship-plugin-manifest.json";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    internal static string GetManifestPath(string settingsRootPath) =>
        Path.Combine(settingsRootPath, ManifestFileName);

    internal static bool HasManagedInstallation(string settingsRootPath)
    {
        var manifest = ReadManifest(settingsRootPath);
        if (manifest is null
            || string.IsNullOrWhiteSpace(manifest.PluginsDirectory)
            || manifest.ImportedFiles.Length == 0)
        {
            return false;
        }

        return manifest.ImportedFiles.Any(file =>
            !string.IsNullOrWhiteSpace(file)
            && File.Exists(Path.Combine(manifest.PluginsDirectory, file)));
    }

    internal static string ResolvePluginsDirectory(string pythonExecutablePath)
    {
        if (string.IsNullOrWhiteSpace(pythonExecutablePath) || !File.Exists(pythonExecutablePath))
        {
            throw new InvalidOperationException("Install Python and VapourSynth before importing the Vship plugin. / 导入 Vship 插件前，请先安装 Python 和 VapourSynth。");
        }

        var startInfo = new ProcessStartInfo
        {
            FileName = pythonExecutablePath,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            WorkingDirectory = Path.GetDirectoryName(pythonExecutablePath) ?? AppContext.BaseDirectory
        };
        startInfo.ArgumentList.Add("-c");
        startInfo.ArgumentList.Add(
            "import os, vapoursynth as vs; base = os.path.dirname(vs.__file__); "
            + "cand = os.path.join(base, 'plugins') if os.path.basename(vs.__file__).lower().startswith('__init__') "
            + "else (os.path.join(base, 'vapoursynth', 'plugins') if os.path.isdir(os.path.join(base, 'vapoursynth', 'plugins')) else os.path.join(base, 'plugins')); "
            + "print(cand)");
        VapourSynthRuntimePathResolver.EnrichProcessPath(startInfo);

        using var _ = ErrorDialogSuppression.Enter();
        var result = ProcessProbeRunner.Run(startInfo, TimeSpan.FromSeconds(15), "VapourSynth plugin directory lookup timed out.");
        if (result.ExitCode != 0)
        {
            throw new InvalidOperationException("Could not locate the VapourSynth plugins folder. Install VapourSynth in the active Python environment first. / 未能定位 VapourSynth 插件目录，请先在当前 Python 环境中安装 VapourSynth。");
        }

        var pluginsDirectory = result.StandardOutput
            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .LastOrDefault();
        if (string.IsNullOrWhiteSpace(pluginsDirectory))
        {
            throw new InvalidOperationException("VapourSynth did not report a plugins directory. / VapourSynth 未返回有效的插件目录。");
        }

        return Path.GetFullPath(pluginsDirectory);
    }

    internal static VshipPluginManifest Import(string sourcePath, string pluginsDirectory, string settingsRootPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginsDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(settingsRootPath);

        var source = Path.TrimEndingDirectorySeparator(Path.GetFullPath(sourcePath));
        var target = Path.GetFullPath(pluginsDirectory);
        if (string.Equals(source, target, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Select a Vship DLL or extracted folder outside the VapourSynth plugins folder. / 请选择 VapourSynth 插件目录之外的 Vship DLL 或解压文件夹。");
        }

        var filesToCopy = CollectSourceFiles(source);
        foreach (var file in filesToCopy)
        {
            var destination = Path.GetFullPath(Path.Combine(target, Path.GetFileName(file)));
            if (string.Equals(Path.GetFullPath(file), destination, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("Select a Vship DLL or extracted folder outside the VapourSynth plugins folder. / 请选择 VapourSynth 插件目录之外的 Vship DLL 或解压文件夹。");
            }
        }

        Directory.CreateDirectory(target);

        var previousManifest = ReadManifest(settingsRootPath);
        var importedNames = new List<string>(filesToCopy.Count);
        foreach (var file in filesToCopy)
        {
            var fileName = Path.GetFileName(file);
            var destination = Path.Combine(target, fileName);
            File.Copy(file, destination, overwrite: true);
            importedNames.Add(fileName);
        }

        var importedSet = new HashSet<string>(importedNames, StringComparer.OrdinalIgnoreCase);
        if (previousManifest is not null
            && string.Equals(Path.GetFullPath(previousManifest.PluginsDirectory), target, StringComparison.OrdinalIgnoreCase))
        {
            foreach (var stale in previousManifest.ImportedFiles.Where(name => !importedSet.Contains(name)))
            {
                BestEffortCleanup.DeleteFile(Path.Combine(target, stale), $"stale Vship plugin file '{stale}'");
            }
        }

        Directory.CreateDirectory(settingsRootPath);
        var manifest = new VshipPluginManifest(target, importedNames.Distinct(StringComparer.OrdinalIgnoreCase).ToArray());
        File.WriteAllText(GetManifestPath(settingsRootPath), JsonSerializer.Serialize(manifest, JsonOptions));
        return manifest;
    }

    internal static void Uninstall(string settingsRootPath)
    {
        var manifest = ReadManifest(settingsRootPath);
        if (manifest is not null && !string.IsNullOrWhiteSpace(manifest.PluginsDirectory))
        {
            foreach (var fileName in manifest.ImportedFiles)
            {
                if (string.IsNullOrWhiteSpace(fileName))
                {
                    continue;
                }

                var filePath = Path.Combine(manifest.PluginsDirectory, Path.GetFileName(fileName));
                if (File.Exists(filePath))
                {
                    File.Delete(filePath);
                }
            }
        }

        var manifestPath = GetManifestPath(settingsRootPath);
        if (File.Exists(manifestPath))
        {
            File.Delete(manifestPath);
        }
    }

    internal static VshipPluginManifest? ReadManifest(string settingsRootPath)
    {
        var manifestPath = GetManifestPath(settingsRootPath);
        if (!File.Exists(manifestPath))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<VshipPluginManifest>(File.ReadAllText(manifestPath), JsonOptions);
        }
        catch
        {
            return null;
        }
    }

    private static IReadOnlyList<string> CollectSourceFiles(string source)
    {
        if (File.Exists(source))
        {
            var fileName = Path.GetFileName(source);
            if (!fileName.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)
                || !fileName.Contains("vship", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("Select a Vship plugin DLL (such as libvship_VULKAN.dll or libvship.dll), or select the extracted folder. / 请选择 Vship 插件 DLL（如 libvship_VULKAN.dll 或 libvship.dll），或选择完整的解压文件夹。");
            }

            return [source];
        }

        if (!Directory.Exists(source))
        {
            throw new FileNotFoundException("The selected Vship plugin file or folder was not found.", source);
        }

        var dlls = Directory.EnumerateFiles(source, "*.dll", new EnumerationOptions
            {
                RecurseSubdirectories = true,
                AttributesToSkip = FileAttributes.ReparsePoint,
                MatchCasing = MatchCasing.CaseInsensitive
            })
            .OrderBy(path => path.Count(character => character == Path.DirectorySeparatorChar))
            .ThenBy(path => path, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var vshipDll = dlls.FirstOrDefault(path =>
            Path.GetFileName(path).Contains("vship", StringComparison.OrdinalIgnoreCase));
        if (vshipDll is null)
        {
            throw new FileNotFoundException("No Vship DLL (such as libvship.dll or libvship_VULKAN.dll) was found in the selected folder. / 所选文件夹中未找到 Vship DLL（如 libvship.dll 或 libvship_VULKAN.dll）。");
        }

        var pluginRoot = Path.GetDirectoryName(vshipDll)!;
        return Directory.EnumerateFiles(pluginRoot, "*.dll", SearchOption.TopDirectoryOnly)
            .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }
}
