using System;

using System.Collections;

using System.Collections.Generic;

using System.Linq;

using AmongUs.Data;

using AmongUs.GameOptions;

using BepInEx.Unity.IL2CPP.Utils.Collections;

using HarmonyLib;

using Hazel;

using TownOfHost.Modules;

using TownOfHost.Roles.AddOns.Common;

using TownOfHost.Roles.Core;

using TownOfHost.Roles.Crewmate;

using TownOfHost.Roles.Impostor;

using static TownOfHost.Translator;



namespace TownOfHost

{

    public enum CustomRPC

    {

        VersionCheck = 80,

        RequestRetryVersionCheck = 81,

        SyncCustomSettings = 100,

        SyncAssignOption,

        SetDeathReason,

        EndGame,

        PlaySound,

        SetCustomRole,

        ReplaceSubRole,

        SetNameColorData,

        SetRealKiller,

        SetLoversPlayers,

        SetMadonnaLovers,

        SetCupidLovers,



        // 既存の連番(240〜255)を動かさない、非ホスト用のホスト直送コマンドRPC。

// 最後の番号が255(1バイトの上限)なので、空いている番号を使う
        PhoneChat = 234,
        PingPong = 235,
        ClientModeAim = 236,
        ClientModeStage = 237,
        ClientModeDraw = 238,

        RequestCommandProcessing = 239,

        ModUnload = 240,

        SetInvisible = 241,

        SendAIMessage = 242,

        SendAIReply = 243,

        GetAchievement = 244,

        PublicRoleSync = 245,



        SyncYomiage,

        MeetingInfo,

        CustomRoleSync,

        CustomSubRoleSync,

        ShowMeetingKill,

        ClientSendHideMessage,

        SyncModSystem,

        SyncAssassinState,

        SyncDummyHunterScore,

        SyncTestBot,

    }



    public enum Sounds

    {

        KillSound,

        TaskComplete,

        // Null等の「フェーズ達成」演出用。

        // 本来は幽霊がキルを守った時の「パリン」音を使いたいが、

        // バニラ側の正確な音源フィールド名が特定できなかったため、

        // 差し替えが1箇所で済むようKillSfxを代用している。

        // (正しいクリップが分かればPlaySoundのcase内を差し替えるだけでよい)

        GuardBreak,
        SabotageAlarm = 3

    }



    [HarmonyPatch(typeof(PlayerControl), nameof(PlayerControl.HandleRpc))]

    internal class RPCHandlerPatch

    {

        public static bool Prefix(PlayerControl __instance, [HarmonyArgument(0)] byte callId, [HarmonyArgument(1)] MessageReader reader)

