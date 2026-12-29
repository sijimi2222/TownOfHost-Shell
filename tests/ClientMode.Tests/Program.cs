using System.Text.RegularExpressions;
using TownOfHost.Modules;

int passed = 0;
void Check(bool ok, string name) { if (!ok) throw new Exception("FAIL " + name); passed++; }

// 0.5秒ごとに見た時、何秒に何をするか
List<(float At, ClientModeGate.Act Act)> Run(ClientModeGate gate, int id, float from, float to, Func<float, bool> ready)
{
    var result = new List<(float, ClientModeGate.Act)>();
    for (float t = from; t <= to; t += .5f)
        if (gate.Check(id, ready(t), t) is var act && act != ClientModeGate.Act.None) result.Add((t, act));
    return result;
}
const ClientModeGate.Act Ask = ClientModeGate.Act.Ask, Kick = ClientModeGate.Act.Kick;
Check(Run(new(), 1, 100, 160, _ => true).Count == 0, "Shell の人には何もしない");
Check(Run(new(), 1, 100, 120, _ => false).SequenceEqual(new[] { (105f, Ask), (110f, Ask), (115f, Ask), (120f, Kick) }), "3回聞き直して20秒で退出");
Check(Run(new(), 1, 100, 160, t => t >= 108).SequenceEqual(new[] { (105f, Ask) }), "遅れて返事が来たら残れる");
var two = new ClientModeGate();
Run(two, 1, 100, 115, _ => false);
Check(two.Check(2, false, 115.5f) == ClientModeGate.Act.None && Run(two, 2, 116, 119, _ => false).Count == 0, "後から来た人の時間は別に数える");
two.Clear();
Check(two.Check(1, false, 121f) == ClientModeGate.Act.None, "部屋を作り直したら数え直す");

var root = new DirectoryInfo(AppContext.BaseDirectory);
while (root != null && !File.Exists(Path.Combine(root.FullName, "TownOfHost.csproj"))) root = root.Parent;
string Read(string path) => File.ReadAllText(Path.Combine(root.FullName, path));
string Flat(string path) => Regex.Replace(Read(path), @"\s+", " ");

var mode = Read("Modules/ClientMode/ClientMode.cs");
Check(Guid.TryParse(Regex.Match(mode, "RegistrationGuid = \"([^\"]+)\"").Groups[1].Value, out var guid)
    && guid == Guid.Parse("95492a97-bec5-4b94-9838-9098c1ea783f"), "登録の番号は変えない");
Check(mode.Contains("Main.ClientModeRoom.Value ? RegistrationGuid : \"\""), "OFF の時は登録を消す");
Check(Regex.IsMatch(Read("main.cs"), @"ClientModeRoom = Config\.Bind\([^\n]+\n\s*ClientModeRoom\.Value = false;"), "起動するたびに OFF");
Check(Flat("Patches/GameStartManagerPatch.cs").Contains("ClientMode.RoomActive ? !ClientMode.Ready(client.Character.PlayerId) : !MatchVersions(client.Character.PlayerId, true)"), "ホストモードの確認は今までのまま");
Check(Flat("Patches/GameStartManagerPatch.cs").Contains("Prefix(GameStartManager __instance) { if (!ClientMode.CanBegin()) return false;"), "確認できない人がいる間は始めない");
Check(Flat("Patches/onGameStartedPatch.cs").Contains("ClientMode.OnGameStart();"), "試合の始まりにモードを決める");
Check(Flat("Modules/RPC.cs").Contains("writer.Write(ClientMode.Protocol); AmongUsClient.Instance.FinishRpcImmediately(writer); Main.playerVersion[PlayerControl"), "版はバージョン確認の最後に足す");

