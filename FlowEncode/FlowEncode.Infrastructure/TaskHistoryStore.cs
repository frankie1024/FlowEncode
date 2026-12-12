using System.Diagnostics;
using System.Text.Json;
using FlowEncode.Application;

namespace FlowEncode.Infrastructure;

public sealed class TaskHistoryStore : ITaskHistoryStore
{
    internal const int MaxRetainedTerminalRecords = 200;
    private readonly string _directory;
    private readonly object _gate = new();
    private int _savesSincePrune;
    private readonly Dictionary<string, DateTimeOffset> _terminal = new(StringComparer.OrdinalIgnoreCase);
    private bool _indexed;
    public TaskHistoryStore(LocalAppPaths paths) => _directory = Path.Combine(paths.DataRootPath, "tasks");
    public IReadOnlyList<TaskHistoryRecord> Load()
    {
        lock (_gate) return LoadCore();
    }

    private IReadOnlyList<TaskHistoryRecord> LoadCore()
    {
        _terminal.Clear();
        if (!Directory.Exists(_directory))
        {
            _indexed = true;
            return [];
        }
        var records = new List<TaskHistoryRecord>();
        foreach (var path in Directory.EnumerateFiles(_directory, "*.json"))
            try
            {
                var record = TryReadValidRecord(path);
                records.Add(record);
                Index(path, record.Snapshot);
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or JsonException
                or ArgumentException or InvalidOperationException or NullReferenceException)
            { Debug.WriteLine("Task history preserved but unreadable: " + path + " — " + ex.Message); }
        _indexed = true;
        return records;
    }

    private bool Index(string path, TaskSnapshot snapshot)
    {
        if (snapshot.State is Domain.EncodingJobState.Completed or Domain.EncodingJobState.Failed or Domain.EncodingJobState.Cancelled)
        {
            _terminal[path] = snapshot.FinishedAt ?? snapshot.CreatedAt;
            return true;
        }
        _terminal.Remove(path);
        return false;
    }

    public void Save(TaskHistoryRecord record)
    {
        lock (_gate)
        {
            if (!_indexed) LoadCore();
            Directory.CreateDirectory(_directory);
            var path = Path.Combine(_directory, record.Snapshot.TaskId.ToString("N") + ".json");
            var temporary = path + ".tmp";
            try { File.WriteAllBytes(temporary, JsonSerializer.SerializeToUtf8Bytes(record)); File.Move(temporary, path, true); }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }

            if (Index(path, record.Snapshot) && ++_savesSincePrune >= 16)
            {
                _savesSincePrune = 0;
                PruneExcessTerminalRecords();
            }
        }
    }

    internal void PruneExcessTerminalRecords(int maxRetained = MaxRetainedTerminalRecords)
    {
        lock (_gate)
        {
            if (maxRetained < 0 || !Directory.Exists(_directory)) return;
            if (!_indexed) LoadCore();
            if (_terminal.Count <= maxRetained) return;
            foreach (var (path, timestamp) in _terminal.OrderByDescending(item => item.Value).Skip(maxRetained).ToArray())
            {
                try
                {
                    // Revalidate only eviction candidates. Never delete a damaged or replaced receipt.
                    var current = TryReadValidRecord(path);
                    if (!Index(path, current.Snapshot) || _terminal[path] != timestamp) continue;
                    File.Delete(path);
                    _terminal.Remove(path);
                }
                catch (Exception ex)
                {
                    if (ex is FileNotFoundException or JsonException or InvalidDataException
                        or ArgumentException or InvalidOperationException or NullReferenceException)
                        _terminal.Remove(path);
                    Debug.WriteLine("Task history prune skipped: " + path + " — " + ex.Message);
                }
            }
        }
    }

    private static TaskHistoryRecord TryReadValidRecord(string path)
    {
        var record = JsonSerializer.Deserialize<TaskHistoryRecord>(File.ReadAllBytes(path));
        if (record?.Snapshot is not { } snapshot || record.Workload is not { } workload)
            throw new InvalidDataException("Task history is missing its receipt or request.");
        workload.Validate();
        if (snapshot.TaskId != workload.TaskId || snapshot.Kind != workload.Kind
            || !Enum.IsDefined(snapshot.State) || !Enum.IsDefined(snapshot.Origin)
            || snapshot.Log is null || snapshot.Summary is null || snapshot.Stage is null
            || snapshot.Artifacts is null || snapshot.Artifacts.Any(a => a is null || string.IsNullOrWhiteSpace(a.Path))
            || !string.Equals(snapshot.SourcePath, workload.SourcePath, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(snapshot.OutputPath, workload.OutputPath, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Task history receipt does not match its request.");
        return record;
    }
}
