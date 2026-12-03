using AmongUs.GameOptions;
using UnityEngine;
using TownOfHost.Modules;
using TownOfHost.Roles.Core;

namespace TownOfHost.Roles.Crewmate;

// バスカー(クルー): ベントに入ると、少しして一定時間だけ幽霊(守護天使)になり、時間が来ると自動で元の姿に戻る。
// タスク完了ごと、タスクを全て終えた後は5秒ごとに使用回数が増える。
// EKN(EndKnot, GPL v3) の Astral(日本語名「バスカー」、元は EHR の Astral) から移植。
// 役職名「バスカー」は SuperNewRoles 発祥のため From は SNR のみを表示する。
public sealed class Busker : RoleBase
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(Busker),
            player => new Busker(player),
            CustomRoles.Busker,
            () => RoleTypes.Engineer,
            CustomRoleTypes.Crewmate,
            1001000,
            SetupOptionItem,
            "bsk",
            "#8cffff",
            (0, -2),
            from: From.SuperNewRoles,
            isNewRole: true
        );

    public Busker(PlayerControl player) : base(RoleInfo, player, () => HasTask.True)
    {
        uses = OptionUseLimit.GetInt() == InfiniteUses ? float.PositiveInfinity : OptionUseLimit.GetInt();
        ghost = new BuskerGhost(player, killer: false);
    }

    static OptionItem OptionAbilityCooldown, OptionDuration, OptionUseLimit, OptionUseGainPerTask, OptionChargePerFiveSeconds;
    enum OptionName { BuskerAbilityCooldown, BuskerDuration, BuskerUseLimit, BuskerUseGainPerTask, BuskerChargeAfterTasks }

    // EKN と同じ: ベントに入ってから幽霊になるまでの待ち、全タスク完了後に回数が増える間隔
    const float GhostDelay = 2f;
    const float ChargeInterval = 5f;

    readonly BuskerGhost ghost;
    float uses;
    float chargeTimer;
    LateTask pendingGhost;

    const int InfiniteUses = 21;
    sealed class UseLimitOption : IntegerOptionItem
    {
        public UseLimitOption(int id, string name, TabGroup tab)
            : base(id, name, 1, tab, false, new(1, InfiniteUses, 1)) { }
        public override string GetString() => GetInt() == InfiniteUses ? ApplyFormat("∞") : base.GetString();
        public override string GetValueString(bool coloroff) => GetString();
    }

    static void SetupOptionItem()
    {
        OptionAbilityCooldown = IntegerOptionItem.Create(RoleInfo, 10, OptionName.BuskerAbilityCooldown, new(0, 120, 1), 15, false).SetValueFormat(OptionFormat.Seconds);
        OptionDuration = IntegerOptionItem.Create(RoleInfo, 11, OptionName.BuskerDuration, new(1, 30, 1), 10, false).SetValueFormat(OptionFormat.Seconds);
        // 使用回数: 1～20回、その次が∞
        OptionUseLimit = new UseLimitOption(RoleInfo.ConfigId + 12, OptionName.BuskerUseLimit.ToString(), RoleInfo.Tab);
        OptionUseLimit.SetParent(RoleInfo.RoleOption);
        OptionUseLimit.SetParentRole(RoleInfo.RoleName);
        OptionUseLimit.SetValueFormat(OptionFormat.Times);
        OptionUseGainPerTask = IntegerOptionItem.Create(RoleInfo, 13, OptionName.BuskerUseGainPerTask, new(0, 5, 1), 1, false).SetValueFormat(OptionFormat.Times);
        OptionChargePerFiveSeconds = FloatOptionItem.Create(RoleInfo, 14, OptionName.BuskerChargeAfterTasks, new(0f, 5f, 0.05f), 0.2f, false).SetValueFormat(OptionFormat.Times);
    }

    public override void ApplyGameOptions(IGameOptions opt)
    {
        AURoleOptions.EngineerCooldown = OptionAbilityCooldown.GetFloat();
        AURoleOptions.EngineerInVentMaxTime = 1f;
        // 幽霊中の守護天使の「守る」ボタンは使わせない
        AURoleOptions.GuardianAngelCooldown = 900f;
    }

    // ベントに入ると、少し後に幽霊になる(EKN と同じ。ベントは1秒で追い出される)
    public override bool OnEnterVent(PlayerPhysics physics, int ventId)
    {
        if (!AmongUsClient.Instance.AmHost || ghost.IsGhost || uses < 1f || pendingGhost != null) return true;
        pendingGhost = new LateTask(() =>
        {
            pendingGhost = null;
            if (!Player.IsAlive() || GameStates.IsMeeting || GameStates.CalledMeeting) return;
            if (ghost.IsGhost || uses < 1f) return;
            uses -= 1f;
            ghost.Become(OptionDuration.GetInt());
            Logger.Info($"{Player.GetNameWithRole().RemoveHtmlTags()} が幽霊になりました(残り{uses:0.##}回)", "Busker");
        }, GhostDelay, "Busker.Ghost", true);
        return true;
    }

    public override bool OnCompleteTask(uint taskid)
    {
        if (Player.IsAlive()) uses += OptionUseGainPerTask.GetInt();
        return true;
    }

    public override void OnFixedUpdate(PlayerControl player)
    {
        if (!AmongUsClient.Instance.AmHost || player.PlayerId != Player.PlayerId) return;
        if (ghost.Tick()) UtilsNotifyRoles.NotifyRoles(SpecifySeer: Player);

        // タスクを全て終えた後は、5秒ごとに使用回数が増える
        if (!Player.IsAlive() || !MyTaskState.IsTaskFinished || GameStates.IsMeeting || float.IsInfinity(uses)) return;
        chargeTimer += Time.fixedDeltaTime;
        if (chargeTimer < ChargeInterval) return;
        chargeTimer = 0f;
        float before = (int)uses;
        uses += OptionChargePerFiveSeconds.GetFloat();
        if ((int)uses != before) UtilsNotifyRoles.NotifyRoles(SpecifySeer: Player);
    }

    void CancelPending()
    {
        pendingGhost?.CallStop();
        pendingGhost = null;
    }

    public override void OnReportDeadBody(PlayerControl reporter, NetworkedPlayerInfo target)
    {
        CancelPending();
        ghost.Restore(true);
    }
    public override void OnStartMeeting()
    {
        CancelPending();
        ghost.Restore(true);
    }

    public override string GetLowerText(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false, bool isForHud = false)
    {
        seen ??= seer;
        if (seer == null || seen != seer || seer.PlayerId != Player.PlayerId || isForMeeting || !ghost.IsGhost) return "";
        return $"<{RoleInfo.RoleColorCode}>{string.Format(Translator.GetString("BuskerSuffix"), ghost.SecondsLeft)}</color>";
    }

    public override string GetProgressText(bool comms = false, bool GameLog = false)
        => Utils.ColorString(RoleInfo.RoleColor, float.IsInfinity(uses) ? "(∞)" : $"({(int)uses})");
}
