using System.Collections.Generic;
using UnityEngine;

namespace TownOfHost.Modules;

// 役の絵 (クライアントモードだけ)。何をどこに出すかは ClientLook で届き、細かい動きは各自の画面で作る。
// 当たり判定は今まで通りホストの役の中で行い、ここは見た目だけ。
internal sealed class RoleVisual : ClientVisual
{
    // 位置と向きは役ごとに違う間隔で届く。前に届いてからの時間と同じだけかけて、次の位置へ動かす
    private const float ShortestStep = 0.05f, LongestStep = 0.2f;
    private const float JumpDistance = 3f;   // これより遠くへ動いた時は、間をつながずに移す
    private const float FadeOutTime = 0.15f;
    // 奥行き。Ground は人の足元の下、Back はすぐ後ろ、Front はすぐ手前、Top は何よりも手前
    private const float Ground = 0.01f, Back = 0.002f, Front = -0.002f, Top = -1f;

    private readonly List<SpriteRenderer> parts = new();
    private TMPro.TextMeshPro text;
    private ClientLook look;
    private Vector2 target, at;
    private float speed, turn, angle, age, changed, sinceSet, grown, fade = 1f;
    private bool finishing;

    internal ClientArt Art => look.Art;
    internal override bool StaysThroughMeeting => look.Lasts;
    internal bool Covers(byte playerId) => look.Follow == playerId && (look.Art is ClientArt.Charge or ClientArt.Beam);

    internal RoleVisual(ClientLook look, Vector2 position) : base("RoleVisual." + look.Art)
    {
        this.look = look;
        target = at = position;
        angle = look.Angle;
        grown = look.Size;
        Build();
    }

    internal void Set(ClientLook next, Vector2 position)
    {
        if (next.Number != look.Number || next.Flag != look.Flag) changed = 0f;
        if (next.Follow != look.Follow) at = position;
        turn = Mathf.Abs(Mathf.DeltaAngle(angle, next.Angle)) / Mathf.Clamp(sinceSet, ShortestStep, LongestStep);
        look = next;
        MoveTo(position);
    }

    internal void MoveTo(Vector2 position)
    {
        target = position;
        float distance = Vector2.Distance(at, target);
        if (distance > JumpDistance) at = target;
        speed = distance / Mathf.Clamp(sinceSet, ShortestStep, LongestStep);
        sinceSet = 0f;
    }

    /// <summary>少しの間で薄くなって消える</summary>
    internal void Finish() => finishing = true;

    internal override bool Tick(float deltaTime)
    {
        age += deltaTime;
        changed += deltaTime;
        sinceSet += deltaTime;
        if (finishing)
        {
            fade -= deltaTime / FadeOutTime;
            if (fade <= 0f) return false;
        }
        at = Vector2.MoveTowards(at, target, speed * deltaTime);
        angle = Mathf.MoveTowardsAngle(angle, look.Angle, turn * deltaTime);
        grown = Mathf.MoveTowards(grown, look.Size, 1.5f * deltaTime);
        var position = at;
        if (look.Follow != ClientLook.Nobody)
        {
            var player = PlayerCatch.GetPlayerById(look.Follow);
            if (player == null) return false;
            position += (Vector2)player.transform.position;
        }
        MoveRoot(position);
        Draw();
        return true;
    }

    // ===== 部品 =====
    // 1枚目から順に P(0), P(1)… で動かす。画像はどれも1辺の長さで読むので、大きさ1がワールドの1になる
    private void Parts(params (string Image, float Depth)[] images)
    {
        foreach (var (image, depth) in images) parts.Add(Add(image, PixelsOf(image), depth));
    }

    private static float PixelsOf(string image) => image switch
    {
        "Engine" or "Car" or "Net" or "Saw1" or "Saw2" or "Cone" => 256f,
        "Crater" or "Cracks" or "Lava" or "Hole" or "Wave" or "Rubble" or "Slash" or "Web" or "Rifle" or "GunMark" => 256f,
        "Streak" or "BeamGlow" or "BeamBody" or "BeamCore" or "GlowCap" or "BodyCap" or "CoreCap" => 64f, // Cap は幅が半分の、丸い端
        _ => 128f,
    };

    private void P(int index, float x, float y, float degrees, float width, float height, Color color, float alpha = 1f)
        => Place(parts[index], new Vector2(x, y), degrees, width, height, With(color, alpha * fade));

    private void Label(string value, float y)
    {
        text.text = value;
        text.transform.localPosition = new Vector3(0f, y, text.transform.localPosition.z);
        text.alpha = fade;
    }

    private static Color With(Color color, float alpha) => new(color.r, color.g, color.b, color.a * Mathf.Clamp01(alpha));

    private Color Tint
    {
        get
        {
            int player = look.PlayerColor;
            if (player >= 0) return player < Palette.PlayerColors.Length ? (Color)Palette.PlayerColors[player] : Color.gray;
            return new Color((look.Color >> 16 & 255) / 255f, (look.Color >> 8 & 255) / 255f, (look.Color & 255) / 255f);
        }
    }

    // 出た時に、少し行き過ぎてから元の大きさに落ち着く
    private static float Pop(float time, float length = 0.25f)
    {
        float t = Mathf.Clamp01(time / length) - 1f;
        return 1f + t * t * (2.7f * t + 1.7f);
    }

    private static float Wave(float time, float speed) => 0.5f + 0.5f * Mathf.Sin(time * speed);
    private static Vector2 Direction(float degrees) => new(Mathf.Cos(degrees * Mathf.Deg2Rad), Mathf.Sin(degrees * Mathf.Deg2Rad));

