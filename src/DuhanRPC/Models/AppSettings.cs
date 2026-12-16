namespace DuhanRPC.Models;

public sealed class AppSettings
{
    public int Version { get; set; } = CurrentVersion;

    public const int CurrentVersion = 2;

    public bool SharingEnabled { get; set; } = true;
    public bool ShowAlbumArt { get; set; } = true;
    public bool ShowSpotifyButton { get; set; } = true;

    public bool ShowLyrics { get; set; } = false;

    public bool CloseToTray { get; set; } = true;

    public string Theme { get; set; } = "System";
}
