using System.Collections.Generic;
using System.Linq;

using TownOfHost.Roles.Core;

namespace TownOfHost.Modules;

// 設定が、初期値ではなく全部いちばん低い値(0番)になってしまうのを防ぐ・直す
// 前の版では、コピーした設定の文字列に「0番の項目」を書かなかったので、
// 文字列を作った後に増えた役(文字列に1つも出てこない)まで、読み込むと全部0番になっていた
internal static class OptionDefaults
{
    /// <summary>「書いていない項目は初期値」という新しい書き方の印。設定の番号としては使わない</summary>
    internal const int MarkerId = 100_000_000;

    /// <summary>どの役の設定か。役の出る確率の項目だけは、親ではなく自分の役として持っている</summary>
    static CustomRoles RoleOf(OptionItem option) => option.ParentRole != CustomRoles.NotAssigned ? option.ParentRole : option.CustomRole;

    /// <summary>文字列に書かないと元に戻せない項目か</summary>
    internal static bool MustWrite(OptionItem option, int value)
        => value != 0 || option.DefaultValue != 0 || ShellOptionIds.IsRecoveredOption(option.Id);

    /// <summary>文字列に1つでも項目が書いてある役</summary>
    internal static HashSet<CustomRoles> RolesIn(IReadOnlyDictionary<int, int> parsed)
        => OptionItem.AllOptions.Where(option => parsed.ContainsKey(option.Id)).Select(RoleOf).ToHashSet();

    /// <summary>文字列に書いていない項目の値</summary>
    internal static int MissingValue(OptionItem option, bool marked, HashSet<CustomRoles> written)
    {
        if (marked || ShellOptionIds.IsRecoveredOption(option.Id)) return option.DefaultValue;
        // 前の書き方: 役がまるごと無いなら、文字列を作った時にまだ無かった役
        return RoleOf(option) != CustomRoles.NotAssigned && !written.Contains(RoleOf(option)) ? option.DefaultValue : 0;
    }

    /// <summary>設定画面の「初期値に戻す」で戻す項目か。100万番からは一般の設定と新しい役が混ざっているので、役の設定だけ戻す</summary>
    internal static bool IsResettable(OptionItem option)
        => option.Id > 0 && option.Id is not 2 and not 3
        && (option.Id < 1_000_000 || (!option.IsSingleValue && RoleOf(option) != CustomRoles.NotAssigned));

    /// <summary>前の版の読み込みで全部0番になった役の設定を、初期値に戻す。わざと0番にした物と区別できないので、1つの保存ファイルに1回だけ使う</summary>
    /// <returns>直した役</returns>
    internal static List<CustomRoles> RepairZeroed()
    {
        var repaired = new List<CustomRoles>();
        foreach (var group in OptionItem.AllOptions
            .Where(option => !option.IsSingleValue && option.DefaultValue != 0 && RoleOf(option) != CustomRoles.NotAssigned)
            .GroupBy(RoleOf))
        {
            var options = group.ToArray();
            // ON/OFFが1つだけの役は、自分でOFFにしただけかもしれないので触らない
            if (options.Length == 1 && options[0] is BooleanOptionItem) continue;
            for (var preset = 0; preset < OptionItem.NumPresets; preset++)
            {
                // 一括設定が上書きしたキルクールダウンは、0番でなくても壊れていない印にはならない。値はそのまま残す
                var zeroed = options.Where(option => !BatchKillCooldown.Overwrote(option, preset)).ToArray();
                if (zeroed.Length == 0 || zeroed.Any(option => option.AllValues[preset] != 0)) continue;
                if (zeroed.Length < options.Length && zeroed.Length == 1 && zeroed[0] is BooleanOptionItem) continue;
                foreach (var option in zeroed) option.AllValues[preset] = option.DefaultValue;
                if (!repaired.Contains(group.Key)) repaired.Add(group.Key);
            }
        }
        return repaired;
    }
}
