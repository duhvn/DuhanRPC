using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using DuhanRPC.Models;

namespace DuhanRPC.Services.Lyrics;

public sealed class LyricsService
{
    private static readonly TimeSpan MissTtl = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan ErrorTtl = TimeSpan.FromMinutes(2);

    private static readonly string Dir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DuhanRPC", "lyrics");

    private readonly IReadOnlyList<ILyricsProvider> _providers;
    private readonly ConcurrentDictionary<string, Task<LrcLyrics?>> _pending = new();
    private readonly ConcurrentDictionary<string, DateTimeOffset> _missUntil = new();

    public LyricsService(IReadOnlyList<ILyricsProvider>? providers = null)
    {
        _providers = providers ?? new ILyricsProvider[]
        {
            new LrclibProvider()
        };
    }

    public static string FolderPath => Dir;

    public static (int Count, long Bytes) GetSavedInfo()
    {
        try
        {
            if (!Directory.Exists(Dir))
                return (0, 0);

            var files = new DirectoryInfo(Dir).GetFiles("*.lrc");
            return (files.Length, files.Sum(f => f.Length));
        }
        catch (Exception ex)
        {
            Log.Error("Kayıtlı sözler okunamadı", ex);
            return (0, 0);
        }
    }

    public static void OpenFolder()
    {
        try
        {
            Directory.CreateDirectory(Dir);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"\"{Dir}\"")
            {
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            Log.Error("Söz klasörü açılamadı", ex);
        }
    }

    public static int ClearSaved()
    {
        var deleted = 0;
        try
        {
            if (!Directory.Exists(Dir))
                return 0;

            foreach (var file in new DirectoryInfo(Dir).GetFiles())
            {
                if (file.Extension is not (".lrc" or ".tmp"))
                    continue;

                try
                {
                    file.Delete();
                    deleted++;
                }
                catch (Exception ex)
                {
                    Log.Error($"Söz silinemedi: {file.Name}", ex);
                }
            }
        }
        catch (Exception ex)
        {
            Log.Error("Sözler temizlenemedi", ex);
        }

        Log.Info($"Kaydedilen sözler silindi ({deleted} dosya).");
        return deleted;
    }

    public Task<LrcLyrics?> GetAsync(TrackSnapshot track)
    {
        var key = CacheKey(track);

        if (_missUntil.TryGetValue(key, out var until) && until > DateTimeOffset.UtcNow)
            return Task.FromResult<LrcLyrics?>(null);

        return _pending.GetOrAdd(key, _ => LoadAsync(key, track));
    }

    private async Task<LrcLyrics?> LoadAsync(string key, TrackSnapshot track)
    {
        try
        {
            var path = PathFor(key);

            if (File.Exists(path))
            {
                try
                {
                    var cached = LrcLyrics.Parse(await File.ReadAllTextAsync(path));
                    if (cached is not null)
                        return cached;
                }
                catch (Exception ex)
                {
                    Log.Error("Kayıtlı söz okunamadı", ex);
                }
            }

            var reached = false;
            foreach (var provider in _providers)
            {
                try
                {
                    var lrc = await provider.FetchSyncedAsync(track);
                    reached = true;

                    var parsed = LrcLyrics.Parse(lrc);
                    if (lrc is null || parsed is null)
                        continue;

                    Save(path, lrc);
                    Log.Info($"Söz bulundu ({provider.Name}): {track.Artist} - {track.Title}");
                    return parsed;
                }
                catch (Exception ex)
                {
                    Log.Error($"Söz kaynağı hatası ({provider.Name})", ex);
                }
            }

            _missUntil[key] = DateTimeOffset.UtcNow + (reached ? MissTtl : ErrorTtl);
            Log.Info(reached
                ? $"Senkronize söz bulunamadı: {track.Artist} - {track.Title}"
                : $"Söz kaynaklarına ulaşılamadı: {track.Artist} - {track.Title}");
            return null;
        }
        finally
        {
            _pending.TryRemove(key, out _);
        }
    }

    private static void Save(string path, string lrc)
    {
        try
        {
            Directory.CreateDirectory(Dir);
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, lrc, new UTF8Encoding(false));
            File.Move(tmp, path, overwrite: true);
        }
        catch (Exception ex)
        {
            Log.Error("Söz kaydedilemedi", ex);
        }
    }

    private static string CacheKey(TrackSnapshot t) =>
        string.Join('|',
            CoverArtService.Normalize(CoverArtService.FirstArtist(t.Artist)),
            CoverArtService.Normalize(CoverArtService.CleanTitle(t.Title)),
            CoverArtService.Normalize(CoverArtService.CleanTitle(t.Album)),
            (int)Math.Round(t.Duration.TotalSeconds));

    private static string PathFor(string key)
    {
        var hash = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(key)));
        return Path.Combine(Dir, hash + ".lrc");
    }
}