        {

            RpcCalls rpcType = (RpcCalls)callId;
            BlackoutRescue.OnRpc(__instance, callId, reader);
            // 調査用 (2026-12-20 MOD 入りの参加者のコマンドが効かない件): ホストに依頼が届いたか
            if (callId == (byte)CustomRPC.RequestCommandProcessing)
                Logger.Info($"COMMAND_RELAY_ARRIVED from={__instance?.PlayerId} amHost={AmongUsClient.Instance.AmHost}", "CommandRelay");

            if (DebugModeManager.AmDebugger)

                Logger.Info($"{__instance?.Data?.PlayerId}({__instance?.Data?.GetLogPlayerName()}):{callId}({RPC.GetRpcName(callId)})", "ReceiveRPC");

            MessageReader subReader = MessageReader.Get(reader);
            // コマンド隠しの間は、客の定型文もホストにしか見えないので送り直す (TownOfHost_L を参考)
            if (rpcType == RpcCalls.SendQuickChat && ChatShield.Active && AmongUsClient.Instance.AmHost && !TownOfHost.Roles.Impostor.MochiMaker.BlocksChat(__instance.PlayerId))
            {
                var copy = MessageReader.Get(reader);
                try
                {
                    var bytes = copy.ReadBytes(copy.BytesRemaining);
                    ChatShield.Relay(__instance, callId, w => w.Write(bytes));
                }
                catch (Exception ex) { Logger.Exception(ex, "ChatShield"); }
                finally { copy.Recycle(); }
            }
            switch (rpcType)

            {

                case RpcCalls.SetName:

                    try

                    {

                        subReader.ReadUInt32();

                        string name = subReader.ReadString();

                        if (subReader.BytesRemaining > 0 && (subReader?.ReadBoolean() ?? true)) return false;

                        // ダミー (CustomNetObject、PlayerId 254) は、参加者側では Data が参加者自身のデータを指している (Customnetobject.SetName の説明を参照)。
                        // 本来の処理に渡すと参加者自身の名前が絵に書き換わり、欲張りサンタの網が自分の名前欄にも出て二重に見えた (2026-12-20 Android 参加者で確認)。
                        // ダミーの名前欄だけを書き換え、データには触らない
                        if (!AmongUsClient.Instance.AmHost && __instance.PlayerId == 254)
                        {
                            if (__instance.cosmetics?.nameText != null) __instance.cosmetics.nameText.text = name;
                            return false;
                        }

                        Logger.Info("名前変更:" + __instance.GetNameWithRole().RemoveHtmlTags() + " => " + name, "SetName");

                    }

                    catch (System.IO.InvalidDataException)

                    {

                        // SetName RPCの形式が異なる場合はログ解析だけを省略し、本来のHandleRpcへ渡す。

                    }

                    break;

                case RpcCalls.SetRole:

                    RoleTypes role = (RoleTypes)subReader.ReadUInt16();

                    Logger.Info("役職:" + __instance.GetRealName().RemoveHtmlTags() + " => " + role, "SetRole");

                    if (AmongUsClient.Instance.AmHost is false && __instance.PlayerId == PlayerControl.LocalPlayer.PlayerId)

                        _ = new LateTask(() => CustomButtonHud.BottonHud(), 1f, "setbutton", true);

                    break;

                case RpcCalls.SendChat:

                    var text = subReader.ReadString();

                    var playerName = __instance?.Data?.PlayerName ?? __instance.name;

                    bool systemmeg = playerName.IsSystemMessage() || text.IsSystemMessage();

                    if (DebugModeManager.AmDebugger)

                        Logger.Info($"{(systemmeg ? "○" : "")}{__instance.GetNameWithRole().RemoveHtmlTags()}:{text.RemoveHtmlTags()}", "ReceiveChat");

                    ChatCommands.OnReceiveChat(__instance, text, out var canceled);
                    // コマンド隠しの間は、客同士の書き込みはホストにしか見えない。コマンドでない物だけ送り直す
                    if (!canceled && AmongUsClient.Instance.AmHost && ChatShield.ShouldRelay(text))
                        ChatShield.Relay(__instance, (byte)RpcCalls.SendChat, w => w.Write(text));
                    if (canceled) return false;

                    break;

                case RpcCalls.StartMeeting:

                    PlayerControl p = PlayerCatch.GetPlayerById(subReader.ReadByte());

                    Logger.Info($"{__instance.GetNameWithRole().RemoveHtmlTags()} => {p?.GetNameWithRole().RemoveHtmlTags() ?? "null"}", "StartMeeting");

                    if (AmongUsClient.Instance.AmHost is false && p is null)

                    {

                        __instance.GetPlayerState().NumberOfRemainingButtons--;

                    }

                    break;

                case RpcCalls.CheckVanish:

                case RpcCalls.StartVanish:

                    if (PlayerControlPhantomPatch.CheckVanish(__instance) is false) return false;

                    break;

            }

            if (__instance.PlayerId != 0

                && Enum.IsDefined(typeof(CustomRPC), (int)callId)

                && !(callId is (byte)CustomRPC.VersionCheck or (byte)CustomRPC.RequestRetryVersionCheck or (byte)CustomRPC.ModUnload or (byte)CustomRPC.ClientSendHideMessage or (byte)CustomRPC.RequestCommandProcessing)
                && !ClientAim.Accepts(callId) && !PhoneChat.Accepts(callId) && callId != (byte)CustomRPC.PingPong)

            {

                Logger.Warn($"{__instance?.Data?.GetLogPlayerName()}:{callId}({RPC.GetRpcName(callId)}) ホスト以外から送信されたためキャンセルしました。", "CustomRPC");

                // 役のデータの通信は、v2.4.6 までの参加者のMODが役の配られた時に自分から送ってしまう。無視するだけにして、キックはしない
                if (AmongUsClient.Instance.AmHost && !IsRoleSync(callId))

                {

                    AmongUsClient.Instance.KickPlayer(__instance.GetClientId(), false);

                    Logger.Warn($"不正なRPCを受信したため{__instance?.Data?.GetLogPlayerName()}をキックしました。", "Kick");

                    Logger.seeingame(string.Format(GetString("Warning.InvalidRpc"), __instance?.Data?.GetLogPlayerName()));

                }

                return false;

            }

            return true;

        }



        // 役のデータの通信 (ホストだけが送る物)
        static bool IsRoleSync(byte callId) => callId is (byte)CustomRPC.CustomRoleSync or (byte)CustomRPC.CustomSubRoleSync;

        public static void Postfix(PlayerControl __instance, [HarmonyArgument(0)] byte callId, [HarmonyArgument(1)] MessageReader reader)

