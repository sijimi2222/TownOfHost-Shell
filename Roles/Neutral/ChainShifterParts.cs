using System.Collections.Generic;
using System.Linq;

namespace TownOfHost.Roles.Neutral;

// チェインシフターの計算だけの部分。ゲーム本体には触らないので、tests/ChainShifter.Tests でそのまま試せる

/// <summary>役を交換する時</summary>
public enum ChainShiftWhen : byte { Now, MeetingStart, MeetingEnd }

public static class ChainShifterRules
{
    // 変更方法の並び: 0 キル、1 投票、2 両方
    public static bool UsesKill(int method) => method is 0 or 2;
    public static bool UsesVote(int method) => method is 1 or 2;

    // 変更タイミングの並び。キルは 即時/会議始め/会議終わり、投票は 即時/会議終わり
    public static ChainShiftWhen KillWhen(int index) => (ChainShiftWhen)index;
    public static ChainShiftWhen VoteWhen(int index) => index == 0 ? ChainShiftWhen.Now : ChainShiftWhen.MeetingEnd;

    /// <summary>この投票を、役を交換する相手選びとして使うか。1回の会議で1回だけ</summary>
    /// <param name="elapsed">投票できるようになってからの秒数</param>
    public static bool PicksByVote(float elapsed, float limit, bool picked, byte me, byte votedFor)
        => !picked && elapsed <= limit && votedFor != me && votedFor < 253;

    /// <summary>キルボタンの届く距離(短い/普通/長い)のうち、設定の範囲に足りる一番短い物</summary>
    public static int KillDistanceIndex(float range, IReadOnlyList<float> distances)
    {
        for (var i = 0; i < distances.Count; i++)
            if (distances[i] >= range) return i;
        return distances.Count - 1;
    }
}

/// <summary>近くにいた時間。離れると最初から数え直す</summary>
public sealed class ChainShifterProximity
{
    readonly Dictionary<byte, float> times = new();
    readonly HashSet<byte> ready = new();
    public IReadOnlyCollection<byte> Ready => ready;
    public bool IsReady(byte id) => ready.Contains(id);

    /// <returns>交換できる人が増えたか減ったか</returns>
    public bool Update(byte id, bool near, float deltaTime, float need)
    {
        if (!near)
        {
            times.Remove(id);
            return ready.Remove(id);
        }
        times.TryGetValue(id, out var time);
        times[id] = time += deltaTime;
        return time >= need && ready.Add(id);
    }

    /// <summary>いなくなった人を消す</summary>
    public bool Keep(ICollection<byte> ids)
    {
        foreach (var id in times.Keys.Where(id => !ids.Contains(id)).ToArray()) times.Remove(id);
        return ready.RemoveWhere(id => !ids.Contains(id)) > 0;
    }

    public void Set(IEnumerable<byte> ids)
    {
        Clear();
        ready.UnionWith(ids);
    }

    public void Clear()
    {
        times.Clear();
        ready.Clear();
    }
}
