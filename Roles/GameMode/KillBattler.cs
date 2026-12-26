using AmongUs.GameOptions;
using Hazel;
using TownOfHost.Roles.Core;
using TownOfHost.Roles.Core.Interfaces;

namespace TownOfHost.Roles.GameMode;

/// <summary>キルバトルの参加者。中身は Modules/GameMode/KillBattle.cs</summary>
public sealed class KillBattler : RoleBase, IKiller
{
    public static readonly SimpleRoleInfo RoleInfo = SimpleRoleInfo.Create(
        typeof(KillBattler), pc => new KillBattler(pc), CustomRoles.KillBattler,
        () => RoleTypes.Impostor, CustomRoleTypes.Neutral, 69960, null, "killbattler", KillBattle.ModeColor,
        isDesyncImpostor: true,
        assignInfo: new RoleAssignInfo(CustomRoles.KillBattler, CustomRoleTypes.Neutral)
        { IsInitiallyAssignableCallBack = () => false });

    // キル数とシールドは、GM も含めて全員に見せる
    public KillBattler(PlayerControl player) : base(RoleInfo, player, () => HasTask.False) => CustomRoleManager.MarkOthers.Add(Mark);

    private static string Mark(PlayerControl seer, PlayerControl seen, bool isForMeeting)
        => isForMeeting ? "" : KillBattle.Mark((seen ?? seer).PlayerId);

    public bool CanUseKillButton() => KillBattle.CanKill(Player);
    public bool CanUseSabotageButton() => false;
    public bool CanUseImpostorVentButton() => KillBattle.VentAllowed;
    public float CalculateKillCooldown() => KillBattle.CooldownOf(Player.PlayerId);
    public override void ApplyGameOptions(IGameOptions opt) => opt.SetVision(true);

    // MOD 入りの人は画面の下に出すので、名前の所には出さない
    public override string GetLowerText(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false, bool isForHud = false)
        => isForMeeting || seer != Player || (seen ?? seer) != seer || !isForHud && seer.IsModClient() ? "" : KillBattle.StatusText(seer, isForHud);

    public override string GetProgressText(bool comms = false, bool GameLog = false)
        => GameLog && KillBattle.Players.TryGetValue(Player.PlayerId, out var data)
            ? $"<color=#ffd84d>({string.Format(Translator.GetString("KillBattleResult"), data.Kills, data.Deaths)})</color>" : "";

    internal void Sync()
    {
        using var sender = CreateSender(SendOption.Reliable);
        KillBattle.Write(sender.Writer, Player.PlayerId);
    }

    public override void ReceiveRPC(MessageReader reader) => KillBattle.Read(reader, Player.PlayerId);
}
