using System.Text;
using TownOfHost.Roles.Impostor;
using UnityEngine;

var passed = 0;
void Check(bool ok, string what)
{
    if (!ok) { Console.Error.WriteLine($"FAILED: {what}"); Environment.Exit(1); }
    passed++;
}
const GunbladeWeapon Sword = GunbladeWeapon.Sword, Gun = GunbladeWeapon.Gun;
GunbladeGauge New(int start = 0, int max = 3, bool power = true, int need = 3, GunbladePowerKind kind = GunbladePowerKind.GunbladerPowerByWeapon)
    => new(start, max, power, need, kind);

// 弾: 剣で倒した人数だけ増え、最大で止まる。銃のキルでは増えない
var g = New();
Check(!g.TryShoot(out _), "弾が無ければ撃てない");
g.BeginSlash(out var powered); Check(!powered, "最初は強化されない");
g.OnSlashKill(powered); g.OnSlashKill(powered);
Check(g.Ammo == 2 && g.Points == 2, "2人斬れば2発・2ポイント");
Check(g.TryShoot(out powered) && !powered && g.Ammo == 1, "撃つと1発減る");
g.OnShotKill(powered);
Check(g.Ammo == 1 && g.Points == 3, "銃のキルは弾が増えず、ポイントだけ増える");
Check(g.Powered(Sword) && g.Powered(Gun) && !g.Powered(GunbladeWeapon.Stowed), "3ポイントで両方の武器が強化される");

// スーパーショット: 弾を使わず、ポイントを使い切り、キルしてもポイントは増えない
Check(g.TryShoot(out powered) && powered && g.Ammo == 1 && g.Points == 0, "スーパーショットは弾を使わない");
g.OnShotKill(powered); Check(g.Points == 0 && g.Ammo == 1, "スーパーショットのキルでポイントは増えない");
var empty = New(need: 1); empty.OnShotKill(false);
Check(empty.Ammo == 0 && empty.TryShoot(out powered) && powered, "弾が0でもスーパーショットは撃てる");

// 大剣: 空振りでもポイントが戻り、倒した分の弾は増える
g = New(max: 10); for (var i = 0; i < 5; i++) g.OnSlashKill(false);
Check(g.Points == 3 && g.Ammo == 5, "ポイントは必要な数で止まる");
g.BeginSlash(out powered); Check(powered && g.Points == 0, "空振りでもポイントは戻る");
g.OnSlashKill(powered); Check(g.Points == 0 && g.Ammo == 6, "大剣のキルは弾だけ増える");
g = New(max: 1); g.OnSlashKill(false); g.OnSlashKill(false); Check(g.Ammo == 1, "弾は最大数で止まる");
Check(New(start: 5, max: 2).Ammo == 2, "最初の弾数も最大数まで");

// 強化の種類と OFF
g = New(start: 1, kind: GunbladePowerKind.GunbladerPowerSwordOnly, need: 1); g.OnShotKill(false);
Check(g.Powered(Sword) && !g.Powered(Gun), "大剣だけ");
Check(g.TryShoot(out powered) && !powered && g.Points == 1 && g.Ammo == 0, "大剣だけの時、銃は普通の弾でポイントは残る");
g = New(kind: GunbladePowerKind.GunbladerPowerShotOnly, need: 1); g.OnShotKill(false);
g.BeginSlash(out powered); Check(!powered && g.Points == 1, "スーパーショットだけの時、剣は普通でポイントは残る");
g = New(power: false, need: 1); g.OnSlashKill(false); g.BeginSlash(out powered);
Check(!powered && g.Points == 0 && g.Ammo == 1, "強化OFF");

// 斬撃の範囲(右向き: 70度から -140度)
Vector2 O = new(3f, -2f);
Vector2 At(float deg, float r) { var a = deg * Mathf.Deg2Rad; return new Vector2(3f + r * MathF.Cos(a), -2f + r * MathF.Sin(a)); }
bool In(float deg, float r, float swept = -140f, float len = 1.5f) => GunbladeMath.InSweep(O, At(deg, r), 70f, swept, len, 0.3f);
Check(In(0, 1.2f) && In(69, 1.2f) && In(-69, 1.2f), "範囲の中");
Check(!In(180, 1.2f) && !In(120, 1.2f) && !In(-120, 1.2f), "後ろと真横より外");
Check(In(0, 1.79f) && !In(0, 1.81f), "届く長さ + 体の半径");
Check(In(180, 0.2f), "重なっている人には当たる");
Check(!In(-60, 1.2f, swept: -30f) && In(60, 1.2f, swept: -30f), "振り下ろした所までしか当たらない");
// 左向き(180度をまたぐ): 110度から +140度
Check(GunbladeMath.InSweep(O, At(-175, 1f), 110f, 140f, 1.5f, 0.3f) && !GunbladeMath.InSweep(O, At(0, 1f), 110f, 140f, 1.5f, 0.3f), "左向き");
// 大きい剣でも、振り終わりまでにすき間なく当たる
for (var deg = -69; deg <= 69; deg++) Check(In(deg, 4.4f, len: 4.5f), $"大剣のすき間 {deg}");

