using System;

namespace TownOfHost.Modules;

// 投票から数十秒後の退出を調べる。通常の10秒の記録とは別に、名前や本文を持たない秒単位の集計だけ残す。
// 呼び出し側の SendTrafficRecorder.gate で保護する。
internal sealed class VoteTrafficWindow
{
    private struct Bucket
    {
        public int Sent, Reliable, Empty, Received, Bytes, Largest;
    }

    private readonly Bucket[] seconds = new Bucket[75];
    private double started = double.NaN;

    internal void Reset() => started = double.NaN;

    internal void Begin(double now)
    {
        Array.Clear(seconds);
        started = now;
    }

    internal void Record(double now, bool received, bool reliable, bool empty, int bytes)
    {
        var elapsed = now - started;
        if (!(elapsed >= 0 && elapsed < seconds.Length)) return;
        ref var bucket = ref seconds[(int)elapsed];
        if (received) { bucket.Received++; return; }
        bucket.Sent++;
        if (reliable) bucket.Reliable++;
        if (empty) bucket.Empty++;
        bucket.Bytes += bytes;
        bucket.Largest = Math.Max(bucket.Largest, bytes);
    }

    internal string Describe(double firstExit)
    {
        var elapsed = firstExit - started;
        if (!(elapsed >= 1 && elapsed <= seconds.Length)) return null;
        // 退出した秒は後始末の送信が混ざるため除外。直前の詳細は従来の10秒記録で見る。
        int complete = (int)elapsed;
        int peak = 0, reliablePeak = 0, largest = 0, empty = 0, silent = 0;
        for (int i = 0; i < complete; i++)
        {
            ref var bucket = ref seconds[i];
            if (bucket.Sent > seconds[peak].Sent) peak = i;
            if (bucket.Reliable > seconds[reliablePeak].Reliable) reliablePeak = i;
            largest = Math.Max(largest, bucket.Largest);
            empty += bucket.Empty;
            if (bucket.Received == 0) silent++;
        }
        var first = seconds[0];
        return $"vote_ms={(int)Math.Round(elapsed * 1000)} whole_s={complete} first_s={first.Sent}n/{first.Bytes}B rel={first.Reliable} " +
            $"peak={seconds[peak].Sent}@{peak}s rel_peak={seconds[reliablePeak].Reliable}@{reliablePeak}s " +
            $"max_bytes={largest} empty={empty} no_rx_s={silent}";
    }
}
