/*
    何度も使えることはバグです。
    成功すると二度と使えないのは正しい仕様なので修正は行わないでください。
    - mia2302
*/
using System.Linq;
using AmongUs.GameOptions;
using Hazel;
using TownOfHost.Modules;
using TownOfHost.Roles.Core;
using TownOfHost.Roles.Core.Interfaces;
using TownOfHost.Roles.Crewmate;
using UnityEngine;

namespace TownOfHost.Roles.Impostor;

public sealed class Samurai : RoleBase, IImpostor, IUsePhantomButton
{
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(Samurai),
            player => new Samurai(player),
            CustomRoles.Samurai,
            () => RoleTypes.Phantom,
            CustomRoleTypes.Impostor,
            6600,
            SetupOptionItem,
            "sam",
            "#ff1919",
            OptionSort: (3, 16),
            introSound: () => GetIntroSound(RoleTypes.Shapeshifter),
            from: From.SuperNewRoles
        );

    static OptionItem OptionKillCooldown;
    static OptionItem OptionAbilityCooldown;
    static OptionItem OptionCanVent;
    static OptionItem OptionCanSabotage;
    static OptionItem OptionSlashRange;

    static float KillCooldown;
    static float AbilityCooldown;
    static bool CanVent;
    static bool CanSabotage;
    static float SlashRange;

    enum OptionName
    {
        SamuraiSlashRange
    }

    public Samurai(PlayerControl player)
        : base(RoleInfo, player)
    {
        KillCooldown = OptionKillCooldown.GetFloat();
        AbilityCooldown = OptionAbilityCooldown.GetFloat();
        CanVent = OptionCanVent.GetBool();
        CanSabotage = OptionCanSabotage.GetBool();
        SlashRange = OptionSlashRange.GetFloat();
        Used = false;
    }

    static void SetupOptionItem()
    {
        OptionKillCooldown = FloatOptionItem.Create(RoleInfo, 10, GeneralOption.KillCooldown, OptionBaseCoolTime, 30f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionAbilityCooldown = FloatOptionItem.Create(RoleInfo, 11, GeneralOption.Cooldown, OptionBaseCoolTime, 25f, false)
            .SetValueFormat(OptionFormat.Seconds);
        OptionCanVent = BooleanOptionItem.Create(RoleInfo, 12, GeneralOption.CanVent, true, false);
        OptionCanSabotage = BooleanOptionItem.Create(RoleInfo, 13, GeneralOption.CanUseSabotage, true, false);
        OptionSlashRange = FloatOptionItem.Create(RoleInfo, 14, OptionName.SamuraiSlashRange, new(0.5f, 6f, 0.25f), 2f, false)
            .SetValueFormat(OptionFormat.Multiplier);
    }

    public float CalculateKillCooldown() => KillCooldown;
    public bool CanUseSabotageButton() => CanSabotage;
    public bool CanUseImpostorVentButton() => CanVent;

    public override bool CanClickUseVentButton => CanVent;
    public override bool OnEnterVent(PlayerPhysics physics, int ventId) => CanVent;
    public override bool CanVentMoving(PlayerPhysics physics, int ventId) => CanVent;

    public override void ApplyGameOptions(IGameOptions opt)
    {
        AURoleOptions.PhantomCooldown = AbilityCooldown;
    }

    bool IUsePhantomButton.IsPhantomRole => !Used;
    bool IUsePhantomButton.IsresetAfterKill => false;
    bool Used;
    void IUsePhantomButton.OnClick(ref bool AdjustKillCooldown, ref bool? ResetCooldown)
    {
        AdjustKillCooldown = false;
        ResetCooldown = false;
        if (!AmongUsClient.Instance.AmHost || !GameStates.IsInTask || GameStates.CalledMeeting || !Player.IsAlive()) return;

        if (KillTargetsInFront() <= 0) return;
        Used = true;
        SendRPC();
        Jizo.Checkroom(Player.GetPlainShipRoom(), Player);
        UtilsNotifyRoles.NotifyRoles(OnlyMeName: true, SpecifySeer: Player);
    }
    void SendRPC()
    {
        using var sender = CreateSender();
    }
    public override void ReceiveRPC(MessageReader _)
    {
        Used = true;
    }
    int KillTargetsInFront()
    {
        var position = (Vector2)Player.transform.position;
        var origin = Player.GetTruePosition();
        var forward = Player.cosmetics.FlipX ? Vector2.left : Vector2.right;

        var targets =
            PlayerCatch.AllAlivePlayerControls
                .Where(target => target != null && target.PlayerId != Player.PlayerId)
                .Where(target => IsTargetInSlashArea(target, origin, forward))
                .OrderBy(target => Vector2.Distance(origin, target.GetTruePosition()))
                .ToList();

        if (targets.Count == 0) return 0;

        var killCount = 0;
        foreach (var target in targets)
        {
            if (!target.IsAlive()) continue;
            if (target.GetCustomRole().IsImpostor() && !SuddenDeathMode.NowSuddenDeathMode) continue;
            if (SuddenDeathMode.NowSuddenDeathTemeMode && SuddenDeathMode.IsSameteam(target.PlayerId, Player.PlayerId)) continue;
            if (CustomRoleManager.OnCheckMurder(Player, target, target, target, true, true, 1, CustomDeathReason.Kill))
            {
                killCount++;
            }
        }

        if (killCount > 0)
        {
            // クライアントモードの絵。誰が斬ったか周りに分からないのはホストモードと同じなので、本人にだけ見せる
            ClientEffect.Flash(new(ClientArt.Slash, SlashRange, forward.x < 0f ? 180f : 0f, 0xff4040), origin, 0.4f, Player.PlayerId);
            ForceResetKillCooldown();
            RestorePositionWithoutWarp(position);
        }

        return killCount;
    }

    void RestorePositionWithoutWarp(Vector2 origin)
    {
        if (!Player.IsAlive()) return;

        Player.RpcSnapToForced(origin);
        _ = new LateTask(() =>
        {
            if (!GameStates.IsInTask || GameStates.CalledMeeting || !Player.IsAlive()) return;
            Player.RpcSnapToForced(origin);
        }, 0.12f, "SamuraiRestorePosition", true);
    }

    void ForceResetKillCooldown()
    {
        if (!Player.IsAlive()) return;

        Player.ResetKillCooldown();
        Player.SyncSettings();
        Player.RpcResetAbilityCooldown(Sync: true);

        _ = new LateTask(() =>
        {
            if (!GameStates.IsInTask || GameStates.CalledMeeting || !Player.IsAlive()) return;
            Player.ResetKillCooldown();
            Player.SyncSettings();
            Player.RpcResetAbilityCooldown(Sync: true);
        }, 0.15f, "SamuraiForceResetKillCooldown", true);
    }

    bool IsTargetInSlashArea(PlayerControl target, Vector2 origin, Vector2 forward)
    {
        var offset = target.GetTruePosition() - origin;
        var distance = offset.magnitude;
        if (distance <= 0.01f || distance > SlashRange) return false;

        var forwardDot = Vector2.Dot(offset.normalized, forward);
        return forwardDot >= 0.35f;
    }

    public override string GetLowerText(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false, bool isForHud = false)
    {
        seen ??= seer;
        if (isForMeeting) return "";
        if (seer.PlayerId != Player.PlayerId || seen.PlayerId != Player.PlayerId || !Player.IsAlive()) return "";

        if (isForHud) return GetString("SamuraiLowerText");
        return $"<size=50%>{GetString("SamuraiLowerText")}</size>";
    }

    public override string GetAbilityButtonText() => "必殺技";

    public void OnCheckMurderAsKiller(MurderInfo _)
    {
        Jizo.Checkroom(Player.GetPlainShipRoom(), Player);
    }

    public override bool OverrideAbilityButton(out string text)
    {
        text = "Samurai_Ability";
        return true;
    }
}