        {

            if (DebugModeManager.EnableTOHhmDebugMode.GetBool() && callId != (byte)RpcCalls.SetPetStr)

                Logger.Info(callId + $"{(callId < (byte)CustomRPC.VersionCheck ? (RpcCalls)callId : (CustomRPC)callId)}" + "RPCを受け取りました！", "RPC");



            if (callId < (byte)CustomRPC.VersionCheck) return;
            // Prefix が止めても Postfix は動くので、ホスト以外から来た役のデータはここでも捨てる
            if (__instance.PlayerId != 0 && IsRoleSync(callId)) return;



            try

            {

if (!((CustomRPC)callId is CustomRPC.VersionCheck or CustomRPC.RequestRetryVersionCheck or CustomRPC.ClientSendHideMessage or CustomRPC.RequestCommandProcessing)

                && reader.ReadString() != Main.ForkId)

                {

                    Logger.Warn($"別MODのRPCをキャンセルしました {__instance.PlayerId}", "cancel");

                    return;

                }

            }

            catch

            {

                reader.Position = 0;

                Logger.Error($"エラーが発生したため、RPCをキャンセルしました {__instance.PlayerId}", "cancel");

                return;

            }



            CustomRPC rpcType = (CustomRPC)callId;

            switch (rpcType)

            {

                case CustomRPC.VersionCheck:

                    try

                    {

                        Version version = Version.Parse(reader.ReadString());

                        string tag = reader.ReadString();

                        string forkId = 3 <= version.Major ? reader.ReadString() : Main.OriginalForkId;

                        ClientMode.ReadProtocol(__instance.PlayerId, reader);
                        Main.playerVersion[__instance.PlayerId] = new PlayerVersion(version, tag, forkId);
                        Logger.Info($"VERSION_CHECK_RECEIVED from={__instance.PlayerId} match={GameStartManagerPatch.GameStartManagerUpdatePatch.MatchVersions(__instance.PlayerId)}", "CommandRelay");

                        if (GameStartManagerPatch.GameStartManagerUpdatePatch.MatchVersions(__instance.PlayerId))

                        {

                            if (!AmongUsClient.Instance.AmHost) break;

                            OptionItem.SyncAllOptions();

                            RPC.RpcSyncRoomTimer();

                            RPC.SyncYomiage();

                        }

                    }

                    catch

                    {

                        Logger.Warn($"{__instance?.Data?.GetLogPlayerName()}({__instance.PlayerId}): バージョン情報が無効です", "RpcVersionCheck");

                        _ = new LateTask(() =>

                        {

                            MessageWriter writer = AmongUsClient.Instance.StartRpcImmediately(PlayerControl.LocalPlayer.NetId, (byte)CustomRPC.RequestRetryVersionCheck, SendOption.Reliable, __instance.GetClientId());

                            AmongUsClient.Instance.FinishRpcImmediately(writer);

                        }, 1f, "Retry Version Check Task");

                    }

                    break;

                case CustomRPC.RequestRetryVersionCheck:

                    RPC.RpcVersionCheck();

                    break;

                case CustomRPC.SyncCustomSettings:

                    int optionId = reader.ReadPackedInt32();

                    if (optionId >= 0 && OptionItem.FastOptions.TryGetValue(optionId, out var optionSync))

                    {

                        optionSync.SetValue(reader.ReadPackedInt32());

                        break;

                    }

                    int indexId = reader.ReadPackedInt32();

                    int maxId = reader.ReadPackedInt32();

                    for (var i = indexId; i < maxId; i++)

                        OptionItem.AllOptions[i].SetValue(reader.ReadPackedInt32());

                    break;

                case CustomRPC.SyncAssignOption:

                    AssignOptionItem.ReadRpc(reader);

                    break;

                case CustomRPC.SetDeathReason:

                    RPC.GetDeathReason(reader);

                    break;

                case CustomRPC.EndGame:

                    RPC.EndGame(reader);

                    break;

                case CustomRPC.PlaySound:

                    byte playerID = reader.ReadByte();

                    Sounds sound = (Sounds)reader.ReadByte();

                    RPC.PlaySound(playerID, sound);

                    break;

                case CustomRPC.SetCustomRole:

                    byte CustomRoleTargetId = reader.ReadByte();

                    CustomRoles customRole = (CustomRoles)reader.ReadPackedInt32();

                    int log = reader.ReadInt32();

                    RPC.SetCustomRole(CustomRoleTargetId, customRole, log);

                    break;

                case CustomRPC.ReplaceSubRole:

                    byte SubRoleTargetId = reader.ReadByte();

                    CustomRoles subRole = (CustomRoles)reader.ReadPackedInt32();

                    bool removeSubRole = reader.ReadBoolean();

                    if (!removeSubRole && subRole == CustomRoles.Securer && !Securer.CanBeAssigned(PlayerCatch.GetPlayerById(SubRoleTargetId))) break;

                    if (!removeSubRole && subRole == CustomRoles.Sealer && !Sealer.CanBeAssigned(PlayerCatch.GetPlayerById(SubRoleTargetId))) break;

                    var subRoleState = PlayerState.GetByPlayerId(SubRoleTargetId);

                    if (removeSubRole) subRoleState.RemoveSubRole(subRole);

                    else subRoleState.SetSubRole(subRole, true);

                    break;

                case CustomRPC.SetNameColorData:

                    NameColorManager.ReceiveRPC(reader);

                    break;

                case CustomRPC.SetLoversPlayers:

                    Lovers.RPCSetLovers(reader);

                    break;

                case CustomRPC.SetMadonnaLovers:

                    Lovers.MaMadonnaLoversPlayers.Clear();

                    int Macount = reader.ReadInt32();

                    for (int i = 0; i < Macount; i++)

                    {

                        var targetid = reader.ReadByte();

                        Lovers.MaMadonnaLoversPlayers.Add(PlayerCatch.GetPlayerById(targetid));

                        Lovers.HaveLoverDontTaskPlayers.Add(targetid);

                    }

                    break;

                case CustomRPC.SetCupidLovers:

                    Lovers.CuCupidLoversPlayers.Clear();

                    int CuCount = reader.ReadInt32();

                    for (int i = 0; i < CuCount; i++)

                    {

                        var targetid = reader.ReadByte();

                        Lovers.CuCupidLoversPlayers.Add(PlayerCatch.GetPlayerById(targetid));

                        Lovers.HaveLoverDontTaskPlayers.Add(targetid);

                    }

                    break;

                case CustomRPC.SetRealKiller:

                    byte targetId = reader.ReadByte();

                    byte killerId = reader.ReadByte();

                    string killroom = reader.ReadString();

                    RPC.SetRealKiller(targetId, killerId, killroom);

                    if (killerId == PlayerControl.LocalPlayer.PlayerId && !AmongUsClient.Instance.AmHost)

                    {

                        var State = PlayerState.GetByPlayerId(targetId);

                        Main.HostKill.TryAdd(targetId, State.DeathReason);

                    }

                    break;

                case CustomRPC.SyncYomiage:

                    Yomiage.YomiageS.Clear();

                    int yomi = reader.ReadInt32();

                    for (int i = 0; i < yomi; i++)

                        Yomiage.YomiageS[reader.ReadInt32()] = reader.ReadString();

                    break;

                case CustomRPC.ModUnload:

                    RPC.RpcModUnload(__instance.PlayerId);

                    break;

                case CustomRPC.MeetingInfo:

                    if (reader.ReadBoolean())

                        ReportDeadBodyPatch.CancelMeeting(reader);

                    else

                        ReportDeadBodyPatch.SetMeetingInfo(reader);

                    break;

                case CustomRPC.CustomRoleSync:

                    CustomRoleManager.DispatchRpc(reader, __instance.GetClientId() == AmongUsClient.Instance.HostId);

                    break;

                case CustomRPC.CustomSubRoleSync:

                    SubRoleRPCSender.DispatchRpc(reader);

                    break;

                case CustomRPC.ShowMeetingKill:

                    MeetingVoteManager.ResetVoteManager(reader.ReadByte());

                    break;

                case CustomRPC.ClientSendHideMessage:

                    // 旧クライアントとの互換用。新クライアントはRequestCommandProcessingを使う。

                    ChatCommands.OnReceiveChat(__instance, reader.ReadString(), out var cancld, true);

                    break;

                case CustomRPC.RequestCommandProcessing:

                    // End-K-Not方式: 非ホストのMOD導入者がホストだけへ送ったコマンドを処理する。

                    // 調査用: どの条件で捨てたかを残す (本文は残さない)
                    Logger.Info($"COMMAND_RELAY_RECEIVED from={__instance?.PlayerId} amHost={AmongUsClient.Instance.AmHost} mod={(__instance != null && __instance.IsModClient())} known=[{string.Join(",", Main.playerVersion.Keys)}]", "CommandRelay");

                    if (!AmongUsClient.Instance.AmHost || __instance == null || !__instance.IsModClient()) break;

                    var commandText = reader.ReadString();

                    Logger.Info($"COMMAND_RELAY_TEXT cmd={ChatCommands.CommandRelayName(commandText)} cmdPrefix={commandText.TrimStart().StartsWith("/cmd", StringComparison.OrdinalIgnoreCase)}", "CommandRelay");

                    if (!commandText.TrimStart().StartsWith("/cmd", StringComparison.OrdinalIgnoreCase)) break;

                    ChatCommands.OnReceiveChat(__instance, commandText, out var ignored, true);

                    break;

                case CustomRPC.SyncModSystem:

                    RPC.RpcModSetting(reader);

                    break;

                case CustomRPC.SyncAssassinState:

                    byte assassinId = reader.ReadByte();

                    if (CustomRoleManager.GetByPlayerId(assassinId) is not Roles.Impostor.Assassin assassinRole) break;

                    assassinRole.ReceiveStateRPC(reader);

                    break;

                case CustomRPC.SyncDummyHunterScore:

                    DummyHunter.ReceiveSyncScore(reader);

                    break;

                case CustomRPC.SyncTestBot:

                    TestBotManager.ReceiveSync(reader);

                    break;

                case CustomRPC.ClientModeDraw:

                    ClientDraw.Receive(reader, __instance.GetClientId() == AmongUsClient.Instance.HostId);
                    break;
                case CustomRPC.PhoneChat: // クライアントモードのスマホ。参加者からの文は、ホストが送ってよい人かを確かめる
                    PhoneChat.Receive(__instance, reader, __instance.GetClientId() == AmongUsClient.Instance.HostId);
                    break;
                case CustomRPC.PingPong: // ロビーの卓球台。参加者からの物は審判 (ホスト) が中身を確かめる
                    Modules.PingPong.PingPongRoom.Receive(__instance, reader, __instance.GetClientId() == AmongUsClient.Instance.HostId);
                    break;
                case CustomRPC.ClientModeAim:
                    ClientAim.Receive(__instance, reader, __instance.GetClientId() == AmongUsClient.Instance.HostId);
                    break;
                case CustomRPC.ClientModeStage:
                    Modules.Island.IslandStage.Receive(reader, __instance.GetClientId() == AmongUsClient.Instance.HostId);

                    break;

                case CustomRPC.GetAchievement:

                    byte id = reader.ReadByte();

                    int flug = reader.ReadInt32();

                    int achiid = reader.ReadInt32();

                    Achievements.RpcCompleteAchievement(id, flug, achiid);

                    break;

                case CustomRPC.PublicRoleSync:

                    {

                        byte playerid = reader.ReadByte();

                        if (playerid == PlayerControl.LocalPlayer.PlayerId)

                        {

                            var recrole = (CustomRoles)reader.ReadPackedInt32();

                            switch (recrole)

                            {

                                case CustomRoles.Cakeshop:

                                    Cakeshop.ReceivePublickRPC(reader);

                                    break;

                                case CustomRoles.EvilBlender:

                                    EvilBlender.ReceivePublickRpc(reader);

                                    break;

                            }

                        }

                    }

                    break;

            }

        }

    }



