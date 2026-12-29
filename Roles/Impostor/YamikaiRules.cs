using System.Collections.Generic;
using System.Linq;

namespace TownOfHost.Roles.Impostor;

/// <summary>闇飼いの計算だけの部分。ゲーム本体には触らないので、tests/Yamikai.Tests でそのまま試せる</summary>
public static class YamikaiRules
{
    /// <summary>復活させる人を、新しい死体から順に選ぶ</summary>
    /// <param name="deaths">死んだ順 (後ろほど新しい)。載っていない死体は一番古いものとして扱う</param>
    public static List<byte> Choose(IEnumerable<byte> bodies, List<byte> deaths, int max)
        => bodies.OrderByDescending(id => deaths.IndexOf(id)).ThenBy(id => id).Take(max).ToList();
}
