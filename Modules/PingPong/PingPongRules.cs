using System;
using System.Collections.Generic;

namespace TownOfHost.Modules.PingPong;

// ロビーの卓球台の決まり (2026-12-28 ユーザー指示)。球の動き・審判・CPU だけで、画面にも通信にも触らない (tests/PingPong.Tests)。
// 台の上の場所: x = 横 (台の真ん中が0)、y = 台からの高さ、z = 奥行き。席0 が z=0 の側、席1 が z=Length の側。

/// <summary>1回打った球。どこからどこへ何秒で届くかだけで、途中の動きは全部決まる (通信はこれだけで足りる)</summary>
public readonly record struct Shot(int Side, int Number, float From, float To, float Time);

public enum Phase : byte { Empty, Serve, Rally, Over }

/// <summary>審判が知らせる今の様子</summary>
public readonly record struct TableState(byte Seat0, byte Seat1, byte Score0, byte Score1, byte Server, Phase Phase, ushort Number, ushort Rally)
{
    public byte Seat(int side) => side == 0 ? Seat0 : Seat1;
    public int Score(int side) => side == 0 ? Score0 : Score1;
    public int SideOf(byte player) => player == PingPongRules.Nobody ? -1 : Seat0 == player ? 0 : Seat1 == player ? 1 : -1;
    public bool Full => Seat0 != PingPongRules.Nobody && Seat1 != PingPongRules.Nobody;
}

public static class PingPongRules
{
    public const byte Nobody = byte.MaxValue, Cpu = 254;
    public const float HalfWidth = 0.78f, Length = 2.74f, NetHeight = 0.17f, BallRadius = 0.046f;
    public const int Goal = 5;
    /// <summary>ラケットを合わせられる幅と、少し遅れても返せる時間</summary>
    public const float Reach = 0.3f, Late = 0.16f;
    /// <summary>狙える横の端</summary>
    public const float Edge = 0.62f;
    /// <summary>打つ所は台の端から少し外</summary>
    public const float Outside = 0.12f;

    private const float Bounce = 0.738f, Start = 0.22f, End = 0.24f, Arc = 0.25f;

    /// <summary>打ってから time 秒後の球の場所。届いた後は、そのまま後ろへ落ちていく</summary>
    public static (float X, float Y, float Z) Ball(Shot shot, float time)
    {
        float u = Math.Max(0f, time / shot.Time);
        float x = shot.From + (shot.To - shot.From) * u, z = -Outside + (Length + Outside * 2f) * u, y;
        if (u < Bounce)
        {
            float r = u / Bounce;
            y = Start * (1f - r) + 4f * Arc * r * (1f - r);
        }
        else if (u <= 1f)
        {
            float r = (u - Bounce) / (1f - Bounce);
            y = End * r + 0.24f * r * (1f - r);
        }
        else y = End - 2.6f * (u - 1f) * (u - 1f) - 0.5f * (u - 1f);
        return (x, y, shot.Side == 0 ? z : Length - z);
    }

    /// <summary>台で弾む時刻 (音を鳴らす)</summary>
    public static float BounceTime(Shot shot) => shot.Time * Bounce;

    /// <summary>ラケットが球に届くか</summary>
    public static bool Touches(Shot shot, float paddle) => Math.Abs(shot.To - paddle) <= Reach;

    /// <summary>これより速く動かしたら「振った」と見る (1秒に何メートルか)</summary>
    public const float SwingSpeed = 0.9f;

    /// <summary>返す球を決める。振った向きへ飛び、速く振るほど速い球になる。振らずに当てただけなら、当たった所でゆるく左右に分かれる</summary>
    public static Shot Return(int side, int number, float ball, float paddle, float swingX, float swingY, int rally)
    {
        float speed = MathF.Sqrt(swingX * swingX + swingY * swingY);
        float power = Clamp((speed - 0.5f) / 3f, 0f, 1f);
        float swung = Clamp((speed - 0.4f) / (SwingSpeed - 0.4f), 0f, 1f);
        float still = ball * 0.2f + Clamp(ball - paddle, -Reach, Reach) * 1.3f;
        // まっすぐ上に振ればまっすぐ、斜めならその向き、真横なら端へ
        float aimed = speed < 0.01f ? ball : ball + swingX / speed * 1.3f;
        float to = Clamp(still + (aimed - still) * swung, -Edge, Edge);
        return new Shot(side, number, ball, to, FlightTime(power, rally));
    }

    /// <summary>届くまでの秒数。強く打つほど、ラリーが続くほど短い</summary>
    public static float FlightTime(float power, int rally) => (1.15f - 0.4f * Clamp(power, 0f, 1f)) * Math.Max(0.62f, MathF.Pow(0.985f, rally));