// 弾の通り道
Check(GunbladeMath.HitsPath(new(0, 0), new(1, 0), new(0.5f, 0.4f), 0.45f, out var along) && MathF.Abs(along - 0.5f) < 0.001f, "通り道の横");
Check(!GunbladeMath.HitsPath(new(0, 0), new(1, 0), new(0.5f, 0.5f), 0.45f, out _), "通り道から外れる");
Check(!GunbladeMath.HitsPath(new(0, 0), new(1, 0), new(-0.6f, 0), 0.45f, out _), "後ろには当たらない");
Check(GunbladeMath.HitsPath(new(1, 1), new(1, 1), new(1, 1.1f), 0.45f, out along) && along == 0f, "動かない時も落ちない");
Check(GunbladeMath.Quantize(-2f) == 0 && GunbladeMath.Quantize(-7f) == 355 && GunbladeMath.Quantize(358f) == 0, "5度刻み");

// 絵: 全角度・全部の大きさで、1枚で名前の上限に収まり、行の幅がそろう
int maxBytes = 0;
foreach (var weapon in new[] { Sword, Gun })
    foreach (var gold in new[] { false, true })
        foreach (var size in new[] { 0.5f, 1f, 1.5f, 6f })
            for (var angle = 0; angle < 360; angle += 5)
            {
                var art = GunbladeArt.Weapon(weapon, gold, angle, size);
                var bytes = Encoding.UTF8.GetByteCount(art.Text);
                maxBytes = Math.Max(maxBytes, bytes);
                Check(bytes <= GunbladeArt.ByteLimit, $"{weapon} {angle}度 {size}倍: {bytes}バイト");
                var plain = System.Text.RegularExpressions.Regex.Replace(art.Text, "<[^>]*>", "").Split('\n');
                Check(plain.All(r => r.Length == art.WidthCells), $"{weapon} {angle}度: 行の幅");
                Check(plain.Sum(r => r.Count(c => c == '■')) >= 12, $"{weapon} {angle}度: 絵がある");
                // 絵の中心は、手元から向いている方にある
                var a = angle * Mathf.Deg2Rad;
                var forward = art.CenterCells.x * MathF.Cos(a) + art.CenterCells.y * MathF.Sin(a);
                var side = -art.CenterCells.x * MathF.Sin(a) + art.CenterCells.y * MathF.Cos(a);
                // 銃は銃身が手より上にある形なので、中心が少し横にずれる
                Check(forward > 3f && MathF.Abs(side) < (weapon == Gun ? 3.5f : 2.5f), $"{weapon} {angle}度: 向き {forward:0.0} {side:0.0}");
                // 銃の持ち手は、左右どちらを向いても銃身より下に来る
                if (weapon == Gun && !gold && MathF.Abs(MathF.Cos(a)) > 0.7f)
                {
                    var tagged = art.Text.Split('\n');
                    Check(Array.FindLastIndex(tagged, r => r.Contains("<#a52>")) > Array.FindIndex(tagged, r => r.Contains("<#567>")), $"銃 {angle}度: 持ち手が下");
                }
            }
foreach (var super in new[] { false, true })
{
    var text = GunbladeArt.Bullet(super, super ? 4f : 1f);
    Check(Encoding.UTF8.GetByteCount(text) <= GunbladeArt.ByteLimit, "弾の大きさ");
}
if (args.Contains("--dump"))
    foreach (var gold in new[] { false, true })
        foreach (var w in new[] { Sword, Gun })
            for (var a = 0; a < 360; a += 5)
                Console.WriteLine("DUMP " + System.Text.Json.JsonSerializer.Serialize(new { w = w.ToString(), gold, a, t = GunbladeArt.Weapon(w, gold, a, 1f).Text }));
if (args.Contains("--show"))
    foreach (var (w, a) in new[] { (Sword, 0), (Sword, 45), (Sword, 90), (Gun, 0), (Gun, 135) })
        Console.WriteLine($"{w} {a}\n" + System.Text.RegularExpressions.Regex.Replace(GunbladeArt.Weapon(w, false, a, 1f).Text, "<[^>]*>", "").Replace('■', '#'));
Console.WriteLine($"Gunblader: {passed} checks passed (largest art {maxBytes} bytes)");
