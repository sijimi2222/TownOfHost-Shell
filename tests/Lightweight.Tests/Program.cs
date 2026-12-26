using TownOfHost.Modules;

int passed = 0;
void Check(bool ok, string name) { if (!ok) throw new Exception("NG: " + name); passed++; }

// フレーム数: 落とすのは「ON・ほかの窓を見ている・試合の外・秒読みでない」の時だけ
foreach (bool on in new[] { false, true })
    foreach (bool focused in new[] { false, true })
        foreach (bool match in new[] { false, true })
            foreach (bool count in new[] { false, true })
                Check(LightweightPolicy.ShouldCapFps(on, focused, match, count) == (on && !focused && !match && !count), "fps条件");
Check(LightweightPolicy.CappedFps(-1) == 30 && LightweightPolicy.CappedFps(0) == 30 && LightweightPolicy.CappedFps(60) == 30, "30に落とす");
Check(LightweightPolicy.CappedFps(20) == 20 && LightweightPolicy.CappedFps(30) == 30, "もともと30以下はそのまま");

// 待機スレッド
Check(LightweightPolicy.WorkerCount(15, 2) == 2, "15→2");
Check(LightweightPolicy.WorkerCount(2, 2) == -1 && LightweightPolicy.WorkerCount(1, 2) == -1, "増やさない");
Check(LightweightPolicy.WorkerCount(15, 0) == -1 && LightweightPolicy.WorkerCount(15, -3) == -1, "0は変えない");

// メモリを返す時
List<int> Run(int seconds, Func<int, bool> focused, Func<int, bool> match, Func<int, bool> count)
{
    var s = new MemoryTrimSchedule(); var hits = new List<int>();
    for (int t = 0; t <= seconds; t++) if (s.Step(t, focused(t), match(t), count(t))) hits.Add(t);
    return hits;
}
Check(Run(600, _ => true, _ => false, _ => false).SequenceEqual(new[] { 21 }), "起動して落ち着いた時の1回だけ");
Check(Run(600, _ => true, t => t is >= 100 and < 400, _ => false).SequenceEqual(new[] { 21, 408 }), "試合が終わって8秒後");
Check(Run(600, _ => false, t => t >= 25, _ => false).SequenceEqual(new[] { 21 }), "試合中は返さない");
Check(Run(300, t => t is < 100 or > 200, _ => false, _ => false).SequenceEqual(new[] { 21, 131 }), "裏に回して30秒後に1回だけ");
Check(Run(600, _ => true, t => t is >= 100 and < 400 or >= 405, _ => false).SequenceEqual(new[] { 21 }), "すぐ次の試合が始まったら返さない");
Check(Run(100, _ => true, _ => false, t => t == 21).Count == 0, "秒読み中は返さない");

// ソースと資料
var root = new DirectoryInfo(AppContext.BaseDirectory);
while (root != null && !File.Exists(Path.Combine(root.FullName, "TownOfHost.csproj"))) root = root.Parent;
string Read(string p) => File.ReadAllText(Path.Combine(root.FullName, p));
var csproj = Read("TownOfHost.csproj");
foreach (var name in new[] { "string.csv", "achievements.csv" })
{
    Check(csproj.Contains($@".\Resources\{name}"), name + " を圧縮する");
    Check(Read("Modules/Translator.cs").Contains($"OpenTable(assembly, \"TownOfHost.Resources.{name}\")"), name + " を圧縮から読む");
}
var csv = File.ReadAllLines(Path.Combine(root.FullName, "Resources/string.csv"));
foreach (var key in new[] { "LightInBackground", "LightInBackgroundInfo" })
    Check(csv.Count(l => l.StartsWith($"\"{key}\",")) == 1, "文章 " + key);
// DLL に入れない画像が、どこからも読まれていないこと
var code = string.Concat(new[] { "Modules", "Patches", "Roles", "Helpers" }.SelectMany(d => Directory.GetFiles(Path.Combine(root.FullName, d), "*.cs", SearchOption.AllDirectories)).Select(File.ReadAllText));
Check(!code.Contains("\"#U") && !code.Contains("タイトルなし.png") && !code.Contains("ShowOption.jpg"), "外した画像を使っていない");
// 毎フレームの名前探しが戻っていないこと
Check(!Read("Patches/HudPatch.cs").Contains("GameObject.Find(\"Main Camera/Hud/TaskDisplay\")?"), "HUDの部品探し");
// 役職の「？」の説明が出るパネルは、設定画面の間は隠れていても出す
Check(Read("Patches/HudPatch.cs").Contains("if (!__instance.TaskPanel.gameObject.activeSelf) __instance.TaskPanel.gameObject.SetActive(true);"), "「？」の説明のパネル");
Check(Read("Patches/PlayerContorols/FixedUpatePatch.cs").Contains("ShowLobbyName(__instance, lobbyText"), "ロビーの名前は1回だけ書く");
Console.WriteLine($"Lightweight.Tests: {passed} passed");
