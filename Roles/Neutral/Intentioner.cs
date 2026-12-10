using AmongUs.GameOptions;
using Hazel;
using UnityEngine;
using TownOfHost.Roles.Core;
using TownOfHost.Roles.Core.Interfaces;

namespace TownOfHost.Roles.Neutral;

// インテンショナー: キルクールが明けると近くのプレイヤーを強制的にキルしてしまう。
// ファントムボタンで意思を強化している間は、キルが相手のシールドで防がれる。
// 設定数キルすると自滅し、それ未満で生存していれば追加勝利する。
public sealed class Intentioner : RoleBase, IKiller, IUsePhantomButton, IAdditionalWinner
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(Intentioner),
            player => new Intentioner(player),
            CustomRoles.Intentioner,
            () => RoleTypes.Phantom,
            CustomRoleTypes.Neutral,
            999500,
            SetupOptionItem,
            "itn",
            "#b0a0d8",
            (0, -12),
            true,
            countType: CountTypes.Crew,
            from: From.TownOfHost_Shell,
            isNewRole: true
        );

    public Intentioner(PlayerControl player) : base(RoleInfo, player, () => HasTask.False)
    {
        killTimer = 0f;
        willTimer = 0f;
        willActive = false;
        killCount = 0;
        suicided = false;
    }

    static OptionItem OptionKillCooldown, OptionAbilityCooldown, OptionAbilityDuration, OptionSuicideKillCount, OptionAdditionalWin;
    enum OptionName { IntentionerAbilityCooldown, IntentionerAbilityDuration, IntentionerSuicideKillCount, IntentionerAdditionalWin }

    float killTimer;
    float willTimer;
    bool willActive;
    int killCount;
    bool suicided;

    static void SetupOptionItem()
    {
        OptionKillCooldown = FloatOptionItem.Create(RoleInfo, 10, GeneralOption.KillCooldown, new(0f, 180f, 0.5f), 40f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionAbilityCooldown = FloatOptionItem.Create(RoleInfo, 11, OptionName.IntentionerAbilityCooldown, new(0f, 180f, 0.5f), 20f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionAbilityDuration = FloatOptionItem.Create(RoleInfo, 12, OptionName.IntentionerAbilityDuration, new(0f, 180f, 0.5f), 5f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionSuicideKillCount = IntegerOptionItem.Create(RoleInfo, 13, OptionName.IntentionerSuicideKillCount, new(1, 14, 1), 3, false)
            .SetValueFormat(OptionFormat.Times);
        // オン: 追加勝利 (従来の動作)。オフ: 勝利優先度に従って単独勝利
        OptionAdditionalWin = BooleanOptionItem.Create(RoleInfo, 14, OptionName.IntentionerAdditionalWin, true, false);
        SoloWinOption.Create(RoleInfo, 15, show: () => OptionAdditionalWin?.GetBool() != true, defo: 15);
    }

    int KillLimit => OptionSuicideKillCount.GetInt();

    public float CalculateKillCooldown() => OptionKillCooldown.GetFloat();
    public bool CanUseKillButton() => Player.IsAlive();
    public bool CanUseSabotageButton() => false;
    public bool CanUseImpostorVentButton() => false;
    public override bool CanUseAbilityButton() => Player.IsAlive();

    public override void ApplyGameOptions(IGameOptions opt)
    {
        AURoleOptions.PhantomCooldown = OptionAbilityCooldown.GetFloat();
    }

    public override void StartGameTasks()
    {
        killTimer = 0f;
    }

    public override void AfterMeetingTasks()
    {
        killTimer = 0f;
    }

    public override void OnStartMeeting()
    {
        if (!AmongUsClient.Instance.AmHost || !willActive) return;
        willActive = false;
        willTimer = 0f;
        SendRPC();
    }

    // 意思の強化
    void IUsePhantomButton.OnClick(ref bool AdjustKillCooldown, ref bool? ResetCooldown)
    {
        AdjustKillCooldown = true;
        ResetCooldown = false;
        if (!AmongUsClient.Instance.AmHost || !Player.IsAlive() || willActive) return;
        ResetCooldown = true;
        willActive = true;
        willTimer = 0f;
        Logger.Info($"{Player.GetNameWithRole().RemoveHtmlTags()} が意思を強化しました", "Intentioner");
        SendRPC();
        UtilsNotifyRoles.NotifyRoles(OnlyMeName: true, SpecifySeer: Player);
    }

    // 意思の強化中は自分からのキルを相手のシールドで防ぐ
    public void OnCheckMurderAsKiller(MurderInfo info)
    {
        if (!willActive) return;
        var (killer, target) = info.AttemptTuple;
        if (killer == target) return;
        killer.RpcProtectedMurderPlayer(target);
        info.DoKill = false;
    }

    void IKiller.OnMurderPlayerAsKiller(MurderInfo info)
    {
        if (!AmongUsClient.Instance.AmHost) return;
        if (!Is(info.AttemptKiller)) return;
        if (!info.IsCanKilling || info.IsFakeSuicide || info.IsSuicide) return;

        killTimer = 0f;
        killCount++;
        Logger.Info($"{Player.GetNameWithRole().RemoveHtmlTags()} のキル数: {killCount}/{KillLimit}", "Intentioner");
        SendRPC();
        UtilsNotifyRoles.NotifyRoles(OnlyMeName: true, SpecifySeer: Player);
    }

    public override void OnFixedUpdate(PlayerControl player)
    {
        if (!AmongUsClient.Instance.AmHost || player.PlayerId != Player.PlayerId) return;
        if (!Player.IsAlive() || !GameStates.IsInTask || GameStates.IsMeeting || GameStates.CalledMeeting || GameStates.Intro) return;

        // 一定数キルしてしまうと自滅
        if (killCount >= KillLimit)
        {
            if (suicided) return;
            suicided = true;
            Logger.Info($"{Player.GetNameWithRole().RemoveHtmlTags()} はキル数が上限に達したため自滅します", "Intentioner");
            CustomRoleManager.OnCheckMurder(Player, Player, Player, Player, true, true, 99, CustomDeathReason.Suicide);
            return;
        }

        if (willActive)
        {
            willTimer += Time.fixedDeltaTime;
            if (willTimer >= OptionAbilityDuration.GetFloat())
            {
                willActive = false;
                willTimer = 0f;
                SendRPC();
                UtilsNotifyRoles.NotifyRoles(OnlyMeName: true, SpecifySeer: Player);
            }
        }

        if (Player.inVent) return;
        killTimer += Time.fixedDeltaTime;
        if (killTimer < OptionKillCooldown.GetFloat()) return;

        // 殺りたくなかった: キル範囲に入った一番近い相手を強制的にキルしてしまう
        var range = NormalGameOptionsV12.KillDistances[Mathf.Clamp(Main.NormalOptions.KillDistance, 0, 2)];
        PlayerControl target = null;
        var best = range;
        foreach (var pc in PlayerCatch.AllAlivePlayerControls)
        {
            if (pc == null || pc.PlayerId == Player.PlayerId || pc.inVent) continue;
            var distance = Vector2.Distance(Player.GetTruePosition(), pc.GetTruePosition());
            if (distance > best) continue;
            best = distance;
            target = pc;
        }
        if (target == null) return;

        killTimer = 0f;
        if (willActive)
        {
            Logger.Info($"{Player.GetNameWithRole().RemoveHtmlTags()} は意思の強化で {target.GetNameWithRole().RemoveHtmlTags()} へのキルを防ぎました", "Intentioner");
            Player.RpcProtectedMurderPlayer(target);
            Player.ResetKillCooldown();
            Player.SetKillCooldown(delay: true);
            return;
        }
        Logger.Info($"{Player.GetNameWithRole().RemoveHtmlTags()} => {target.GetNameWithRole().RemoveHtmlTags()} を強制キルします", "Intentioner");
        CustomRoleManager.OnCheckMurder(Player, target, Player, target, true, false);
    }

    public bool CheckWin(ref CustomRoles winnerRole)
    {
        if (!Player.IsAlive() || killCount >= KillLimit) return false;
        if (OptionAdditionalWin.GetBool()) return true;
        winnerRole = CustomRoles.Intentioner;
        // 勝利優先度が現在の勝者より高ければ単独勝利、同じなら共に勝利、低ければ勝利しない。
        return CustomWinnerHolder.ResetAndSetAndChWinner(CustomWinner.Intentioner, Player.PlayerId, true);
    }

    public override string GetMark(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false)
    {
        seen ??= seer;
        if (seen == seer && Is(seen) && Player.IsAlive() && killCount < KillLimit && OptionAdditionalWin.GetBool()) return Utils.AdditionalAliveWinnerMark;
        return "";
    }

    public override string GetLowerText(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false, bool isForHud = false)
    {
        seen ??= seer;
        if (seer == null || seen != seer || seer.PlayerId != Player.PlayerId || isForMeeting || !Player.IsAlive() || !willActive) return "";
        return $"<{RoleInfo.RoleColorCode}>{GetString("IntentionerWillActive")}</color>";
    }

    public override string GetProgressText(bool comms = false, bool GameLog = false)
        => Utils.ColorString(RoleInfo.RoleColor, $"({killCount}/{KillLimit})");

    public override string GetAbilityButtonText() => GetString("IntentionerAbilityButton");

    void SendRPC()
    {
        using var sender = CreateSender();
        sender.Writer.Write(willActive);
        sender.Writer.Write(killCount);
    }

    public override void ReceiveRPC(MessageReader reader)
    {
        willActive = reader.ReadBoolean();
        killCount = reader.ReadInt32();
    }
}