    [HarmonyPatch(typeof(PlayerControl), nameof(PlayerControl.HandleRoleRpc))]

    internal class HandleRoleRpcPatch

    {

        public static bool Prefix([HarmonyArgument(0)] byte callId)

            => !Enum.IsDefined(typeof(CustomRPC), (int)callId);

    }



    internal static class RPC

    {

        public static void SyncCustomSettingsRPC()

        {

            if (!AmongUsClient.Instance.AmHost) return;

            if (!PlayerCatch.AnyModClient()) return;



            int count = 0;

            MessageWriter writer = null;



            foreach (OptionItem co in OptionItem.AllOptions)

            {

                if (co is AssignOptionItem assignOptionItem)

                {

                    assignOptionItem.SendRpc(true);

                }

                if (count == 0 || count % 500 == 0)

                {

                    if (writer != null) AmongUsClient.Instance.FinishRpcImmediately(writer);

                    writer = AmongUsClient.Instance.StartRpcImmediately(PlayerControl.LocalPlayer.NetId, (byte)CustomRPC.SyncCustomSettings, SendOption.Reliable, -1);

                    writer.WritePacked(-1);

                    writer.WritePacked(count);

                    writer.WritePacked(Math.Min(OptionItem.AllOptions.Count, count + 500));

                }

                writer.WritePacked(co.GetValue());

                count++;

            }

            AmongUsClient.Instance.FinishRpcImmediately(writer);

        }



