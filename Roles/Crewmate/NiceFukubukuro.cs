using AmongUs.GameOptions;
using Hazel;
using UnityEngine;
using TownOfHost.Modules;
using TownOfHost.Patches;
using TownOfHost.Roles.Core;
using TownOfHost.Roles.Core.Interfaces;

namespace TownOfHost.Roles.Crewmate;

// ナイス福袋屋: 決められた数のタスクを終えるごとに福袋が1つ増え、近くの人にキルボタンで渡せる (キルはできない)
// ・ペットを撫でるとタスクモードと配達モードが切り替わる。切り替えの仕組みは牛乳屋と同じ
public sealed class NiceFukubukuro : LuckyBagRole, IKiller
{
    // キルボタンは福袋を渡すのに使う
    bool IKiller.UsesDirectKillCooldown => false;
    public static readonly SimpleRoleInfo RoleInfo =
        SimpleRoleInfo.Create(
            typeof(NiceFukubukuro),
            player => new NiceFukubukuro(player),
            CustomRoles.NiceFukubukuro,
            () => RoleTypes.Engineer,
            CustomRoleTypes.Crewmate,
            1004200,
            SetupOptionItem,
            "nfuku",
            "#ff8a5c",
            (0, -31),
            true,
            introSound: () => GetIntroSound(RoleTypes.Crewmate),
            from: From.TownOfHost_Shell,
            isNewRole: true
        );
    public NiceFukubukuro(PlayerControl player) : base(RoleInfo, player, () => HasTask.True)
    {
        bagCount = OptionInitial.GetInt();
        cooldown = OptionCooldown.GetFloat();
    }

    static OptionItem OptionInitial, OptionPerTask, OptionCooldown, OptionGreat, OptionGood, OptionBad;
    enum OptionName { FukubukuroInitial, FukubukuroPerTask, FukubukuroGreat, FukubukuroGood, FukubukuroBad }
    static void SetupOptionItem()
    {
        OptionInitial = IntegerOptionItem.Create(RoleInfo, 10, OptionName.FukubukuroInitial, new(0, 15, 1), 0, false).SetValueFormat(OptionFormat.Times);
        OptionPerTask = IntegerOptionItem.Create(RoleInfo, 11, OptionName.FukubukuroPerTask, new(1, 20, 1), 2, false);
        OptionCooldown = FloatOptionItem.Create(RoleInfo, 12, GeneralOption.Cooldown, new(0f, 180f, 0.5f), 20f, false).SetValueFormat(OptionFormat.Seconds);
        OptionGreat = IntegerOptionItem.Create(RoleInfo, 13, OptionName.FukubukuroGreat, new(0, 100, 5), 15, false).SetValueFormat(OptionFormat.Percent);
        OptionGood = IntegerOptionItem.Create(RoleInfo, 14, OptionName.FukubukuroGood, new(0, 100, 5), 55, false).SetValueFormat(OptionFormat.Percent);
        OptionBad = IntegerOptionItem.Create(RoleInfo, 15, OptionName.FukubukuroBad, new(0, 100, 5), 30, false).SetValueFormat(OptionFormat.Percent);
    }

    bool delivering;
    float cooldown;
    int shownCooldown;

    internal override LuckyBagResult Draw()
    {
        int great = OptionGreat.GetInt(), good = OptionGood.GetInt(), bad = OptionBad.GetInt();
        return LuckyBagRules.Draw(IRandom.Instance.Next(System.Math.Max(1, LuckyBagRules.Total(great, good, bad))), great, good, bad, 0);
    }

    public float CalculateKillCooldown() => CanUseKillButton() ? OptionCooldown.GetFloat() : 999f;
    public bool CanUseKillButton() => Player.IsAlive() && delivering && bagCount > 0;
    public bool CanUseImpostorVentButton() => false;
    public bool CanUseSabotageButton() => false;
    public override bool CanClickUseVentButton => false;
    public override bool OnEnterVent(PlayerPhysics physics, int ventId) => false;
    public override RoleTypes? AfterMeetingRole => delivering ? RoleTypes.Impostor : RoleTypes.Engineer;

    public override void Add()
    {
        base.Add();
        PetActionManager.Register(Player.PlayerId, OnPet);
        if (AmongUsClient.Instance.AmHost)
            _ = new LateTask(() => { if (context.IsCurrent && Player.IsAlive() && !GameStates.CalledMeeting) SwitchMode(false); }, 2f, "NiceFukubukuro.Init", true);
    }
    public override void OnDestroy() => PetActionManager.Unregister(Player.PlayerId);

    public override void ApplyGameOptions(IGameOptions opt)
    {
        opt.SetVision(false);
        if (delivering) return;
        AURoleOptions.EngineerCooldown = Mathf.Max(cooldown, 0.1f);
        AURoleOptions.EngineerInVentMaxTime = 0f;
    }

