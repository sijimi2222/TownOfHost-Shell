using System.Collections.Generic;
using System.Linq;
using AmongUs.GameOptions;
using Hazel;
using UnityEngine;
using TownOfHost.Modules;
using TownOfHost.Roles.AddOns.Common;
using TownOfHost.Roles.Core;
using TownOfHost.Roles.Core.Interfaces;

namespace TownOfHost.Roles.Neutral;

// ルシファー(Shellオリジナル): シールドで人を護る第三陣営。クルーが勝つと追加勝利
// ・キルボタンで相手に、ファントムボタンで自分にシールドを貼る。時間切れか、枚数分のキルを防ぐと消える
// ・吊られるか、決めた数以上の票が入ると、追放されずにサタン(Satan.cs)へ堕ちる
public sealed class Lucifer : RoleBase, IKiller, IUsePhantomButton, IAdditionalWinner
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(Lucifer),
            player => new Lucifer(player),
            CustomRoles.Lucifer,
            () => RoleTypes.Phantom,
            CustomRoleTypes.Neutral,
            1003800,
            SetupOptionItem,
            "luc",
            "#8fd3ff",
            (0, -28),
            true,
            introSound: () => GetIntroSound(RoleTypes.GuardianAngel),
            countType: CountTypes.Crew,
            from: From.TownOfHost_Shell,
            isNewRole: true
        );

    public Lucifer(PlayerControl player) : base(RoleInfo, player, () => HasTask.False)
    {
        context = new RoleAbilityContext(this);
        shields = new LuciferShields(player.PlayerId);
    }

    // ニュートラルの役ごとに並ぶほかの設定で使う番号。連番に混ぜると、後ろの設定の保存値がずれる
    internal const int SheriffOptionId = 1003890;
    internal const int SwitchSheriffOptionId = 1003891;
    internal const int FactionOptionId = 1003892;

    // ===== 設定 =====
    static OptionItem OptionKillCooldown, OptionGuardTime, OptionGuardSheets, OptionPhantomCooldown, OptionSelfGuardTime, OptionSelfGuardSheets,
        OptionMaxPlayers, OptionSyncCooldown, OptionFallVotes;
    enum OptionName
    {
        LuciferGuardTime, LuciferGuardSheets, LuciferPhantomCooldown, LuciferSelfGuardTime, LuciferSelfGuardSheets,
        LuciferMaxPlayers, LuciferSyncCooldown, LuciferFallVotes,
    }

    static void SetupOptionItem()
    {
        OptionKillCooldown = Seconds(10, GeneralOption.KillCooldown, 30f);
        OptionGuardTime = Seconds(11, OptionName.LuciferGuardTime, 15f);
        OptionGuardSheets = IntegerOptionItem.Create(RoleInfo, 12, OptionName.LuciferGuardSheets, new(1, 99, 1), 2, false).SetValueFormat(OptionFormat.Pieces);
        OptionPhantomCooldown = Seconds(13, OptionName.LuciferPhantomCooldown, 25f);
        OptionSelfGuardTime = Seconds(14, OptionName.LuciferSelfGuardTime, 10f);
        OptionSelfGuardSheets = IntegerOptionItem.Create(RoleInfo, 15, OptionName.LuciferSelfGuardSheets, new(1, 99, 1), 1, false).SetValueFormat(OptionFormat.Pieces);
        OptionMaxPlayers = IntegerOptionItem.Create(RoleInfo, 16, OptionName.LuciferMaxPlayers, new(1, 15, 1), 3, false).SetValueFormat(OptionFormat.Players);
        OptionSyncCooldown = BooleanOptionItem.Create(RoleInfo, 17, OptionName.LuciferSyncCooldown, true, false);
        OptionFallVotes = IntegerOptionItem.Create(RoleInfo, 18, OptionName.LuciferFallVotes, new(1, 15, 1), 3, false).SetValueFormat(OptionFormat.Votes);
        // 堕ちた後のサタンの設定も、ここにまとめて置く(+30〜)
        Satan.SetupOptions(RoleInfo);
    }
    static OptionItem Seconds(int id, System.Enum name, float value)
        => FloatOptionItem.Create(RoleInfo, id, name, new(0f, 180f, 0.5f), value, false).SetValueFormat(OptionFormat.Seconds);

    // ===== 状態 =====
    readonly RoleAbilityContext context;
    readonly LuciferShields shields;
    float fallTimer;
    /// <summary>票で堕ちることが決まった。役が替わるのは次のターンの初め</summary>
    internal bool Falling { get; private set; }

    // キルボタンは護るボタン。キル役としては扱わない(相手のカウンターなどを動かさない)
    public bool IsKiller => false;
    public bool CanUseKillButton() => Player.IsAlive() && !Falling;
    public bool CanUseSabotageButton() => false;
    public bool CanUseImpostorVentButton() => false;
    public override bool OnInvokeSabotage(SystemTypes systemType) => false;
    public float CalculateKillCooldown() => OptionKillCooldown.GetFloat();
    public override void ApplyGameOptions(IGameOptions opt)
    {
        opt.SetVision(false);
        AURoleOptions.PhantomCooldown = OptionPhantomCooldown.GetFloat();
    }

    // ===== 護る =====
    public void OnCheckMurderAsKiller(MurderInfo info)
    {
        info.DoKill = false;
        var target = info.AttemptTarget;
        if (!context.CanAct || Falling || target == null || !target.IsAlive() || Is(target)) return;
        if (!shields.Give(target.PlayerId, Time.time, OptionGuardTime.GetFloat(), OptionGuardSheets.GetInt(), OptionMaxPlayers.GetInt())) return;
        Logger.Info($"{Player.Data?.GetLogPlayerName()} が {target.Data?.GetLogPlayerName()} にシールドを貼った", nameof(Lucifer));
        Player.SetKillCooldown(target: target);
        if (OptionSyncCooldown.GetBool())
            _ = new LateTask(() => { if (context.CanAct) Player.RpcResetAbilityCooldown(); }, 0.1f, "Lucifer.SyncPhantom", true);
        NotifyState();
    }
    bool IUsePhantomButton.IsresetAfterKill => false;
    public void OnClick(ref bool AdjustKillCooldown, ref bool? ResetCooldown)
    {
        AdjustKillCooldown = true;
        ResetCooldown = false;
        if (!context.CanAct || Falling) return;
        shields.Give(Player.PlayerId, Time.time, OptionSelfGuardTime.GetFloat(), OptionSelfGuardSheets.GetInt(), OptionMaxPlayers.GetInt());
        Logger.Info($"{Player.Data?.GetLogPlayerName()} が自分にシールドを貼った", nameof(Lucifer));
        ResetCooldown = true;
        if (OptionSyncCooldown.GetBool())
        {
            // キルクールは自分で最初からにするので、残り時間を保つ共通の処理は止める(両方動くと長さが倍になる)
            AdjustKillCooldown = false;
            Player.SetKillCooldown();
        }
        NotifyState();
    }

    /// <summary>この人にシールドを貼っているルシファー</summary>
    internal static Lucifer FindShield(byte targetId)
        => CustomRoleManager.AllActiveRoles.Values.OfType<Lucifer>().FirstOrDefault(lucifer => lucifer.shields.Has(targetId, Time.time) && lucifer.Player.IsAlive());
    /// <summary>シールドを1枚使ってキルを防ぐ</summary>
    internal static void UseShield(PlayerControl killer, PlayerControl target)
    {
        var lucifer = FindShield(target.PlayerId);
        if (lucifer == null) return;
        lucifer.shields.Use(target.PlayerId, Time.time);
        UtilsGameLog.AddGameLog("Guard", UtilsName.GetPlayerColor(target) + ":  "
            + string.Format(GetString("GuardMaster.Guard"), UtilsName.GetPlayerColor(killer, true)) + $"({UtilsName.GetPlayerColor(lucifer.Player)})");
        Logger.Info($"{target.Data?.GetLogPlayerName()} をシールドで護った 残り{lucifer.shields.Left(target.PlayerId)}枚", nameof(Lucifer));
        lucifer.NotifyState();
    }

    public override void OnFixedUpdate(PlayerControl player)
    {
        if (!AmongUsClient.Instance.AmHost || !Player.IsAlive()) return;
        if (Falling)
        {
            // 会議の後の役の配り直しが終わってから替える
            if (!GameStates.task || !MyState.HasSpawned || !context.CanAct) return;
            fallTimer += Time.fixedDeltaTime;
            if (fallTimer >= 1f) Fall();
            return;
        }
        if (shields.RemoveExpired(Time.time)) NotifyState();
    }
    public override void OnReportDeadBody(PlayerControl reporter, NetworkedPlayerInfo target) => ClearShields();
    public override void OnMurderPlayerAsTarget(MurderInfo info) => ClearShields();
    void ClearShields()
    {
        if (AmongUsClient.Instance.AmHost && shields.Clear()) SendRPC();
    }

    // ===== 堕ちる =====
    /// <summary>投票の結果が決まった時。堕ちるルシファーは追放しない</summary>
    internal static void OnVoteResult(IReadOnlyDictionary<byte, int> votes, ref NetworkedPlayerInfo exiled)
    {
        if (!AmongUsClient.Instance.AmHost) return;
        foreach (var lucifer in CustomRoleManager.AllActiveRoles.Values.OfType<Lucifer>().ToArray())
        {
            var id = lucifer.Player.PlayerId;
            votes.TryGetValue(id, out var count);
            var isExiled = exiled != null && exiled.PlayerId == id;
            if (!lucifer.TryStartFall(isExiled, count)) continue;
            if (isExiled) exiled = null;
        }
    }
    /// <summary>同数の全員を追放する設定の時。true: 堕ちるので追放しない</summary>
    internal static bool AvoidsTieExile(byte id) => CustomRoleManager.GetByPlayerId(id) is Lucifer lucifer && lucifer.TryStartFall(true, 0);

    bool TryStartFall(bool exiled, int votes)
    {
        if (Falling) return exiled;
        if (!Player.IsAlive() || !Amnesia.CheckAbility(Player) || !LuciferRules.Falls(exiled, votes, OptionFallVotes.GetInt())) return false;
        Falling = true;
        shields.Clear();
        // 役が替わる前に、クルーとして数えて試合が終わらないようにする
        MyState.SetCountType(CountTypes.Satan);
        Logger.Info($"{Player.Data?.GetLogPlayerName()} が堕ちる 追放:{exiled} 票:{votes}", nameof(Lucifer));
        SendRPC();
        // 会議ボタンのクールは、会議が終わる時の設定で決まるので先に送っておく
        UtilsOption.MarkEveryoneDirtySettings();
        return true;
    }
    void Fall()
    {
        var me = Player;
        if (!Utils.RoleSendList.Contains(me.PlayerId)) Utils.RoleSendList.Add(me.PlayerId);
        me.RpcSetCustomRole(CustomRoles.Satan, true, null);
        (me.GetRoleClass() as Satan)?.Begin();
    }

    public bool CheckWin(ref CustomRoles winnerRole) => !Falling && CustomWinnerHolder.WinnerTeam is CustomWinner.Crewmate;

    // ===== 表示 =====
    void NotifyState()
    {
        SendRPC();
        UtilsNotifyRoles.NotifyRoles(SpecifySeer: Player);
    }
    void SendRPC()
    {
        if (!context.IsCurrent) return;
        using var sender = CreateSender();
        sender.Writer.Write(Falling);
        sender.Writer.Write((byte)shields.All.Count);
        foreach (var (id, shield) in shields.All)
        {
            sender.Writer.Write(id);
            sender.Writer.Write((byte)shield.Left);
        }
    }
    public override void ReceiveRPC(MessageReader reader)
    {
        Falling = reader.ReadBoolean();
        shields.Clear();
        // 時間切れはホストが知らせる
        for (var i = reader.ReadByte(); i > 0; i--) shields.Set(reader.ReadByte(), float.MaxValue, reader.ReadByte());
    }

    public override string GetMark(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false)
    {
        seen ??= seer;
        if (isForMeeting || !Is(seer) || !shields.Has(seen.PlayerId, Time.time)) return "";
        return Utils.ColorString(RoleInfo.RoleColor, $"◆{shields.Left(seen.PlayerId)}");
    }
    public override string GetProgressText(bool comms = false, bool gamelog = false)
        => gamelog ? "" : Utils.ColorString(RoleInfo.RoleColor, $"({shields.Guarded(Time.time)}/{OptionMaxPlayers.GetInt()})");
    public bool OverrideKillButtonText(out string text)
    {
        text = GetString("LuciferGuardButton");
        return true;
    }
    public override string GetAbilityButtonText() => GetString("LuciferSelfGuardButton");
}