    /// <summary>通信で届いた球がまともな値か</summary>
    public static bool Valid(Shot shot) => shot.Side is 0 or 1 && float.IsFinite(shot.From) && float.IsFinite(shot.To) && float.IsFinite(shot.Time)
        && Math.Abs(shot.From) <= 1.2f && Math.Abs(shot.To) <= Edge + 0.01f && shot.Time is >= 0.4f and <= 1.5f;

    public static float Clamp(float value, float low, float high) => value < low ? low : value > high ? high : value;

    // ---- 遊ぶ人の画面 (1600x900 の点)。手前が自分。台の絵 (tests/PingPong.Tests/make_art.py) と同じ見方 ----

    private const float EyeY = 1.32f, EyeZ = -1.55f, Focus = 1010f, Middle = 610f;
    private static readonly float Cos = MathF.Cos(33f * MathF.PI / 180f), Sin = MathF.Sin(33f * MathF.PI / 180f);

    /// <summary>台の上の場所を、画面の点と大きさ (1メートルが何点か) にする。x と z は見ている人の向きで渡す</summary>
    public static (float X, float Y, float Scale) Project(float x, float y, float z)
    {
        float dy = y - EyeY, dz = z - EyeZ, depth = dz * Cos - dy * Sin, scale = Focus / depth;
        return (800f + x * scale, Middle - (dy * Cos + dz * Sin) * scale, scale);
    }

    /// <summary>席1の人は反対側から見るので、左右と奥行きを逆にする</summary>
    public static (float X, float Y, float Z) Seen(int side, (float X, float Y, float Z) at) => side == 0 ? at : (-at.X, at.Y, Length - at.Z);

    /// <summary>自分が打つ所での、画面の横の点とラケットの場所の関係</summary>
    public static float PaddleFromScreen(float screenX) => (screenX - 800f) / Project(0f, End, -Outside).Scale;

    // ---- ロビーで見える台 (絵の点、真ん中が0、上がプラス) ----

    public static (float X, float Y) OnLobbyTable((float X, float Y, float Z) at)
    {
        float depth = Clamp((at.X + HalfWidth) / (HalfWidth * 2f), -0.3f, 1.3f), along = at.Z / Length;
        float left = -240f - 60f * depth, right = 240f + 60f * depth;
        return (left + (right - left) * along, 110f - 140f * depth + at.Y * 170f);
    }
}

/// <summary>ラケットの動きを少しの間だけ覚えて、「振ったか・球に触れたか・どの向きか」を決める。向きは遊ぶ人の画面のまま (右がプラス、上がプラス)</summary>
public sealed class SwingTracker
{
    /// <summary>球が届くこれだけ前に振っても当たる</summary>
    public const double Early = 0.28;
    /// <summary>振り始めてから、向きが決まるまで待つ時間と、振るのを待つ時間</summary>
    private const double Settle = 0.045, WaitSwing = 0.09, Span = 0.06, Keep = 0.6;

    private readonly record struct Sample(double At, float X, float Y, bool Start, float SpeedX, float SpeedY)
    {
        public float Speed => MathF.Sqrt(SpeedX * SpeedX + SpeedY * SpeedY);
    }

    private readonly List<Sample> samples = new();

    public float SpeedX => samples.Count == 0 ? 0f : samples[^1].SpeedX;
    public float SpeedY => samples.Count == 0 ? 0f : samples[^1].SpeedY;

    public void Clear() => samples.Clear();

    /// <summary>今のラケットの場所。start = 指を置き直した時 (そこまで飛んだ分は、振ったことにしない)</summary>
    public void Add(double now, float x, float y, bool start)
    {
        float speedX = 0f, speedY = 0f;
        if (!start)
        {
            // 1フレームだけの揺れに振り回されないよう、少し前からの動きで見る
            for (int i = samples.Count - 1; i >= 0; i--)
            {
                double past = now - samples[i].At;
                if (past > 0.001) { speedX = (float)((x - samples[i].X) / past); speedY = (float)((y - samples[i].Y) / past); }
                if (samples[i].Start || past >= Span) break;
            }
        }
        samples.Add(new Sample(now, x, y, start, speedX, speedY));
        while (samples.Count > 2 && now - samples[0].At > Keep) samples.RemoveAt(0);
    }

    /// <summary>since より後のラケットの通り道が、球に触れたか</summary>
    public bool Touched(float ball, double since)
    {
        for (int i = samples.Count - 1; i >= 0 && (samples[i].At >= since || i == samples.Count - 1); i--)
        {
            float a = samples[i].X, b = samples[i].Start || i == 0 ? a : samples[i - 1].X;
            if (Math.Max(a, b) >= ball - PingPongRules.Reach && Math.Min(a, b) <= ball + PingPongRules.Reach) return true;
        }
        return false;
    }

