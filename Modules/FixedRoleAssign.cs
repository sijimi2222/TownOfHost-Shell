using System.Collections.Generic;
using System.Linq;
using System.Text;
using AmongUs.GameOptions;
using TownOfHost.Roles.Core;

namespace TownOfHost.Modules;

/// <summary>
/// 開発用: 「次の1試合だけ、この人をこの役職にする」指定(/debug setrole)。
/// TOHhmデバッグモードのホスト本人だけが使える。試合が始まると指定は消える(本番に残らないように)。
/// 割り当ては、もとからある「ホストの役職固定(/cr)」と同じやり方で、ほかの人にも使えるようにしたもの。
/// </summary>
public static class FixedRoleAssign
{
    sealed class Entry
    {
        public CustomRoles Role;
        public string Key;   // 指定した時の人(フレンドコード、無ければ名前)。抜けて別の人が同じIDに入った時は使わない
        public string Name;
    }

    static readonly Dictionary<byte, Entry> pending = new();

    public static bool HasAny => pending.Count > 0;

    static string KeyOf(PlayerControl pc)
    {
        var fc = pc?.Data?.FriendCode;
        return string.IsNullOrEmpty(fc) ? pc?.Data?.PlayerName ?? "" : fc;
    }

    /// <summary>指定できるか。ホスト以外には、見え方をずらす必要がある役職(第三陣営のキル役職など)は指定できない</summary>
    public static bool CanFix(PlayerControl target, CustomRoles role, out string reason)
    {
        reason = "";
        if (role.IsAddOn() || role.IsGhostRole() || role.IsLovers() || role is CustomRoles.NotAssigned or CustomRoles.GM)
        {
            reason = "属性・幽霊役職・ラバーズは指定できないよ";
            return false;
        }
        if (target == null || target.IsTestBot())
        {
            reason = "そのIDの人がいないよ";
            return false;
        }
        if (target.AmOwner) return true;
        var info = role.GetRoleInfo();
        if (info == null) return true;
        var baseRole = info.BaseRoleType.Invoke();
        var impostorBase = baseRole is RoleTypes.Impostor or RoleTypes.Shapeshifter or RoleTypes.Phantom or RoleTypes.Viper;
        if (info.IsDesyncImpostor || info.IsCantSeeTeammates || (impostorBase && !role.IsImpostor()))
        {
            reason = "この役職は見え方を人ごとに変える必要があるので、ホスト以外には指定できないよ";
            return false;
        }
        return true;
    }

    public static void Set(PlayerControl target, CustomRoles role)
        => pending[target.PlayerId] = new Entry { Role = role, Key = KeyOf(target), Name = target.Data?.PlayerName ?? "" };

    public static bool Remove(byte playerId) => pending.Remove(playerId);
    public static void Clear() => pending.Clear();

    public static string Describe()
    {
        if (pending.Count == 0) return "役職の指定はないよ";
        var sb = new StringBuilder("次の試合の役職の指定:");
        foreach (var (id, e) in pending.OrderBy(x => x.Key))
            sb.Append('\n').Append($"{id}: {e.Name} => {Utils.ColorString(UtilsRoleText.GetRoleColor(e.Role), Translator.GetString($"{e.Role}"))}");
        return sb.ToString();
    }

    /// <summary>
    /// 試合開始時(ホストの役職固定と同じ場所)に呼ぶ。指定どおりに役職を付け、ランダムの割り当てから外す。
    /// 使った指定はすべて消す(次の1試合だけ有効)。
    /// </summary>
    public static void Apply(List<PlayerControl> allPlayers)
    {
        if (pending.Count == 0) return;
        foreach (var (id, e) in pending.ToList())
        {
            var pc = allPlayers.FirstOrDefault(p => p != null && p.PlayerId == id);
            if (pc == null || KeyOf(pc) != e.Key)
            {
                Logger.Warn($"役職の指定 {id}:{e.Name} => {e.Role} は、その人がいないので使わなかった", nameof(FixedRoleAssign));
                continue;
            }
            if (!CanFix(pc, e.Role, out var reason))
            {
                Logger.Warn($"役職の指定 {id}:{e.Name} => {e.Role} は使えなかった ({reason})", nameof(FixedRoleAssign));
                continue;
            }
            allPlayers.Remove(pc);
            // 役職のクラスはあとの CreateInstance() で作られるので、ここでは記録だけ(ここで作ると二重になる)
            PlayerState.GetByPlayerId(pc.PlayerId).SetMainRole(e.Role);
            pc.RpcSetRole(e.Role.GetRoleInfo()?.BaseRoleType.Invoke() ?? RoleTypes.Crewmate, Main.SetRoleOverride && GameModeManager.IsStandardClass());
            // バニラの割り当てに入らないようにする(ホストの役職固定と同じ。あとで全員の死亡フラグは戻される)
            pc.Data.IsDead = true;
            Logger.Info($"役職の指定: {pc.Data?.GetLogPlayerName()} = {e.Role}", nameof(FixedRoleAssign));
        }
        pending.Clear();
    }
}
