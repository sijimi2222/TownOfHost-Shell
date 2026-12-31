using System;
using System.Collections.Generic;
using System.Linq;
using AmongUs.GameOptions;
using HarmonyLib;
using Hazel;
using InnerNet;
using TownOfHost.Attributes;
using TownOfHost.Patches;
using TownOfHost.Roles.Core;
using UnityEngine;

namespace TownOfHost.Modules;

// 暗転した (黒い画面のまま動けない) 参加者を、ホストが見つけて試合の画面に戻す (2026-12-30 ユーザー指示)。
// 戻し方は TownOfHost_L v10.0.6 の Modules/Net/ScreenRescue.cs (GPL-3.0、https://github.com/haru03741-glitch/TownOfHost_L) を参考にした。
// ・本人にだけ空の会議を出してすぐ閉じる。本人の画面では「だれも追放されなかった」の演出が流れ、終わると操作が戻る
// ・本編は、演出の終わりに人数が決着の形だと黒いまま止まる。会議の後の暗転対策 (AntiBlackout.SetRole) と同じ並びを本人にだけ見せておき、演出の後で本当の生死と役に戻す
// ・MOD を入れた人は、決着の形でも止まらない (DontBlackoutPatch) ので見張らない。クライアントモードでは何もしないのと同じ
internal static class BlackoutRescue
{
    private const string Tag = nameof(BlackoutRescue);
    private const float CutsceneSeconds = 11.5f; // 会議の後のエアシップ (BlackoutPlayerSetRole) と同じ
    private const float Gap = 0.4f;

    private sealed class Flight { public uint Hud; public float EndAt; public bool Restored; }

    private static BlackoutWatch watch = new();
    private static readonly Dictionary<byte, Flight> flights = new();
    private static bool open, failed;
    private static float nextRescue;

    [GameModuleInitializer]
    public static void Init()
    {
        watch = new();
        flights.Clear();
        open = failed = false;
        nextRescue = 0f;
    }

    private static bool Enabled => !failed && AmongUsClient.Instance != null && AmongUsClient.Instance.AmHost && Options.BlackoutAutoRescue?.GetBool() == true
        && GameStates.InGame && !GameStates.IsLobby && !GameStates.IsFreePlay
        && Options.CurrentGameMode is CustomGameMode.Standard or CustomGameMode.SuddenDeath;

    // 会議やその前後でない、ふつうに動ける時間
    private static bool Calm => GameStates.IsInTask && !GameStates.CalledMeeting && !GameStates.ExiledAnimate && !MeetingHud.Instance && !ExileController.Instance
        && !AntiBlackout.IsCached && CustomWinnerHolder.WinnerTeam is CustomWinner.Default && !InnerNetClientPatch.DontTouch && !GameDataSerializePatch.DontTouch;

    private static bool Target(PlayerControl pc)
        => pc != null && pc.Data != null && !pc.Data.Disconnected && !pc.AmOwner && !pc.isDummy && pc.GetClientId() >= 0 && !pc.IsModClient();

    internal static void Tick()
    {
        if (!open && flights.Count == 0 && !GameStates.IsInTask) return;
        try
        {
            float now = Time.realtimeSinceStartup;
            if (flights.Count > 0) Land(now);
            if (!Enabled) { open = false; return; }
            bool inTask = GameStates.IsInTask;
            if (inTask != open)
            {
                open = inTask;
                if (inTask) watch.Begin(now, PlayerCatch.AllPlayerControls.Where(Target).Select(pc => pc.PlayerId).ToArray(), (MapNames)Main.NormalOptions.MapId == MapNames.Airship);
                else watch.End();
            }
            if (!open || !watch.Watching) return;
            if (watch.StepDue(now))
                foreach (var pc in PlayerCatch.AllPlayerControls)
                {
                    if (pc == null || !watch.Waits(pc.PlayerId)) continue;
                    var at = pc.transform.position;
                    watch.Step(pc.PlayerId, at.x, at.y, now);
                }
            if (now < nextRescue || !Calm || !watch.TryNext(now, out var id, out var gaveUp)) return;
            var target = PlayerCatch.GetPlayerById(id);
            if (!Target(target)) { watch.Forget(id); return; }
            if (gaveUp)
            {
                Logger.Warn($"PlayerId={id} は画面を戻しても動かないので、このあとは見張らない", Tag);
                Logger.seeingame(string.Format(Translator.GetString("BlackoutRescueStill"), UtilsName.GetRealName(target)));
                return;
            }
            // 役の力で止められている人・ベントや乗り物の中の人は、暗転ではない
            if (target.inVent || target.inMovingPlat || target.onLadder || Main.AllPlayerSpeed.TryGetValue(id, out var speed) && speed <= Main.MinSpeed)
            {
                watch.Postpone(id, now);
                return;
            }
            nextRescue = now + Gap;
            int tries = watch.Rescued(id, now);
            if (!Launch(target, now)) return;
            Logger.Warn($"PlayerId={id} から何も届かないので、画面を戻す ({tries}回目)", Tag);
            Logger.seeingame(string.Format(Translator.GetString("BlackoutRescueSent"), UtilsName.GetRealName(target)));
        }
        catch (Exception e)
        {
            // 試合は止めない。この試合の見張りだけをやめる (次の試合の Init で戻る)
            failed = true;
            open = false;
            Logger.Exception(e, Tag);
        }
    }