        public static void SyncCustomSettingsRPC(OptionItem item)

        {

            if (!AmongUsClient.Instance.AmHost || !PlayerCatch.AnyModClient()) return;

            if (item is AssignOptionItem) return;



            MessageWriter writer = AmongUsClient.Instance.StartRpcImmediately(PlayerControl.LocalPlayer.NetId, (byte)CustomRPC.SyncCustomSettings, SendOption.Reliable, -1);

            writer.WritePacked(item.Id);

            writer.WritePacked(item.GetValue());

            AmongUsClient.Instance.FinishRpcImmediately(writer);

        }



        public static void PlaySoundRPC(byte PlayerID, Sounds sound)

        {

            if (AmongUsClient.Instance.AmHost)

                PlaySound(PlayerID, sound);

            MessageWriter writer = AmongUsClient.Instance.StartRpcImmediately(PlayerControl.LocalPlayer.NetId, (byte)CustomRPC.PlaySound, SendOption.None, -1);

            writer.Write(PlayerID);

            writer.Write((byte)sound);

            AmongUsClient.Instance.FinishRpcImmediately(writer);

        }



        public static IEnumerator CoRpcVersionCheck()

        {

            while (PlayerControl.LocalPlayer == null) yield return new UnityEngine.WaitForSeconds(0.5f);



            MessageWriter writer = AmongUsClient.Instance.StartRpcImmediately(PlayerControl.LocalPlayer.NetId, (byte)CustomRPC.VersionCheck, SendOption.Reliable);

            writer.Write(Main.PluginVersion);

            writer.Write(Main.VersionCheckTag);

            writer.Write(Main.ForkId);
            // 前の版は、この後ろの1バイトを読まない
            writer.Write(ClientMode.Protocol);
            AmongUsClient.Instance.FinishRpcImmediately(writer);
            Main.playerVersion[PlayerControl.LocalPlayer.PlayerId] = new PlayerVersion(Main.PluginVersion, Main.VersionCheckTag, Main.ForkId);

        }



        public static void RpcVersionCheck()

        {

            AmongUsClient.Instance.StartCoroutine(CoRpcVersionCheck().WrapToIl2Cpp());

        }



        public static void RpcModUnload(byte playerId)

        {

            Main.playerVersion.Remove(playerId);

            Logger.Info($"Id{playerId}がMODをアンロードしました", "ModUnload");

        }



        public static void RpcSyncRoomTimer()

        {

            MessageWriter writer = AmongUsClient.Instance.StartRpcImmediately(PlayerControl.LocalPlayer.NetId, (byte)CustomRPC.SyncModSystem, SendOption.None, -1);

            writer.Write((int)ModSystem.SyncRoomTimer);

            writer.Write(GameStartManagerPatch.GetTimer());

            AmongUsClient.Instance.FinishRpcImmediately(writer);

        }



        public static void RpcShowMeetingKill(byte targetId)

        {

            MessageWriter writer = AmongUsClient.Instance.StartRpcImmediately(PlayerControl.LocalPlayer.NetId, (byte)CustomRPC.ShowMeetingKill, SendOption.None, -1);

            writer.Write(targetId);

            AmongUsClient.Instance.FinishRpcImmediately(writer);

        }



        public static void SendDeathReason(byte playerId, CustomDeathReason deathReason)

        {

            MessageWriter writer = AmongUsClient.Instance.StartRpcImmediately(PlayerControl.LocalPlayer.NetId, (byte)CustomRPC.SetDeathReason, SendOption.None, -1);

            writer.Write(playerId);

            writer.Write((int)deathReason);

            AmongUsClient.Instance.FinishRpcImmediately(writer);

        }



        public static void GetDeathReason(MessageReader reader)

        {

            byte playerId = reader.ReadByte();

            CustomDeathReason deathReason = (CustomDeathReason)reader.ReadInt32();

            PlayerState state = PlayerState.GetByPlayerId(playerId);

            state.DeathReason = deathReason;

            state.IsDead = true;

        }



        public static void SyncYomiage()

