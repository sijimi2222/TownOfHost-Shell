using System;
using System.Collections.Generic;
using UnityEngine;

namespace TownOfHost.Modules.Island;

// ロビーの右の板に、スケルドの代わりに温泉街の名前を出す。
// 選んでいるかはホストしか知らないので、Shell を確認できた参加者に、変わった時だけ1人ずつ知らせる。
internal static class IslandLobby
{
    private const float Interval = 0.5f;

    private static readonly Dictionary<int, bool> told = new(); // ホスト: 知らせた相手と内容
    private static float next;
    private static bool before, failed;

    /// <summary>参加者: ホストから聞いた内容</summary>
    internal static bool Told { get; set; }

    internal static bool Shown => AmongUsClient.Instance != null && (AmongUsClient.Instance.AmHost
        ? ClientMode.RoomActive && Main.IslandStage.Value && Main.NormalOptions != null && Main.NormalOptions.MapId == 0
        : Told);

    internal static void Reset()
    {
        told.Clear();
        Told = before = false;
        next = 0f;
    }

    internal static void Tick(GameStartManager manager)
    {
        if (failed || Time.time < next) return;
        next = Time.time + Interval;
        try
        {
            bool shown = Shown;
            if (ClientMode.RoomActive) Tell(shown);
            if (shown) IslandPicker.LobbyImage(manager);
            else if (before) IslandPicker.RefreshLobby(); // スケルドの絵に戻す
            before = shown;
        }
        catch (Exception e) { failed = true; Logger.Exception(e, "IslandLobby"); } // ロビーの処理は止めない
    }

    private static void Tell(bool shown)
    {
        foreach (var client in AmongUsClient.Instance.allClients.ToArray())
        {
            if (client == null || client.Character == null || client.Id == AmongUsClient.Instance.ClientId) continue;
            told.TryGetValue(client.Id, out bool last); // 知らせていない人の画面は、スケルドのまま
            if (last == shown || !ClientMode.Ready(client.Character.PlayerId)) continue;
            told[client.Id] = shown;
            IslandStage.SendLobby(client.Id, shown);
        }
    }
}