    void OnPet()
    {
        if (!context.CanAct) return;
        SwitchMode(!delivering);
        SyncState();
    }
    void SwitchMode(bool toDelivery)
    {
        delivering = toDelivery;
        if (!Player.IsAlive()) return;
        ShowRoles(toDelivery);
        if (toDelivery) Player.SetKillCooldown(Mathf.Max(cooldown, 0.1f), delay: true);
        else
        {
            Player.MarkDirtySettings();
            _ = new LateTask(() => { if (context.IsCurrent && Player.IsAlive() && !delivering) Player.RpcResetAbilityCooldown(Sync: true); }, 0.1f, "NiceFukubukuro.Task", true);
        }
    }
    // 配達モードの間だけ、本人の画面で本人をインポスターにする。ほかのインポスターが仲間に見えないようにもする
    void ShowRoles(bool toDelivery)
    {
        foreach (var pc in PlayerCatch.AllAlivePlayerControls)
        {
            var role = pc.GetCustomRole();
            if (Is(pc)) pc.RpcSetRoleDesync(toDelivery ? RoleTypes.Impostor : RoleTypes.Engineer, Player.GetClientId());
            else if (role.IsImpostor()) pc.RpcSetRoleDesync(toDelivery ? RoleTypes.Scientist : role.GetRoleTypes(), Player.GetClientId());
        }
    }

    public void OnCheckMurderAsKiller(MurderInfo info)
    {
        if (!Is(info.AttemptKiller) || info.IsSuicide) return;
        info.DoKill = false;
        if (!delivering || !GiveTo(info.AttemptTarget)) return;
        cooldown = OptionCooldown.GetFloat();
        Player.SetKillCooldown(Mathf.Max(cooldown, 0.1f), delay: true);
    }

    public override bool OnCompleteTask(uint taskid)
    {
        if (!context.IsCurrent || !Player.IsAlive() || !LuckyBagRules.GainsByTask(MyTaskState.CompletedTasksCount, OptionPerTask.GetInt())) return true;
        bagCount++;
        SyncState();
        return true;
    }

    public override void OnStartMeeting()
    {
        if (!AmongUsClient.Instance.AmHost || !delivering) return;
        delivering = false;
        SyncState();
    }
    public override void AfterMeetingTasks()
    {
        if (!AmongUsClient.Instance.AmHost || !Player.IsAlive()) return;
        cooldown = OptionCooldown.GetFloat();
        SwitchMode(false);
        SyncState();
    }
    // 配達モードのまま死ぬと霊界でタスクができないので、クルーのゴーストに戻す
    public override void OnDead(PlayerControl player)
    {
        if (!AmongUsClient.Instance.AmHost || !Is(player) || !delivering) return;
        delivering = false;
        ShowRolesToDead();
        SyncState();
        CrewModeSwitchGhost.RestoreTaskGhost(Player);
    }
    void ShowRolesToDead()
    {
        foreach (var pc in PlayerCatch.AllAlivePlayerControls)
            if (!Is(pc) && pc.GetCustomRole().IsImpostor()) pc.RpcSetRoleDesync(pc.GetCustomRole().GetRoleTypes(), Player.GetClientId());
    }

    public override void OnFixedUpdate(PlayerControl player)
    {
        if (!AmongUsClient.Instance.AmHost || GameStates.CalledMeeting || GameStates.Intro || !player.IsAlive()) return;
        cooldown = Mathf.Max(0f, cooldown - Time.fixedDeltaTime);
        var now = Mathf.CeilToInt(cooldown);
        if (now == shownCooldown) return;
        shownCooldown = now;
        if (now == 0 && delivering) player.SetKillCooldown(0.5f);
        if (!delivering) Player.MarkDirtySettings();
    }

    protected override void WriteState(MessageWriter writer)
    {
        base.WriteState(writer);
        writer.Write(delivering);
    }
    protected override void ReadState(MessageReader reader)
    {
        base.ReadState(reader);
        delivering = reader.ReadBoolean();
    }

    public override string GetLowerText(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false, bool isForHud = false)
    {
        seen ??= seer;
        if (!Is(seer) || seen.PlayerId != seer.PlayerId || isForMeeting || !Player.IsAlive()) return "";
        var text = $"<color={RoleInfo.RoleColorCode}>{GetString(delivering ? bagCount > 0 ? "FukubukuroNiceDeliver" : "FukubukuroNiceEmpty" : "FukubukuroNiceTask")}</color>";
        return isForHud ? text : $"<size=60%>{text}</size>";
    }
    public bool OverrideKillButtonText(out string text)
    {
        text = GetString("FukubukuroButton");
        return true;
    }
}