        {

            MessageWriter writer = AmongUsClient.Instance.StartRpcImmediately(PlayerControl.LocalPlayer.NetId, (byte)CustomRPC.SyncYomiage, SendOption.None, -1);

            writer.Write(Yomiage.YomiageS.Count);

            foreach (var data in Yomiage.YomiageS)

            {

                writer.Write(data.Key);

                writer.Write(data.Value);

            }

            AmongUsClient.Instance.FinishRpcImmediately(writer);

        }



        public static void EndGame(MessageReader reader)

        {

            try

            {

                CustomWinnerHolder.ReadFrom(reader);

            }

            catch (Exception ex)

            {

                Logger.Error($"正常にEndGameを行えませんでした。\n{ex}", "EndGame", false);

            }

        }



        public static void PlaySound(byte playerID, Sounds sound)

        {

            if (PlayerControl.LocalPlayer != null && (PlayerControl.LocalPlayer.PlayerId == playerID
                || playerID == byte.MaxValue && sound == Sounds.SabotageAlarm))

                switch (sound)

                {

                    case Sounds.KillSound:

                        _ = SoundManager.Instance.PlaySound(PlayerControl.LocalPlayer.KillSfx, false, 0.8f);

                        break;

                    case Sounds.TaskComplete:

                        _ = SoundManager.Instance.PlaySound(DestroyableSingleton<HudManager>.Instance.TaskCompleteSound, false, 0.8f);

                        break;

                    case Sounds.SabotageAlarm:
                        if (ShipStatus.Instance != null && ShipStatus.Instance.SabotageSound != null)
                            _ = SoundManager.Instance.PlaySound(ShipStatus.Instance.SabotageSound, false, 0.8f);
                        break;

                    case Sounds.GuardBreak:

                        // TODO: 本来は幽霊のキルガード時の「パリン」音に差し替えたい。

                        // 正確な音源フィールド名が判明次第、ここだけ差し替えればよい。

                        _ = SoundManager.Instance.PlaySound(PlayerControl.LocalPlayer.KillSfx, false, 0.8f);

                        break;

                    default:

                        break;

                }

        }



        public static void SetCustomRole(byte targetId, CustomRoles role, int log)

        {

            RoleBase roleClass = CustomRoleManager.GetByPlayerId(targetId);

            if (role.IsMainRole())

            {

                PlayerState.GetByPlayerId(targetId).SetMainRole(role);

                if (roleClass != null) roleClass.Dispose();

                CustomRoleManager.CreateInstance(role, PlayerCatch.GetPlayerById(targetId));



                if (log == 0) UtilsGameLog.LastLogRole[targetId] = "<b> " + Utils.ColorString(UtilsRoleText.GetRoleColor(role), GetString($"{role}")) + "</b>";

                else if (log == 1) UtilsGameLog.LastLogRole[targetId] = $"<size=40%>{UtilsGameLog.LastLogRole[targetId].RemoveSizeTags()}</size><b>=> " + Utils.ColorString(UtilsRoleText.GetRoleColor(role), GetString($"{role}")) + "</b>";

            }

            else if (!role.IsMainRole())

            {

                if (role == CustomRoles.Securer && !Securer.CanBeAssigned(PlayerCatch.GetPlayerById(targetId))) return;

                if (role == CustomRoles.Sealer && !Sealer.CanBeAssigned(PlayerCatch.GetPlayerById(targetId))) return;

                if (role.IsGhostRole()) PlayerState.GetByPlayerId(targetId).SetGhostRole(role);

                else PlayerState.GetByPlayerId(targetId).SetSubRole(role);

            }



            HudManager.Instance.SetHudActive(true);

            if (PlayerControl.LocalPlayer.PlayerId == targetId)

            {

                if (GameStates.AfterIntro && role.IsMainRole())

                {

                    Main.showkillbutton = false;

                    CustomButtonHud.BottonHud(true);

                    _ = new LateTask(() => Main.showkillbutton = true, 0.5f, "", true);

                }

                RemoveDisableDevicesPatch.UpdateDisableDevices();

            }

        }



        public static void SyncLoversPlayers(CustomRoles lover)

        {

            if (!AmongUsClient.Instance.AmHost) return;

            if (!PlayerCatch.AnyModClient()) return;

            MessageWriter writer = AmongUsClient.Instance.StartRpcImmediately(PlayerControl.LocalPlayer.NetId, (byte)CustomRPC.SetLoversPlayers, SendOption.Reliable, -1);

            writer.Write((int)lover);

            ColorLovers.Alldatas.TryGetValue(lover, out var data);

            {

                writer.Write(data.LoverPlayer.Count);

                foreach (var pc in data.LoverPlayer)

                    writer.Write(pc.PlayerId);

            }

            AmongUsClient.Instance.FinishRpcImmediately(writer);

        }



        public static void SyncMadonnaLoversPlayers()

        {

            if (!AmongUsClient.Instance.AmHost) return;

            MessageWriter writer = AmongUsClient.Instance.StartRpcImmediately(PlayerControl.LocalPlayer.NetId, (byte)CustomRPC.SetMadonnaLovers, SendOption.Reliable, -1);

            writer.Write(Lovers.MaMadonnaLoversPlayers.Count);

            foreach (PlayerControl lp in Lovers.MaMadonnaLoversPlayers)

                writer.Write(lp.PlayerId);

            AmongUsClient.Instance.FinishRpcImmediately(writer);

        }



        public static void SyncCupidLoversPlayers()

