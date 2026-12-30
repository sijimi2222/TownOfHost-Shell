using System;
using System.Collections.Generic;

namespace TownOfHost.Roles.AddOns.Common;

// ギャンブルガードの抽選。ゲーム本体に触らないので、tests/GambleGuard.Tests でそのまま試せる
internal static class GambleGuardRules
{
    /// <summary>ガードが貫通されたか。キルパワーの数だけ抽選し、1回でも当たれば貫通</summary>
    /// <param name="next">0以上、指定した数未満の乱数</param>
    internal static bool Pierced(int percent, int killPower, Func<int, int> next)
    {
        for (var i = 0; i < Math.Max(1, killPower); i++)
            if (next(100) < percent) return true;
        return false;
    }

    /// <summary>候補から重ならないように最大 count 人を選ぶ。足りなければいる分だけ</summary>
    internal static List<T> Pick<T>(IEnumerable<T> candidates, int count, Func<int, int> next)
    {
        var rest = new List<T>(candidates);
        var picked = new List<T>();
        while (picked.Count < count && rest.Count > 0)
        {
            var index = next(rest.Count);
            picked.Add(rest[index]);
            rest.RemoveAt(index);
        }
        return picked;
    }
}