    /// <summary>since より後で、一番しっかり振った時の速さと向き。構えで後ろへ引いた分は軽く見る</summary>
    public (float X, float Y) Best(double since)
    {
        float best = 0f, x = 0f, y = 0f;
        foreach (var sample in samples)
        {
            float score = sample.SpeedY < -0.4f * sample.Speed ? sample.Speed * 0.4f : sample.Speed;
            if (sample.At < since || score <= best) continue;
            best = score; x = sample.SpeedX; y = sample.SpeedY;
        }
        return (x, y);
    }

    /// <summary>振り始めて、向きが決まったか</summary>
    public bool Swung(double now, double since)
    {
        foreach (var sample in samples)
            if (sample.At >= since && sample.Speed >= PingPongRules.SwingSpeed) return now - sample.At >= Settle;
        return false;
    }

    /// <summary>届いた球を今打つか。振っていればすぐ、振っていなければ少しだけ待ってから当てて返す</summary>
    public bool Hits(float ball, double arrived, double now)
    {
        double since = arrived - Early;
        if (now < arrived || !Touched(ball, since)) return false;
        return Swung(now, since) || now - arrived >= WaitSwing;
    }
}

/// <summary>審判。ホストが1人だけ持つ (CPU戦では自分の画面の中だけで持つ)</summary>
public sealed class Referee
{
    private const double AnswerLimit = 5, ServeLimit = 25, RestTime = 5;
    private readonly byte[] seats = { PingPongRules.Nobody, PingPongRules.Nobody };
    private readonly int[] scores = new int[2];
    private int server, number, rally, expected, firstServer;
    private double since;
    private float flight;
    private Phase phase;

    public event Action<TableState> Changed;
    public event Action<Shot> Shown;

    public TableState State => new(seats[0], seats[1], (byte)scores[0], (byte)scores[1], (byte)server, phase, (ushort)number, (ushort)rally);

    public bool Sit(byte player, int wish, double now)
    {
        if (player == PingPongRules.Nobody || State.SideOf(player) >= 0) { Tell(); return false; }
        int side = wish is 0 or 1 && seats[wish] == PingPongRules.Nobody ? wish : seats[0] == PingPongRules.Nobody ? 0 : seats[1] == PingPongRules.Nobody ? 1 : -1;
        if (side < 0) return false;
        seats[side] = player;
        if (State.Full) Begin(now);
        Tell();
        return true;
    }

    public void Leave(byte player)
    {
        int side = State.SideOf(player);
        if (side < 0) return;
        seats[side] = PingPongRules.Nobody;
        phase = Phase.Empty;
        scores[0] = scores[1] = rally = 0;
        Tell();
    }

    public bool Shoot(byte player, Shot shot, double now)
    {
        int side = State.SideOf(player);
        if (side < 0 || shot.Side != side || !PingPongRules.Valid(shot) || (ushort)(number + 1) != shot.Number) return false;
        if (phase == Phase.Serve ? side != server : phase != Phase.Rally || side != expected) return false;
        // 球が届くはずのない早さの返事は受けない (続けて送り付けられても、全員に広げない)
        if (phase == Phase.Rally && now - since < flight * 0.5f) return false;
        phase = Phase.Rally;
        flight = shot.Time;
        number = shot.Number;
        rally++;
        expected = 1 - side;
        since = now;
        Shown?.Invoke(shot);
        return true;
    }

    public bool Miss(byte player, int missed, double now)
    {
        if (phase != Phase.Rally || State.SideOf(player) != expected || missed != number) return false;
        Point(1 - expected, now);
        return true;
    }

    public void Tick(double now)
    {
        if (phase == Phase.Rally && now - since > AnswerLimit) Point(1 - expected, now); // 返事が無い時は、返せなかったことにする
        else if (phase == Phase.Serve && now - since > ServeLimit) Leave(seats[server]); // ずっとサーブしない人は席を空ける
        else if (phase == Phase.Over && now - since > RestTime) { Begin(now); Tell(); }
    }

    private void Begin(double now)
    {
        scores[0] = scores[1] = rally = 0;
        server = firstServer;
        firstServer = 1 - firstServer; // 次の試合は、反対の人からサーブ
        phase = Phase.Serve;
        since = now;
    }

    private void Point(int winner, double now)
    {
        scores[winner]++;
        since = now;
        if (scores[winner] >= PingPongRules.Goal) phase = Phase.Over;
        else
        {
            phase = Phase.Serve;
            server = 1 - server;
        }
        Tell();
        rally = 0;
    }

    private void Tell() => Changed?.Invoke(State);
}