    private void Build()
    {
        switch (look.Art)
        {
            case ClientArt.Star: Parts(("Glow", Back), ("Flare", Back), ("Star", 0f)); break;
            case ClientArt.Blood: Parts(("Blood", Ground)); break;
            case ClientArt.Crush: Parts(("Crush", Ground)); break;
            case ClientArt.Portal: Parts(("Glow", Ground), ("Portal", Ground - 0.001f), ("Portal", Ground - 0.002f), ("OrbCore", Ground - 0.003f)); break;
            case ClientArt.TrapSpeed:
            case ClientArt.TrapSlow: Parts(("Glow", Ground), ("TrapPlate", Ground - 0.001f), ("TrapArrow", Ground - 0.002f), ("TrapArrow", Ground - 0.002f)); break;
            case ClientArt.TrapNotify: Parts(("Glow", Ground), ("TrapPlate", Ground - 0.001f), ("TrapBell", Ground - 0.002f)); break;
            case ClientArt.Beacon: Parts(("Ring", Ground), ("Beacon", Back), ("Glow", 0f)); break;
            case ClientArt.Figure: Parts(("Figure", Back), ("FigureVisor", 0f)); text = AddText(Front); break;
            case ClientArt.Bubble: Parts(("Bubble", Front)); text = AddText(Front * 2f); break;
            case ClientArt.Rocket: Parts(("Glow", Top), ("Streak", Top), ("Rocket", Top - 0.01f)); break;
            case ClientArt.Mark: Parts(("Glow", Ground), ("Mark", Ground - 0.001f), ("Ring", Ground - 0.002f)); break;
            case ClientArt.Spark:
            case ClientArt.Bloom:
                Parts(("Glow", Top), ("Burst", Top - 0.01f), ("Burst", Top - 0.02f), ("Flare", Top - 0.03f));
                if (look.Art == ClientArt.Bloom) text = AddText(Top - 0.04f);
                break;
            case ClientArt.Bomb: Parts(("Glow", Front), ("Bomb", Front * 2f), ("Flare", Front * 3f)); text = AddText(Front * 4f); break;
            case ClientArt.Tower: Parts(("Tower", 0f), ("Glow", Front), ("Flare", Front * 2f)); break;
            case ClientArt.Light: Parts(("Cone", Ground)); break;
            case ClientArt.Net: Parts(("Net", Front), ("NetRim", Front * 2f)); break;
            case ClientArt.Sack: Parts(("Sack", Back)); break;
            case ClientArt.Saw: Parts(("Saw1", Front), ("Saw2", Front)); break;
            case ClientArt.Sword: Parts(("Glow", Front * 0.5f), ("SwordBlade", Front), ("SwordHilt", Front * 2f)); break;
            case ClientArt.Gun: Parts(("Gun", Front)); break;
            case ClientArt.Rifle: Parts(("Rifle", Front), ("Flare", Front - 0.001f), ("Star", Front - 0.0011f)); break;
            case ClientArt.GunMark: Parts(("Glow", Ground), ("GunMark", Ground - 0.001f)); break;
            case ClientArt.Bullet: Parts(("Streak", Top), ("Glow", Top - 0.01f), ("OrbCore", Top - 0.02f)); break;
            case ClientArt.Snowball: Parts(("Glow", Front), ("Snowball", Front * 2f)); break;
            case ClientArt.Ice: Parts(("Ice", Front)); text = AddText(Front * 2f); break;
            case ClientArt.Engine: Parts(("Engine", Front), ("Smoke", Front), ("Smoke", Front), ("Smoke", Front), ("Glow", Front * 2f)); text = AddText(Top); break;
            case ClientArt.Car: Parts(("Car", Front)); break;
            case ClientArt.Drill: Parts(("Drill1", Front), ("Drill2", Front)); break;
            case ClientArt.Fan: Parts(("Fan", Front)); break;
            case ClientArt.Cage: Parts(("CageBack", Ground), ("CageFront", Front * 2f)); break;
            // 災害: 0 と 1 は、来る前の知らせ (Warn) で使う
            case ClientArt.Meteor:
                Parts(("Glow", Ground), ("Ring", Ground - 0.001f), ("Crater", Ground - 0.002f), ("Streak", Top), ("Rock", Top - 0.01f), ("Burst", Top - 0.02f), ("Glow", Top - 0.03f));
                text = AddText(Top - 0.04f);
                break;
            case ClientArt.Quake:
                Parts(("Glow", Ground), ("Ring", Ground - 0.001f), ("Cracks", Ground - 0.002f), ("Smoke", Front), ("Smoke", Front), ("Smoke", Front));
                text = AddText(Top);
                break;
            case ClientArt.Sand:
                Parts(("Glow", Ground), ("Ring", Ground - 0.001f), ("Glow", Front), ("Smoke", Front * 2f), ("Smoke", Front * 2f), ("Smoke", Front * 2f), ("Smoke", Front * 2f), ("Smoke", Front * 2f), ("Smoke", Front * 2f));
                text = AddText(Top);
                break;
            case ClientArt.Lava:
                Parts(("Glow", Ground), ("Ring", Ground - 0.001f), ("Glow", Ground - 0.002f), ("Lava", Ground - 0.003f), ("OrbCore", Ground - 0.004f), ("OrbCore", Ground - 0.004f), ("OrbCore", Ground - 0.004f));
                text = AddText(Top);
                break;
            case ClientArt.Hole:
                Parts(("Glow", Ground), ("Ring", Ground - 0.001f), ("Hole", Ground - 0.002f));
                text = AddText(Top);
                break;
            case ClientArt.Tornado:
                Parts(("Glow", Ground), ("Ring", Ground - 0.001f), ("Smoke", Front), ("Smoke", Front), ("Swirl", Front * 2f), ("Swirl", Front * 2.1f), ("Swirl", Front * 2.2f),
                    ("Swirl", Front * 2.3f), ("Swirl", Front * 2.4f), ("Swirl", Front * 2.5f), ("Swirl", Front * 2.6f));
                text = AddText(Top);
                break;
            case ClientArt.Tsunami:
                Parts(("Glow", Ground), ("Ring", Ground - 0.001f), ("Glow", Ground - 0.002f), ("Wave", Front));
                text = AddText(Top);
                break;
            case ClientArt.Collapse:
                Parts(("Glow", Ground), ("Ring", Ground - 0.001f), ("Rubble", Back), ("Smoke", Front), ("Smoke", Front), ("Smoke", Front));
                text = AddText(Top);
                break;
            case ClientArt.Charge: Parts(("Orb", Top), ("OrbCore", Top - 0.01f), ("Ring", Top - 0.02f), ("Star", Top - 0.03f)); break;
            case ClientArt.Beam:
                Parts(("BeamGlow", Top), ("BeamBody", Top - 0.01f), ("BeamCore", Top - 0.03f), ("GlowCap", Top), ("BodyCap", Top - 0.01f), ("CoreCap", Top - 0.03f), ("Flare", Top - 0.04f),
                    ("Streak", Top - 0.02f), ("Streak", Top - 0.02f), ("Streak", Top - 0.02f), ("Streak", Top - 0.02f), ("Streak", Top - 0.02f),
                    ("Streak", Top - 0.02f), ("Streak", Top - 0.02f), ("Streak", Top - 0.02f), ("Streak", Top - 0.02f), ("Streak", Top - 0.02f));
                break;
            case ClientArt.Slash: Parts(("Slash", Top), ("Slash", Top - 0.01f)); break;
            case ClientArt.Web: Parts(("Web", Ground)); break;
            case ClientArt.Arrow: Parts(("Streak", Top), ("Arrow", Top - 0.01f)); break;
            case ClientArt.Launch: Parts(("Glow", Top), ("Streak", Top - 0.01f), ("Figure", Top - 0.02f), ("FigureVisor", Top - 0.03f), ("Smoke", Front), ("Smoke", Front), ("Smoke", Front)); break;
            default: Logger.Warn($"知らない絵です: {look.Art}", "RoleVisual"); break;
        }
    }

