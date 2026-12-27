using System.Collections.Generic;
using System.Linq;
using AmongUs.GameOptions;
using Hazel;
using UnityEngine;

using TownOfHost.Attributes;
using TownOfHost.Modules;
using TownOfHost.Roles.AddOns.Common;
using TownOfHost.Roles.Core;
using TownOfHost.Roles.Core.Interfaces;
using TownOfHost.Roles.Crewmate;

namespace TownOfHost.Roles.Neutral;

// チェインシフター(TheOtherRoles の役が元): ほかの人と役を交換する第三陣営
// ・キルボタンか、会議の初めの投票で相手を選ぶ。相手は死なず、相手がチェインシフターになる
// ・試合が終わった時にチェインシフターだった人は負ける。属性(ラバーズなど)は交換しない
public sealed class ChainShifter : RoleBase, IKiller
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(ChainShifter),
            player => new ChainShifter(player),
            CustomRoles.ChainShifter,
            () => RoleTypes.Impostor,
            CustomRoleTypes.Neutral,
            1004000,
            SetupOptionItem,
            "chsf",
            "#868686",
            (0, -29),
            true,
            introSound: () => GetIntroSound(RoleTypes.Shapeshifter),
            countType: CountTypes.Crew,
            from: From.TheOtherRoles,
            isNewRole: true
        );

    public ChainShifter(PlayerControl player) : base(RoleInfo, player, () => HasTask.False)
        => context = new RoleAbilityContext(this);

    // ニュートラルの役ごとに並ぶほかの設定で使う番号。連番に混ぜると、後ろの設定の保存値がずれる
    internal const int SheriffOptionId = 1004090;
    internal const int SwitchSheriffOptionId = 1004091;

    // ===== 設定 =====
    static OptionItem OptionMethod, OptionKillCooldown, OptionKillTiming, OptionNearTime, OptionRange, OptionVoteTime, OptionVoteTiming;
    enum OptionName
    {
        ChainShifterMethod, ChainShifterKillTiming, ChainShifterNearTime, ChainShifterRange, ChainShifterVoteTime, ChainShifterVoteTiming,
    }
    static readonly string[] Methods = { "ChainShifterMethodKill", "ChainShifterMethodVote", "ChainShifterMethodBoth" };
    static readonly string[] KillTimings = { "ChainShifterNow", "ChainShifterMeetingStart", "ChainShifterMeetingEnd" };
    static readonly string[] VoteTimings = { "ChainShifterNow", "ChainShifterMeetingEnd" };
    static bool UsesKill => ChainShifterRules.UsesKill(OptionMethod.GetValue());
    static bool UsesVote => ChainShifterRules.UsesVote(OptionMethod.GetValue());
    static float NearTime => OptionNearTime.GetFloat();

    static void SetupOptionItem()
    {
        OptionMethod = StringOptionItem.Create(RoleInfo, 10, OptionName.ChainShifterMethod, Methods, 0, false);
        OptionKillCooldown = FloatOptionItem.Create(RoleInfo, 11, GeneralOption.KillCooldown, new(0f, 180f, 0.5f), 20f, false).SetValueFormat(OptionFormat.Seconds).SetEnabled(() => UsesKill);
        OptionKillTiming = StringOptionItem.Create(RoleInfo, 12, OptionName.ChainShifterKillTiming, KillTimings, 0, false).SetEnabled(() => UsesKill);
        OptionNearTime = FloatOptionItem.Create(RoleInfo, 13, OptionName.ChainShifterNearTime, new(0f, 180f, 0.5f), 3f, false).SetValueFormat(OptionFormat.Seconds).SetEnabled(() => UsesKill);
        OptionRange = FloatOptionItem.Create(RoleInfo, 14, OptionName.ChainShifterRange, new(0.25f, 10f, 0.25f), 1.25f, false).SetValueFormat(OptionFormat.Multiplier).SetEnabled(() => UsesKill);
        OptionVoteTime = IntegerOptionItem.Create(RoleInfo, 15, OptionName.ChainShifterVoteTime, new(1, 300, 1), 20, false).SetValueFormat(OptionFormat.Seconds).SetEnabled(() => UsesVote);
        OptionVoteTiming = StringOptionItem.Create(RoleInfo, 16, OptionName.ChainShifterVoteTiming, VoteTimings, 0, false).SetEnabled(() => UsesVote);
    }

    // ===== 状態 =====
    const byte None = byte.MaxValue;
    const float NoticeSeconds = 10f;
    enum Notice : byte { None, Became, Refused, Cancelled }

    readonly RoleAbilityContext context;
    readonly ChainShifterProximity proximity = new();
    byte partner = None;
    ChainShiftWhen partnerWhen;
    Notice notice;
    float noticeTimer, notifyTimer, afterMeetingTimer;
    bool dirty, meetingPassed, votePicked;

    // 会議中に役が替わった人。会議中はバニラの役を配れないので、次のターンの初めに配り直す
    static readonly Dictionary<byte, float> waitingBaseRole = new();
    [GameModuleInitializer]
    public static void Init() => waitingBaseRole.Clear();
    public override void Add() => CustomRoleManager.OnFixedUpdateOthers.Add(RestoreBaseRole);

    // キルボタンは役を交換するボタン。キル役としては扱わない(相手のカウンターなどを動かさない)
    public bool IsKiller => false;
    public bool CanUseKillButton() => Player.IsAlive() && UsesKill;
    public bool CanUseSabotageButton() => false;
    public bool CanUseImpostorVentButton() => false;
    public override bool OnInvokeSabotage(SystemTypes systemType) => false;
    public float CalculateKillCooldown() => OptionKillCooldown.GetFloat();
    public override void ApplyGameOptions(IGameOptions opt)
    {
        opt.SetVision(false);
        AURoleOptions.KillDistance = ChainShifterRules.KillDistanceIndex(OptionRange.GetFloat(), NormalGameOptionsV12.KillDistances.ToArray());
    }

    // ===== 相手を選ぶ =====
    static bool CanSwapWith(PlayerControl target)
        => !target.Is(CustomRoles.GM) && !target.Is(CustomRoles.ChainShifter)
        // 2人1組の役は、組んだ相手を人で覚えているので、片方だけ移すと壊れる
        && !target.GetCustomRole().IsCombinationRole();

    public void OnCheckMurderAsKiller(MurderInfo info)
    {
        info.DoKill = false;
        var target = info.AttemptTarget;
        if (!context.CanAct || !UsesKill || target == null || !target.IsAlive() || Is(target)) return;

        // 0秒の時は範囲だけを見る。通信の遅れの分だけ少し広く取る
        if (NearTime > 0f ? !proximity.IsReady(target.PlayerId) : Distance(target) > OptionRange.GetFloat() + 0.5f) return;
        if (!CanSwapWith(target))
        {
            Show(Notice.Refused);
            return;
        }
        // 役の交換はキルの判定が終わってから(OnFixedUpdate)。判定の途中で自分の役を消さない
        Reserve(target.PlayerId, ChainShifterRules.KillWhen(OptionKillTiming.GetValue()));
        if (partnerWhen != ChainShiftWhen.Now) Player.SetKillCooldown(target: target);
        NotifyState();
    }

    float Distance(PlayerControl target) => Vector2.Distance(Player.GetTruePosition(), target.GetTruePosition());

    public override bool CheckVoteAsVoter(byte votedForId, PlayerControl voter)
    {
        if (!Is(voter) || !Player.IsAlive() || !UsesVote || !SelfVoteManager.Canuseability() || MeetingHud.Instance == null) return true;
        // 話し合いの時間は投票できないので、投票できるようになってから数える
        var elapsed = MeetingHud.Instance.discussionTimer - Main.NormalOptions.DiscussionTime;
        if (!ChainShifterRules.PicksByVote(elapsed, OptionVoteTime.GetInt(), votePicked, Player.PlayerId, votedForId)) return true;
        var target = PlayerCatch.GetPlayerById(votedForId);
        if (target == null || !target.IsAlive()) return true;

        votePicked = true;
        var me = Player.PlayerId;
        if (!CanSwapWith(target))
        {
            Utils.SendMessage(GetString("ChainShifterRefused"), me);
            return false;
        }
        var when = ChainShifterRules.VoteWhen(OptionVoteTiming.GetValue());
        if (when == ChainShiftWhen.Now)
        {
            Swap(target);
            return false;
        }
        Reserve(target.PlayerId, when);
        meetingPassed = true;
        Utils.SendMessage(string.Format(GetString("ChainShifterReservedEnd"), UtilsName.GetPlayerColor(target, true)) + "\n" + GetString("ChainShifterVoteAgain"), me);
        SendRPC();
        return false;
    }

    void Reserve(byte id, ChainShiftWhen when)
    {
        partner = id;
        partnerWhen = when;
        meetingPassed = false;
        afterMeetingTimer = 0f;
        notice = Notice.None;
        Logger.Info($"{Player.Data?.GetLogPlayerName()} が {PlayerCatch.GetPlayerById(id)?.Data?.GetLogPlayerName()} を選んだ ({when})", nameof(ChainShifter));
    }

    // ===== 会議とターン =====
    /// <summary>会議が呼ばれ、全員の役の会議前の処理が終わった時(ホストだけ)</summary>
    internal static void OnMeetingCalled()
    {
        foreach (var shifter in CustomRoleManager.AllActiveRoles.Values.OfType<ChainShifter>().ToArray())
        {
            shifter.proximity.Clear();
            // すぐ交換するはずだった分も、会議が先に来たらここで交換する
            if (shifter.partner != None && shifter.partnerWhen != ChainShiftWhen.MeetingEnd) shifter.SwapWithPartner();
        }
    }

    public override void OnStartMeeting()
    {
        votePicked = false;
        meetingPassed = true;
        notice = Notice.None;
        if (!AmongUsClient.Instance.AmHost) return;
        SendRPC();
        if (Player.IsAlive() && UsesVote && SelfVoteManager.Canuseability())
            Utils.SendMessage(string.Format(GetString("ChainShifterVoteGuide"), OptionVoteTime.GetInt()), Player.PlayerId);
    }

    public override void OnFixedUpdate(PlayerControl player)
    {
        if (!AmongUsClient.Instance.AmHost || !Player.IsAlive()) return;

        notifyTimer += Time.fixedDeltaTime;
        if (notice != Notice.None && (noticeTimer -= Time.fixedDeltaTime) <= 0f)
        {
            notice = Notice.None;
            dirty = true;
        }
        if (partner != None && TrySwapInTurn()) return;
        if (context.CanAct && UsesKill && NearTime > 0f) UpdateProximity();
        // 名前の書き直しは重いので、まとめて送る
        if (dirty && notifyTimer >= 0.5f) NotifyState();
    }

    /// <returns>true: 役が替わったので、この役の処理は終わり</returns>
    bool TrySwapInTurn()
    {
        var ended = partnerWhen == ChainShiftWhen.MeetingEnd && meetingPassed;
        if (partnerWhen != ChainShiftWhen.Now && !ended) return false;
        if (!GameStates.task || !context.CanAct) return false;
        if (ended)
        {
            // 会議の後の役の配り直しが、2人とも終わってから替える
            if (!MyState.HasSpawned || (PlayerCatch.GetPlayerById(partner) is { } waiting && waiting.IsAlive() && !PlayerState.GetByPlayerId(partner).HasSpawned)) return false;
            if ((afterMeetingTimer += Time.fixedDeltaTime) < 1f) return false;
        }
        return SwapWithPartner();
    }

    void UpdateProximity()
    {
        var alive = new HashSet<byte>();
        foreach (var target in PlayerCatch.AllAlivePlayerControls)
        {
            if (Is(target)) continue;
            alive.Add(target.PlayerId);
            dirty |= proximity.Update(target.PlayerId, Distance(target) <= OptionRange.GetFloat(), Time.fixedDeltaTime, NearTime);
        }
        dirty |= proximity.Keep(alive);
    }

    // ===== 交換 =====
    bool SwapWithPartner()
    {
        var target = PlayerCatch.GetPlayerById(partner);
        partner = None;
        if (context.IsCurrent && Player.IsAlive() && target != null && target.Data != null && !target.Data.Disconnected && target.IsAlive() && CanSwapWith(target))
            return Swap(target);
        if (!context.IsCurrent) return false;
        // 会議中は名前の下の文が出ないので、チャットで知らせる
        if (GameStates.CalledMeeting) Utils.SendMessage(GetString("ChainShifterCancelled"), Player.PlayerId);
        else Show(Notice.Cancelled);
        return false;
    }

    /// <returns>false: 交換できなかった(ワルキューレに跳ね返された)</returns>
    bool Swap(PlayerControl target)
    {
        var me = Player;
        var role = target.GetCustomRole();
        if (Walkure.TryRejectRoleChange(me, target, Walkure.RoleChangeSource.Jackal)) return false;

        var inMeeting = GameStates.CalledMeeting || GameStates.IsMeeting;
        Logger.Info($"{me.Data?.GetLogPlayerName()} が {target.Data?.GetLogPlayerName()} と役を交換 ({role}) 会議中:{inMeeting}", nameof(ChainShifter));
        UtilsGameLog.AddGameLog("ChainShifter", string.Format(GetString("ChainShifterLog"), UtilsName.GetPlayerColor(me), UtilsName.GetPlayerColor(target), UtilsRoleText.GetRoleColorAndtext(role)));
        foreach (var id in new[] { me.PlayerId, target.PlayerId })
            if (!Utils.RoleSendList.Contains(id)) Utils.RoleSendList.Add(id);

        // 相手の画面で周りがクルーに見えるよう、相手を後にする。ここから先、この役の Player は空になる
        SuspiciousTeller.CleanupBeforeRoleChange(target, role, CustomRoles.ChainShifter);
        me.RpcSetCustomRole(role, true, null);
        target.RpcSetCustomRole(CustomRoles.ChainShifter, true, null);
        PlayerState.GetByPlayerId(me.PlayerId)?.InitTask(me);
        GameData.Instance?.RecomputeTaskCounts();
        UtilsOption.MarkEveryoneDirtySettings();

        if (inMeeting)
        {
            waitingBaseRole[me.PlayerId] = 0f;
            waitingBaseRole[target.PlayerId] = 0f;
            Utils.SendMessage(string.Format(GetString("ChainShifterTook"), UtilsRoleText.GetRoleColorAndtext(role)), me.PlayerId);
            Utils.SendMessage(GetString("ChainShifterBecame"), target.PlayerId);
        }
        else FixViews(me);
        (target.GetRoleClass() as ChainShifter)?.Begin(inMeeting);
        UtilsNotifyRoles.NotifyRoles(ForceLoop: true);
        return true;
    }

    void Begin(bool inMeeting)
    {
        // 同じ会議の中で、すぐ交換し返せないようにする
        votePicked = inMeeting;
        if (!inMeeting) Show(Notice.Became);
    }

    // 役の終わりはMODの入った全員の画面で動く。タスクのない役からある役へ替わった時に、タスク数を数え直す
    public override void OnDestroy()
    {
        var me = Player;
        _ = new LateTask(() =>
        {
            if (me != null && GameStates.InGame && !GameStates.IsEnded) PlayerState.GetByPlayerId(me.PlayerId)?.InitTask(me);
        }, 0.5f, "ChainShifter.InitTask", true);
    }

    static void RestoreBaseRole(PlayerControl player)
    {
        if (!AmongUsClient.Instance.AmHost || waitingBaseRole.Count == 0 || !waitingBaseRole.TryGetValue(player.PlayerId, out var time)) return;
        if (!GameStates.task || PlayerState.GetByPlayerId(player.PlayerId)?.HasSpawned != true) return;
        if (time < 1f)
        {
            waitingBaseRole[player.PlayerId] = time + Time.fixedDeltaTime;
            return;
        }
        waitingBaseRole.Remove(player.PlayerId);
        if (!player.IsAlive()) return;
        player.RpcSetCustomRole(player.GetCustomRole(), true, null, restoreBaseRole: true);
        FixViews(player);
    }

    /// <summary>バニラの画面では、インポスター同士はキルの相手に選べない。キルできるはずの人と、味方のはずの人の見え方を合わせる</summary>
    static void FixViews(PlayerControl player)
    {
        var info = player.GetCustomRole().GetRoleInfo();
        if (info == null || info.IsDesyncImpostor || !IsImpostorBase(info)) return;
        foreach (var other in PlayerCatch.AllAlivePlayerControls)
        {
            if (other.PlayerId == player.PlayerId || other.GetCustomRole().GetRoleInfo() is not { } otherInfo) continue;
            // シェリフなど、自分の画面だけインポスターの人からは、クルーに見せる
            if (otherInfo.IsDesyncImpostor) Send(player, RoleTypes.Crewmate, other);
            // 味方のインポスターは、インポスターに見せる
            else if (IsImpostorBase(otherInfo) && !info.IsCantSeeTeammates && !player.Is(CustomRoles.OneWolf) && !other.Is(CustomRoles.OneWolf))
                Send(other, otherInfo.BaseRoleType.Invoke(), player);
        }
        static bool IsImpostorBase(SimpleRoleInfo info) => RoleManager.IsImpostorRole(info.BaseRoleType.Invoke());
        static void Send(PlayerControl target, RoleTypes role, PlayerControl seer)
        {
            if (seer.PlayerId == PlayerControl.LocalPlayer.PlayerId) return;
            var clientId = seer.GetClientId();
            if (clientId != -1) target.RpcSetRoleDesync(role, clientId);
        }
    }

    // ===== 勝敗 =====
    public override void CheckWinner(GameOverReason reason) => CustomWinnerHolder.CantWinPlayerIds.Add(Player.PlayerId);

    // ===== 表示 =====
    void Show(Notice value)
    {
        notice = value;
        noticeTimer = NoticeSeconds;
        NotifyState();
    }

    void NotifyState()
    {
        dirty = false;
        notifyTimer = 0f;
        SendRPC();
        UtilsNotifyRoles.NotifyRoles(SpecifySeer: Player);
    }

    void SendRPC()
    {
        if (!context.IsCurrent) return;
        using var sender = CreateSender();
        sender.Writer.Write(partner);
        sender.Writer.Write((byte)partnerWhen);
        sender.Writer.Write((byte)notice);
        sender.Writer.Write((byte)proximity.Ready.Count);
        foreach (var id in proximity.Ready) sender.Writer.Write(id);
    }

    public override void ReceiveRPC(MessageReader reader)
    {
        partner = reader.ReadByte();
        partnerWhen = (ChainShiftWhen)reader.ReadByte();
        notice = (Notice)reader.ReadByte();
        var ids = new byte[reader.ReadByte()];
        for (var i = 0; i < ids.Length; i++) ids[i] = reader.ReadByte();
        proximity.Set(ids);
    }

    // 近くにいた時間が足りて、交換できる人の印
    public override string GetMark(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false)
    {
        seen ??= seer;
        return isForMeeting || !Is(seer) || !proximity.IsReady(seen.PlayerId) ? "" : Utils.ColorString(RoleInfo.RoleColor, "◆");
    }

    public override string GetLowerText(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false, bool isForHud = false)
    {
        seen ??= seer;
        if (isForMeeting || !Is(seer) || !Is(seen) || !Player.IsAlive()) return "";
        var text = notice switch
        {
            Notice.Became => GetString("ChainShifterBecame"),
            Notice.Refused => GetString("ChainShifterRefused"),
            Notice.Cancelled => GetString("ChainShifterCancelled"),
            _ when partner != None && partnerWhen != ChainShiftWhen.Now && PlayerCatch.GetPlayerById(partner) is { } target
                => string.Format(GetString(partnerWhen == ChainShiftWhen.MeetingStart ? "ChainShifterReservedStart" : "ChainShifterReservedEnd"), UtilsName.GetPlayerColor(target, true)),
            _ when UsesKill => GetString(NearTime > 0f ? "ChainShifterHintNear" : "ChainShifterHint"),
            _ => GetString("ChainShifterHintVote"),
        };
        text = Utils.ColorString(RoleInfo.RoleColor, text);
        return isForHud ? text : $"<size=60%>{text}</size>";
    }

    public bool OverrideKillButtonText(out string text)
    {
        text = GetString("ChainShifterButton");
        return true;
    }
}
