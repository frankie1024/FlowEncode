using System.Diagnostics;
using System.Text.Json;

namespace FlowEncode.Infrastructure;

internal sealed class DeewConfigLease : IDisposable
{
    private readonly FileStream _lock;
    private readonly string _config;
    private readonly string _backup;
    public DeewConfigEditor Snapshot { get; }
    public string? RestorationError { get; private set; }
    private bool _disposed;

    private DeewConfigLease(FileStream fileLock, string config, DeewConfigEditor snapshot)
    { _lock = fileLock; _config = config; _backup = config + ".flowencode-backup.json"; Snapshot = snapshot; }

    public static async Task<DeewConfigLease> AcquireAsync(string executable, string? managedTemp,
        Func<CancellationToken, Task> initialize, CancellationToken token,
        Func<CancellationToken, Task>? migrate = null)
    {
        var config = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(executable))!, "config.toml");
        var fileLock = await LockToolchainAsync(Path.GetDirectoryName(config)!, token);
        DeewConfigLease? lease = null;
        try
        {
            Recover(config, config + ".flowencode-backup.json");
            if (!File.Exists(config))
            {
                token.ThrowIfCancellationRequested();
                await initialize(token);
                if (!File.Exists(config)) throw new InvalidDataException("deew -gc did not generate config.toml.");
            }
            if ((File.GetAttributes(config) & FileAttributes.ReadOnly) != 0)
                throw new UnauthorizedAccessException("deew config.toml is read-only. Move deew to a writable portable directory.");
            var original = await File.ReadAllBytesAsync(config, token);
            var snapshot = new DeewConfigEditor(original, previewLegacyMigration: migrate is not null);
            // Let deew migrate before recording the temporary override. Otherwise
            // its automatic migration would conflict with the restoration backup.
            if (migrate is not null && !snapshot.IsVersion2)
            {
                await migrate(token);
                original = await File.ReadAllBytesAsync(config, token);
                snapshot = new DeewConfigEditor(original);
            }
            if (snapshot.IsVersion2 != (migrate is not null))
                throw new InvalidDataException("deew 5.8+ requires config_version = 2; older deew requires the v1 config. Check the selected deew executable and config.toml.");
            lease = new(fileLock, config, snapshot);
            var temporary = snapshot.Edit(snapshot.IsVersion2 ? null : managedTemp);
            // Verify replacement permissions before recording a pending change.
            var probe = config + "." + Guid.NewGuid().ToString("N") + ".probe";
            try { File.WriteAllBytes(probe, original); File.Move(probe, probe + ".replace"); }
            finally { File.Delete(probe); File.Delete(probe + ".replace"); }
            WriteAtomic(lease._backup, JsonSerializer.SerializeToUtf8Bytes(new Backup(Convert.ToBase64String(original), Convert.ToBase64String(temporary))));
            WriteAtomic(config, temporary);
            return lease;
        }
        catch
        {
            try { if (lease is not null) Recover(config, lease._backup); }
            finally { fileLock.Dispose(); }
            throw;
        }
    }

    internal static async Task<FileStream> LockToolchainAsync(string directory, CancellationToken token)
    {
        var deadline = DateTime.UtcNow.AddMinutes(30);
        while (true)
        {
            token.ThrowIfCancellationRequested();
            try { return OpenToolchainLock(directory); }
            catch (IOException) when (DateTime.UtcNow < deadline) { await Task.Delay(150, token); }
            catch (UnauthorizedAccessException ex) { throw new InvalidOperationException("deew must be in a writable portable directory. Move or reimport the complete directory.", ex); }
        }
    }

    internal const string LockFileName = "config.toml.flowencode.lock";

    internal static FileStream OpenToolchainLock(string directory, bool readOnly = false) =>
        new(Path.Combine(directory, LockFileName), FileMode.OpenOrCreate,
            readOnly ? FileAccess.Read : FileAccess.ReadWrite, readOnly ? FileShare.Read : FileShare.None);

    internal static void Recover(string config, string backupPath)
    {
        if (!File.Exists(backupPath)) return;
        var (original, needsRestore) = ReadRecovery(config, backupPath);
        if (needsRestore) WriteAtomic(config, original);
        File.Delete(backupPath);
    }

    // A read-only preview can use the original settings of an interrupted job.
    // Execution restores them under the exclusive lock before migration or encoding.
    internal static byte[]? ReadConfigForPreview(string config, out bool recoveryPending)
    {
        var backupPath = config + ".flowencode-backup.json";
        recoveryPending = File.Exists(backupPath);
        if (recoveryPending) return ReadRecovery(config, backupPath).Original;
        return File.Exists(config) ? File.ReadAllBytes(config) : null;
    }

    private static (byte[] Original, bool NeedsRestore) ReadRecovery(string config, string backupPath)
    {
        var backup = JsonSerializer.Deserialize<Backup>(File.ReadAllBytes(backupPath)) ?? throw new InvalidDataException("Invalid deew recovery backup: " + backupPath);
        var current = File.Exists(config) ? File.ReadAllBytes(config) : [];
        var original = Convert.FromBase64String(backup.Original);
        var temporary = Convert.FromBase64String(backup.Temporary);
        if (current.AsSpan().SequenceEqual(original)) return (original, false);
        if (current.AsSpan().SequenceEqual(temporary)) return (original, true);
        throw new InvalidOperationException($"deew config was edited externally. Current config and recovery backup preserved: {backupPath}. Resolve the conflict before retrying.");
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { Recover(_config, _backup); }
        catch (Exception ex) { RestorationError = ex.Message; Debug.WriteLine(ex); }
        finally { _lock.Dispose(); }
        // Keep the lock file: unlinking it lets a third waiter bypass a second lease on Unix.
    }

    private static void WriteAtomic(string path, byte[] bytes)
    {
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(temporary, bytes);
            for (var attempt = 0; ; attempt++)
            {
                try
                {
                    if (File.Exists(path)) File.Replace(temporary, path, null);
                    else File.Move(temporary, path);
                    break;
                }
                catch (IOException ex) when (attempt < 10 && (ex.HResult & 0xffff) is 5 or 32 or 33 or 1175)
                {
                    // Windows scanners can briefly retain a newly generated config.
                    // Keep atomic replacement and the recovery backup intact.
                    Thread.Sleep(50);
                }
            }
        }
        finally { File.Delete(temporary); }
    }
    private sealed record Backup(string Original, string Temporary);
}