    /// <summary>エアシップで、本人の画面から湧く場所が届いた (見張りの始まる少し前に届く人もいる)</summary>
    internal static void OnSpawnChosen(PlayerControl pc)
    {
        if (Enabled && Target(pc)) watch.Arrived(pc.PlayerId, Time.realtimeSinceStartup);
    }
    /// <summary>参加者から届いた通信。動いている印になる物だけを見る</summary>
    internal static void OnRpc(PlayerControl pc, byte callId, MessageReader reader)
    {
        if (!open || pc == null) return;
        switch ((RpcCalls)callId)
        {
            case RpcCalls.CompleteTask or RpcCalls.ReportDeadBody or RpcCalls.CheckMurder or RpcCalls.CheckShapeshift or RpcCalls.CheckProtect
                or RpcCalls.CheckVanish or RpcCalls.CheckAppear or RpcCalls.EnterVent or RpcCalls.ExitVent or RpcCalls.ClimbLadder or RpcCalls.Pet or RpcCalls.UsePlatform or RpcCalls.CheckZipline:
                watch.Active(pc.PlayerId);
                break;
            case RpcCalls.SendQuickChat:
                watch.Chat(pc.PlayerId, null, Time.realtimeSinceStartup);
                break;
            case RpcCalls.SendChat:
                var copy = MessageReader.Get(reader);
                try
                {
                    if (watch.Chat(pc.PlayerId, copy.ReadString(), Time.realtimeSinceStartup)) Logger.Info($"PlayerId={pc.PlayerId} が暗転を訴えたので、早く画面を戻す", Tag);
                }
                finally { copy.Recycle(); }
                break;
        }
    }

    // 本人にだけ、会議を出してすぐ閉じる
    private static bool Launch(PlayerControl pc, float now)
    {
        int clientId = pc.GetClientId();
        if (!HudManager.InstanceExists || HudManager.Instance.MeetingPrefab == null) return false;
        // 仮のインポスター1人と、それより多い仲間が要る
        var others = PlayerCatch.AllPlayerControls.Where(other => other != null && other.Data != null && !other.Data.Disconnected && other.PlayerId != pc.PlayerId).ToArray();
        if (others.Length < 2) return false;
        var impostor = others.FirstOrDefault(other => other.IsAlive() && other.GetCustomRole() is not CustomRoles.Detective) ?? others[0];
        SendPlayers(clientId, asAlive: true);
        var sender = CustomRpcSender.Create("BlackoutRescueSetRole", SendOption.Reliable);
        sender.StartMessage(clientId);
        foreach (var other in others.Append(pc))
        {
            if (other.GetCustomRole() is CustomRoles.Detective && other != impostor) continue; // AntiBlackout.SetRole と同じ
            sender.StartRpc(other.NetId, RpcCalls.SetRole)
                .Write((ushort)(other == impostor ? RoleTypes.Impostor : RoleTypes.Crewmate))
                .Write(true)
                .EndRpc();
        }
        sender.EndMessage();
        sender.SendMessage();

        var client = AmongUsClient.Instance;
        uint hud = client.NetIdCnt;
        client.NetIdCnt = hud + 1U;
        Send(clientId, writer =>
        {
            writer.StartMessage(4); // 出す
            writer.WritePacked(HudManager.Instance.MeetingPrefab.SpawnId);
            writer.WritePacked(-2);
            writer.Write((byte)SpawnFlags.None);
            writer.WritePacked(1);
            writer.WritePacked(hud);
            writer.StartMessage(1);
            writer.WritePacked(0);
            writer.EndMessage();
            writer.EndMessage();
            writer.StartMessage(2); // 閉じる
            writer.WritePacked(hud);
            writer.Write((byte)RpcCalls.CloseMeeting);
            writer.EndMessage();
        });
        flights[pc.PlayerId] = new Flight { Hud = hud, EndAt = now + CutsceneSeconds };
        return true;
    }

