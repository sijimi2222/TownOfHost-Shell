using TownOfHost.Modules.PingPong;
using R = TownOfHost.Modules.PingPong.PingPongRules;

var passed = 0;
void Check(bool ok, string what)
{
    if (!ok) { Console.Error.WriteLine($"FAILED: {what}"); Environment.Exit(1); }
    passed++;
}
var rng = new Random(5);
float Next(float a, float b) => a + (float)rng.NextDouble() * (b - a);

// 球: ネットを越え、相手の台で1回だけ弾み、相手の手元に届く
for (int n = 0; n < 400; n++)
{
    int side = n % 2;
    var shot = R.Return(side, n, Next(-0.8f, 0.8f), Next(-1f, 1f), Next(-9f, 9f), Next(-9f, 9f), n % 80);
    Check(R.Valid(shot), "返した球はまともな値");
    float last = float.NaN; bool crossed = false;
    for (float t = 0f; t <= shot.Time; t += 0.004f)
    {
        var at = R.Ball(shot, t);
        Check(at.Y >= -0.001f, "台にめり込まない");
        Check(float.IsNaN(last) || Math.Abs(at.Y - last) < 0.06f, "高さが飛ばない");
        last = at.Y;
        float away = side == 0 ? at.Z : R.Length - at.Z;
        if (!crossed && away >= R.Length / 2f) { crossed = true; Check(at.Y > R.NetHeight + R.BallRadius, "ネットを越える"); }
    }
    var bounce = R.Ball(shot, R.BounceTime(shot));
    Check(Math.Abs(bounce.Y) < 0.001f && Math.Abs(bounce.X) <= R.HalfWidth && (side == 0 ? bounce.Z > R.Length / 2f && bounce.Z < R.Length : bounce.Z < R.Length / 2f && bounce.Z > 0f), "相手の台で弾む");
    var end = R.Ball(shot, shot.Time);
    Check(Math.Abs(end.X - shot.To) < 0.001f && Math.Abs(end.Z - (side == 0 ? R.Length + R.Outside : -R.Outside)) < 0.001f, "相手に届く");
    Check(R.Ball(shot, shot.Time + 0.7f).Y < 0f, "返せない球は落ちる");
}
Check(R.Return(0, 1, 0, 0, 2f, 0, 0).To > 0.3f && R.Return(0, 1, 0, 0, -2f, 0, 0).To < -0.3f, "振った向きへ飛ぶ");
Check(R.Return(0, 1, 0, 0, 0, 4f, 0).Time < R.Return(0, 1, 0, 0, 0, 0, 0).Time && R.FlightTime(0, 40) < R.FlightTime(0, 0), "強いほど・続くほど速い");
Check(!R.Valid(new Shot(0, 1, float.NaN, 0, 1)) && !R.Valid(new Shot(2, 1, 0, 0, 1)) && !R.Valid(new Shot(0, 1, 0, 3, 1)) && !R.Valid(new Shot(0, 1, 0, 0, 0.01f)), "おかしな値は受けない");

foreach (float from in new[] { -0.5f, 0f, 0.5f })
{
    Check(Math.Abs(R.Return(0, 1, from, from, 0, 3f, 0).To - from) < 0.01f, "まっすぐ振ればまっすぐ");
    Check(R.Return(0, 1, from, from, 2f, 2f, 0).To > Math.Min(from + 0.4f, 0.6f) && R.Return(0, 1, from, from, -2f, 2f, 0).To < Math.Max(from - 0.4f, -0.6f), "斜めに振ればその向き");
    // 通り過ぎた後のラケットの場所には左右されない
    Check(R.Return(0, 1, from, from + 0.8f, 2f, 2f, 0).To == R.Return(0, 1, from, from - 0.8f, 2f, 2f, 0).To, "通り過ぎても向きは同じ");
}

