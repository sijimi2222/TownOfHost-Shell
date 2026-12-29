using System;
using System.Collections.Generic;
using Hazel;
using UnityEngine;

namespace TownOfHost.Modules;

// クライアントモード: 全員が同じ TOH-Shell を入れて遊ぶ部屋。ダミーの代わりに、各自の画面で本物の絵を出せる。
// OFF の時は何もしないので、今までのホストモードはそのまま動く。
//
// 公式サーバーで全員導入の MOD を使う時は、部屋を作る時の登録が要る (2026-12-25 に確認)。
//   https://www.innersloth.com/among-us-mod-policy/
//   https://github.com/Innersloth-LLC/AmongUsModdingInformation
// CurrentModRegistration に自分の GUID を入れておくと、ゲームが部屋の作成と部屋検索の両方に付けてくれる。
// 登録は部屋を作る時に決まるので、切り替えは次に作る部屋から効く。
internal static class ClientMode
{
    // TOH-Shell の GUID。変えると別の MOD として扱われるので変えない (秘密の値ではない)
    internal const string RegistrationGuid = "95492a97-bec5-4b94-9838-9098c1ea783f";

    // 各自の画面に絵を出す通信の版。バージョンの確認の最後に1バイト足して送る。
    // 絵の通信の形を変えたら上げる (版が違う人とは始められない)
    internal const byte Protocol = 10; // 3 = 温泉街に足したタスク、4 = スナイパーの銃と、合わない機械の入れ替え、5 = 厨房のゴミ捨てを外した、6 = 広い温泉街 (間取りとタスクが変わった)、7 = 扉の前の物を動かし、客室を広げた、8 = キルバトル、9 = ルシファーとサタン、10 = スマホ

    private const float LobbyInterval = 0.5f;

    private static readonly Dictionary<byte, byte> protocols = new();
    private static readonly ClientModeGate gate = new();
    private static int roomId = int.MinValue;
    private static bool room, playing;
    private static float nextLobbyCheck;

    /// <summary>自分が作ったクライアントモードの部屋か (ホストだけ true になる)</summary>
    internal static bool RoomActive => room && AmongUsClient.Instance != null && AmongUsClient.Instance.AmHost;

    /// <summary>この試合で、ダミーの代わりに各自の画面へ絵を出すか (ホストだけ true になる)</summary>
    internal static bool Active => playing && AmongUsClient.Instance != null && AmongUsClient.Instance.AmHost;

    /// <summary>設定に合わせて MOD の登録を入れる・消す。起動時と、設定を切り替えた時に呼ぶ</summary>
    internal static void ApplyRegistration()
    {
        try
        {
            CurrentModRegistration.ModRegistrationGuidString = Main.ClientModeRoom.Value ? RegistrationGuid : "";
            Logger.Info($"クライアントモード : {(Main.ClientModeRoom.Value ? "ON" : "OFF")}", "ClientMode");
        }
        catch (Exception e)
        {
            // 登録できないまま部屋を作ると規約に反するので、使えないことにする
            Main.ClientModeRoom.Value = false;
            Logger.Exception(e, "ClientMode");
        }
    }

    /// <summary>部屋に入った時。自分が作った部屋なら、今の設定をこの部屋のモードとして覚える</summary>
    internal static void OnJoined(AmongUsClient client)
    {
        playing = false;
        startHidden = false;
        Island.IslandStage.Reset();
        Island.IslandLobby.Reset();
        ClientAim.Reset();
        PhoneChat.Init();
        gate.Clear();
        nextLobbyCheck = 0f;
        // 試合の後に同じ部屋へ戻った時は、作った時のモードのまま。ローカルの部屋は番号がいつも同じなので毎回見直す
        if (client.GameId == roomId && !GameStates.IsLocalGame) return;
        roomId = client.GameId;
        room = client.AmHost && Main.ClientModeRoom.Value;
        if (!room) return;
        Logger.Info("クライアントモードの部屋を作りました", "ClientMode");
        _ = new LateTask(() =>
        {
            if (RoomActive && GameStates.IsLobby) Utils.SendMessage(Translator.GetString("ClientModeLobby"));
        }, 6f, "ClientMode.Lobby", true);
    }

    /// <summary>バージョンの確認に足した1バイトを読む。足していない版からは 0 になる</summary>
    internal static void ReadProtocol(byte playerId, MessageReader reader)
        => protocols[playerId] = reader.Position < reader.Length ? reader.ReadByte() : (byte)0;

    internal static bool Ready(byte playerId)
        // 自分は必ず同じ版。部屋を作った直後は、自分のバージョンの記録がまだ無いことがある
        => PlayerControl.LocalPlayer != null && PlayerControl.LocalPlayer.PlayerId == playerId
            || GameStartManagerPatch.GameStartManagerUpdatePatch.MatchVersions(playerId)
                && protocols.TryGetValue(playerId, out var version) && version == Protocol;

    // 確認待ちで隠した開始ボタンは、ゲームが自分では戻さないので、そろったらこちらで戻す
    private static bool startHidden;

    internal static void OnStartHidden() => startHidden = RoomActive;

    internal static void RestoreStart(GameStartManager manager)
    {
        if (!startHidden) return;
        startHidden = false;
        // カウントダウン中は元から隠れている。取り消した時はゲームが戻す
        if (manager.startState == GameStartManager.StartingStates.NotStarting) manager.StartButton.gameObject.SetActive(true);
    }

    private static bool AllReady()
    {
        foreach (var client in AmongUsClient.Instance.allClients.ToArray())
        {
            if (client == null) continue;
            if (client.Character == null || !Ready(client.Character.PlayerId)) return false;
        }
        return true;
    }

    /// <summary>ロビーにいる間。Shell の返事がない人に聞き直し、それでも来なければ退出させる</summary>
    internal static void LobbyTick()
    {
        if (!RoomActive || Time.time < nextLobbyCheck) return;
        nextLobbyCheck = Time.time + LobbyInterval;
        foreach (var client in AmongUsClient.Instance.allClients.ToArray())
        {
            if (client == null || client.Character == null || client.Id == AmongUsClient.Instance.ClientId) continue;
            switch (gate.Check(client.Id, Ready(client.Character.PlayerId), Time.time))
            {
                case ClientModeGate.Act.Ask:
                    var writer = AmongUsClient.Instance.StartRpcImmediately(PlayerControl.LocalPlayer.NetId,
                        (byte)CustomRPC.RequestRetryVersionCheck, SendOption.Reliable, client.Id);
                    AmongUsClient.Instance.FinishRpcImmediately(writer);
                    break;
                case ClientModeGate.Act.Kick:
                    Logger.Info($"同じ版の Shell を確認できないため退出させます (ClientID:{client.Id})", "ClientMode");
                    Logger.seeingame(string.Format(Translator.GetString("ClientModeKicked"), client.PlayerName));
                    AmongUsClient.Instance.KickPlayer(client.Id, false);
                    break;
            }
        }
    }

    /// <summary>開始してよいか。確認できていない人がいる間は始めない</summary>
    internal static bool CanBegin()
    {
        if (!RoomActive || AllReady()) return true;
        Logger.seeingame(Translator.GetString("ClientModeNotReady"));
        return false;
    }

    /// <summary>試合が始まる時 (役職が配られる前)</summary>
    internal static void OnGameStart()
    {
        playing = RoomActive && AllReady();
        // 開始の直前に人が変わった時などは、誰にでも見えるホストモードの表示に戻す
        if (RoomActive && !playing) Logger.Warn("確認できない人がいるので、この試合はホストモードの表示にします", "ClientMode");
        Island.IslandStage.OnGameStart(playing);
    }
}
