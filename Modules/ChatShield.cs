using System;
using System.Collections.Generic;
using HarmonyLib;
using Hazel;
using InnerNet;
using TownOfHost.Patches;
using UnityEngine;

namespace TownOfHost.Modules;

/// <summary>
/// /cmd を付けずに打ったコマンドを他の人に見せない (ホストのみ・MOD の無い人にも効く)。
/// TownOfHost_L v1.0.3 の ChatShield を参考にした (LK の案を参考にした: 他の人を死亡扱いにする仕組みは K の案)。
///
/// 本編のチャット欄は「送り主が死亡で、自分が生存」の時だけ書き込みを出さない。
/// そこで本編の客ごとに「本人とホスト以外は死亡」の PlayerInfo をその客にだけ送り、客同士の書き込みをホストにだけ届ける。
/// ホストはコマンドでない書き込みと定型文を、宛先ごとに「その間だけ送り主を生存」にして送り直す。
/// ・ロビー: 無い役職の番号の SetRole を送って客の画面の役職の物を消し、体を見えるままにする (幽霊の見た目にはなる)
/// ・会議: 投票欄ができた後に死亡扱いを送る (投票は壊れない)。PlayerInfo を送ると名前が本名に戻るので、見えていた名前を送り直す
/// 試合が始まる前・投票の結果の前に本物へ戻す。MOD 入りの客には送らない (MOD 入りの客は手元で他の人のコマンドを出さない)。
/// 既存の「試合中チャットコマンドを非表示にする」(ExHideChatCommand) と会議で両方 ON の時は、こちらを使う (二重に送らない)。
/// </summary>
public static class ChatShield
{
    const string Tag = "ChatShield";
    enum Phase { None, Lobby, Meeting }
    // 嘘を送ってある場面
    static Phase phase;
    // 開始のカウントダウン中 (本物へ戻して、嘘を送らない)
    static bool starting;
    // 自分で書き出している間 (全員への配りの送り分けに入らない)
    static bool writing;
    // SendAllStreamedObjects の中 (全員への配りの最中)
    static bool inStream;
    static readonly List<float> reapplyAt = new();
    // 本物を送ってある MOD 入りの客 (ClientId)
    static readonly HashSet<int> realSent = new();
    static float nextKeep;
    // 会議: 始まった時刻 (投票欄ができるのを待つ)・投票が終わったか
    static float meetingStartedAt = -1f;
    static bool votingDone;
    const float MeetingDelay = 2f;
    // 本編に無い役職の番号 (客の画面の役職の物を消す)
    const ushort NoRole = 200;

    public static bool Active => phase != Phase.None;
    /// <summary>会議で本編の客の画面の他の人を死亡扱いにしている</summary>
    public static bool HidingInMeeting => phase == Phase.Meeting;

    static bool Experimental => Options.ExperimentalMode?.GetBool() == true;
    /// <summary>会議のコマンド隠しの設定が ON (既存の ExHideChatCommand の会議の死亡扱いを止める)</summary>
    public static bool MeetingOptionOn => Experimental && Options.ExHideMeetingCommands?.GetBool() == true;
    public static bool LobbyOptionOn => Experimental && Options.ExHideLobbyCommands?.GetBool() == true;
    /// <summary>コマンド隠しが ON で、/cmd 付きを使えるようにする設定が OFF</summary>
    public static bool CmdPrefixBlocked => (MeetingOptionOn || LobbyOptionOn) && Options.ExAllowCmdPrefix?.GetBool() != true;

    static Phase Wanted()
    {
        if (!AmongUsClient.Instance || !AmongUsClient.Instance.AmHost || !PlayerControl.LocalPlayer || !GameData.Instance) return Phase.None;
        if (GameStates.IsFreePlay) return Phase.None;
        if (LobbyOptionOn
            && AmongUsClient.Instance.GameState == InnerNetClient.GameStates.Joined
            && LobbyBehaviour.Instance && !starting) return Phase.Lobby;
        if (MeetingOptionOn
            && GameStates.IsMeeting && MeetingHud.Instance && !ExileController.Instance && !votingDone && !GameStates.ExiledAnimate
            && meetingStartedAt >= 0f && Time.realtimeSinceStartup - meetingStartedAt >= MeetingDelay
            && !AntiBlackout.IsCached && !AntiBlackout.IsSet && !Roles.Impostor.Assassin.NowUse) return Phase.Meeting;
        return Phase.None;
    }

    static void Tick()
    {
        var want = Wanted();
        if (phase != Phase.None && want != phase) Restore("off");
        if (want == Phase.None) { reapplyAt.Clear(); return; }
        var now = Time.realtimeSinceStartup;
        var due = phase == Phase.None || now >= nextKeep;
        for (var i = reapplyAt.Count - 1; i >= 0; i--)
            if (now >= reapplyAt[i]) { due = true; reapplyAt.RemoveAt(i); }
        if (!due) return;
        nextKeep = now + (want == Phase.Lobby ? 10f : 5f);
        Apply(want);
    }

