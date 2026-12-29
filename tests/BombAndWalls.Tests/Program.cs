using System.Reflection;
using TownOfHost;
using TownOfHost.Modules;
using TownOfHost.Roles.Core;
using TownOfHost.Roles.Neutral;
using UnityEngine;

int passed = 0, failed = 0;
void Check(bool ok, string name) { if (ok) passed++; else { failed++; Console.WriteLine("FAILED: " + name); } }
byte Holder(BombPasser r) => (byte)typeof(BombPasser).GetField("holder", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(r);

(BombPasser, PlayerControl[]) Room(int count, float radius = 0f)
{
    PlayerCatch.All.Clear(); CustomRoleManager.AllActiveRoles.Clear(); CustomRoleManager.Killed.Clear(); Main.AllPlayerSpeed.Clear();
    CustomWinnerHolder.WinnerTeam = CustomWinner.Default; Time.time = 100f;
    BombPasser.RoleInfo.Setup(); Made.Items[15].Value = radius;
    var all = Enumerable.Range(0, count).Select(i => new PlayerControl { PlayerId = (byte)i }).ToArray();
    PlayerCatch.All.AddRange(all);
    return (new BombPasser(all[0]), all);
}
void Give(BombPasser r, PlayerControl[] all, int to) => r.OnCheckMurderAsKiller(new MurderInfo { K = all[0], T = all[to] });
void Run(BombPasser r, PlayerControl[] all, float seconds) { for (var t = 0f; t < seconds; t += .1f) { Time.time += .1f; r.OnFixedUpdate(all[0]); } }

// ===== 爆弾回し屋 =====
{
    // 3人(本人・A・B)が集まっている時: A → B → 本人 → A と回り、すぐ前の人には戻らない
    var (r, all) = Room(3); Give(r, all, 1);
    var order = new List<byte> { 0, Holder(r) };
    for (var i = 0; i < 80; i++) { Run(r, all, .1f); if (Holder(r) != order[^1]) order.Add(Holder(r)); }
    Check(order.Count >= 6, "回り続ける " + string.Join(",", order));
    Check(Enumerable.Range(2, order.Count - 2).All(i => order[i] != order[i - 2]), "すぐ前の人には戻らない " + string.Join(",", order));
    Check(order.Contains(0) && order.Skip(1).Contains((byte)0), "本人にも移る");
}
{
    // ほかの人がベントの中でも、A と B の間を行き来しない
    var (r, all) = Room(4); all[3].inVent = true; all[0].transform.position = new(50, 0); Give(r, all, 1);
    Run(r, all, 5f); Check(Holder(r) == 2, "ベントの人がいても、B から A に戻らない");
}
{
    // 生存者が2人だけなら、返せる
    var (r, all) = Room(2); Give(r, all, 1); Run(r, all, 1.3f); Check(Holder(r) == 0, "2人だけなら本人に返る");
    Run(r, all, 1.1f); Check(Holder(r) == 1, "もう一度返せる");
}
{
    // 遠い人には移らない
    var (r, all) = Room(3); all[0].transform.position = new(50, 0); all[2].transform.position = new(9, 0); Give(r, all, 1);
    Run(r, all, 5f); Check(Holder(r) == 1, "遠い人には移らない");
}
{
    // 自分が持っている時に爆発: 自分だけ死に、人数には入らず、勝てない
    var (r, all) = Room(3); all[2].transform.position = new(50, 0); Made.Items[12].Value = 1; Made.Items[11].Value = 1.5f; Give(r, all, 1);
    Run(r, all, 3f);
    Check(CustomRoleManager.Killed.SequenceEqual(new byte[] { 0 }) || CustomRoleManager.Killed.SequenceEqual(new byte[] { 1 }), "持っている人だけ死ぬ");
}
{
    var (r, all) = Room(4, 3f); all[3].transform.position = new(50, 0); Made.Items[12].Value = 2; Made.Items[11].Value = 1f; Made.Items[13].Value = .25f;
    all[0].transform.position = new(2, 0); all[2].transform.position = new(-2, 0); Give(r, all, 1); Run(r, all, 2f);
    Check(CustomRoleManager.Killed.SequenceEqual(new byte[] { 1, 2, 0 }), "巻き込み: 本人は最後に死ぬ " + string.Join(",", CustomRoleManager.Killed));
    Check(r.GetProgressText() == "(2/2)", "自分の分は数えない " + r.GetProgressText());
    Check(CustomWinnerHolder.WinnerTeam == CustomWinner.Default, "死んだら勝てない");
}
{
    var (r, all) = Room(4, 3f); all[0].transform.position = all[3].transform.position = new(50, 0); Made.Items[12].Value = 2; Made.Items[11].Value = .9f; Give(r, all, 1); Run(r, all, 2f);
    Check(all[0].Alive && CustomWinnerHolder.WinnerTeam == CustomWinner.BombPasser, "離れていれば生き残って勝つ");
}

// ===== 立てる場所: 背の低い物で囲まれた所(スケルドのエンジンと同じ作り) =====
{
    void Box(int layer, float x1, float y1, float x2, float y2)
    {
        Vector2 a = new(x1, y1), b = new(x2, y1), c = new(x2, y2), d = new(x1, y2);
        foreach (var (p, q) in new[] { (a, b), (b, c), (c, d), (d, a) }) PhysicsHelpers.Walls.Add((layer, p, q));
    }
    PhysicsHelpers.Walls.Clear(); Box(1, -10, -10, 10, 10); Box(4, -2, -1, 2, 1);
    var anchors = new List<Vector2> { new(5, -8) };
    bool Ok(float x, float y) => HermitWarp.IsStandable(new(x, y)) && HermitWarp.IsReachable(new(x, y), anchors);
    for (var x = -1.9f; x < 2f; x += .2f) for (var y = -.9f; y < 1f; y += .2f) Check(!Ok(x, y), $"箱の中 {x:0.0},{y:0.0}");
    Check(Ok(0, -5), "見える床"); Check(Ok(3, 3), "横の床"); Check(Ok(2.3f, .5f), "箱のすぐ横");
    Check(!Ok(20, 0), "部屋の外"); Check(!Ok(0, -1.1f), "箱に近すぎる");
    // まっすぐは見えないが、角を1回曲がれば行ける
    Check(Ok(0, 1.5f), "箱の裏");
    // 撃った先が箱の中しか無ければ、見つからない
    Check(!HermitWarp.TryFindSpace(new(0, -3), 90f, 2.5f, 3.5f, false, anchors, out _), "箱の中へは飛ばない");
    Check(HermitWarp.TryFindSpace(new(0, -3), 90f, 2.5f, 6f, false, anchors, out var p) && p.y > 1f, "箱の向こうへ飛ぶ");
}
Console.WriteLine($"{passed} passed, {failed} failed");
return failed == 0 ? 0 : 1;