// 振り方: 球は 1.0 秒に x=0.1 へ届く。いつ・どう振ると当たるか
(bool Hit, float X, float Y) Swing(double start, double length, float x0, float y0, float x1, float y1, double fps = 60, bool jump = false)
{
    var tracker = new SwingTracker();
    for (double t = 0.3; t < 1.4; t += 1 / fps)
    {
        float k = (float)Math.Clamp((t - start) / length, 0, 1);
        tracker.Add(t, x0 + (x1 - x0) * k, y0 + (y1 - y0) * k, jump && k > 0 && t - start < 1 / fps + 1e-6);
        if (tracker.Hits(0.1f, 1.0, t)) { var (x, y) = tracker.Best(1.0 - SwingTracker.Early); return (true, x, y); }
        if (t > 1.0 + R.Late) return (false, 0, 0);
    }
    return (false, 0, 0);
}
foreach (double fps in new[] { 30.0, 60, 120 })
    foreach (double start in new[] { 0.80, 0.86, 0.92, 0.98, 1.02 })
    {
        var right = Swing(start, 0.12, -0.5f, -0.3f, 0.7f, 0.5f, fps);
        Check(right.Hit && right.X > 1.5f && right.Y > 0.8f, $"球を通り過ぎて振っても当たり、右上へ ({start}, {fps})");
        var left = Swing(start, 0.12, 0.7f, -0.3f, -0.5f, 0.5f, fps);
        Check(left.Hit && left.X < -1.5f, $"左上へ ({start}, {fps})");
        var straight = Swing(start, 0.12, 0.1f, -0.3f, 0.1f, 0.6f, fps);
        Check(straight.Hit && Math.Abs(straight.X) < 0.01f && straight.Y > 1.5f, $"まっすぐ上へ ({start}, {fps})");
    }
Check(Swing(2, 1, 0.15f, 0, 0.15f, 0) is { Hit: true, X: 0f, Y: 0f }, "振らずに当てても返る");
Check(!Swing(2, 1, -0.6f, 0, -0.6f, 0).Hit && !Swing(0.9, 0.1, -0.9f, 0, -0.5f, 0.6f).Hit, "球から離れていればミス");
Check(!Swing(0.4, 0.1, -0.6f, 0, 0.9f, 0).Hit, "早すぎればミス");
Check(!Swing(0.9, 0.0001, -0.6f, 0, 0.9f, 0, 60, true).Hit, "指を置き直して飛んだだけでは当たらない");

// 見え方: 奥ほど小さく上、手前の人から見て左右が合う。画面の外に出ない
var near = R.Project(0.5f, 0f, 0f); var far = R.Project(0.5f, 0f, R.Length);
Check(near.Scale > far.Scale && near.Y > far.Y && near.X > far.X && far.X > 800f, "遠近");
Check(Math.Abs(R.PaddleFromScreen(R.Project(0.3f, 0.24f, -R.Outside).X) - 0.3f) < 0.001f, "指とラケットの場所");
var corner = R.Project(R.HalfWidth, 0f, 0f); Check(corner.X < 1250f && corner.Y < 780f && far.Y > 300f, "台が画面に入る");
var swapped = R.Seen(1, R.Seen(1, (0.2f, 0.1f, 0.4f))); Check(Math.Abs(swapped.X - 0.2f) + Math.Abs(swapped.Z - 0.4f) < 0.001f, "反対側の見え方");
var lobbyLeft = R.OnLobbyTable((0, 0, 0)); var lobbyRight = R.OnLobbyTable((0, 0, R.Length));
Check(Math.Abs(lobbyLeft.X + lobbyRight.X) < 0.01f && lobbyLeft.X < -200f && R.OnLobbyTable((0, 0.2f, 1f)).Y > R.OnLobbyTable((0, 0, 1f)).Y, "ロビーの台");