    private void Draw()
    {
        float s = look.Size, pop = Pop(age);
        var white = Color.white;
        var tint = Tint;
        switch (look.Art)
        {
            // 大きさ: 星の幅
            case ClientArt.Star:
            {
                float beat = Wave(age, 3f), size = s * pop * (1f + 0.05f * beat);
                P(0, 0f, 0f, 0f, size * 1.9f, size * 1.9f, tint, 0.35f + 0.2f * beat);
                P(1, 0f, 0f, age * 25f, size * 1.6f, size * 1.6f, tint, 0.45f);
                P(2, 0f, 0.06f * Mathf.Sin(age * 2f), 6f * Mathf.Sin(age * 1.6f), size, size, tint);
                break;
            }
            // 大きさ: しみの幅。床に広がる
            case ClientArt.Blood:
            case ClientArt.Crush:
            {
                float spread = s * (0.35f + 0.65f * Mathf.Clamp01(1f - Mathf.Pow(1f - Mathf.Clamp01(age / 0.5f), 3f)));
                P(0, 0f, 0f, 0f, spread, spread, look.Art == ClientArt.Crush ? tint : white, 0.95f);
                break;
            }
            // 大きさ: 渦の幅。Flag: 使えるようになった
            case ClientArt.Portal:
            {
                float alpha = look.Flag ? 1f : 0.45f, spin = look.Flag ? 90f : 25f, size = s * pop;
                P(0, 0f, 0f, 0f, size * 1.5f, size * 1.1f, tint, 0.5f * alpha);
                P(1, 0f, 0f, -age * spin, size, size, tint, alpha);
                P(2, 0f, 0f, -age * spin * 1.7f, size * 0.62f, size * 0.62f, Color.Lerp(tint, white, 0.5f), alpha);
                P(3, 0f, 0f, 0f, size * 0.3f, size * 0.3f, white, alpha * (0.6f + 0.3f * Wave(age, 5f)));
                break;
            }
            // 大きさ: 板の幅。矢印が流れる
            case ClientArt.TrapSpeed:
            case ClientArt.TrapSlow:
            {
                float way = look.Art == ClientArt.TrapSpeed ? 1f : -1f, size = s * pop, alpha = look.Flag ? 1f : 0.65f;
                P(0, 0f, 0f, 0f, size * 1.5f, size * 1.5f, tint, 0.35f * alpha);
                P(1, 0f, 0f, 0f, size, size, white, alpha);
                for (int i = 0; i < 2; i++)
                {
                    float flow = Mathf.Repeat(age * 0.9f + i * 0.5f, 1f);
                    P(2 + i, 0f, way * (flow - 0.5f) * size * 0.4f, way > 0f ? 0f : 180f, size * 0.55f, size * 0.55f, tint, alpha * Mathf.Sin(flow * Mathf.PI));
                }
                break;
            }
            case ClientArt.TrapNotify:
            {
                float size = s * pop, alpha = look.Flag ? 1f : 0.65f;
                P(0, 0f, 0f, 0f, size * 1.5f, size * 1.5f, tint, (0.2f + 0.2f * Wave(age, 4f)) * alpha);
                P(1, 0f, 0f, 0f, size, size, white, alpha);
                P(2, 0f, 0f, 12f * Mathf.Sin(age * 5f), size * 0.6f, size * 0.6f, tint, alpha);
                break;
            }
            // 大きさ: 高さ。足元から輪が広がる
            case ClientArt.Beacon:
            {
                float wave = Mathf.Repeat(age * 0.7f, 1f);
                P(0, 0f, -0.35f * s, 0f, s * (0.4f + 1.4f * wave), s * (0.2f + 0.7f * wave), tint, 0.8f * (1f - wave));
                P(1, 0f, 0f, 0f, s * pop, s * pop, white);
                P(2, 0f, 0.3f * s, 0f, s * 0.7f, s * 0.7f, tint, 0.35f + 0.5f * Wave(age, 6f));
                break;
            }
            // 大きさ: 背の高さ。Flag: 倒れている人
            case ClientArt.Figure:
            {
                float lie = look.Flag ? 90f : 0f, alpha = 0.8f * Mathf.Clamp01(age / 0.3f), y = look.Flag ? -0.15f : 0.03f * Mathf.Sin(age * 2.2f);
                P(0, 0f, y, lie, s, s, tint, alpha);
                P(1, 0f, y, lie, s, s, white, alpha);
                Label(look.Flag ? $"<size=130%>{Translator.GetString("TimeWatcherBody")}</size>" : "", 0.65f * s);
                break;
            }
            // 大きさ: 泡の直径。Number: 残り秒数 (マイナスなら出さない)
            case ClientArt.Bubble:
            {
                float wobble = 0.035f * Mathf.Sin(age * 3.1f), y = 0.05f * Mathf.Sin(age * 1.7f), beat = look.Number >= 0 ? 0.12f * Mathf.Clamp01(1f - changed / 0.25f) : 0f;
                P(0, 0f, y, 5f * Mathf.Sin(age * 0.8f), s * pop * (1f + wobble + beat), s * pop * (1f - wobble + beat), white, 0.9f);
                Label(look.Number >= 0 ? $"<b><size=280%>{look.Number}</size></b>" : "", y);
                break;
            }
            // 大きさ: ロケットの長さ
            case ClientArt.Rocket:
            {
                float flicker = 0.7f + 0.3f * Wave(age, 40f), sway = 3f * Mathf.Sin(age * 14f);
                P(0, 0f, -0.45f * s, 0f, s * 0.9f * flicker, s * 0.9f * flicker, new Color(1f, 0.6f, 0.2f), 0.7f);
                P(1, 0f, -1f * s, 90f, s * 1.3f * flicker, s * 0.3f, new Color(1f, 0.75f, 0.35f), 0.9f);
                P(2, 0f, 0f, sway, s, s, white);
                break;
            }
            // 大きさ: 印の幅。落ちてくる場所を知らせる
            case ClientArt.Mark:
            {
                float close = Mathf.Repeat(age * 1.2f, 1f), beat = Wave(age, 9f);
                P(0, 0f, 0f, 0f, s * 1.4f, s * 1.4f, tint, 0.2f + 0.2f * beat);
                P(1, 0f, 0f, age * 40f, s * pop, s * pop, tint, 0.75f + 0.25f * beat);
                P(2, 0f, 0f, 0f, s * (2f - close), s * (2f - close), tint, close);
                break;
            }
            // 大きさ: 開いた時の幅。開いて、少し落ちながら消える
            case ClientArt.Spark:
            case ClientArt.Bloom:
            {
                bool large = look.Art == ClientArt.Bloom;
                float life = age / (large ? 1.4f : 0.9f), open = 1f - Mathf.Pow(1f - Mathf.Clamp01(life / 0.45f), 3f);
                float alpha = Mathf.Clamp01((1f - life) / 0.5f), y = -0.25f * life * life * s;
                P(0, 0f, 0f, 0f, s * 1.5f * open, s * 1.5f * open, tint, 0.5f * alpha);
                P(1, 0f, y, 0f, s * open, s * open, tint, alpha);
                P(2, 0f, y, 12f, s * 0.6f * open, s * 0.6f * open, Color.Lerp(tint, white, 0.6f), alpha);
                P(3, 0f, 0f, 20f, s * (1f - open), s * (1f - open), white, 1f - open);
                if (large) Label(alpha > 0f ? "<b><size=150%><#ffd84d>たーまやー！</color></size></b>" : "", 0.62f * s);
                break;
            }
            // 大きさ: 爆弾の幅。Number: 残り秒数。少なくなるほど速く点滅する
            case ClientArt.Bomb:
            {
                float hurry = look.Number <= 5 ? 18f : look.Number <= 10 ? 9f : 4f, beat = Wave(age, hurry), size = s * pop * (1f + (look.Number <= 5 ? 0.12f : 0.04f) * beat);
                P(0, 0f, 0f, 0f, size * 1.8f, size * 1.8f, tint, 0.15f + 0.45f * beat);
                P(1, 0f, 0f, 4f * Mathf.Sin(age * hurry), size, size, Color.Lerp(white, tint, look.Number <= 5 ? 0.6f * beat : 0f));
                P(2, 0.3f * size, 0.42f * size, age * 200f, size * (0.4f + 0.2f * Wave(age, 31f)), size * (0.4f + 0.2f * Wave(age, 31f)), new Color(1f, 0.85f, 0.4f));
                Label($"<b><size=190%>{look.Number}</size></b>", -0.1f * size);
                break;
            }
            // 大きさ: 灯台の高さ
            case ClientArt.Tower:
            {
                P(0, 0f, 0.5f * s * (1f - Mathf.Clamp01(pop)) * -1f, 0f, s, s * pop, white);
                P(1, 0f, 0.3f * s, 0f, s * 1.1f, s * 1.1f, tint, 0.5f + 0.2f * Wave(age, 5f));
                P(2, 0f, 0.3f * s, age * 60f, s * 0.7f, s * 0.7f, tint, 0.9f);
                break;
            }
            // 大きさ: 光の届く長さ。Number: 光の幅の半分 (度)
            case ClientArt.Light:
            {
                var direction = Direction(angle) * (0.5f * s);
                float width = 2f * Mathf.Tan(Mathf.Clamp(look.Number, 1, 80) * Mathf.Deg2Rad) * s;
                P(0, direction.x, direction.y, angle, s, width, tint, (0.5f + 0.06f * Wave(age, 11f)) * Mathf.Clamp01(age / 0.3f));
                break;
            }
            // 大きさ: 手元から先までの長さ。Flag: 溜め終わった
            case ClientArt.Net:
            {
                var middle = Direction(angle) * (0.5f * s);
                P(0, middle.x, middle.y, angle, s, s * Upright(), white);
                P(1, middle.x, middle.y, angle, s, s, look.Flag ? Color.Lerp(tint, white, 0.6f * Wave(age, 12f)) : tint);
                break;
            }
            // 大きさ: 袋の幅。中の人が動いて揺れる
            case ClientArt.Sack:
                P(0, 0f, 0.03f * Mathf.Abs(Mathf.Sin(age * 5f)), 4f * Mathf.Sin(age * 5f), s * pop, s * pop * (1f + 0.04f * Mathf.Sin(age * 10f)), white);
                break;
            // 大きさ: 手元から刃先までの長さ。2枚を入れ替えて、刃が回って見えるようにする
            case ClientArt.Saw:
            {
                var middle = Direction(angle) * (0.5f * s);
                bool first = Mathf.Repeat(age * 24f, 2f) < 1f;
                float shake = 0.012f * Mathf.Sin(age * 90f);
                P(0, middle.x, middle.y + shake, angle, s, s * Upright(), white, first ? 1f : 0f);
                P(1, middle.x, middle.y + shake, angle, s, s * Upright(), white, first ? 0f : 1f);
                break;
            }
            // 大きさ: 手元から剣先までの長さ。Flag: 強化中
            case ClientArt.Sword:
            {
                var middle = Direction(angle) * (0.5f * s);
                P(0, middle.x * 1.3f, middle.y * 1.3f, angle, s * 1.2f, s * 0.55f, tint, look.Flag ? 0.45f + 0.25f * Wave(age, 10f) : 0f);
                P(1, middle.x, middle.y, angle, s, s, look.Flag ? tint : white);
                P(2, middle.x, middle.y, angle, s, s * Upright(), white);
                break;
            }
            // 大きさ: 銃の長さ。手で持つ所が基準の位置に来る。Flag: 強化中
            case ClientArt.Gun:
            {
                float up = Upright(), x = 0.393f * s, y = 0.071f * s * up;
                var along = Direction(angle);
                P(0, along.x * x - along.y * y, along.y * x + along.x * y, angle, s, s * up, look.Flag ? Color.Lerp(tint, white, 0.35f * Wave(age, 10f)) : white);
                break;
            }
            // 大きさ: 銃の長さ。出す時は、下から構える。Flag: 撃った (火が出て、少し後ろへ下がる)
            case ClientArt.Rifle:
            {
                float up = Upright(), draw = 1f - Mathf.Pow(1f - Mathf.Clamp01(age / 0.22f), 3f), shot = look.Flag ? 1f - Mathf.Clamp01(changed / 0.3f) : 0f;
                float aim = angle - up * 55f * (1f - draw) + up * 9f * shot;
                var along = Direction(aim);
                var middle = along * (s * (0.27f - 0.09f * shot)) + new Vector2(0f, -0.06f);
                var muzzle = middle + along * (0.52f * s);
                P(0, middle.x, middle.y, aim, s, s * up, white, draw);
                P(1, muzzle.x, muzzle.y, age * 300f, 0.9f * shot, 0.9f * shot, new Color(1f, 0.72f, 0.3f), shot);
                P(2, muzzle.x, muzzle.y, age * 120f, 0.5f * shot, 0.5f * shot, white, shot);
                break;
            }
            // 大きさ: 印の幅。撃った場所の床に残る
            case ClientArt.GunMark:
                P(0, 0f, 0f, 0f, s * 1.5f, s * 1.5f, tint, 0.18f + 0.12f * Wave(age, 4f));
                P(1, 0f, 0f, 0f, s * pop, s * pop, white, 0.95f);
                break;
            // 大きさ: 弾の太さ
            case ClientArt.Bullet:
            {
                var back = Direction(angle) * (-0.9f * s);
                P(0, back.x, back.y, angle, s * 3f, s * 0.9f, tint, 0.9f);
                P(1, 0f, 0f, 0f, s * 2.4f, s * 2.4f, tint, 0.7f + 0.2f * Wave(age, 45f));
                P(2, 0f, 0f, 0f, s, s, Color.Lerp(tint, white, 0.75f));
                break;
            }
            // 大きさ: 直径。Flag: 飛んでいる
            case ClientArt.Snowball:
                P(0, 0f, 0f, 0f, s * 1.7f, s * 1.7f, new Color(0.75f, 0.93f, 1f), 0.45f);
                P(1, 0f, 0f, look.Flag ? -age * 420f : 0f, s * pop, s * pop, white);
                break;
            // 大きさ: 氷の高さ
            case ClientArt.Ice:
                P(0, 0f, 0f, 0f, s * pop, s * pop, white, 0.78f + 0.06f * Wave(age, 2f));
                Label($"<size=85%><#9fd8ff>{Translator.GetString("SnowballerFrozenText")}</color></size>", 1.3f);
                break;
            // 大きさ: 車両の長さ。Flag: 汽笛 (止まっている)。Number: -1 なら左向き
            case ClientArt.Engine:
            {
                float way = look.Number < 0 ? -1f : 1f, bounce = look.Flag ? 0.008f * Mathf.Sin(age * 50f) : 0.018f * Mathf.Sin(age * 30f);
                P(0, 0f, bounce, 0f, s * way, s, white);
                for (int i = 0; i < 3; i++)
                {
                    float rise = Mathf.Repeat(age * (look.Flag ? 1.6f : 1.1f) + i / 3f, 1f), size = 0.25f + 0.55f * rise;
                    P(1 + i, way * (0.22f * s - (look.Flag ? 0.1f : 1.1f) * rise), 0.28f * s + 0.75f * rise, 40f * i + 60f * rise, size, size, white, 0.75f * (1f - rise));
                }
                P(4, way * 0.5f * s, 0.01f * s, 0f, 0.8f, 0.8f, new Color(1f, 1f, 0.7f), 0.55f + 0.2f * Wave(age, 20f));
                Label(look.Flag ? "<b><size=110%><#ffdd55>ポォーッ！ 列車が来るぞ！</color></size></b>" : "", 0.45f * s + 0.35f + 0.03f * Mathf.Sin(age * 30f));
                break;
            }
            case ClientArt.Car:
                P(0, 0f, 0.018f * Mathf.Sin(age * 30f + 1.5f), 0f, s * (look.Number < 0 ? -1f : 1f), s, white);
                break;
            // 大きさ: ドリルの長さ。2枚を入れ替えて、溝が回って見えるようにする
            case ClientArt.Drill:
            {
                bool first = Mathf.Repeat(age * 30f, 2f) < 1f;
                float shake = 0.02f * Mathf.Sin(age * 80f);
                P(0, shake, -shake, angle, s, s, white, first ? 1f : 0f);
                P(1, shake, -shake, angle, s, s, white, first ? 0f : 1f);
                break;
            }
            // 大きさ: 長さ。Flag: 振り下ろした
            case ClientArt.Fan:
                P(0, 0f, 0f, angle - 90f + (look.Flag ? 0f : 4f * Mathf.Sin(age * 16f)), s, s, white);
                break;
            // 大きさ: 檻の高さ。上から落ちてくる
            case ClientArt.Cage:
            {
                float drop = 1f - Mathf.Clamp01(age / 0.3f), y = 1.2f * drop * drop;
                P(0, 0f, y, 0f, s, s, white, 1f - drop);
                P(1, 0f, y, 0f, s, s, white, 1f - drop);
                break;
            }
            // ここから災害。大きさ: 当たる広さの直径。Flag: 起きた (それまでは知らせ)。Number: 起きるまでの秒数
            // 最後の1秒で落ちてきて、数え終わった所で当たる
            case ClientArt.Meteor:
            {
                Warn(new Color(1f, 0.45f, 0.2f), "DeathReason.Meteor");
                float up = look.Number == 1 ? 1f - Mathf.Clamp01(changed) : 0f, falling = !look.Flag && look.Number == 1 ? 1f : 0f, hit = Mathf.Clamp01(changed / 0.6f);
                P(2, 0f, 0f, 0f, s * Across, s * Across, white, look.Flag ? 1f : 0f);
                P(3, 5f * up + 0.6f, 9f * up + 1.1f, 61f, 3.2f, 1f, new Color(1f, 0.65f, 0.25f), falling);
                P(4, 5f * up, 9f * up, age * 220f, s * 0.75f, s * 0.75f, white, falling);
                P(5, 0f, 0f, 0f, s * 2f * hit, s * 2f * hit, new Color(1f, 0.7f, 0.3f), look.Flag ? 1f - hit : 0f);
                P(6, 0f, 0f, 0f, s * 2.2f, s * 2.2f, new Color(1f, 0.6f, 0.25f), look.Flag ? 0.95f * (1f - hit) + 0.2f * Wave(age, 6f) : 0f);
                break;
            }
            case ClientArt.Quake:
            {
                Warn(new Color(0.75f, 0.62f, 0.48f), "NDEarthquake");
                float on = Started(0.3f);
                P(2, 0.03f * Mathf.Sin(age * 47f), 0.03f * Mathf.Sin(age * 61f), 0f, s * Across, s * Across, white, on);
                for (int i = 0; i < 3; i++) Dust(3 + i, i, 3, 0.35f * s, 0.6f, new Color(0.62f, 0.55f, 0.47f), 0.5f * on);
                break;
            }
            case ClientArt.Sand:
            {
                var sand = new Color(0.93f, 0.82f, 0.5f);
                Warn(sand, "NDSandStorm");
                float on = Started(0.5f);
                P(2, 0f, 0f, 0f, s * 1.35f, s * 1.35f, sand, 0.75f * on);
                for (int i = 0; i < 6; i++)
                {
                    float far = s * (i % 2 == 0 ? 0.33f : 0.17f), size = s * (0.5f + 0.06f * Mathf.Sin(age * 2f + i));
                    var spot = Direction(age * (i % 2 == 0 ? 130f : 200f) + i * 60f) * far;
                    P(3 + i, spot.x, spot.y, -age * 90f + i * 40f, size, size, Color.Lerp(sand, white, 0.12f * (i % 3)), 0.6f * on);
                }
                break;
            }
            // 広がる時は、当たる広さに合わせて少しずつ大きくなる
            case ClientArt.Lava:
            {
                Warn(new Color(1f, 0.4f, 0.1f), "NDVolcanoEruption");
                float on = Started(0.2f), size = grown * Across * (1f + 0.02f * Mathf.Sin(age * 4f));
                P(2, 0f, 0f, 0f, grown * 1.9f, grown * 1.9f, new Color(1f, 0.45f, 0.1f), (0.5f + 0.2f * Wave(age, 5f)) * on);
                P(3, 0f, 0f, 0f, size, size, Color.Lerp(white, new Color(1f, 0.85f, 0.7f), Wave(age, 3f)), on);
                for (int i = 0; i < 3; i++)
                {
                    float life = Mathf.Repeat(age * 0.8f + i / 3f, 1f), round = Mathf.Floor(age * 0.8f + i / 3f);
                    var spot = Direction(round * 137f + i * 120f) * (0.28f * grown);
                    P(4 + i, spot.x, spot.y + 0.1f * life, 0f, 0.28f * grown * life, 0.28f * grown * life, new Color(1f, 0.8f, 0.35f), Mathf.Sin(life * Mathf.PI) * on);
                }
                break;
            }
            case ClientArt.Hole:
            {
                Warn(new Color(0.6f, 0.55f, 0.5f), "NDSinkhole");
                float open = s * Across * (look.Flag ? Pop(changed, 0.4f) : 0f);
                P(2, 0f, 0f, 0f, open, open, white, look.Flag ? 1f : 0f);
                break;
            }
            // 根元の幅が当たる広さ。外の輪は引き寄せられる広さ
            case ClientArt.Tornado:
            {
                var wind = new Color(0.86f, 0.9f, 0.94f);
                Warn(wind, "NDTornado");
                float on = Started(0.4f);
                if (look.Flag) P(1, 0f, 0f, 0f, s * 1.62f, s * 1.62f, wind, 0.35f * on);
                for (int i = 0; i < 2; i++) Dust(2 + i, i, 2, 0.5f * s, 0.9f, new Color(0.7f, 0.66f, 0.6f), 0.6f * on);
                for (int i = 0; i < 7; i++)
                {
                    float width = s * (0.8f + 0.24f * i) * on, side = Mathf.Repeat(age * 7f + i * 0.4f, 2f) < 1f ? 1f : -1f;
                    P(4 + i, (0.04f + 0.03f * i) * Mathf.Sin(age * 5f - i * 0.6f), 0.36f * i, 0f, width * side, width * 0.45f, wind, 0.85f * on);
                }
                break;
            }
            // 向き: 進む方向。進む側の半円が当たる広さ
            case ClientArt.Tsunami:
            {
                Warn(new Color(0.3f, 0.7f, 1f), "NDTsunami");
                float on = Started(0.3f), swell = 1f + 0.03f * Mathf.Sin(age * 7f);
                P(2, 0f, 0f, 0f, s * 1.7f, s * 1.7f, new Color(0.3f, 0.7f, 1f), 0.4f * on);
                P(3, 0f, 0f, angle, s * Across, s * Across * swell, white, 0.95f * on);
                break;
            }
            // 色: 部屋の番号。部屋全体が当たる広さなので、絵は目印だけ
            case ClientArt.Collapse:
            {
                string room = Translator.GetString(((SystemTypes)look.Color).ToString());
                Warn(new Color(1f, 0.35f, 0.3f), "NDBuildingCollapse", room);
                float on = Started(0.15f), drop = look.Flag ? 1f - Mathf.Clamp01(changed / 0.25f) : 0f;
                P(2, 0f, 2f * drop * drop, 0f, s, s, white, on);
                for (int i = 0; i < 3; i++) Dust(3 + i, i, 3, 0.45f * s, 0.8f, new Color(0.7f, 0.68f, 0.65f), Mathf.Lerp(0.8f, 0.25f, Mathf.Clamp01(changed / 3f)) * on);
                if (look.Flag) Label($"<b><#ff5a4e>{Translator.GetString("NDCollapsedRoom")}</color></b>\n{room}", 0.62f * s);
                break;
            }
            // 大きさ: 溜め終わった時の玉の直径。Number: 溜める時間 (0.1秒ごと)。撃つ向きの手元に、光が集まって育つ
            case ClientArt.Charge:
            {
                float charge = Mathf.Clamp01(age / Mathf.Max(0.1f, look.Number / 10f)), beat = Wave(age, 8f + 22f * charge);
                float size = s * (0.25f + 0.7f * charge + 0.08f * beat), gather = Mathf.Repeat(age * (1f + 1.6f * charge), 1f), ring = Mathf.Lerp(2.2f, 0.3f, gather) * Mathf.Max(0.8f, s);
                var hand = Direction(angle) * (0.45f + 0.4f * s);
                P(0, hand.x, hand.y, -age * 120f, size, size, tint, 0.4f + 0.5f * charge);
                P(1, hand.x, hand.y, 0f, size * 0.5f, size * 0.5f, white, 0.4f + 0.6f * charge);
                P(2, hand.x, hand.y, 0f, ring, ring, tint, 0.75f * gather);
                P(3, hand.x, hand.y, age * 110f, size * 0.4f, size * 0.4f, Color.Lerp(tint, white, 0.7f), 0.8f);
                break;
            }
            // 大きさ: 当たる幅。Number: 長さ
            case ClientArt.Beam:
            {
                float shape = Mathf.Clamp01((age + 0.02f) / 0.12f) * fade, width = s * shape * (1f + 0.03f * Mathf.Sin(age * 70f) + 0.02f * Mathf.Sin(age * 113f));
                var way = Direction(angle);
                var side = new Vector2(-way.y, way.x);
                Vector2 start = way * 0.45f, middle = way * (0.45f + 0.5f * look.Number);
                Bar(0, 3, width * 1.35f, tint, 0.55f);
                Bar(1, 4, width, tint, 0.9f);
                Bar(2, 5, width * 0.5f, white, 1f);
                P(6, start.x, start.y, age * 200f, width * 1.5f, width * 1.5f, Color.Lerp(tint, white, 0.5f), 0.9f);
                void Bar(int bar, int cap, float thick, Color color, float alpha)
                {
                    var round = start - way * (0.25f * thick);
                    P(bar, middle.x, middle.y, angle, look.Number, thick, color, alpha);
                    P(cap, round.x, round.y, angle, thick, thick, color, alpha);
                }
                // 光の筋は、画面に入る手前の 24 に集める
                for (int i = 0; i < 10; i++)
                {
                    float seed = i * 0.618034f % 1f, along = Mathf.Repeat(seed * 24f + age * 38f * (0.8f + 0.4f * seed), 24f);
                    var spot = start + way * along + side * (((i * 0.414214f % 1f) - 0.5f) * width * 0.85f);
                    P(7 + i, spot.x, spot.y, angle, 1.2f + 1.6f * seed, 0.1f + 0.12f * seed, white, 0.7f);
                }
                break;
            }
            // 大きさ: 刃が届く長さ
            case ClientArt.Slash:
            {
                float life = Mathf.Clamp01(age / 0.35f), reach = s / 0.47f * (0.8f + 0.2f * Mathf.Clamp01(life / 0.3f)), swing = Mathf.Lerp(14f, -14f, Mathf.Clamp01(life / 0.4f)) * Upright();
                P(0, 0f, 0f, angle + swing, reach, reach, tint, 0.8f * (1f - life));
                P(1, 0f, 0f, angle + swing * 0.5f, reach * 0.9f, reach * 0.9f, white, 0.9f * (1f - life));
                break;
            }
            // 大きさ: かかる広さの直径。Flag: 使えるようになった。Number: 1 なら人がかかっている
            case ClientArt.Web:
            {
                float shake = look.Number == 1 ? 0.03f * Mathf.Sin(age * 23f) : 0f, size = s * 1.1f * pop;
                P(0, shake, 0f, 2f * Mathf.Sin(age), size, size, white, look.Flag ? 0.95f : 0.4f);
                break;
            }
            // 大きさ: 矢の長さ
            case ClientArt.Arrow:
            {
                var back = Direction(angle) * (-0.9f * s);
                P(0, back.x, back.y, angle, s * 1.6f, s * 0.2f, white, 0.55f);
                P(1, 0f, 0f, angle, s, s, white);
                break;
            }
            // 大きさ: 背の高さ。足から火をふいて、上へ飛んでいく
            case ClientArt.Launch:
            {
                float y = 5.5f * age * age, alpha = Mathf.Clamp01((1.5f - age) / 0.3f), flicker = 0.7f + 0.3f * Wave(age, 40f);
                P(0, 0f, y - 0.6f * s, 0f, s * 1.3f * flicker, s * 1.3f * flicker, new Color(1f, 0.6f, 0.2f), 0.8f * alpha);
                P(1, 0f, y - 1.1f * s, 90f, s * 1.4f * flicker, s * 0.4f, new Color(1f, 0.75f, 0.35f), 0.9f * alpha);
                P(2, 0f, y, 5f * Mathf.Sin(age * 20f), s, s, tint, alpha);
                P(3, 0f, y, 5f * Mathf.Sin(age * 20f), s, s, white, alpha);
                for (int i = 0; i < 3; i++) Dust(4 + i, i, 3, 0.3f, 1f, white, 0.7f * Mathf.Clamp01(1f - age / 1.2f));
                break;
            }
        }
    }

