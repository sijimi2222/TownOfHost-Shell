using System.Text.RegularExpressions;
using TownOfHost.Modules;

int passed = 0;
void Check(bool ok, string name) { if (!ok) throw new Exception("失敗: " + name); passed++; }
byte[] Ids(int count) => Enumerable.Range(1, count).Select(i => (byte)i).ToArray();
List<(float At, byte Id, bool GaveUp)> Run(BlackoutWatch watch, float from, float to, bool rescue = true, Action<float> each = null)
{
    var got = new List<(float, byte, bool)>();
    for (float now = from; now <= to; now += 0.1f)
    {
        each?.Invoke(now);
        if (!watch.TryNext(now, out var id, out var gaveUp)) continue;
        got.Add((now, id, gaveUp));
        if (!gaveUp && rescue) watch.Rescued(id, now);
    }
    return got;
}
bool Near(float a, float b) => Math.Abs(a - b) < 0.25f;

// 1人だけ止まっている: 始めは25秒、だめなら24秒後にもう1回、それでもだめならあきらめる
var watch = new BlackoutWatch();
watch.Begin(100f, Ids(10), false);
for (byte id = 2; id <= 10; id++) watch.Active(id);
var log = Run(watch, 100f, 200f);
Check(log.Count == 3 && log.All(x => x.Id == 1), "1人だけを3回扱う");
Check(Near(log[0].At, 125f) && !log[0].GaveUp && Near(log[1].At, 149f) && !log[1].GaveUp && Near(log[2].At, 173f) && log[2].GaveUp, "助ける時刻");
Check(!watch.Watching, "あきらめたら終わり");
// 放置とみた人は、次のターンでは見張らない。何か届けば、その次からまた見張る
watch.End();
watch.Begin(300f, Ids(10), false);
Check(!watch.Waits(1) && watch.Waits(2), "放置の人は見張らない");
watch.End();
watch.Chat(1, "ただいま", 350f);
watch.Begin(400f, Ids(10), false);
Check(watch.Waits(1), "会議で話したら、また見張る");
for (byte id = 2; id <= 10; id++) watch.Active(id);
Check(Near(Run(watch, 400f, 421f)[0].At, 420f), "会議の後は20秒");
// 1回助けた所で会議になり、何も届いていなければ、次は見張らない。助ける前に会議になった人は次も見張る
watch.End();
watch.Begin(500f, Ids(3), false);
Check(!watch.Waits(1) && watch.Waits(2) && watch.Waits(3), "助けた後に黙っている人だけ外す");

// ほとんどの人が止まっている: 11秒で1人ずつ全員
watch = new BlackoutWatch();
watch.Begin(0f, Ids(8), false);
watch.Active(1); watch.Active(2);
log = Run(watch, 0f, 12f);
Check(log.Count == 6 && log.All(x => x.At is > 10.9f and < 12f) && log.Select(x => x.Id).SequenceEqual(new byte[] { 3, 4, 5, 6, 7, 8 }), "4分の3が止まったら早く助ける");
watch = new BlackoutWatch();
watch.Begin(0f, Ids(8), false);
for (byte id = 1; id <= 3; id++) watch.Active(id);
Check(Run(watch, 0f, 24f).Count == 0, "半分くらいなら待つ");
watch = new BlackoutWatch();
watch.Begin(0f, Ids(2), false);
Check(Run(watch, 0f, 24f).Count == 0, "2人では早めない");
// エアシップは場所を選ぶ時間の分だけ待ち、まとめて早めない
watch = new BlackoutWatch();
watch.Begin(0f, Ids(8), true);
Check(Run(watch, 0f, 34f).Count == 0 && Run(watch, 34f, 36f).Count == 8, "エアシップは10秒長い");

