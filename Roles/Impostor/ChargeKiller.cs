using AmongUs.GameOptions;
using Hazel;
using UnityEngine;

using TownOfHost.Roles.Core;
using TownOfHost.Roles.Core.Interfaces;

namespace TownOfHost.Roles.Impostor;

// チャージキラー: キルクールが溜まった状態で一定時間ごとにカウントが増える(キルでリセット)。
// キルすると、次のキルクールがカウントの数(秒)だけ短くなる。
public sealed class ChargeKiller : RoleBase, IImpostor
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(ChargeKiller),
            player => new ChargeKiller(player),
            CustomRoles.ChargeKiller,
            () => RoleTypes.Impostor,
            CustomRoleTypes.Impostor,
            1003200,
            SetupOptionItem,
            "chk",
            OptionSort: (0, -24),
            from: From.TownOfHost_Shell,
            isNewRole: true
        );

    public ChargeKiller(PlayerControl player) : base(RoleInfo, player)
    {
        count = 0f;
        reduction = 0f;
        elapsed = 0f;
        cooldownLeft = Options.DefaultKillCooldown;
    }

    static OptionItem OptionCountInterval, OptionCountAmount, OptionCountCarryOver;
    enum OptionName
    {
        ChargeKillerCountInterval,
        ChargeKillerCountAmount,
        ChargeKillerCountCarryOver,
    }

    float count;        // 現在のカウント
    float reduction;    // 今回のキルクールから引く秒数
    float elapsed;      // キル可能になってからの経過時間
    float cooldownLeft; // キルクールの残り(ホストで推定)

    static void SetupOptionItem()
    {
        OptionCountInterval = FloatOptionItem.Create(RoleInfo, 10, OptionName.ChargeKillerCountInterval, new(0.1f, 180f, 0.1f), 5f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionCountAmount = FloatOptionItem.Create(RoleInfo, 11, OptionName.ChargeKillerCountAmount, new(0.5f, 180f, 0.5f), 1f, false);
        OptionCountCarryOver = BooleanOptionItem.Create(RoleInfo, 12, OptionName.ChargeKillerCountCarryOver, false, false);
    }

    public float CalculateKillCooldown() => Mathf.Max(0f, RoleKillCooldownOption.Resolve(this, Options.DefaultKillCooldown) - reduction);

    public override void StartGameTasks()
    {
        if (!AmongUsClient.Instance.AmHost) return;
        elapsed = 0f;
        cooldownLeft = CalculateKillCooldown();
    }

    public override void OnStartMeeting()
    {
        if (!AmongUsClient.Instance.AmHost) return;
        // 短縮は次のキルクール1回分だけ。会議後は通常のキルクールに戻す
        reduction = 0f;
        Player?.ResetKillCooldown();
    }

    public override void AfterMeetingTasks()
    {
        if (!AmongUsClient.Instance.AmHost) return;
        elapsed = 0f;
        cooldownLeft = CalculateKillCooldown();
        if (!OptionCountCarryOver.GetBool()) count = 0f;
        SendRPC();
    }

    public override void OnFixedUpdate(PlayerControl player)
    {
        if (!AmongUsClient.Instance.AmHost || player == null || player.PlayerId != Player.PlayerId || !Player.IsAlive()) return;
        if (!GameStates.IsInTask || GameStates.CalledMeeting || GameStates.Intro || GameStates.IsMeeting) return;

        if (cooldownLeft > 0f)
        {
            cooldownLeft -= Time.fixedDeltaTime;
            return;
        }

        var interval = OptionCountInterval.GetFloat();
        elapsed += Time.fixedDeltaTime;
        if (elapsed < interval) return;
        while (elapsed >= interval)
        {
            elapsed -= interval;
            count += OptionCountAmount.GetFloat();
        }
        SendRPC();
        UtilsNotifyRoles.NotifyRoles(OnlyMeName: true, SpecifySeer: Player);
    }

    void IKiller.OnMurderPlayerAsKiller(MurderInfo info)
    {
        if (!AmongUsClient.Instance.AmHost) return;
        if (!Is(info.AttemptKiller)) return;
        if (!info.IsCanKilling || info.IsFakeSuicide || info.IsSuicide) return;

        reduction = count;
        count = 0f;
        elapsed = 0f;
        cooldownLeft = CalculateKillCooldown();
        SendRPC();

        var killer = Player;
        _ = new LateTask(() =>
        {
            if (killer == null) return;
            killer.ResetKillCooldown();
            killer.SetKillCooldown(delay: true);
        }, 0.2f, "ChargeKiller SyncSetting");
        UtilsNotifyRoles.NotifyRoles(OnlyMeName: true, SpecifySeer: Player);
    }

    public override string GetProgressText(bool comms = false, bool gamelog = false)
        => Utils.ColorString(Palette.ImpostorRed, $"({count:0.#})");

    void SendRPC()
    {
        using var sender = CreateSender();
        sender.Writer.Write(count);
    }

    public override void ReceiveRPC(MessageReader reader)
    {
        count = reader.ReadSingle();
    }
}