    /// <summary>嘘を送る相手 (本編の客。会議では生きている人だけ。死んだ人の画面には元から全部出る)</summary>
    static bool IsTarget(PlayerControl pc, Phase p)
        => IsClient(pc) && !realSent.Contains(pc.GetClientId()) && (p == Phase.Lobby || !pc.Data.IsDead);

    /// <summary>target の画面で死亡扱いにする人</summary>
    static bool Hides(NetworkedPlayerInfo data, PlayerControl target, Phase p)
        => data != null && !data.Disconnected && data.PlayerId != target.PlayerId && data.PlayerId != PlayerControl.LocalPlayer.PlayerId
            && data.Object && (p == Phase.Lobby || !data.IsDead);

    static void Apply(Phase p)
    {
        var sent = 0;
        foreach (var target in PlayerCatch.AllPlayerControls)
        {
            if (!IsClient(target)) continue;
            if (target.IsModClient())
            {
                if (realSent.Add(target.GetClientId()) && p == Phase.Lobby && phase == Phase.Lobby) SendReal(target, p);
                continue;
            }
            if (!IsTarget(target, p)) continue;
            var writer = Begin(target);
            if (writer == null) continue;
            var written = 0;
            foreach (var data in GameData.Instance.AllPlayers)
            {
                if (!Hides(data, target, p)) continue;
                if (writer.Length > 500)
                {
                    Finish(writer);
                    writer = Begin(target);
                }
                WriteData(writer, data, dead: true);
                if (p == Phase.Lobby) WriteRole(writer, data.Object, NoRole);
                else WriteShownName(writer, data.Object, target);
                written++;
            }
            // 隠す相手がいない (ホストと本人だけ) 時は空の電文を送らない
            if (written == 0) { writer.Recycle(); continue; }
            Finish(writer);
            sent++;
        }
        if (phase != p) Logger.Info($"コマンド隠し ({p}): {sent} 人の画面で他の人を死亡扱いにした", Tag);
        phase = p;
    }

    /// <summary>嘘を送った客全員へ本物を送り直す</summary>
    static void Restore(string why)
    {
        var p = phase;
        phase = Phase.None;
        reapplyAt.Clear();
        if (AmongUsClient.Instance && AmongUsClient.Instance.AmHost && GameData.Instance)
            foreach (var target in PlayerCatch.AllPlayerControls)
                if (IsClient(target) && !realSent.Contains(target.GetClientId())) SendReal(target, p);
        realSent.Clear();
        Logger.Info($"コマンド隠し ({p}): 本物へ戻した ({why})", Tag);
    }

    /// <summary>1 人の客へ、他の全員の本物の PlayerInfo (ロビーでは役職の物も・会議では見えていた名前も) を送る</summary>
    static void SendReal(PlayerControl target, Phase p)
    {
        var writer = Begin(target);
        if (writer == null) return;
        foreach (var data in GameData.Instance.AllPlayers)
        {
            if (data == null || data.Disconnected || data.PlayerId == target.PlayerId) continue;
            if (writer.Length > 500)
            {
                Finish(writer);
                writer = Begin(target);
            }
            WriteData(writer, data, dead: data.IsDead);
            if (data.Object && data.PlayerId != PlayerControl.LocalPlayer.PlayerId)
            {
                if (p == Phase.Lobby) WriteRole(writer, data.Object, (ushort)data.RoleType);
                else if (p == Phase.Meeting) WriteShownName(writer, data.Object, target);
            }
        }
        Finish(writer);
    }

    /// <summary>
    /// 客の書き込み (や定型文) を、送り主以外の本編の客へ送り直す (MOD 入りの客には元の書き込みが見えている)。
    /// 宛先ごとに、送る間だけ送り主を生存にする。会議では死んだ人の書き込みは送り直さない (本編でも生きている人には出ない)
    /// </summary>
    public static void Relay(PlayerControl sender, byte callId, Action<MessageWriter> payload)
    {
        var p = phase;
        if (p == Phase.None || sender == null || sender.Data == null || sender.AmOwner) return;
        if (p == Phase.Meeting && sender.Data.IsDead) return;
        foreach (var target in PlayerCatch.AllPlayerControls)
        {
            if (!IsTarget(target, p) || target.PlayerId == sender.PlayerId) continue;
            var writer = Begin(target);
            if (writer == null) continue;
            try
            {
                WriteData(writer, sender.Data, dead: false);
                if (p == Phase.Meeting) WriteShownName(writer, sender, target);
                writer.StartMessage(2);
                writer.WritePacked(sender.NetId);
                writer.Write(callId);
                payload(writer);
                writer.EndMessage();
                WriteData(writer, sender.Data, dead: true);
                if (p == Phase.Meeting) WriteShownName(writer, sender, target);
            }
            catch (Exception ex) { Logger.Exception(ex, Tag); }
            Finish(writer);
        }
    }

