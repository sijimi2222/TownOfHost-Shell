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

// サタン(Shellオリジナル): ルシファーが堕ちた姿。最初から配られることはない
// ・ほかのキル役がいなくなり、人数で上回れば単独勝利(スノーボーラーなどと同じ)
// ・決めたターン数を過ぎると、会議の後に自滅する
// 設定はルシファーの設定の下に置く
public sealed class Satan : RoleBase, ILNKiller
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(Satan),
            player => new Satan(player),
            CustomRoles.Satan,
            () => RoleTypes.Impostor,
            CustomRoleTypes.Neutral,
            1003900,
            () => PavlovDog.HideRoleOptions(CustomRoles.Satan),
            "stn",
            "#a855f7",
            (0, -28),
            true,
            introSound: () => GetIntroSound(RoleTypes.Impostor),
            countType: CountTypes.Satan,
            assignInfo: new RoleAssignInfo(CustomRoles.Satan, CustomRoleTypes.Neutral) { IsInitiallyAssignableCallBack = () => false },
            from: From.TownOfHost_Shell,
            isNewRole: true
        );

    public Satan(PlayerControl player) : base(RoleInfo, player, () => HasTask.False)
    {
        context = new RoleAbilityContext(this);
        turnsLeft = OptionTurns.GetInt();
        CustomRoleManager.LowerOthers.Add(GetLowerTextOthers);
    }
    public override void OnDestroy() => CustomRoleManager.LowerOthers.Remove(GetLowerTextOthers);

    // ニュートラルの役ごとに並ぶほかの設定で使う番号
    internal const int SheriffOptionId = 1003990;
    internal const int SwitchSheriffOptionId = 1003991;
    internal const int ObolusOptionId = 1003992;
    internal const int FactionOptionId = 1003993;

    // ===== 設定 =====
    static OptionItem OptionKillCooldown, OptionSpeed, OptionVision, OptionTurns, OptionArrow, OptionArrowInterval,
        OptionChangeButton, OptionButtonCooldown, OptionHideBodies, OptionPurpleName, OptionAnnounce;
    enum OptionName
    {
        SatanKillCooldown, SatanSpeed, SatanVision, SatanTurns, SatanArrow, SatanArrowInterval,
        SatanChangeButton, SatanButtonCooldown, SatanHideBodies, SatanPurpleName, SatanAnnounce,
    }
    internal static void SetupOptions(SimpleRoleInfo lucifer)
    {
        SoloWinOption.Create(lucifer, 30, CustomRoles.Satan, defo: 1);
        OptionKillCooldown = FloatOptionItem.Create(lucifer, 31, OptionName.SatanKillCooldown, new(0f, 180f, 0.5f), 25f, false).SetValueFormat(OptionFormat.Seconds);
        OptionSpeed = FloatOptionItem.Create(lucifer, 32, OptionName.SatanSpeed, new(0f, 3f, 0.25f), 0.5f, false).SetValueFormat(OptionFormat.Multiplier);
        OptionVision = FloatOptionItem.Create(lucifer, 33, OptionName.SatanVision, new(0f, 5f, 0.25f), 1f, false).SetValueFormat(OptionFormat.Multiplier);
        OptionTurns = IntegerOptionItem.Create(lucifer, 34, OptionName.SatanTurns, new(1, 99, 1), 2, false).SetValueFormat(OptionFormat.day);
        OptionArrow = BooleanOptionItem.Create(lucifer, 35, OptionName.SatanArrow, true, false);
        OptionArrowInterval = FloatOptionItem.Create(lucifer, 36, OptionName.SatanArrowInterval, new(0f, 10f, 0.5f), 1f, false, OptionArrow).SetValueFormat(OptionFormat.Seconds);
        OptionChangeButton = BooleanOptionItem.Create(lucifer, 37, OptionName.SatanChangeButton, true, false);
        OptionButtonCooldown = FloatOptionItem.Create(lucifer, 38, OptionName.SatanButtonCooldown, new(0f, 180f, 0.5f), 30f, false, OptionChangeButton).SetValueFormat(OptionFormat.Seconds);
        OptionHideBodies = BooleanOptionItem.Create(lucifer, 39, OptionName.SatanHideBodies, true, false);
        OptionPurpleName = BooleanOptionItem.Create(lucifer, 40, OptionName.SatanPurpleName, true, false);
        OptionAnnounce = BooleanOptionItem.Create(lucifer, 41, OptionName.SatanAnnounce, true, false);
    }

    // ===== 状態 =====
    const float AnnounceTime = 8f;
    readonly RoleAbilityContext context;
    readonly HashSet<byte> hiddenBodies = new();
    int turnsLeft;
    bool announcing;
    float announceUntil;
    float arrowTimer;
    string arrow = "";

    public float CalculateKillCooldown() => OptionKillCooldown.GetFloat();
    public bool CanUseSabotageButton() => false;
    public bool CanUseImpostorVentButton() => false;
    public override bool OnInvokeSabotage(SystemTypes systemType) => false;

    public override void ApplyGameOptions(IGameOptions opt)
    {
        opt.SetVision(false);
        foreach (var name in new[] { FloatOptionNames.CrewLightMod, FloatOptionNames.ImpostorLightMod })
            opt.SetFloat(name, LuciferRules.AddVision(opt.GetFloat(name), Main.DefaultCrewmateVision, OptionVision.GetFloat()));
    }
    /// <summary>移動速度を足す</summary>
    internal static void ApplySpeed(PlayerControl player, ref float speed)
    {
        if (player.GetRoleClass() is Satan && player.IsAlive() && Amnesia.CheckAbility(player)) speed += OptionSpeed.GetFloat();
    }
    /// <summary>サタンがいる間(堕ちると決まった時から)の、会議ボタンのクール</summary>
    internal static void ApplyButtonCooldown(IGameOptions opt)
    {
        if (OptionChangeButton?.GetBool() != true) return;
        if (!CustomRoleManager.AllActiveRoles.Values.Any(role => role is Satan or Lucifer { Falling: true } && role.Player.IsAlive())) return;
        opt.SetInt(Int32OptionNames.EmergencyCooldown, Mathf.CeilToInt(OptionButtonCooldown.GetFloat()));
    }
    /// <summary>名前が全員に紫で見えるか</summary>
    internal static bool HasPurpleName(PlayerControl player) => player.GetRoleClass() is Satan && OptionPurpleName.GetBool();

    /// <summary>ルシファーから堕ちた直後</summary>
    internal void Begin()
    {
        announcing = OptionAnnounce.GetBool();
        announceUntil = Time.time + AnnounceTime;
        SendRPC();
        UtilsOption.MarkEveryoneDirtySettings();
        UtilsNotifyRoles.NotifyRoles(ForceLoop: true);
    }

    public override void OnFixedUpdate(PlayerControl player)
    {
        if (!context.CanAct) return;
        if (announcing && Time.time >= announceUntil) StopAnnouncing();
        if (!OptionArrow.GetBool()) return;
        arrowTimer -= Time.fixedDeltaTime;
        if (arrowTimer > 0f) return;
        // 0秒でも、参加者へ送りすぎないように間を空ける
        arrowTimer = Mathf.Max(0.2f, OptionArrowInterval.GetFloat());
        var next = NearestArrow();
        if (next == arrow) return;
        arrow = next;
        SendRPC();
        UtilsNotifyRoles.NotifyRoles(OnlyMeName: true, SpecifySeer: Player);
    }
    string NearestArrow()
    {
        var here = Player.GetTruePosition();
        var nearest = PlayerCatch.AllAlivePlayerControls.Where(pc => pc != null && !Is(pc) && !pc.Is(CustomRoles.GM))
            .Select(pc => pc.GetTruePosition() - here).OrderBy(to => to.sqrMagnitude).Cast<Vector2?>().FirstOrDefault();
        return nearest is { } way ? LuciferRules.Arrow(way.x, way.y) : "";
    }
    void StopAnnouncing()
    {
        if (!announcing) return;
        announcing = false;
        SendRPC();
        UtilsNotifyRoles.NotifyRoles(ForceLoop: true);
    }

    public void OnMurderPlayerAsKiller(MurderInfo info)
    {
        if (!info.IsSuicide && info.AttemptTarget != null && OptionHideBodies.GetBool()) hiddenBodies.Add(info.AttemptTarget.PlayerId);
    }
    public override bool CancelReportDeadBody(PlayerControl reporter, NetworkedPlayerInfo target, ref DontReportreson reason)
    {
        if (target == null || !hiddenBodies.Contains(target.PlayerId)) return false;
        reason = DontReportreson.Other;
        return true;
    }

    public override void OnStartMeeting()
    {
        if (!AmongUsClient.Instance.AmHost) return;
        hiddenBodies.Clear();
        announcing = false;
        arrow = "";
        arrowTimer = 0f;
        SendRPC();
    }
    public override void AfterMeetingTasks()
    {
        if (!AmongUsClient.Instance.AmHost || !Player.IsAlive()) return;
        turnsLeft--;
        SendRPC();
        if (turnsLeft > 0) return;
        Logger.Info($"{Player.Data?.GetLogPlayerName()} は生存できるターンが終わったので自滅する", nameof(Satan));
        MeetingHudPatch.TryAddAfterMeetingDeathPlayers(CustomDeathReason.Suicide, Player.PlayerId);
    }
    // 会議ボタンのクールを元に戻す
    public override void OnDead(PlayerControl player)
    {
        if (AmongUsClient.Instance.AmHost && Is(player)) UtilsOption.MarkEveryoneDirtySettings();
    }

    // ===== 表示 =====
    void SendRPC()
    {
        if (!context.IsCurrent) return;
        using var sender = CreateSender();
        sender.Writer.Write((byte)Mathf.Max(0, turnsLeft));
        sender.Writer.Write(announcing);
        sender.Writer.Write(arrow);
    }
    public override void ReceiveRPC(MessageReader reader)
    {
        turnsLeft = reader.ReadByte();
        announcing = reader.ReadBoolean();
        arrow = reader.ReadString();
    }
    public override string GetProgressText(bool comms = false, bool gamelog = false)
        => gamelog ? "" : Utils.ColorString(RoleInfo.RoleColor, $"({turnsLeft})");
    public override string GetSuffix(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false)
    {
        seen ??= seer;
        return isForMeeting || !Is(seer) || !Is(seen) || !Player.IsAlive() || arrow == "" ? "" : Utils.ColorString(RoleInfo.RoleColor, arrow);
    }
    string GetLowerTextOthers(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false, bool isForHud = false)
    {
        seen ??= seer;
        if (!announcing || isForMeeting || seer != seen) return "";
        return $"<size={(isForHud ? "100%" : "80%")}><{RoleInfo.RoleColorCode}>{GetString("SatanAnnouncement")}</color></size>";
    }
}