        {

            if (!AmongUsClient.Instance.AmHost) return;

            MessageWriter writer = AmongUsClient.Instance.StartRpcImmediately(PlayerControl.LocalPlayer.NetId, (byte)CustomRPC.SetCupidLovers, SendOption.Reliable, -1);

            writer.Write(Lovers.CuCupidLoversPlayers.Count);

            foreach (PlayerControl lp in Lovers.CuCupidLoversPlayers)

                writer.Write(lp.PlayerId);

            AmongUsClient.Instance.FinishRpcImmediately(writer);

        }



        public static void SendRpcLogger(uint targetNetId, byte callId, int targetClientId = -1)

        {

            if (!DebugModeManager.AmDebugger) return;

            string rpcName = GetRpcName(callId);

            string from = targetNetId.ToString();

            string target = targetClientId.ToString();

            try

            {

                target = targetClientId < 0 ? "All" : AmongUsClient.Instance.GetClient(targetClientId)?.PlayerName;

                from = PlayerCatch.AllPlayerControls.FirstOrDefault(c => c.NetId == targetNetId)?.Data?.PlayerName;

            }

            catch { }

            Logger.Info($"FromNetID:{targetNetId}({from}) TargetClientID:{targetClientId}({target}) CallID:{callId}({rpcName})", "SendRPC");

        }



        public static string GetRpcName(byte callId)

        {

            string rpcName;

            if ((rpcName = Enum.GetName(typeof(RpcCalls), callId)) != null) { }

            else if ((rpcName = Enum.GetName(typeof(CustomRPC), callId)) != null) { }

            else rpcName = callId.ToString();

            return rpcName;

        }

        public static void SetRealKiller(byte targetId, byte killerId, string KillRoom)

        {

            PlayerState state = PlayerState.GetByPlayerId(targetId);

            state.RealKiller.Item1 = DateTime.Now;

            state.RealKiller.Item2 = killerId;



            if (!AmongUsClient.Instance.AmHost) return;

            MessageWriter writer = AmongUsClient.Instance.StartRpcImmediately(PlayerControl.LocalPlayer.NetId, (byte)CustomRPC.SetRealKiller, SendOption.None, -1);

            writer.Write(targetId);

            writer.Write(killerId);

            writer.Write(KillRoom);

            AmongUsClient.Instance.FinishRpcImmediately(writer);

        }



        public static MessageWriter RpcPublicRoleSync(byte playerid, CustomRoles role)

        {

            MessageWriter writer = AmongUsClient.Instance.StartRpcImmediately(PlayerControl.LocalPlayer.NetId, (byte)CustomRPC.PublicRoleSync, SendOption.None, -1);

            writer.Write(playerid);

            writer.WritePacked((int)role);

            return writer;

        }



        public static void RpcSyncAllNetworkedPlayer(int TargetClientId = -1, SendOption sendOption = SendOption.None)

        {

            if (AntiBlackout.IsCached || AntiBlackout.IsSet) return;

            MessageWriter writer = MessageWriter.Get(sendOption);

            if (TargetClientId < 0)

            {

                writer.StartMessage(5);

                writer.Write(AmongUsClient.Instance.GameId);

            }

            else

            {

                if (TargetClientId == PlayerControl.LocalPlayer.GetClientId()) return;

                writer.StartMessage(6);

                writer.Write(AmongUsClient.Instance.GameId);

                writer.WritePacked(TargetClientId);

            }

            foreach (var player in GameData.Instance.AllPlayers)

            {

                if (writer.Length > 400)

                {

                    writer.EndMessage();

                    AmongUsClient.Instance.SendOrDisconnect(writer);

                    writer.Recycle();



                    writer = MessageWriter.Get(sendOption);

                    if (TargetClientId < 0)

                    {

                        writer.StartMessage(5);

                        writer.Write(AmongUsClient.Instance.GameId);

                    }

                    else

                    {

                        writer.StartMessage(6);

                        writer.Write(AmongUsClient.Instance.GameId);

                        writer.WritePacked(TargetClientId);

                    }

                }



                writer.StartMessage(1);

                {

                    writer.WritePacked(player.NetId);

                    player.Serialize(writer, false);

                }

                writer.EndMessage();

            }

            writer.EndMessage();

            AmongUsClient.Instance.SendOrDisconnect(writer);

            writer.Recycle();

        }



        public enum ModSystem

        {

            KillDummy,

            SyncDeviceTimer,

            SyncRoomTimer,

            SyncSkinShuffle,

            SyncMuderMystery,

            SyncNextSpawn,

            SyncOneLove,

            SyncVoteResult,

            ShowIntro,

            SyncSurrenderReveal,

            ShowKillFlash

        }



        public static void RpcModSetting(MessageReader reader)

