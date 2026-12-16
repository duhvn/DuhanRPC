using DuhanRPC.Models;

namespace DuhanRPC.Services.Lyrics;

public interface ILyricsProvider
{
    string Name { get; }

    Task<string?> FetchSyncedAsync(TrackSnapshot track);
}
