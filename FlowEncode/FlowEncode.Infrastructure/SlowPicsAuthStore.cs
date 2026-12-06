using System.Text;
using System.Text.Json;

namespace FlowEncode.Infrastructure;

internal sealed record SlowPicsStoredAuth(
    string? Username,
    string? Password,
    Dictionary<string, string>? Cookies)
{
    public static SlowPicsStoredAuth Empty { get; } = new(null, null, null);

    public bool HasCredentials => !string.IsNullOrWhiteSpace(Username) && !string.IsNullOrWhiteSpace(Password);

    public bool HasCookies => Cookies is { Count: > 0 };

    public bool IsEmpty => string.IsNullOrWhiteSpace(Username) && !HasCredentials && !HasCookies;
}

internal interface ISlowPicsAuthStore
{
    SlowPicsStoredAuth Load();

    void Save(SlowPicsStoredAuth auth);

    void Clear();
}

internal sealed class DpapiSlowPicsAuthStore : ISlowPicsAuthStore
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly string _filePath;
    private readonly object _gate = new();

    public DpapiSlowPicsAuthStore(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        _filePath = filePath;
    }

    public SlowPicsStoredAuth Load()
    {
        lock (_gate)
        {
            if (!File.Exists(_filePath))
            {
                return SlowPicsStoredAuth.Empty;
            }

            try
            {
                var protectedBytes = File.ReadAllBytes(_filePath);
                if (protectedBytes.Length == 0)
                {
                    return SlowPicsStoredAuth.Empty;
                }

                var plainBytes = WindowsDpapiProtector.Unprotect(protectedBytes);
                var json = Encoding.UTF8.GetString(plainBytes);
                var parsed = JsonSerializer.Deserialize<SlowPicsStoredAuth>(json, JsonOptions);
                return parsed ?? SlowPicsStoredAuth.Empty;
            }
            catch
            {
                return SlowPicsStoredAuth.Empty;
            }
        }
    }

    public void Save(SlowPicsStoredAuth auth)
    {
        ArgumentNullException.ThrowIfNull(auth);
        lock (_gate)
        {
            if (auth.IsEmpty)
            {
                ClearUnsafe();
                return;
            }

            var directory = Path.GetDirectoryName(_filePath);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var json = JsonSerializer.Serialize(auth, JsonOptions);
            var plainBytes = Encoding.UTF8.GetBytes(json);
            var protectedBytes = WindowsDpapiProtector.Protect(plainBytes);

            var tempPath = $"{_filePath}.{Guid.NewGuid():N}.tmp";
            try
            {
                File.WriteAllBytes(tempPath, protectedBytes);
                File.Move(tempPath, _filePath, overwrite: true);
            }
            finally
            {
                if (File.Exists(tempPath))
                {
                    try
                    {
                        File.Delete(tempPath);
                    }
                    catch
                    {
                    }
                }
            }
        }
    }

    public void Clear()
    {
        lock (_gate)
        {
            ClearUnsafe();
        }
    }

    private void ClearUnsafe()
    {
        if (!File.Exists(_filePath))
        {
            return;
        }

        try
        {
            File.Delete(_filePath);
        }
        catch
        {
        }
    }
}