    // 災害の画像は、当たる広さが画像の 84% になるように描いてある
    private const float Across = 1f / 0.84f;

    /// <summary>災害が来る前の知らせ。当たる広さの輪と、残り秒数と名前。起きたら消える</summary>
    private void Warn(Color color, string name, string place = "")
    {
        float alpha = look.Flag ? 1f - Mathf.Clamp01(changed / 0.2f) : 1f, close = Mathf.Repeat(age, 1f), s = look.Size;
        P(0, 0f, 0f, 0f, s * 1.3f, s * 1.3f, color, (0.3f + 0.25f * Wave(age, 9f)) * alpha);
        P(1, 0f, 0f, 0f, s * (1.7f - 0.65f * close), s * (1.7f - 0.65f * close), color, (0.3f + 0.7f * close) * alpha);
        string count = look.Number > 0 ? look.Number.ToString() : "";
        Label(look.Flag ? "" : $"<b><size=280%>{count}</size>\n{Translator.GetString(name)}</b>\n{place}", 0.2f);
    }

    /// <summary>災害が起きてから、だんだん 0 から 1 になる</summary>
    private float Started(float length) => look.Flag ? Mathf.Clamp01(changed / length) : 0f;

    /// <summary>足元から立つ砂ぼこり。count 個の中の i 個目</summary>
    private void Dust(int part, int i, int count, float spread, float height, Color color, float alpha)
    {
        float life = Mathf.Repeat(age * 0.9f + (float)i / count, 1f), size = 0.35f + 0.6f * life;
        float x = count < 2 ? 0f : spread * (2f * i / (count - 1f) - 1f);
        P(part, x * (1f + 0.4f * life), -0.1f + height * life, 50f * i + 50f * life, size, size, color, alpha * Mathf.Sin(life * Mathf.PI));
    }

    // 左を向いた時に、絵の上下が逆にならないように裏返す
    private float Upright() => Mathf.Cos(angle * Mathf.Deg2Rad) < -0.001f ? -1f : 1f;
}
