using System.Text.RegularExpressions;
using TownOfHost.Modules;

var passed = 0;
void Check(bool ok, string what)
{
    if (!ok) { Console.Error.WriteLine($"FAILED: {what}"); Environment.Exit(1); }
    passed++;
}

// 送る文
Check(PhoneChatRules.Clean("  こんにちは\n元気？\r ") == "こんにちは 元気？", "改行は空白");
Check(PhoneChatRules.Clean(null) == "" && PhoneChatRules.Clean(" \n ") == "", "空の文");
Check(PhoneChatRules.Clean(new string('あ', 300)).Length == PhoneChatRules.MaxLength, "長すぎる分は切る");
Check(PhoneChatRules.Clean(new string('a', 99) + "😀😀") == new string('a', 99), "絵文字を半分に切らない");

// いつものチャットの命令
Check(PhoneChatRules.TryCommand("/cmd sc 次は 赤", out var kind, out var body) && kind == "sc" && body == "次は 赤", "/cmd sc (空白も残る)");
Check(PhoneChatRules.TryCommand("/lc すき", out kind, out body) && kind == "lc" && body == "すき", "/lc");
Check(PhoneChatRules.TryCommand("/cmd /Twinschat a", out kind, out body) && kind == "tc", "/Twinschat");
Check(PhoneChatRules.TryCommand("/cc", out kind, out body) && kind == "cc" && body == "", "本文なし");
foreach (var other in new[] { "sc これ", "/cmd pm #3 a", "/score", "/cmd h r", "", null, "/cmd", "こんにちは /sc" })
    Check(!PhoneChatRules.TryCommand(other, out _, out _), $"関係ない文: {other}");

// 折り返し
var random = new Random(1);
for (int round = 0; round < 3000; round++)
{
    var text = string.Concat(Enumerable.Range(0, random.Next(1, 100)).Select(_ => random.Next(6) switch { 0 => "a", 1 => "ｱ", 2 => "😀", 3 => " ", 4 => "漢", _ => "あ" }));
    var lines = PhoneChatRules.Wrap(text, PhoneChatRules.LineWidth);
    Check(string.Concat(lines) == text, "折り返しても文が減らない");
    Check(lines.All(line => line.Length > 0 && PhoneChatRules.Width(line) <= PhoneChatRules.LineWidth + 1.2f && !char.IsLowSurrogate(line[0])), "幅に入る");
    int caret = random.Next(text.Length + 1);
    var (window, at) = PhoneChatRules.Window(text, caret, 11f);
    Check(text.Contains(window) && at >= 0 && at <= window.Length && PhoneChatRules.Width(window) <= 11.01f, "入力欄に入る");
}
Check(PhoneChatRules.Window("あいう", 3, 11f) == ("あいう", 3), "短い文は全部見える");
Check(PhoneChatRules.Window(new string('あ', 20), 20, 5f) == ("あああああ", 5), "打っている最後が見える");

// 会話の並べ方: はみ出さない・重ならない・新しい物が下
const float area = 624f;
for (int round = 0; round < 1500; round++)
{
    var talk = new List<PhoneMessage>();
    int day = 1;
    for (int i = random.Next(1, 40); i > 0; i--) { if (random.Next(5) == 0) day++; talk.Add(new(day, (byte)random.Next(3), new string('あ', random.Next(1, 101)))); }
    int skip = random.Next(talk.Count);
    var shown = PhoneChatRules.Talk(talk, 0, skip, area);
    Check(shown.Count > 0 && shown[^1].Index == talk.Count - 1 - skip, "一番下は、とばした次の文");
    float top = 0f;
    foreach (var bubble in shown)
    {
        Check(bubble.Top >= top - 0.01f, "重ならない");
        top = bubble.BodyTop + bubble.BodyHeight;
        Check(top <= area, "下にはみ出さない");
        Check(bubble.ShowName == (talk[bubble.Index].Sender != 0), "自分の文に名前は付けない");
        Check(bubble.ShowDay == (bubble.Index == 0 || talk[bubble.Index - 1].Day != talk[bubble.Index].Day), "日の区切り");
    }
    if (shown[0].Index > 0) Check(shown[0].Top < area * 0.75f, "入る分は並べる"); else Check(shown[0].Top < 0.01f || shown.Count == talk.Count, "少ない時は上から");
}
Check(PhoneChatRules.Talk(new List<PhoneMessage>(), 0, 0, area).Count == 0, "会話なし");
Check(PhoneChatRules.Talk(new[] { new PhoneMessage(1, 1, new string('あ', 100)) }, 0, 0, area)[0].Top == 0f, "一番長い文も画面に入る");

// 一覧
var heights = new List<float> { 34, 92, 92, 34 };
heights.AddRange(Enumerable.Repeat(92f, 14));
int last = PhoneChatRules.LastSkip(heights, 716f);
Check(last > 0 && last + PhoneChatRules.Fit(heights, last, 716f) == heights.Count, "最後まで送れる");
Check(PhoneChatRules.LastSkip(heights.Take(4).ToList(), 716f) == 0 && PhoneChatRules.Fit(heights, 0, 716f) == 9, "入る時は送らない");

