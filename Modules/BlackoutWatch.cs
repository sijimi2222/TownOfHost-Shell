using System;
using System.Collections.Generic;
using System.Linq;

namespace TownOfHost.Modules;

// 暗転した (黒い画面のまま動けない) 人の見張り。だれをいつ助けるかだけを決める。ゲームの部品は使わない (tests/BlackoutRescue.Tests)。
// 考え方と秒数は TownOfHost_L v10.0.6 の Modules/Net/BlackoutWatch.cs (GPL-3.0、
// https://github.com/haru03741-glitch/TownOfHost_L) を参考にした。
internal sealed class BlackoutWatch
{
    internal const float FirstQuiet = 25f;   // 試合の始め。イントロの長さが人ごとに違う
    internal const float Quiet = 20f;        // 会議の後
    internal const float AirshipExtra = 10f; // 湧く場所を選ぶ時間
    internal const float CrowdAfter = 11f;   // 試合の始めに、ほとんどの人が止まったままなら早く助ける
    internal const int CrowdMin = 3;
    internal const float ComplainDelay = 0.5f;
    internal const float Retry = 24f;        // 戻す演出が約11秒。それでも動かない時だけ、もう1回
    internal const float SettleAfterRescue = 14f;
    internal const float Settle = 2f;        // ターンの始めの、位置の移動を歩きと数えない
    internal const float StepSeconds = 0.4f;
    internal const int StepsNeeded = 3;
    internal const int MaxTries = 2;
    private static readonly string[] Words = { "暗転", "真っ暗", "まっくら", "真っ黒", "まっくろ", "ブラックアウト", "black screen", "blackscreen", "blackout" };

    private sealed class Seat { public float At, MoveFrom; public int Tries; }

    private readonly Dictionary<byte, Seat> waiting = new();
    private readonly Dictionary<byte, (float X, float Y, int Steps)> places = new();
    private readonly HashSet<byte> idle = new(); // 助けても動かなかった人。放置とみて、次に何か届くまで見張らない
    // エアシップで湧く場所が決まった時刻。黒い画面のまま止まっている人には場所を選ぶ画面が出ないので、これが届いた人の画面は動いている
    // (選ばずに時間切れになった人の分も届く。前は数えていなかったので、放置しているだけの人の画面まで戻していた 2026-12-31)
    private readonly Dictionary<byte, float> arrived = new();
    internal const float ArrivedBefore = 6f; // 見張りが始まる少し前に選び終わる人もいる。前の会議の始めに遅れて届いた物は数えない
    private const float OnlyIfAsked = float.MaxValue; // 時間では助けない。本人がチャットで訴えた時だけ
    private bool first = true;
    private int crowd;
    private float crowdAt, nextStep;

    internal bool Watching => waiting.Count > 0;
    internal bool Waits(byte id) => waiting.ContainsKey(id);

    /// <summary>みんなが動けるようになった時 (イントロや会議の後)</summary>
    internal void Begin(float now, IEnumerable<byte> players, bool airship)
    {
        waiting.Clear();
        places.Clear();
        nextStep = 0f;
        float quiet = (first ? FirstQuiet : Quiet) + (airship ? AirshipExtra : 0f);
        foreach (var id in players)
            if (!idle.Contains(id)) waiting[id] = new Seat { At = airship && arrived.TryGetValue(id, out var at) && now - at <= ArrivedBefore ? OnlyIfAsked : now + quiet, MoveFrom = now + Settle };
        arrived.Clear();
        crowd = first && !airship ? waiting.Count : 0; // エアシップは湧く場所を選ぶ時間が人ごとに違う
        crowdAt = now + CrowdAfter;
        first = false;
    }

    /// <summary>会議や試合の終わり</summary>
    internal void End()
    {
        foreach (var (id, seat) in waiting) if (seat.Tries > 0) idle.Add(id);
        waiting.Clear();
        crowd = 0;
    }

    /// <summary>動いている印 (タスク・キル・通報など) が届いた</summary>
    internal void Active(byte id)
    {
        idle.Remove(id);
        waiting.Remove(id);
    }

    internal void Forget(byte id) => waiting.Remove(id);
    /// <summary>エアシップで、本人の画面から湧く場所が届いた</summary>
    internal void Arrived(byte id, float now)
    {
        arrived[id] = now;
        if (!waiting.TryGetValue(id, out var seat)) return;
        if (seat.Tries > 0) waiting.Remove(id); // 助けた後に届いた。画面は戻っている
        else seat.At = OnlyIfAsked;
    }

    /// <summary>今は判断できない (足止めされている・乗り物の中など)</summary>
    internal void Postpone(byte id, float now)
    {
        if (waiting.TryGetValue(id, out var seat)) seat.At = Math.Max(seat.At, now + 5f);
    }

    /// <summary>チャット。黒い画面のままでも打てるので、動いている印にはしない。困っていると書いた人は早く助ける</summary>
    internal bool Chat(byte id, string text, float now)
    {
        idle.Remove(id);
        if (!waiting.TryGetValue(id, out var seat) || seat.Tries > 0 || !Complains(text)) return false;
        seat.At = Math.Min(seat.At, now + ComplainDelay);
        return true;
    }

    internal static bool Complains(string text)
        => !string.IsNullOrEmpty(text) && Words.Any(word => text.Contains(word, StringComparison.OrdinalIgnoreCase));

    /// <summary>歩いているかを見る時刻になったか</summary>
    internal bool StepDue(float now)
    {
        if (waiting.Count == 0 || now < nextStep) return false;
        nextStep = now + StepSeconds;
        return true;
    }

    /// <summary>位置を見る。少しずつ3回動いたら歩いている。一気に遠くへ行くのはワープ</summary>
    internal void Step(byte id, float x, float y, float now)
    {
        if (!waiting.TryGetValue(id, out var seat)) return;
        int steps = 0;
        if (now >= seat.MoveFrom && places.TryGetValue(id, out var before))
        {
            float moved = MathF.Sqrt((x - before.X) * (x - before.X) + (y - before.Y) * (y - before.Y));
            steps = before.Steps + (moved is > 0.15f and < 3f ? 1 : 0);
        }
        places[id] = (x, y, steps);
        if (steps >= StepsNeeded) Active(id);
    }

    /// <summary>今助ける人。1人ずつ返す。GaveUp は、2回助けても動かなかった人</summary>
    internal bool TryNext(float now, out byte id, out bool gaveUp)
    {
        if (crowd > 0 && now >= crowdAt)
        {
            int total = crowd;
            crowd = 0;
            if (waiting.Count >= CrowdMin && waiting.Count * 4 >= total * 3)
                foreach (var seat in waiting.Values) if (seat.Tries == 0) seat.At = Math.Min(seat.At, now);
        }
        id = 0;
        gaveUp = false;
        foreach (var (player, seat) in waiting.OrderBy(pair => pair.Value.At).ThenBy(pair => pair.Key))
        {
            if (now < seat.At) return false;
            id = player;
            if (seat.Tries < MaxTries) return true;
            gaveUp = true;
            idle.Add(player);
            waiting.Remove(player);
            return true;
        }
        return false;
    }

    /// <summary>助けた</summary>
    internal int Rescued(byte id, float now)
    {
        if (!waiting.TryGetValue(id, out var seat)) return 0;
        seat.At = now + Retry;
        seat.MoveFrom = now + SettleAfterRescue;
        return ++seat.Tries;
    }
}