// MODを入れた参加者が、試合の始まりに「不正な通信」でキックされていた (2026-12-27)。両方のモードの話
foreach (var (file, type) in new[] { ("Roles/Core/RoleBase.cs", "class RoleRPCSender"), ("Roles/Core/CustomRoleManager.cs", "class SubRoleRPCSender") })
{
    var sender = Regex.Replace(Flat(file), @"// [^/]*?(?=if \()", "");
    sender = sender[sender.IndexOf(type)..];
    Check(sender[sender.IndexOf("public void Dispose()")..].StartsWith("public void Dispose() { if (!AmongUsClient.Instance.AmHost || !PlayerCatch.AnyModClient()) { Writer.Recycle(); return; }"), type + " は参加者からは送らない");
}
var handler = Flat("Modules/RPC.cs");
Check(handler.Contains("static bool IsRoleSync(byte callId) => callId is (byte)CustomRPC.CustomRoleSync or (byte)CustomRPC.CustomSubRoleSync;"), "役のデータの通信は2種類だけ");
Check(handler.Contains("if (AmongUsClient.Instance.AmHost && !IsRoleSync(callId)) { AmongUsClient.Instance.KickPlayer("), "古い版の参加者が役のデータを送ってきてもキックしない。ほかの不正な通信は今までどおり");
int drop = handler.IndexOf("if (__instance.PlayerId != 0 && IsRoleSync(callId)) return;"), dispatch = handler.IndexOf("CustomRoleManager.DispatchRpc(reader");
Check(drop > 0 && drop < handler.IndexOf("SubRoleRPCSender.DispatchRpc(reader)") && drop < dispatch, "キックしない代わりに、参加者から来た役のデータは使わない");
foreach (var file in Directory.GetFiles(Path.Combine(root.FullName, "Roles"), "*.cs", SearchOption.AllDirectories))
    foreach (Match m in Regex.Matches(File.ReadAllText(file), @"CustomRPC\.Custom(Sub)?RoleSync\b"))
        Check(Path.GetFileName(file) is "RoleBase.cs" or "CustomRoleManager.cs" or "LessThan.cs", "役のデータは決まった送り方だけを使う: " + Path.GetFileName(file));

var csv = File.ReadAllLines(Path.Combine(root.FullName, "Resources/string.csv"));
Check(Flat("Patches/GameStartManagerPatch.cs").Contains("StartButton.gameObject.SetActive(false); ClientMode.OnStartHidden();"), "確認待ちで隠したことを覚える");
Check(Flat("Patches/GameStartManagerPatch.cs").Contains("else ClientMode.RestoreStart(__instance);"), "そろったら開始ボタンを戻す");
Check(Flat("Modules/ClientMode/ClientMode.cs").Contains("=> PlayerControl.LocalPlayer != null && PlayerControl.LocalPlayer.PlayerId == playerId ||"), "自分はいつも確認済み");
foreach (var key in new[] { "ClientMode", "ClientModeInfo", "ClientModeCreateInfo", "HostModMode", "HostModModeInfo", "ClientModeRow", "ClientModeLobby", "ClientModeNotReady", "ClientModeKicked" })
    Check(csv.Count(l => l.StartsWith($"\"{key}\",")) == 1, "文章 " + key);

// 使う絵が全部あること (名前を間違えると何も出ない)
var images = Regex.Matches(Read("Modules/ClientMode/NovaBeamVisual.cs"), "Add\\(\"(\\w+)\"").Select(m => m.Groups[1].Value).ToArray();
Check(images.Length == 13, "ノヴァの絵の数");
foreach (var image in images)
{
    var bytes = File.ReadAllBytes(Path.Combine(root.FullName, "Resources/ClientMode", image + ".png"));
    int Size(int at) => bytes[at] << 24 | bytes[at + 1] << 16 | bytes[at + 2] << 8 | bytes[at + 3];
    var unit = float.Parse(Regex.Match(Read("Modules/ClientMode/NovaBeamVisual.cs"), $"Add\\(\"{image}\", (\\d+)f").Groups[1].Value);
    Check(Size(20) == unit && Size(16) == (image.EndsWith("Cap") ? unit / 2 : unit), "絵の大きさ " + image);
}

// 役の絵: 使う画像が全部あり、読み込む大きさと合っていること
var role = Read("Modules/ClientMode/RoleVisual.cs");
var build = role[role.IndexOf("private void Build()")..role.IndexOf("private void Draw()")];
var draw = role[role.IndexOf("private void Draw()")..];
var used = Regex.Matches(build, "\\(\"(\\w+)\"").Select(m => m.Groups[1].Value).Distinct().ToArray();
Check(used.Length >= 40, "役の絵の数 " + used.Length);
foreach (var image in used)
{
    var bytes = File.ReadAllBytes(Path.Combine(root.FullName, "Resources/ClientMode", image + ".png"));
    int width = bytes[18] << 8 | bytes[19], height = bytes[22] << 8 | bytes[23];
    var line = Regex.Match(role, $"\"{image}\"[^\n]*=> (\\d+)f,");
    Check((image.EndsWith("Cap") ? width * 2 : width) == height && height == (line.Success ? int.Parse(line.Groups[1].Value) : 128), $"絵の大きさ {image} {width}x{height}");
}
// どの種類も、部品の用意と描き方の両方があり、描く時に無い部品を使わないこと
string Case(string text, string art) => Regex.Match(text, $@"case ClientArt\.{art}:(?s:.*?)break;").Value;
foreach (var art in Enum.GetNames<ClientArt>().Where(a => a != "None"))
{
    int have = Regex.Matches(Case(build, art), "\\(\"\\w+\", ").Count;
    var indexes = Regex.Matches(Case(draw, art), @"\bP\((\d+)").Select(m => int.Parse(m.Groups[1].Value)).ToArray();
    Check(have > 0 && indexes.Length > 0 && indexes.Max() < have, "絵の用意と描き方 " + art);
    Check(!Case(draw, art).Contains("Label(") || Case(build, art).Contains("AddText("), "文字の用意 " + art);
}