    /// <summary>この書き込みを送り直すか (コマンドは送り直さない)</summary>
    public static bool ShouldRelay(string text)
        => phase != Phase.None && !string.IsNullOrWhiteSpace(text) && !text.TrimStart().StartsWith('/');

    static bool IsClient(PlayerControl pc)
        => pc != null && !pc.AmOwner && pc.Data != null && !pc.Data.Disconnected && pc.GetClientId() >= 0;

    static MessageWriter Begin(PlayerControl target)
    {
        var cid = target.GetClientId();
        if (cid < 0) return null;
        var writer = MessageWriter.Get(SendOption.Reliable);
        writer.StartMessage(6);
        writer.Write(AmongUsClient.Instance.GameId);
        writer.WritePacked(cid);
        return writer;
    }

    /// <summary>閉じて送り、返す</summary>
    static void Finish(MessageWriter writer)
    {
        try
        {
            writer.EndMessage();
            AmongUsClient.Instance.SendOrDisconnect(writer);
        }
        finally { writer.Recycle(); }
    }

    static void WriteData(MessageWriter writer, NetworkedPlayerInfo data, bool dead)
    {
        var isDead = data.IsDead;
        // 宛先 1 人への書き出しで dirty を消すと、同じ時に他の客へ配るはずの更新が届かなくなる
        var dirty = data.DirtyBits;
        writing = true;
        GameDataSerializePatch.SerializeMessageCount++;
        try
        {
            data.IsDead = dead;
            writer.StartMessage(1);
            writer.WritePacked(data.NetId);
            data.Serialize(writer, false);
            writer.EndMessage();
        }
        finally
        {
            data.IsDead = isDead;
            data.DirtyBits = dirty;
            GameDataSerializePatch.SerializeMessageCount--;
            writing = false;
        }
    }

    static void WriteRole(MessageWriter writer, PlayerControl pc, ushort role)
    {
        writer.StartMessage(2);
        writer.WritePacked(pc.NetId);
        writer.Write((byte)RpcCalls.SetRole); // ロビーの間だけ役職を空にして見せ、試合の始めに本物の役職を送り直す
        writer.Write(role);
        writer.Write(true);
        writer.EndMessage();
    }

    /// <summary>PlayerInfo を送ると客の画面の名前が本名に戻るので、その客に見えていた名前を送り直す</summary>
    static void WriteShownName(MessageWriter writer, PlayerControl pc, PlayerControl seer)
    {
        writer.StartMessage(2);
        writer.WritePacked(pc.NetId);
        writer.Write((byte)RpcCalls.SetName);
        writer.Write(pc.Data.NetId);
        writer.Write(MeetingName(pc, seer) ?? "");
        writer.EndMessage();
    }

    /// <summary>会議でその客に見えている名前 (会議の始めの名前を送る前は、最後に送った名前のまま)</summary>
    static string MeetingName(PlayerControl seen, PlayerControl seer)
    {
        if (ChatUpdatePatch.BlockSendName && Main.LastNotifyNames != null
            && Main.LastNotifyNames.TryGetValue((seen.PlayerId, seer.PlayerId), out var last) && last != null)
            return last;
        var name = seen.GetRealName(isMeeting: true).ApplyNameColorData(seer, seen, true);
        name += Roles.Crewmate.Chief.MeetingMark(seer, seen);
        name += Roles.Neutral.Prankster.GetCurseMark(seer, seen, true);
        name += Roles.Neutral.LessThan.PrivateMeetingMark(seer, seen);
        return name;
    }

    /// <summary>
    /// ロビーで全員への PlayerInfo の配り (名前・色などが変わった時) を、本人には本物・他の本編の客には死亡扱いで送り分ける。
    /// そのまま配ると、受けた客の画面でその人が生き返り、書き込みが見えてしまう。送り分けたら true
    /// (会議中は GameDataSerializePatch が全員への配りを止めているので要らない)
    /// </summary>
    public static bool TrySplitBroadcast(NetworkedPlayerInfo data)
    {
        if (phase != Phase.Lobby || writing || !inStream || data == null || data.DirtyBits == 0) return false;
        if (!AmongUsClient.Instance.AmHost || data.PlayerId == PlayerControl.LocalPlayer.PlayerId) return false;
        var sent = 0;
        foreach (var target in PlayerCatch.AllPlayerControls)
        {
            if (!IsClient(target)) continue;
            var writer = Begin(target);
            if (writer == null) continue;
            var hide = target.PlayerId != data.PlayerId && !realSent.Contains(target.GetClientId());
            WriteData(writer, data, dead: hide || data.IsDead);
            Finish(writer);
            sent++;
        }
        return sent > 0;
    }

