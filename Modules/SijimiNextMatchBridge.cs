#if !SHELL_ANDROID
using System;
using System.IO;
using System.Text;
using System.Text.Json;
using HarmonyLib;
using InnerNet;

namespace TownOfHost.Modules;

// Off on every normal installation. No Discord token, HTTP endpoint, player list, or account ID.
// Only the owner's local companion writes the opt-in file under the same Windows user profile.
internal static class SijimiNextMatchBridge
{
    private static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "TOH-Shell", "SijimiNextMatch");
    private static readonly string Session = Guid.NewGuid().ToString("N");
    private static readonly NextMatchState State = new();
    private static long nextPoll;
    private static bool warned;

    internal static void Tick()
    {
        var ticks = Environment.TickCount64;
        if (ticks < nextPoll) return;
        nextPoll = ticks + 2000;
        try
        {
            var configPath = Path.Combine(Folder, "bridge-enabled.json");
            if (!File.Exists(configPath) || new FileInfo(configPath).Length > 1024) return;
            using var config = JsonDocument.Parse(File.ReadAllText(configPath));
            if (!config.RootElement.TryGetProperty("enabled", out var enabled) || enabled.ValueKind != JsonValueKind.True) return;
            var installation = config.RootElement.GetProperty("installation").GetString();
            if (installation == null || installation.Length != 32 || !Guid.TryParseExact(installation, "N", out _)) return;
            var client = AmongUsClient.Instance;
            var state = "Offline";
            var code = "";
            var region = "";
            if (client != null && client.GameId != 0)
            {
                if (!client.AmHost) state = "Guest";
                else
                {
                    state = client.GameState == InnerNetClient.GameStates.Ended ? "Ended"
                        : client.IsGameStarted ? "InGame" : GameStates.IsLobby ? "Lobby" : "Offline";
                    code = GameCode.IntToGameName(client.GameId);
                    region = ServerManager.Instance?.CurrentRegion?.Name ?? "";
                    if (region.Length > 64) region = "";
                }
            }
            var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            State.Observe(state, now);
            var json = JsonSerializer.Serialize(new { installation, session = Session, state, roomCode = code, region,
                round = State.Round, readyRound = State.ReadyRound, readyAt = State.ReadyAt, writtenAt = now });
            var temp = Path.Combine(Folder, "snapshot.tmp");
            File.WriteAllText(temp, json, new UTF8Encoding(false));
            File.Move(temp, Path.Combine(Folder, "snapshot.json"), true);
            warned = false;
        }
        catch
        {
            // File paths, room codes and exception contents must never be logged.
            if (!warned) Logger.Warn("個人用の次試合通知連携を更新できませんでした。", "NextMatchBridge");
            warned = true;
        }
    }
}

[HarmonyPatch(typeof(InnerNetClient), nameof(InnerNetClient.FixedUpdate))]
internal static class SijimiNextMatchTickPatch
{
    [HarmonyPostfix]
    internal static void Postfix() => SijimiNextMatchBridge.Tick();
}
#endif