// 通信の番号は1バイト。最後が255なので、次に足す時も空いている番号を使う
var numbers = new Dictionary<string, int>();
int number = -1;
foreach (Match m in Regex.Matches(Regex.Match(Read("Modules/RPC.cs"), @"enum CustomRPC\s*\{(.*?)\n    \}", RegexOptions.Singleline).Groups[1].Value, @"^\s*(\w+)(?: = (\d+))?,", RegexOptions.Multiline))
    numbers[m.Groups[1].Value] = number = m.Groups[2].Success ? int.Parse(m.Groups[2].Value) : number + 1;
Check(numbers.Count == 36 && numbers.Values.Max() <= 255 && numbers.Values.Distinct().Count() == numbers.Count, "通信の番号があふれない・重ならない");
Check(numbers["PhoneChat"] == 234 && numbers["PingPong"] == 235 && numbers["ClientModeAim"] == 236 && numbers["ClientModeDraw"] == 238 && numbers["ClientModeStage"] == 237 && numbers["SyncTestBot"] == 255 && numbers["CustomRoleSync"] == 248, "今までの番号は変えない");

// 送る列: 同じ絵は最後の変更だけ残る
var queue = new ClientDrawQueue();
var look = new ClientLook(ClientArt.Star);
queue.Show(1, look, 0, 0); queue.Move(1, 5, 6); queue.Show(2, look, 1, 1); queue.Move(3, 7, 7); queue.Move(3, 8, 8);
Check(queue.Count == 3 && queue.Take(1)[0] == new ClientDrawQueue.Command(ClientDrawQueue.Op.Show, 1, look, 5, 6), "出すと動かすは1つになる");
queue.Remove(2); queue.Move(2, 9, 9);
var rest = queue.Take(30);
Check(rest.Length == 2 && rest[0].X == 8 && rest[1].Op == ClientDrawQueue.Op.Remove && queue.Count == 0, "消した絵は動かさない");
for (ushort i = 1; i <= 70; i++) queue.Move(i, i, 0);
Check(queue.Take(30).Length == 30 && queue.Take(30)[^1].Id == 60 && queue.Take(30).Length == 10, "多い時は分けて全部送る");
Check(ClientLook.Hex("#ffb347") == 0xffb347 && new ClientLook(ClientArt.Star, Color: ClientLook.Player(7)).PlayerColor == 7 && look.PlayerColor == -1, "色");

// 会議の後にまた出す絵と、会議で消す絵
Check(new ClientLook(ClientArt.Web).Lasts && new ClientLook(ClientArt.Cage).Lasts && !new ClientLook(ClientArt.Beam).Lasts && !new ClientLook(ClientArt.Star).Lasts, "会議で残す絵");
// 災害は全部、来る前の知らせを出し、当たる広さは判定と同じ値から作ること
foreach (var art in new[] { "Meteor", "Quake", "Sand", "Lava", "Hole", "Tornado", "Tsunami", "Collapse" })
    Check(Case(draw, art).Contains("Warn(") && Case(build, art).Contains("(\"Glow\", Ground), (\"Ring\", Ground - 0.001f)"), "災害の知らせ " + art);
var disaster = Read("Modules/GameMode/NaturalDisasters.cs");
Check(disaster.Contains("float size = HazardRadius * 2f;") && disaster.Contains("GetHazardRadius(this) * 2f") && disaster.Contains("TornadoRadius * 2f"), "災害の広さ");

