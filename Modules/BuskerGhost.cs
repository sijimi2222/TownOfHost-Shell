using System.Collections.Generic;
using AmongUs.GameOptions;
using UnityEngine;
using TownOfHost.Roles.Core;

namespace TownOfHost.Modules;

// バスカー(クルー)の幽霊化・復帰の部品。
// EKN(EndKnot, GPL v3) の Astral(日本語名「バスカー」、元は EHR の Astral) から移植。
//   幽霊化: 全員に対して役職を守護天使(GuardianAngel)にする(生きたまま幽霊の姿になる)。
//   復帰  : 見る人ごとに、本来の役職の見え方へ戻す。EHR は RoleMap を使うが、TOH-Shell には
//           RoleMap が無いので、会議明けの役職の戻し(AntiBlackout.ResetSetRole)と同じ規則で決める。
internal sealed class BuskerGhost
{
    private readonly PlayerControl player;
    // キル役職か(戻った時にキルクールを立て直す)。クルーのバスカーは false
    private readonly bool killer;
    private float endAt = -1f;
    private int lastShownSec = -1;

    public BuskerGhost(PlayerControl player, bool killer = true)
    {
        this.player = player;
        this.killer = killer;
    }

    public bool IsGhost => endAt >= 0f;
    public int SecondsLeft => IsGhost ? Mathf.Max(0, Mathf.CeilToInt(endAt - Time.time)) : 0;

    // 幽霊になる(ホストのみ)
    public void Become(float duration)
    {
        if (!AmongUsClient.Instance.AmHost || player == null || !player.IsAlive() || IsGhost) return;
        endAt = Time.time + duration;
        lastShownSec = -1;
        player.RpcSetRole(RoleTypes.GuardianAngel, true);
        player.GetPlayerState().NowRoleType = RoleTypes.GuardianAngel;
        player.MarkDirtySettings();
        _ = new LateTask(() => { if (IsGhost) player.RpcResetAbilityCooldown(); }, 0.2f, "Busker.GhostCooldown", true);
        UtilsNotifyRoles.NotifyRoles(SpecifySeer: player);
    }

    // 毎フレーム。時間切れなら復帰。残り秒の表示を更新する必要があれば true
    public bool Tick()
    {
        if (!IsGhost) return false;
        if (Time.time >= endAt)
        {
            Restore(false);
            return false;
        }
        var sec = SecondsLeft;
        if (sec == lastShownSec) return false;
        lastShownSec = sec;
        return true;
    }

    // 元の姿に戻す。会議開始時(onMeeting)は役職の見え方だけ戻し、残りは会議明けの一括処理に任せる
    public void Restore(bool onMeeting)
    {
        if (!IsGhost) return;
        endAt = -1f;
        if (!AmongUsClient.Instance.AmHost || player == null || !player.IsAlive()) return;

        RestoreRoleForEveryone();
        if (onMeeting) return;

        player.SyncSettings();
        if (killer) player.ResetKillCooldown();
        _ = new LateTask(() =>
        {
            if (player == null || !player.IsAlive()) return;
            if (killer) player.SetKillCooldown(delay: true);
            player.RpcResetAbilityCooldown();
        }, 0.2f, "Busker.Revive", true);
        UtilsNotifyRoles.NotifyRoles(SpecifySeer: player);
        UtilsNotifyRoles.NotifyRoles();

        // 幽霊中は壁を抜けられるので、立てない場所で戻ったら一番近いベントかスポーン地点へ移す
        Vector2 pos = player.GetTruePosition();
        if (!HermitWarp.IsStandable(pos) || !HermitWarp.IsReachable(pos, HermitWarp.FloorAnchors(player))) player.RpcSnapToForced(ClosestSafePoint(pos));
    }

    // 見る人ごとの役職の見え方を戻す(AntiBlackout.ResetSetRole の規則のうち、生存中の対象1人分)
    void RestoreRoleForEveryone()
    {
        var info = player.GetCustomRole().GetRoleInfo();
        var baseRole = info?.BaseRoleType.Invoke() ?? RoleTypes.Crewmate;
        bool targetDesync = info?.IsDesyncImpostor ?? false;
        foreach (var seer in PlayerCatch.AllPlayerControls)
        {
            if (seer == null || seer.Data == null || seer.Data.Disconnected) continue;
            int clientId = seer.GetClientId();
            if (clientId == -1) continue;
            RoleTypes role;
            if (seer.PlayerId == player.PlayerId)
                role = player.GetRoleClass()?.AfterMeetingRole ?? baseRole;
            else
            {
                bool seerDesync = seer.GetCustomRole().GetRoleInfo()?.IsDesyncImpostor ?? false;
                role = targetDesync || seerDesync ? RoleTypes.Crewmate : baseRole;
            }
            player.RpcSetRoleDesync(role, clientId);
        }
        player.GetPlayerState().NowRoleType = player.GetRoleClass()?.AfterMeetingRole ?? baseRole;
    }

    static Vector2 ClosestSafePoint(Vector2 from)
    {
        var candidates = new List<Vector2>();
        if (ShipStatus.Instance?.AllVents != null)
            foreach (var vent in ShipStatus.Instance.AllVents)
                if (vent != null) candidates.Add(vent.transform.position);
        RandomSpawn.SpawnMap map = Main.NormalOptions.MapId switch
        {
            0 => new RandomSpawn.SkeldSpawnMap(),
            1 => new RandomSpawn.MiraHQSpawnMap(),
            2 => new RandomSpawn.PolusSpawnMap(),
            4 => new RandomSpawn.AirshipSpawnMap(),
            5 => new RandomSpawn.FungleSpawnMap(),
            _ => null
        };
        if (map != null) candidates.AddRange(map.Positions.Values);
        var best = from;
        float bestDist = float.MaxValue;
        foreach (var c in candidates)
        {
            float d = Vector2.Distance(from, c);
            if (d < bestDist) { bestDist = d; best = c; }
        }
        return best;
    }
}