// 審判
var log = new List<TableState>(); var shots = new List<Shot>();
Referee New() { log.Clear(); shots.Clear(); var made = new Referee(); made.Changed += log.Add; made.Shown += shots.Add; return made; }
var judge = New();
Check(judge.Sit(3, 1, 0) && judge.State.Seat1 == 3 && judge.State.Phase == Phase.Empty, "1人目は選んだ側");
Check(!judge.Sit(3, 0, 0) && judge.State.Seat0 == R.Nobody, "同じ人は2つ座れない");
Check(judge.Sit(5, 1, 0) && judge.State.Seat0 == 5 && judge.State.Phase == Phase.Serve, "2人目で始まる");
Check(!judge.Sit(7, 0, 0) && !judge.Shoot(7, new Shot(0, 1, 0, 0, 1), 0), "3人目は入れない・打てない");
Check(!judge.Shoot(3, new Shot(1, 1, 0, 0, 1), 0) && !judge.Shoot(5, new Shot(1, 1, 0, 0, 1), 0) && !judge.Shoot(5, new Shot(0, 2, 0, 0, 1), 0), "番でない人・違う側・違う番号");
Check(judge.Shoot(5, new Shot(0, 1, 0, 0, 1), 0) && judge.State.Phase == Phase.Rally && !judge.Shoot(5, new Shot(0, 2, 0, 0, 1), 0), "続けて2回は打てない");
Check(!judge.Miss(5, 1, 1) && !judge.Miss(3, 0, 1) && judge.Miss(3, 1, 1) && judge.State.Score0 == 1 && judge.State.Server == 1, "返せないと相手の点・サーブは交代");
Check(!judge.Miss(3, 1, 1), "同じ球で2回は点が入らない");
judge.Shoot(3, new Shot(1, 2, 0, 0, 1), 2); judge.Tick(6); Check(judge.State.Score1 == 0, "待っている間");
judge.Tick(7.1); Check(judge.State.Score1 == 1, "返事が無ければ点");
judge.Leave(5); Check(judge.State is { Phase: Phase.Empty, Seat0: R.Nobody, Seat1: 3, Score1: 0 }, "抜けたら空く");
judge.Sit(8, 0, 10); int afk = judge.State.Server; judge.Tick(36); Check(judge.State.Phase == Phase.Empty && judge.State.Seat(afk) == R.Nobody, "サーブしない人は席を空ける");

judge = New(); judge.Sit(1, 0, 0); judge.Sit(2, 1, 0); int first = judge.State.Server;
judge.Shoot((byte)(first + 1), new Shot(first, 1, 0, 0, 1), 0);
Check(!judge.Shoot((byte)(2 - first), new Shot(1 - first, 2, 0, 0, 1), 0.3) && judge.Shoot((byte)(2 - first), new Shot(1 - first, 2, 0, 0, 1), 1), "早すぎる返事は受けない");

// 置き場所: 壁の外や荷物の上に置かない。狭ければ小さくする。床が無ければ見つからない
bool[,] Floor(int w, int h, params (int X, int Y)[] crates)
{
    var free = new bool[41, 41];
    for (int x = 0; x < 41; x++) for (int y = 0; y < 41; y++) free[x, y] = Math.Abs(x - 20) <= w && Math.Abs(y - 20) <= h || x < 3; // 左の端は、つながっていない外側
    foreach (var (x, y) in crates) free[x, y] = false;
    return free;
}
Check(PingPongPlace.Find(Floor(12, 8), new[] { (20, 20) }, out float px, out float py, out float ps) && px == 20 && py == 20 && ps == 1f, "広い部屋は真ん中");
Check(PingPongPlace.Find(Floor(12, 8, (20, 20)), new[] { (15, 20) }, out px, out py, out ps) && (Math.Abs(px - 20) > 6 || Math.Abs(py - 20) > 2) && ps == 1f, "荷物をよける");
Check(PingPongPlace.Find(Floor(4, 3), new[] { (20, 20) }, out px, out py, out ps) && ps < 1f, "狭ければ小さく");
Check(!PingPongPlace.Find(Floor(1, 1), new[] { (20, 20) }, out _, out _, out _) && !PingPongPlace.Find(Floor(12, 8), Array.Empty<(int, int)>(), out _, out _, out _), "置けない");