    // 演出が終わった人を元に戻す。途中で会議が始まる時は、会議の画面が出る前に本当の生死だけ先に送る
    private static void Land(float now)
    {
        foreach (var (id, flight) in flights.ToArray())
        {
            var pc = PlayerCatch.GetPlayerById(id);
            if (!AmongUsClient.Instance.AmHost || !GameStates.InGame || !Target(pc)) { flights.Remove(id); continue; }
            int clientId = pc.GetClientId();
            if (now < flight.EndAt)
            {
                if (flight.Restored || !GameStates.CalledMeeting || AntiBlackout.IsCached) continue;
                flight.Restored = true;
                SendPlayers(clientId, asAlive: false);
                Logger.Info($"PlayerId={id} の画面を戻している間に会議が始まるので、生死だけ先に戻した", Tag);
                continue;
            }
            flights.Remove(id);
            uint hud = flight.Hud;
            Send(clientId, writer =>
            {
                writer.StartMessage(5); // 出した会議を片付ける
                writer.WritePacked(hud);
                writer.EndMessage();
            });
            // 会議中や決着の後は、そちらが全員の生死と役を送り直す
            if (!Calm) continue;
            SendPlayers(clientId, asAlive: false);
            AntiBlackout.ResetSetRole(pc);
            Logger.Info($"PlayerId={id} の画面の戻しを終えた", Tag);
        }
    }

    private static void SendPlayers(int clientId, bool asAlive)
    {
        GameDataSerializePatch.SerializeMessageCount++;
        try
        {
            var infos = new List<NetworkedPlayerInfo>();
            foreach (var info in GameData.Instance.AllPlayers) if (info != null) infos.Add(info);
            foreach (var group in infos.Chunk(3)) // 1通を小さく
                Send(clientId, writer =>
                {
                    foreach (var info in group)
                    {
                        var dirty = info.DirtyBits;
                        bool dead = info.IsDead;
                        try
                        {
                            if (asAlive) info.IsDead = false;
                            writer.StartMessage(1);
                            writer.WritePacked(info.NetId);
                            info.Serialize(writer, true);
                            writer.EndMessage();
                        }
                        finally
                        {
                            info.IsDead = dead;
                            info.DirtyBits = dirty;
                        }
                    }
                });
        }
        finally { GameDataSerializePatch.SerializeMessageCount--; }
    }

    private static void Send(int clientId, Action<MessageWriter> write)
    {
        var writer = MessageWriter.Get(SendOption.Reliable);
        try
        {
            writer.StartMessage(6);
            writer.Write(AmongUsClient.Instance.GameId);
            writer.WritePacked(clientId);
            write(writer);
            writer.EndMessage();
            AmongUsClient.Instance.SendOrDisconnect(writer);
        }
        finally { writer.Recycle(); }
    }

    [HarmonyPatch(typeof(HudManager), nameof(HudManager.Update))]
    private static class TickPatch
    {
        public static void Postfix() => Tick();
    }

    [HarmonyPatch(typeof(PlayerPhysics), nameof(PlayerPhysics.HandleRpc))]
    private static class PhysicsRpcPatch
    {
        public static void Prefix(PlayerPhysics __instance, [HarmonyArgument(0)] byte callId, [HarmonyArgument(1)] MessageReader reader)
            => OnRpc(__instance != null ? __instance.myPlayer : null, callId, reader);
    }
}
