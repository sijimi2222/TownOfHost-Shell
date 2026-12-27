using System;
using System.Linq;

using TownOfHost.Roles.Core;

namespace TownOfHost.Modules;

/// <summary>
/// 一括設定の「キルクールダウン」を、その陣営の全部の役に入れる。
/// ホストが設定画面で値を変えた時だけ使う。設定の値が変わるたびに入れていた頃は、
/// 参加者が設定を受け取った時や、ホストが設定を貼り付けた時にも動き、役ごとのキルクールダウンが上書きされていた
/// </summary>
internal static class BatchKillCooldown
{
    /// <summary>設定画面で項目を変えた後に呼ぶ。一括設定の項目でなければ何もしない</summary>
    internal static void Changed(OptionItem changed)
    {
        if (changed == null || (changed != Options.OptionAllImpostorKillCool && changed != Options.OptionAllNeutralKillCool)) return;
        if (!Options.OptionBatchSetting.GetBool()) return;

        var seconds = changed.GetFloat();
        foreach (var option in OptionItem.KillCoolOption.Where(option => SettingOf(option) == changed))
        {
            var index = NearestIndex(option, seconds);
            if (index >= 0) option.SetValue(index, false, false);
        }
        OptionItem.SyncAllOptions();
        OptionSaver.Save();
    }

    /// <summary>その役のキルクールダウンを決める一括設定。無ければ null</summary>
    static OptionItem SettingOf(OptionItem killCooldown)
        => killCooldown.ParentRole.IsImpostor() ? Options.OptionAllImpostorKillCool
        : killCooldown.ParentRole.IsNeutral() ? Options.OptionAllNeutralKillCool : null;

    /// <summary>前の版の一括設定が、値を上書きした跡か(設定の番号をそのまま入れていた)</summary>
    internal static bool Overwrote(OptionItem option, int preset)
        => OptionItem.KillCoolOption.Contains(option) && SettingOf(option) is OptionItem setting
        && setting.AllValues[preset] != 0 && setting.AllValues[preset] == option.AllValues[preset];

    /// <summary>その秒数にいちばん近い設定の番号。役ごとに刻みも上限も違うので、番号ではなく秒数で合わせる</summary>
    internal static int NearestIndex(OptionItem option, float seconds) => option switch
    {
        FloatOptionItem f => Nearest(seconds, f.Rule.MinValue, f.Rule.MaxValue, f.Rule.Step),
        IntegerOptionItem i => Nearest(seconds, i.Rule.MinValue, i.Rule.MaxValue, i.Rule.Step),
        _ => -1
    };

    static int Nearest(float seconds, float min, float max, float step)
        => (int)Math.Round((Math.Clamp(seconds, min, max) - min) / step);
}
