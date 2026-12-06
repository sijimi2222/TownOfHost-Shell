using AmongUs.GameOptions;

namespace TownOfHost.Roles.Crewmate;

/// <summary>
/// タスクモードと能力モードを切り替えるクルー(ジェイラー・ポリスなど)用。
/// 能力モード中は本人視点の役職がインポスター/ファントムになっているため、そのまま死ぬと
/// 本人がインポスターのゴーストになり、霊界でタスクができない。
/// 死亡時にタスクモードへ戻し、クルーのゴーストに直す。
/// (サボ可能役職をインポスターゴーストにする "Fix sabotage" と同じ考え方)
/// </summary>
internal static class CrewModeSwitchGhost
{
    internal static void RestoreTaskGhost(PlayerControl player)
    {
        if (player == null || AmongUsClient.Instance == null || !AmongUsClient.Instance.AmHost) return;
        var role = player.GetCustomRole();
        _ = new LateTask(() =>
        {
            if (player == null || player.Data == null || player.Data.Disconnected || player.IsAlive()) return;
            // 役職が変わった・幽霊役職になった場合は触らない
            if (player.GetCustomRole() != role || player.IsGhostRole()) return;
            if (player.Data.Role?.Role is RoleTypes.GuardianAngel or RoleTypes.SpiritGuide) return;
            if (GameStates.CalledMeeting || GameStates.IsMeeting || !GameStates.InGame || AntiBlackout.IsSet
                || CustomWinnerHolder.WinnerTeam != CustomWinner.Default) return;

            Logger.Info($"{player.GetNameWithRole().RemoveHtmlTags()}: 能力モードで死亡したためクルーのゴーストに変更", "CrewModeSwitchGhost");
            player.RpcSetRole(RoleTypes.CrewmateGhost, true);
        }, 0.5f, "CrewModeSwitchGhost", true);
    }
}