/// <summary>審判から聞いたことを、画面に出す形で覚えておく物。遊ぶ人も観戦する人も同じ物を使う</summary>
public sealed class Replica
{
    /// <summary>点が入ってから、次のサーブの形に変わるまで</summary>
    public const double Rest = 1.1;

    public TableState State { get; private set; } = new(PingPongRules.Nobody, PingPongRules.Nobody, 0, 0, 0, Phase.Empty, 0, 0);
    public Shot Shot { get; private set; }
    public int Rally { get; private set; }
    private double shotAt, stateAt = -100;
    private bool flying;

    public void Hear(TableState state, double now)
    {
        // 自分がもう打った球を審判がまだ見ていない時に、古い様子で巻き戻さない
        if (flying && state.Phase == Phase.Rally && Newer(Shot.Number, state.Number) && now - shotAt < 2.5) return;
        bool changed = state.Phase != State.Phase || state.Score0 != State.Score0 || state.Score1 != State.Score1 || state.Seat0 != State.Seat0 || state.Seat1 != State.Seat1;
        if (state.Phase != Phase.Rally && changed) stateAt = now;
        if (state.Phase == Phase.Empty || state.Seat0 != State.Seat0 || state.Seat1 != State.Seat1) flying = false;
        State = state;
        if (state.Phase == Phase.Rally) Rally = state.Rally;
    }

    public void Hear(Shot shot, double now)
    {
        if (flying && !Newer(shot.Number, Shot.Number)) return; // 自分が打った球が戻ってきただけ
        Rally = State.Phase == Phase.Rally ? Rally + 1 : 1;
        Shot = shot;
        shotAt = now;
        flying = true;
        State = State with { Phase = Phase.Rally, Number = (ushort)shot.Number };
    }

    private static bool Newer(int a, int b) => (ushort)(a - b) is > 0 and < 30000;

    /// <summary>点が入った直後の、間</summary>
    public bool Resting(double now) => State.Phase is Phase.Serve or Phase.Over && now - stateAt < Rest;

    /// <summary>サーブを打つ番の席。違う時は -1</summary>
    public int Serving(double now) => State.Phase == Phase.Serve && !Resting(now) ? State.Server : -1;

    /// <summary>今飛んでいる球を受ける席。違う時は -1</summary>
    public int Receiving => State.Phase == Phase.Rally && flying ? 1 - Shot.Side : -1;

    public float Elapsed(double now) => (float)(now - shotAt);

    /// <summary>球の場所。相手の返事を待つ間は、相手の手元で止めておく</summary>
    public bool TryBall(double now, bool wait, out (float X, float Y, float Z) at)
    {
        at = default;
        if (!flying || State.Phase == Phase.Empty) return false;
        if (State.Phase != Phase.Rally && !Resting(now)) return false;
        float time = Elapsed(now);
        if (wait && State.Phase == Phase.Rally) time = Math.Min(time, Shot.Time);
        at = PingPongRules.Ball(Shot, time);
        return time < Shot.Time + 0.75f;
    }
}

/// <summary>1人で遊ぶ時の相手</summary>
public sealed class CpuPlayer
{
    private readonly Random random;
    private int thinking = -1;
    private bool willReturn;
    private double serveAt = -1;

    public CpuPlayer(int seed) => random = new Random(seed);

    public void Tick(Referee referee, Replica table, double now)
    {
        const int side = 1;
        if (table.Serving(now) == side)
        {
            if (serveAt < 0) serveAt = now + 0.7 + random.NextDouble() * 0.6;
            if (now >= serveAt) { serveAt = -1; referee.Shoot(PingPongRules.Cpu, Hit(side, table, 0f), now); }
            return;
        }
        serveAt = -1;
        if (table.Receiving != side) return;
        var shot = table.Shot;
        if (thinking != shot.Number)
        {
            thinking = shot.Number;
            // 速い球と、端の球ほど返せない
            double chance = 0.98 - table.Rally * 0.008 - Math.Max(0, 0.95 - shot.Time) * 0.45 - Math.Abs(shot.To - shot.From) * 0.08;
            willReturn = random.NextDouble() < Math.Max(0.45, chance);
        }
        if (table.Elapsed(now) < shot.Time + (willReturn ? 0f : PingPongRules.Late)) return;
        if (willReturn) referee.Shoot(PingPongRules.Cpu, Hit(side, table, shot.To), now);
        else referee.Miss(PingPongRules.Cpu, shot.Number, now);
    }

    private Shot Hit(int side, Replica table, float from)
    {
        float to = (float)(random.NextDouble() * 2 - 1) * PingPongRules.Edge * 0.9f;
        return new Shot(side, (ushort)(table.State.Number + 1), from, to, PingPongRules.FlightTime((float)random.NextDouble() * 0.6f, table.Rally));
    }
}
