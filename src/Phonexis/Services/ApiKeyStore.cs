using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Phonexis.Services;

public interface IApiKeyStore
{
    List<string> Load();
    bool Save(List<string> keys);

    /// <summary>True when a key file exists but could not be decrypted; it was put aside, not overwritten.</summary>
    bool KeysUnreadable { get; }

    /// <summary>The readable key file Phonexis V1 left behind, when all its keys are safely in the encrypted store.</summary>
    string? LegacyPlaintextFile(IReadOnlyCollection<string> storedKeys);
}

/// <summary>
/// Stores YouTube API keys encrypted with Windows DPAPI (per-user scope).
/// Transparently imports the plaintext key file left behind by Phonexis V1.
/// </summary>
public class ApiKeyStore : IApiKeyStore
{
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("Phonexis.V2.KeyStore");
    private readonly ILogService _log;

    public ApiKeyStore(ILogService log)
    {
        _log = log;
    }

    public bool KeysUnreadable { get; private set; }

    public string? LegacyPlaintextFile(IReadOnlyCollection<string> storedKeys)
    {
        try
        {
            if (!File.Exists(AppPaths.LegacyApiKeysFile)) return null;
            var legacy = ReadLegacy();
            return legacy.Count > 0 && legacy.All(storedKeys.Contains) ? AppPaths.LegacyApiKeysFile : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static List<string> ReadLegacy() => Sanitize(File.ReadAllText(AppPaths.LegacyApiKeysFile).Split(','));

    public List<string> Load()
    {
        try
        {
            if (File.Exists(AppPaths.ApiKeysFile))
            {
                var encrypted = File.ReadAllBytes(AppPaths.ApiKeysFile);
                try
                {
                    var raw = ProtectedData.Unprotect(encrypted, Entropy, DataProtectionScope.CurrentUser);
                    var keys = JsonSerializer.Deserialize<List<string>>(Encoding.UTF8.GetString(raw)) ?? new();
                    return Sanitize(keys);
                }
                catch (Exception ex) when (ex is CryptographicException or JsonException)
                {
                    // Another Windows account or a damaged file. Put it aside: saving a new key must not destroy it.
                    KeysUnreadable = true;
                    _log.Error($"API keys unreadable, put aside as {SafeFile.SetAside(AppPaths.ApiKeysFile)}", ex);
                    return new List<string>();
                }
            }

            // One-time migration from V1 plaintext storage.
            if (File.Exists(AppPaths.LegacyApiKeysFile))
            {
                var legacy = ReadLegacy();
                if (legacy.Count > 0 && Save(legacy))
                {
                    _log.Info($"Imported {legacy.Count} API key(s) from Phonexis V1");
                    return legacy;
                }
            }
        }
        catch (Exception ex)
        {
            _log.Error("Failed to load API keys", ex);
        }
        return new List<string>();
    }

    public bool Save(List<string> keys)
    {
        try
        {
            var json = JsonSerializer.Serialize(Sanitize(keys));
            var encrypted = ProtectedData.Protect(Encoding.UTF8.GetBytes(json), Entropy, DataProtectionScope.CurrentUser);
            SafeFile.WriteAllBytes(AppPaths.ApiKeysFile, encrypted);
            return true;
        }
        catch (Exception ex)
        {
            _log.Error("Failed to save API keys", ex);
            return false;
        }
    }

    private static List<string> Sanitize(IEnumerable<string> keys) =>
        keys.Select(k => k.Trim())
            .Where(k => k.Length > 0)
            .Distinct()
            .ToList();
}
