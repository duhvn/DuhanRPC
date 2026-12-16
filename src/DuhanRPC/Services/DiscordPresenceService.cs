using DiscordRPC;
using DuhanRPC.Models;

namespace DuhanRPC.Services;

public sealed class DiscordPresenceService : IDisposable
{
    private DiscordRpcClient? _client;
    private string? _appId;
    private RichPresence? _last;

    public DiscordState State { get; private set; } = DiscordState.Off;

    public void Connect(string appId)
    {
        if (_client is not null && _appId == appId)
            return;

        Teardown();
        _appId = appId;

        try
        {
            var client = new DiscordRpcClient(appId);

            client.OnReady += (_, _) =>
            {
                State = DiscordState.Connected;
                Log.Info("Discord'a bağlanıldı.");

                var last = _last;
                if (last is not null)
                    SafeSet(client, last);
            };

            client.OnConnectionFailed += (_, _) => State = DiscordState.Unavailable;
            client.OnClose += (_, _) => State = DiscordState.Unavailable;
            client.OnError += (_, e) => Log.Error($"Discord RPC hatası: {e.Message}");

            _client = client;
            State = DiscordState.Connecting;

            if (!client.Initialize())
                State = DiscordState.Unavailable;
        }
        catch (Exception ex)
        {
            Log.Error("Discord istemcisi başlatılamadı", ex);
            State = DiscordState.Unavailable;
        }
    }

    public void SetPresence(RichPresence? presence)
    {
        _last = presence;

        var client = _client;
        if (client is null)
            return;

        if (presence is null)
        {
            try { client.ClearPresence(); }
            catch (Exception ex) { Log.Error("Durum temizlenemedi", ex); }
        }
        else
        {
            SafeSet(client, presence);
        }
    }

    public void Disconnect()
    {
        Teardown();
        _last = null;
        State = DiscordState.Off;
    }

    private void Teardown()
    {
        var client = _client;
        _client = null;
        _appId = null;

        if (client is null)
            return;

        try { client.Dispose(); }
        catch (Exception ex) { Log.Error("Discord istemcisi kapatılamadı", ex); }
    }

    private static void SafeSet(DiscordRpcClient client, RichPresence presence)
    {
        try { client.SetPresence(presence); }
        catch (Exception ex) { Log.Error("Durum gönderilemedi", ex); }
    }

    public void Dispose() => Disconnect();
}