// 番号が一周しても続く
judge = New(); judge.Sit(1, 0, 0); judge.Sit(2, 1, 0);
var copy = new Replica(); judge.Changed += s => copy.Hear(s, 0); judge.Shown += s => copy.Hear(s, 0); copy.Hear(judge.State, 0);
int who = judge.State.Server;
for (int n = 1; n <= 70000; n++) { if (!judge.Shoot((byte)(who + 1), new Shot(who, (ushort)n, 0, 0, 1), n) || copy.Shot.Number != (ushort)n) Check(false, $"一周 {n}"); who = 1 - who; }
Check(true, "一周");

// 自分の球が先に見えていて、審判の古い知らせで戻らない
var mine = new Replica(); mine.Hear(new TableState(1, 2, 0, 0, 0, Phase.Serve, 0, 0), 0);
Check(mine.Resting(0.5) && mine.Serving(0.5) == -1 && mine.Serving(2) == 0, "始まりの間");
mine.Hear(new Shot(0, 1, 0, 0, 1), 2); mine.Hear(new Shot(1, 2, 0, 0.1f, 1), 3);
mine.Hear(new TableState(1, 2, 0, 0, 0, Phase.Rally, 1, 1), 3.1); mine.Hear(new Shot(1, 2, 0, 0.1f, 1), 3.2);
Check(mine.State.Number == 2 && mine.Receiving == 0 && Math.Abs(mine.Elapsed(3.5) - 0.5f) < 0.001f && mine.Rally == 2, "巻き戻らない");
Check(mine.TryBall(5, true, out var held) && Math.Abs(held.Z + R.Outside) < 0.001f, "返事を待つ間は手元で止まる");
mine.Hear(new TableState(1, 2, 0, 1, 1, Phase.Serve, 2, 2), 4.2); Check(mine.TryBall(4.3, false, out _) && !mine.TryBall(6, false, out _) && mine.Serving(6) == 1, "点の後");

// CPU戦を最後まで。人は毎回返せるとは限らない。必ず終わり、どちらも勝つことがある
int human = 0, cpu = 0, longest = 0;
for (int game = 0; game < 300; game++)
{
    judge = New(); var table = new Replica(); double now = 0; var opponent = new CpuPlayer(game);
    judge.Changed += s => table.Hear(s, now); judge.Shown += s => table.Hear(s, now);
    judge.Sit(1, 0, 0); judge.Sit(R.Cpu, 1, 0);
    for (; judge.State.Phase != Phase.Over && now < 1500; now += 0.02)
    {
        judge.Tick(now); opponent.Tick(judge, table, now);
        if (table.Serving(now) == 0) judge.Shoot(1, R.Return(0, (ushort)(table.State.Number + 1), 0, 0, Next(-2, 2), 1, 0), now);
        else if (table.Receiving == 0 && table.Elapsed(now) >= table.Shot.Time)
        {
            longest = Math.Max(longest, table.Rally);
            if (rng.NextDouble() < 0.9) judge.Shoot(1, R.Return(0, (ushort)(table.State.Number + 1), table.Shot.To, table.Shot.To, Next(-2, 2), Next(0, 3), table.Rally), now);
            else judge.Miss(1, table.Shot.Number, now);
        }
    }
    Check(judge.State.Phase == Phase.Over && Math.Max(judge.State.Score0, judge.State.Score1) == R.Goal, "最後まで終わる");
    if (judge.State.Score0 == R.Goal) human++; else cpu++;
}
Check(human > 60 && cpu > 30, $"CPUの強さ 人{human} CPU{cpu}");
Console.WriteLine($"PingPong.Tests passed: {passed} (人 {human} - CPU {cpu}, 一番長いラリー {longest})");
