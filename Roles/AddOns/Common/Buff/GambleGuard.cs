using System.Collections.Generic;
using System.Linq;

using TownOfHost.Roles.Core;
using static TownOfHost.Options;

namespace TownOfHost.Roles.AddOns.Common;

/// <summary>
/// ギャンブルガード(Shellオリジナル): ふつうのキルを何度でも防ぐ。
/// ただし一定確率でガードが貫通され、その時は設定した人数を道連れにして死ぬ。キルパワーの数だけ貫通の抽選をする。
/// ほかのガードも持っている時は、そちらを先に使う(タフガイと同じ)
/// </summary>
public static class GambleGuard
{
    private const int Id = 93800;
    public static string SubRoleMark => Utils.ColorString(UtilsRoleText.GetRoleColor(CustomRoles.GambleGuard), "Gg");
    public static List<byte> playerIdList = new();
    static OptionItem OptionPierceChance, OptionDragCount, OptionDragImpostor, OptionDragMadmate, OptionDragCrewmate, OptionDragNeutral, OptionOnExile;
    /// <summary>貫通されたキル。本当に死んだ時だけ道連れにするので、キルが決まるまで覚えておく</summary>
    static readonly Dictionary<byte, MurderInfo> pierced = new();

    public static void SetupCustomOption()
    {
        SetupRoleOptions(Id, TabGroup.Addons, CustomRoles.GambleGuard, fromtext: UtilsOption.GetFrom(From.TownOfHost_Shell));
        AddOnsAssignData.Create(Id + 10, CustomRoles.GambleGuard, true, true, true, true);
        ObjectOptionitem.Create(Id + 57, "AddonOption", true, "", TabGroup.Addons).SetOptionName(() => "Role Option").SetSubRoleOptionItem(CustomRoles.GambleGuard);
        OptionPierceChance = IntegerOptionItem.Create(Id + 50, "GambleGuardPierceChance", new(1, 100, 1), 5, TabGroup.Addons, false).SetSubRoleOptionItem(CustomRoles.GambleGuard).SetValueFormat(OptionFormat.Percent);
        OptionDragCount = IntegerOptionItem.Create(Id + 51, "GambleGuardDragCount", new(0, 14, 1), 3, TabGroup.Addons, false).SetSubRoleOptionItem(CustomRoles.GambleGuard).SetValueFormat(OptionFormat.Players);
        OptionDragImpostor = Toggle(52, "GambleGuardDragImpostor", true);
        OptionDragMadmate = Toggle(53, "GambleGuardDragMadmate", true);
        OptionDragCrewmate = Toggle(54, "GambleGuardDragCrewmate", true);
        OptionDragNeutral = Toggle(55, "GambleGuardDragNeutral", true);
        OptionOnExile = Toggle(56, "GambleGuardOnExile", false);
    }
    static OptionItem Toggle(int id, string name, bool value)
        => BooleanOptionItem.Create(Id + id, name, value, TabGroup.Addons, false).SetSubRoleOptionItem(CustomRoles.GambleGuard);

    public static void Init() { playerIdList = new(); pierced.Clear(); }
    public static void Add(byte playerId) { if (!playerIdList.Contains(playerId)) playerIdList.Add(playerId); }

    static int Random(int max) => IRandom.Instance.Next(max);

    /// <summary>キル判定(ほかのガードを使い切った後に呼ばれる)。防いだら true</summary>
    public static bool TryGuard(MurderInfo info)
    {
        var target = info.AttemptTarget;
        if (target == null || !target.Is(CustomRoles.GambleGuard)) return false;
        pierced.Remove(target.PlayerId);
        var through = GambleGuardRules.Pierced(OptionPierceChance.GetInt(), info.KillPower, Random);
        if (through) pierced[target.PlayerId] = info;
        Logger.Info($"{target.Data?.GetLogPlayerName()} キルパワー{info.KillPower} => {(through ? "貫通" : "防いだ")}", nameof(GambleGuard));
        return !through;
    }

    /// <summary>キルされた後: 貫通されたキルなら、設定した人数を道連れにする</summary>
    public static void OnMurdered(MurderInfo info)
    {
        var owner = info.AttemptTarget;
        if (owner == null || !pierced.Remove(owner.PlayerId, out var kill) || !ReferenceEquals(kill, info)) return;
        foreach (var victim in Choose(owner))
        {
            Logger.Info($"{owner.Data?.GetLogPlayerName()} の道連れ: {victim.Data?.GetLogPlayerName()}", nameof(GambleGuard));
            // その場で倒れるよう、見た目は自分で自分をキルした形にする
            CustomRoleManager.OnCheckMurder(owner, victim, victim, victim, true, true, deathReason: CustomDeathReason.Revenge);
        }
    }

    /// <summary>追放された時: 設定がONなら、抽選なしで設定した人数を道連れにする</summary>
    public static byte[] OnExile(PlayerControl owner, CustomDeathReason reason)
    {
        if (reason != CustomDeathReason.Vote || owner == null || !owner.Is(CustomRoles.GambleGuard) || !OptionOnExile.GetBool()) return System.Array.Empty<byte>();
        var victims = Choose(owner);
        foreach (var victim in victims)
        {
            Logger.Info($"{owner.Data?.GetLogPlayerName()} の追放の道連れ: {victim.Data?.GetLogPlayerName()}", nameof(GambleGuard));
            victim.SetRealKiller(owner);
        }
        return victims.Select(victim => victim.PlayerId).ToArray();
    }

    static List<PlayerControl> Choose(PlayerControl owner)
        => GambleGuardRules.Pick(PlayerCatch.AllAlivePlayerControls.Where(pc => pc != owner && !pc.Is(CustomRoles.GM)
            && !Main.AfterMeetingDeathPlayers.ContainsKey(pc.PlayerId) && CanDrag(pc)), OptionDragCount.GetInt(), Random);
    static bool CanDrag(PlayerControl pc)
        => (pc.Is(CustomRoleTypes.Impostor) && OptionDragImpostor.GetBool())
        || (pc.Is(CustomRoleTypes.Madmate) && OptionDragMadmate.GetBool())
        || (pc.Is(CustomRoleTypes.Crewmate) && OptionDragCrewmate.GetBool())
        || (pc.Is(CustomRoleTypes.Neutral) && OptionDragNeutral.GetBool());
}