    /// <summary>
    /// /cmd 付きを使えない時に、/cmd 付きの入力を断る (ホストと MOD 入りの客の手元)。断ったら true
    /// </summary>
    public static bool TryRejectLocalCmdPrefix(ChatController chat, string text)
    {
        if (!CmdPrefixBlocked || !StartsWithCmdPrefix(text) || chat == null || PlayerControl.LocalPlayer == null) return false;
        chat.AddChat(PlayerControl.LocalPlayer, Translator.GetString("Error.CmdPrefixDisabled"));
        return true;
    }

    public static bool StartsWithCmdPrefix(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        var t = text.TrimStart();
        return t.StartsWith("/cmd", StringComparison.OrdinalIgnoreCase) && (t.Length == 4 || char.IsWhiteSpace(t[4]));
    }

    [HarmonyPatch(typeof(InnerNetClient), nameof(InnerNetClient.FixedUpdate))]
    static class TickPatch
    {
        public static void Postfix()
        {
            try { Tick(); }
            catch (Exception ex) { Logger.Exception(ex, Tag); }
        }
    }

    [HarmonyPatch(typeof(InnerNetClient), nameof(InnerNetClient.SendAllStreamedObjects))]
    static class StreamPatch
    {
        public static void Prefix() => inStream = true;
        public static void Postfix() => inStream = false;
    }

    // 入ってきた人には本物が届き、その人の PlayerInfo も全員へ本物で届くので、少し後にかけ直す
    [HarmonyPatch(typeof(AmongUsClient), nameof(AmongUsClient.OnPlayerJoined))]
    static class JoinPatch
    {
        public static void Postfix()
        {
            if (phase == Phase.None) return;
            var now = Time.realtimeSinceStartup;
            reapplyAt.Add(now + 2f);
            reapplyAt.Add(now + 5f);
        }
    }

    // 開始のカウントダウンが始まったら本物へ戻す (試合の始まりの画面・役職の配りが本物の生死で動くように)
    [HarmonyPatch(typeof(GameStartManager), nameof(GameStartManager.BeginGame))]
    static class BeginPatch
    {
        public static void Postfix()
        {
            if (!AmongUsClient.Instance || !AmongUsClient.Instance.AmHost) return;
            starting = true;
            if (phase == Phase.Lobby) Restore("countdown");
        }
    }

    [HarmonyPatch(typeof(GameStartManager), nameof(GameStartManager.ResetStartState))]
    static class ResetPatch
    {
        public static void Postfix() => starting = false;
    }

    // カウントダウンを通らずに始める時 (コマンド・自動開始など) も、始める前に戻す
    [HarmonyPatch(typeof(AmongUsClient), nameof(AmongUsClient.StartGame))]
    static class StartGamePatch
    {
        public static void Prefix()
        {
            starting = true;
            if (phase == Phase.Lobby) Restore("start");
        }
    }

    // ロビーへ戻った・部屋を作った時
    [HarmonyPatch(typeof(LobbyBehaviour), nameof(LobbyBehaviour.Start))]
    static class LobbyPatch
    {
        public static void Postfix()
        {
            starting = false;
            phase = Phase.None;
            reapplyAt.Clear();
            realSent.Clear();
            meetingStartedAt = -1f;
        }
    }

    // 会議: 投票欄ができるのを待ってから死亡扱いを送る
    [HarmonyPatch(typeof(MeetingHud), nameof(MeetingHud.Start))]
    static class MeetingStartPatch
    {
        public static void Postfix()
        {
            meetingStartedAt = Time.realtimeSinceStartup;
            votingDone = false;
            realSent.Clear();
        }
    }

    /// <summary>投票の結果を送る前に本物へ戻す (結果・追放の画面と、その後の試合が本物の生死で動くように)。MeetingVoteManager から呼ぶ</summary>
    public static void OnVotingEnd()
    {
        try
        {
            votingDone = true;
            if (phase == Phase.Meeting) Restore("voted");
        }
        catch (Exception ex) { Logger.Exception(ex, Tag); }
    }

    // 投票の結果を RpcVotingComplete で送る時 (MeetingVoteManager を通らない時の備え)
    [HarmonyPatch(typeof(MeetingHud), nameof(MeetingHud.RpcVotingComplete))]
    static class VotingCompletePatch
    {
        public static void Prefix() => OnVotingEnd();
    }

    [HarmonyPatch(typeof(MeetingHud), nameof(MeetingHud.OnDestroy))]
    static class MeetingEndPatch
    {
        public static void Postfix()
        {
            meetingStartedAt = -1f;
            if (phase == Phase.Meeting) Restore("meeting end");
        }
    }
}