// 記録と、読んでいない数
var log = new PhoneLog();
var impostor = new PhoneThread(5, 0); var umi = PhoneThread.With(3);
log.Add(impostor, new(1, 1, "a"), false); log.Add(umi, new(1, 3, "b"), false); log.Add(umi, new(1, 3, "c"), false); log.Add(umi, new(1, 0, "d"), true);
Check(log.Unread(umi) == 2 && log.Unread(impostor) == 1 && log.UnreadIn(new[] { umi, impostor }) == 3 && log.UnreadIn(new[] { umi }) == 2, "読んでいない数");
Check(log.Latest(umi) > log.Latest(impostor), "新しい会話が上");
log.See(umi);
Check(log.Unread(umi) == 0 && log.Read(umi).Count == 3 && log.Read(PhoneThread.With(9)).Count == 0, "読んだ後");
for (int i = 0; i < 500; i++) log.Add(umi, new(2, 3, i.ToString()), true);
Check(log.Read(umi).Count == PhoneLog.Keep && log.Read(umi)[^1].Text == "499", "古い分から消す");
log.Clear();
Check(log.Read(umi).Count == 0 && log.Unread(impostor) == 0, "次の試合では空");

// 中身が変わった時だけ送り直す
var one = new PhoneState(2, true, new[] { new PhoneGroup(impostor, true, new byte[] { 1, 2 }) });
Check(one.Signature == (one with { }).Signature && one.Signature != (one with { Day = 3 }).Signature && one.Signature != (one with { CanPrivate = false }).Signature, "目印");
Check(one.Signature != new PhoneState(2, true, new[] { new PhoneGroup(impostor, false, new byte[] { 1, 2 }) }).Signature
    && one.Signature != new PhoneState(2, true, new[] { new PhoneGroup(impostor, true, new byte[] { 12 }) }).Signature, "目印 (グループ)");
Check(!new PhoneState(1, false, Array.Empty<PhoneGroup>()).Any && one.Any, "設定がOFFなら何も出さない");

// ホストモードには影響しない・見てよい人だけに送る
var root = AppContext.BaseDirectory;
while (!File.Exists(Path.Combine(root, "TownOfHost.csproj"))) root = Path.GetDirectoryName(root)!;
string Read(string path) => File.ReadAllText(Path.Combine(root, path)).Replace("\r", "");
var chat = Read("Modules/ClientMode/PhoneChat.cs");
Check(chat.Contains("Serving => ClientMode.Active && GameStates.IsMeeting && !GameStates.ExiledAnimate;"), "クライアントモードの会議だけ");
Check(chat.Contains("callId == (byte)CustomRPC.PhoneChat && ClientMode.RoomActive;"), "ほかのモードでは参加者からの通信を受けない");
Check(chat.Contains("if (!Serving || !CanTalk(MeetingHud.Instance) || !Present(from) || !from.IsAlive()"), "送ってよい人をホストが確かめる");
Check(chat.Contains("if (!fromHost || AmongUsClient.Instance.AmHost) return;"), "ホスト以外からの中身は受けない");
// ホストモードの陣営チャット: 会議のホストだけが決め、役の決め方はスマホと同じ。知らせるのは MOD 入りの本人に、送れるグループだけ
var side = Read("Modules/ClientMode/PhoneChat.HostMode.cs");
Check(side.Contains("AmongUsClient.Instance.AmHost && !ClientMode.Active") && side.Contains("var circles = Circles();"), "ホストモードの会議だけ");
Check(side.Contains("if (!local && !viewer.IsModClient()) continue;") && side.Contains("circle.Speakers.Contains(viewer.PlayerId)).Select(circle => circle.Thread)"), "本人のグループだけ");
Check(!Regex.IsMatch(side, @"Members|Speakers\)"), "仲間の名前は送らない");
foreach (var word in new[] { "SecretChatNowGroup", "SecretChatGroup" }) Check(Read("Modules/SecretChat.cs").Contains($"\"{word}\"") && Regex.Matches(Read("Resources/string.csv"), $"\n\"{word}\",\"").Count == 1, $"文言 {word}");
Check(!Regex.IsMatch(chat, @"Logger\.\w+\([^\n]*(text|body)"), "会話の中身を記録に残さない");
foreach (var option in new[] { "ImpostorHideChat", "JackalHideChat", "OnmyojiHideChat", "PavlovHideChat", "StandHideChat", "RaccoonHideChat", "ConnectingHideChat", "LoversHideChat", "CupidHideChat", "TwinsHideChat", "FreeterHideChat", "OptionGameChatHideChat" })
    Check(chat.Contains($"Options.{option}"), $"設定 {option}");
Check(Read("Modules/SecretChat.cs").Contains("Usable => !PhoneChat.Shown && (CanPrivate || "), "スマホがある時は、秘匿ボタンを出さない");
Check(Regex.Matches(Read("Patches/ChatCommandPatch.cs"), @"PhoneChat\.TakeCommand\(").Count == 2, "いつものチャットの命令もスマホに回す");
var view = Read("Modules/ClientMode/PhoneChatView.cs");
var csv = Read("Resources/string.csv");
foreach (Match key in Regex.Matches(view, "\"(PhoneChat[A-Z]\\w+)\"")) Check(Regex.Matches(csv, $"\n\"{key.Groups[1].Value}\",\"").Count == 1, $"文言 {key.Groups[1].Value}");
foreach (Match image in Regex.Matches(view, "(?:Sprite\\([\\w.]+, |Image\\([^\"\n]*)\"(\\w+)\"")) Check(File.Exists(Path.Combine(root, "Resources/PhoneChat", image.Groups[1].Value + ".png")), $"絵 {image.Groups[1].Value}");

Console.WriteLine($"PhoneChat: {passed} passed");