// 暗転を訴えた人
foreach (var word in new[] { "暗転した", "画面真っ暗なんだけど", "まっくら", "Black Screen", "BLACKOUT!" }) Check(BlackoutWatch.Complains(word), "訴え " + word);
foreach (var word in new[] { "こんにちは", "", null, "黒は白", "暗い" }) Check(!BlackoutWatch.Complains(word), "訴えでない " + word);
watch = new BlackoutWatch();
watch.Begin(0f, Ids(9), false);
for (byte id = 2; id <= 9; id++) watch.Active(id);
Check(!watch.Chat(1, "こんにちは", 5f) && watch.Waits(1), "ふつうのチャットは、動いている印にしない");
Check(watch.Chat(1, "暗転した", 6f) && Near(Run(watch, 6f, 8f)[0].At, 6.5f), "訴えたら0.5秒で助ける");
Check(!watch.Chat(1, "暗転した", 9f) && Run(watch, 9f, 29f).Count == 0, "演出の間に何度書いても重ねない");
Check(!watch.Chat(2, "暗転した", 9f), "動いている人は助けない");

// 歩いたかどうか
(bool Waits, string Name) Walk(string name, Func<int, (float X, float Y)> path, float start = 3f)
{
    var w = new BlackoutWatch();
    w.Begin(0f, Ids(1), false);
    for (int i = 0; i < 12; i++) { float now = start + i * 0.4f; var (x, y) = path(i); w.Step(1, x, y, now); }
    return (w.Waits(1), name);
}
foreach (var (waits, name) in new[] { Walk("止まっている", _ => (1f, 1f)), Walk("ワープ1回", i => i < 5 ? (0f, 0f) : (20f, 5f)), Walk("通信のゆれ", i => (i % 2 * 0.05f, 0f)), Walk("始めの2秒だけ", i => (i * 0.5f, 0f), -3.5f) }) Check(waits, name);
Check(!Walk("歩く", i => (i * 0.9f, 0f)).Waits, "歩いている");
watch = new BlackoutWatch();
watch.Begin(0f, Ids(1), false);
Check(watch.StepDue(0f) && !watch.StepDue(0.3f) && watch.StepDue(0.41f), "位置を見る間隔");
// 足止めされている間は延ばす
Check(Run(watch, 25f, 60f, false, now => watch.Postpone(1, now)).Count == 0, "足止め中は助けない");

// 本体とのつなぎ
var root = AppContext.BaseDirectory;
while (!File.Exists(Path.Combine(root, "TownOfHost.csproj"))) root = Path.GetDirectoryName(root)!;
string Read(string path) => File.ReadAllText(Path.Combine(root, path)).Replace("\r", "");
var rescue = Read("Modules/BlackoutRescue.cs");
Check(rescue.Contains("AmongUsClient.Instance.AmHost && Options.BlackoutAutoRescue?.GetBool() == true"), "ホストで設定がONの時だけ");
Check(rescue.Contains("!pc.AmOwner && !pc.isDummy && pc.GetClientId() >= 0 && !pc.IsModClient()"), "MODなしの参加者だけ");
Check(rescue.Contains("if (!Calm) continue;\n            SendPlayers(clientId, asAlive: false);\n            AntiBlackout.ResetSetRole(pc);"), "会議中は役を送らない");
Check(rescue.Contains("info.IsDead = dead;\n                            info.DirtyBits = dirty;"), "本当の生死は変えない");
Check(!Regex.IsMatch(rescue, @"SendOrDisconnect\(writer\);[\s\S]*SendOrDisconnect\("), "送る所は1つ (本人あてだけ)");
Check(Read("Modules/RPC.cs").Contains("BlackoutRescue.OnRpc(__instance, callId, reader);"), "通信の受け口");
Check(!Regex.IsMatch(rescue, @"Logger\.(Info|Warn)\([^\n]*(ReadString|GetRealName)"), "記録に名前や文を残さない");
Check(Regex.Matches(Read("Modules/OptionHolder.cs"), "BooleanOptionItem.Create\\(105019, \"BlackoutAutoRescue\", true").Count == 1, "設定は最初からON");
foreach (var key in new[] { "BlackoutAutoRescue", "BlackoutAutoRescueInfo", "BlackoutRescueSent", "BlackoutRescueStill" }) Check(Regex.Matches(Read("Resources/string.csv"), $"\n\"{key}\",\"").Count == 1, "文言 " + key);
Console.WriteLine($"BlackoutRescue: {passed} passed");