        {

            if (AmongUsClient.Instance.AmHost) return;



            var type = (ModSystem)reader.ReadInt32();

            Logger.Info($"Rpc-SyncModSystem-{type}", "RPC");

            switch (type)

            {

                case ModSystem.KillDummy:

                    {

                        byte killerId = reader.ReadByte();

                        uint dummyNetId = reader.ReadUInt32();



                        var killer = PlayerCatch.GetPlayerById(killerId);

                        var dummyCno = CustomNetObject.AllObjects

                            .FirstOrDefault(o => o.PlayerControl?.NetId == dummyNetId);



                        if (dummyCno is IKillableDummy kd && killer != null)

                        {

                            kd.OnKilled(killer);

                            Logger.Info($"Dummy killed by {killer.Data.GetLogPlayerName()} via RPC", "KillDummy");

                        }

                    }

                    break;

                case ModSystem.SyncDeviceTimer:

                    DisableDevice.ReadMessage(reader);

                    break;

                case ModSystem.SyncRoomTimer:

                    {

                        float lag = AmongUsClient.Instance.Ping / 1000f;

                        float timer = reader.ReadSingle() - lag;

                        GameStartManagerPatch.SetTimer(timer);

                        Logger.Info($"Set: {timer}", "RPC SetTimer");

                        break;

                    }

                case ModSystem.SyncSkinShuffle:

                    {

                        var count = PlayerControl.AllPlayerControls.Count;

                        for (; count > 0; --count)

                        {

                            byte targetId = reader.ReadByte();

                            var data = PlayerCatch.GetPlayerInfoById(reader.ReadByte());

                            Main.AllPlayerNames[targetId] = reader.ReadString();

                            Main.PlayerColors[targetId] = Palette.PlayerColors[data.DefaultOutfit.ColorId];

                        }

                        break;

                    }

                case ModSystem.SyncMuderMystery:

                    {

                        var readdata = reader.ReadInt32();

                        MurderMystery.DeadArcherCount = readdata is -5 ? null : readdata;

                        break;

                    }

                case ModSystem.SyncNextSpawn:

                    {

                        var playerid = reader.ReadByte();

                        var NextSpornName = reader.ReadString();

                        if (!RandomSpawn.SpawnMap.NextSpornName.TryAdd(playerid, NextSpornName))

                        {

                            RandomSpawn.SpawnMap.NextSpornName[playerid] = NextSpornName;

                        }

                        break;

                    }

                case ModSystem.SyncOneLove:

                    {

                        var oneloveid = reader.ReadByte();

                        var targetid = reader.ReadByte();

                        var isdoublelove = reader.ReadBoolean();

                        Lovers.OneLovePlayer = (oneloveid, targetid, isdoublelove);

                        break;

                    }

                case ModSystem.SyncVoteResult:

                    {

                        var exileId = reader.ReadByte();

                        var Istie = reader.ReadBoolean();

                        var overrideex = reader.ReadByte();

                        var overridno = reader.ReadUInt16();

                        MeetingVoteManager.Voteresult = reader.ReadString();

                        var result = new MeetingVoteManager.VoteResult(exileId, Istie, overrideex, overridno);

                        AntiBlackout.voteresult = result;

                    }

                    break;

                case ModSystem.SyncSurrenderReveal:

                    {

                        var targetId = reader.ReadByte();

                        var killerId = reader.ReadByte();

                        Surrender.RevealedTo[targetId] = killerId;

                    }

                    break;

                case ModSystem.ShowIntro:

                    if (PlayerControl.LocalPlayer.PlayerId != 0)

                    {

                        if (GameStates.IsInGame) return;



                        Logger.Warn("イントロの強制表示", "OnStartGame");

                        PlayerControl.AllPlayerControls.ForEach((Action<PlayerControl>)(pc =>

                        {

                            if (pc == null || pc.Data == null) return;
                            PlayerNameColor.Set(pc);

                            pc.Data.Disconnected = false;

                        }));

                        PlayerControl.LocalPlayer.StopAllCoroutines();

                        HudManagerCoShowIntroPatch.Cancel = false;

                        DestroyableSingleton<HudManager>.Instance.StartCoroutine(DestroyableSingleton<HudManager>.Instance.CoShowIntro());

                        DestroyableSingleton<HudManager>.Instance.HideGameLoader();

                    }

                    break;

                case ModSystem.ShowKillFlash:

                    {

                        var playerid = reader.ReadByte();

                        if (playerid == PlayerControl.LocalPlayer.PlayerId)

                        {

                            Utils.FlashColor(new(1f, 0f, 0f, 0.5f));

                            if (Constants.ShouldPlaySfx()) PlaySound(playerid, Sounds.KillSound);

                        }

                    }

                    break;

            }

        }

    }



    [HarmonyPatch(typeof(InnerNet.InnerNetClient), nameof(InnerNet.InnerNetClient.StartRpcImmediately))]

    internal class StartRpcImmediatelyPatch

    {

        public static void Prefix(InnerNet.InnerNetClient __instance, [HarmonyArgument(0)] uint targetNetId, [HarmonyArgument(1)] byte callId, [HarmonyArgument(3)] int targetClientId = -1)

        {

            RPC.SendRpcLogger(targetNetId, callId, targetClientId);

        }



        public static void Postfix([HarmonyArgument(1)] byte callId, MessageWriter __result)

        {

            if (!Enum.IsDefined(typeof(CustomRPC), (int)callId)) return;

            // 受け取る側 (RPCHandlerPatch.Postfix) が MOD の識別名を読まない RPC には付けない。
            // RequestCommandProcessing に付けていたため、ホストが識別名をコマンドの本文として読み、
            // MOD を入れた参加者のコマンドが全部捨てられていた (2026-12-20 診断ログで確認)
            if ((CustomRPC)callId is CustomRPC.VersionCheck or CustomRPC.RequestRetryVersionCheck or CustomRPC.ClientSendHideMessage or CustomRPC.RequestCommandProcessing) return;

            __result.Write(Main.ForkId);

        }

    }

}