// 狙い (マウス・指)
Check(new[] { 0f, 12.34f, 179.99f, -90f, 359.99f, 725f }.All(a => ClientAimRules.Difference(ClientAimRules.Unpack(ClientAimRules.Pack(a)), a) < 0.02f), "向きを送って戻す");
Check(MathF.Abs(ClientAimRules.Difference(350, 10) - 20) < .001f && MathF.Abs(ClientAimRules.Difference(-179, 179) - 2) < .001f && ClientAimRules.Difference(0, 180) == 180, "向きの差");
Check(ClientAimRules.ShouldSend(true, 0, 0, 0) && !ClientAimRules.ShouldSend(false, 10, 10, 99) && !ClientAimRules.ShouldSend(false, 10, 60, .1f) && ClientAimRules.ShouldSend(false, 10, 60, .15f) && !ClientAimRules.ShouldSend(false, 10, 11, .2f) && ClientAimRules.ShouldSend(false, 10, 11, .3f), "動いた時だけ、1秒に7回まで送る");
{
    int sent = 0; float last = 0, at = -1;
    for (int i = 0; i < 600; i++) { float now = i * 3f % 360f, t = i / 60f; if (ClientAimRules.ShouldSend(i == 0, last, now, t - at)) { sent++; last = now; at = t; } }
    Check(sent <= 68, "回し続けても、10秒で約67回まで");
}
Check(ClientAimRules.Holds(1f, true) && !ClientAimRules.Holds(2f, true) && ClientAimRules.Holds(99f, false), "指を離した後");
var rpc = Flat("Modules/RPC.cs"); var aimCode = Flat("Modules/ClientMode/ClientAim.cs");
Check(rpc.Contains("&& !ClientAim.Accepts(callId) && !PhoneChat.Accepts(callId) && callId != (byte)CustomRPC.PingPong)") && aimCode.Contains("callId == (byte)CustomRPC.ClientModeAim && ClientMode.RoomActive") && aimCode.Contains("if (!ClientMode.Active || player == null || !player.IsAlive()) return;") && mode.Contains("Protocol = 10;"), "狙いの通信はクライアントモードだけ");
foreach (var path in new[] { "Impostor/Nova", "Impostor/Sniper", "Impostor/Gimlet", "Impostor/Gunblader", "Impostor/BubbleBomber", "Neutral/Snowballer" })
    Check(Read($"Roles/{path}.cs") is var aimer && aimer.Contains("ClientAim.Want(Player") && aimer.Contains("ClientAim.TryGet(Player"), "狙い " + path);
// 受付を消してよいのは Stop と Reset だけ (試合の準備中に消すと、その試合の間ずっと狙えない)
Check(aimCode.Split("on = trigger = ").Length == 3 && aimCode.Contains("ShipStatus.Instance == null) return;"), "狙いの受付を途中で消さない");
Check(aimCode.Contains("if (Clicked(me))") && aimCode.Contains("if (Main.IsAndroid() || !Input.GetMouseButtonDown(0)) return false;") && aimCode.Contains("return !OnControls(Input.mousePosition);"), "PC はクリックで発射");
Check(ClientAimRules.IsButtonSize(1.1f, 1.1f) && ClientAimRules.IsButtonSize(3f, .6f) && !ClientAimRules.IsButtonSize(13f, 6f) && !ClientAimRules.IsButtonSize(5f, 5f), "画面に広がる部品はボタンと数えない");
Check(!aimCode.Contains("LeftStickDeadZone") && aimCode.IndexOf("TrackFingers();") < aimCode.IndexOf("if (!on) return;"), "指は狙い始める前から覚える");
var sniper = Read("Roles/Impostor/Sniper.cs");
Check(sniper.Contains("() => UsesPhantom ? RoleTypes.Phantom : RoleTypes.Shapeshifter,") && sniper.Contains("ClientMode.Active ? OpCanShape?.GetBool() == false"), "スナイパーのボタンはクライアントモードだけファントム");
Check(Read("Patches/ActionButtonPatch.cs").Contains("Sniper.HoldsPhantom(player)) return false;") && Read("Patches/PlayerContorols/RoleAbilityPatch.cs").Contains("Sniper.HoldsPhantom(__instance)) return false;"), "スナイパーは透明にならない");

// 公式の MOD 規約が求める免責文
Check(Read("README.md").Contains("This mod is not affiliated with Among Us or Innersloth LLC, and the content contained therein is not endorsed or otherwise sponsored by Innersloth LLC. Portions of the materials contained herein are property of Innersloth LLC. © Innersloth LLC."), "免責文");
Console.WriteLine($"ClientMode.Tests: {passed} passed");
