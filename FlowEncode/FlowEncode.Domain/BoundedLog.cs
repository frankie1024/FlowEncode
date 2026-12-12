namespace FlowEncode.Domain;

/// <summary>A single-owner line buffer. Joining the lines is deferred until a reader needs text.</summary>
public sealed class BoundedLog
{
    private readonly Queue<string> _lines = new();
    private readonly int _limit;
    private readonly int _retained;
    private int _length;
    private string? _text;

    public BoundedLog(int limit, int? retained = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit);
        _limit = limit;
        _retained = retained ?? limit;
        if (_retained <= 0 || _retained > limit) throw new ArgumentOutOfRangeException(nameof(retained));
    }

    public bool Truncated { get; private set; }
    public string? LastMeaningfulLine { get; private set; }
    public string Text => _text ??= string.Join(Environment.NewLine, _lines);

    public void Append(string line)
    {
        if (string.IsNullOrWhiteSpace(line)) return;
        line = line.TrimEnd();
        if (line.Length > _limit)
        {
            line = line[^_retained..];
            Truncated = true;
        }

        if (_lines.Count > 0) _length += Environment.NewLine.Length;
        _lines.Enqueue(line);
        _length += line.Length;
        if (_length > _limit)
        {
            while (_lines.Count > 1 && _length > _retained)
                _length -= _lines.Dequeue().Length + Environment.NewLine.Length;
            Truncated = true;
        }
        LastMeaningfulLine = line;
        _text = null;
    }

    public void Clear()
    {
        _lines.Clear();
        _length = 0;
        Truncated = false;
        LastMeaningfulLine = null;
        _text = null;
    }
}
