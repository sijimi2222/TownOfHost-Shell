using System;
using System.Collections.Generic;
using System.Linq;

using TownOfHost.Roles.Core;
using TownOfHost.Roles.Core.Interfaces;

namespace TownOfHost;

/// <summary>
/// 専用のキルクール設定を持っていなかったインポスター役に付ける「キルクール」。
/// OFF なら今までどおり(ふつうは部屋の共通のキルクール)、0〜180秒ならその秒数にする。
/// ID は 8_100_000 + 役職のRole ID。初期キルクール(8_000_000 台)と同じ決め方
/// </summary>
public static class RoleKillCooldownOption
{
    private const int IdBase = 8_100_000;

    /// <summary>付ける役。自分でキルクールの設定を持つ役は入れない(同じ設定が2つ並ぶ)</summary>
    internal static readonly HashSet<CustomRoles> Targets = new()
    {
        CustomRoles.Administer, CustomRoles.AntiReporter, CustomRoles.Archer, CustomRoles.Bomber, CustomRoles.BountyHunter,
        CustomRoles.ChargeKiller, CustomRoles.EvilGuesser, CustomRoles.EvilHacker, CustomRoles.EvilLinker, CustomRoles.EvilMoving,
        CustomRoles.EvilStandMaster, CustomRoles.EvilTracker, CustomRoles.Evilgambler, CustomRoles.FireWorks, CustomRoles.Insider,
        CustomRoles.Magician, CustomRoles.Mole, CustomRoles.NekoKabocha, CustomRoles.Penguin, CustomRoles.ProgressKiller,
        CustomRoles.SelfBomber, CustomRoles.ShapeKiller, CustomRoles.ShapeMaster, CustomRoles.SmokeMaker, CustomRoles.Sniper,
        CustomRoles.Spider, CustomRoles.Stealth, CustomRoles.StepBomber, CustomRoles.Swooper, CustomRoles.Tairou,
        CustomRoles.Teleporter, CustomRoles.TimeSleeper, CustomRoles.Warlock, CustomRoles.Witch, CustomRoles.Yamikai,
        CustomRoles.EvilFukubukuro, CustomRoles.MochiMaker, CustomRoles.JoyaBell,
    };

    private static readonly Dictionary<Type, OptionItem> ByClass = new();

    public static void Create(SimpleRoleInfo roleInfo)
    {
        // ここで失敗しても、ゲーム設定の読み込み全体は止めない
        try
        {
            if (roleInfo?.ClassType == null || !Targets.Contains(roleInfo.RoleName) || ByClass.ContainsKey(roleInfo.ClassType)) return;
            if (Options.CustomRoleSpawnChances == null || !Options.CustomRoleSpawnChances.TryGetValue(roleInfo.RoleName, out var parent)) return;
            var id = IdBase + (int)roleInfo.RoleName;
            if (OptionItem.AllOptions.Any(option => option.Id == id))
            {
                Logger.Warn($"{roleInfo.RoleName}のキルクールはIDが重なるため作りません(id={id})", "RoleKillCooldown");
                return;
            }
            // 名前を KillCooldown にすると、一括設定のキルクールもそのまま効く
            ByClass[roleInfo.ClassType] = new OffFloatOptionItem(id, "KillCooldown", roleInfo.Tab, 180f, 0.5f)
                .SetParent(parent)
                .SetParentRole(roleInfo.RoleName)
                .SetValueFormat(OptionFormat.Seconds);
        }
        catch (Exception e)
        {
            Logger.Warn($"{roleInfo?.RoleName}のキルクールを作れませんでした: {e.Message}", "RoleKillCooldown");
        }
    }

    /// <summary>その役のキルクール。設定が無いかOFFなら fallback</summary>
    public static float Resolve(IKiller killer, float fallback)
        => killer != null && ByClass.TryGetValue(killer.GetType(), out var option) && option.CurrentValue != 0 ? option.GetFloat() : fallback;
}
