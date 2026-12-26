using TownOfHost.Roles.Impostor;
using UnityEngine;

namespace TownOfHost.Modules;

// ノヴァのビームの絵 (クライアントモードだけ)。当たる範囲は Nova.ApplyBeamHit がホストで決め、ここは見た目だけ。
internal sealed class NovaBeamVisual : ClientVisual
{
    private const float GuideDistance = 1.3f;
    private const float AimLineLength = 6f;
    private const float FadeOut = 0.2f;
    private const int StreakCount = 14;
    private const float StreakSpeed = 38f;

    private static readonly Color Cyan = new(0.42f, 0.9f, 1f, 1f);
    private static readonly Color Alert = new(1f, 0.22f, 0.2f, 1f);
    private static readonly Color Hot = new(1f, 0.6f, 0.3f, 1f);

    private readonly Nova nova;
    private readonly SpriteRenderer guide, aimLine, orb, orbCore, ring, glow, beam, core, glowCap, beamCap, coreCap, flare;
    private readonly SpriteRenderer[] streaks = new SpriteRenderer[StreakCount];

    private Nova.VisualPhase phase = Nova.VisualPhase.None;
    private float phaseTime, shownAngle, fade = 1f;
    private bool started;
    // 消えていく間も同じ場所に描けるように、最後のビームを覚えておく
    private Vector2 origin;
    private float beamAngle, beamWidth, beamLength;
    private bool hasBeam;

    internal NovaBeamVisual(Nova nova) : base("NovaBeamVisual")
    {
        this.nova = nova;
        // どの絵も 1x1 の大きさで読むので、Place の幅・高さがそのまま長さ・太さになる (Cap は幅が半分の、丸い端)
        glow = Add("BeamGlow", 64f, -1.00f);
        glowCap = Add("GlowCap", 64f, -1.00f);
        beam = Add("BeamBody", 64f, -1.01f);
        beamCap = Add("BodyCap", 64f, -1.01f);
        for (int i = 0; i < StreakCount; i++) streaks[i] = Add("Streak", 64f, -1.02f);
        core = Add("BeamCore", 64f, -1.03f);
        coreCap = Add("CoreCap", 64f, -1.03f);
        flare = Add("Flare", 128f, -1.04f);
        aimLine = Add("AimLine", 64f, -1.00f);
        ring = Add("Ring", 128f, -1.05f);
        orb = Add("Orb", 128f, -1.06f);
        orbCore = Add("OrbCore", 128f, -1.07f);
        guide = Add("Star", 128f, -1.08f);
    }

    internal override bool Tick(float deltaTime)
    {
        var next = nova.CurrentVisualPhase;
        if (next != phase) { phase = next; phaseTime = 0f; }
        else phaseTime += deltaTime;

        if (phase == Nova.VisualPhase.Beam)
        {
            origin = nova.VisualAnchor; beamAngle = nova.VisualAngle;
            beamWidth = nova.VisualWidth; beamLength = nova.VisualReach; hasBeam = true; fade = 1f;
        }
        else if (hasBeam)
        {
            fade -= deltaTime / FadeOut;
            if (fade <= 0f) hasBeam = false;
        }

        DrawAim(deltaTime);
        DrawBeam();
        return phase != Nova.VisualPhase.None || hasBeam;
    }

    private static Vector2 Direction(float angle) => new(Mathf.Cos(angle * Mathf.Deg2Rad), Mathf.Sin(angle * Mathf.Deg2Rad));

    // チャージ中と発射待ち: 照準の星・集まる光・ふくらむ玉
    private void DrawAim(float deltaTime)
    {
        bool charging = phase == Nova.VisualPhase.Charge, locked = phase == Nova.VisualPhase.Locked;
        if (!charging && !locked)
        {
            guide.enabled = aimLine.enabled = orb.enabled = orbCore.enabled = ring.enabled = false;
            started = false;
            return;
        }
        // 角度は少しずつしか届かないので、間をなめらかにつなぐ
        shownAngle = started ? Mathf.MoveTowardsAngle(shownAngle, nova.VisualAngle, 270f * deltaTime) : nova.VisualAngle;
        started = true;

        var body = (Vector2)nova.Player.transform.position;
        var direction = Direction(shownAngle);
        var at = body + direction * GuideDistance;
        float charge = locked ? 1f : Mathf.Clamp01(phaseTime / Mathf.Max(0.1f, nova.VisualChargeTime));
        float beat = 0.5f + 0.5f * Mathf.Sin(phaseTime * (locked ? 26f : 6f));
        var color = locked ? Alert : Color.Lerp(nova.VisualColor, Color.white, 0.25f);

        Place(guide, at, phaseTime * (locked ? 260f : 80f), 0.55f + 0.08f * beat, 0.55f + 0.08f * beat, color);

        var power = locked ? Color.Lerp(Hot, Alert, 0.2f + 0.6f * beat) : Cyan;
        var muzzle = body + direction * 0.62f;
        float size = 0.25f + 0.85f * charge + 0.1f * beat;
        Place(orb, muzzle, -phaseTime * 120f, size, size, With(power, 0.35f + 0.45f * charge));
        Place(orbCore, muzzle, 0f, size * 0.45f, size * 0.45f, With(Color.white, 0.4f + 0.6f * charge));

        // 光の輪が、チャージが進むほど速く集まる
        float gather = Mathf.Repeat(phaseTime * (1f + 1.6f * charge), 1f);
        float ringSize = Mathf.Lerp(2f, 0.3f, gather);
        Place(ring, muzzle, 0f, ringSize, ringSize, With(power, 0.7f * gather));

        // 照準の線は、撃つ本人にだけ見せる (ほかの人に見えると避けやすくなってしまう)
        if (nova.Player == PlayerControl.LocalPlayer)
            Place(aimLine, body + direction * (GuideDistance + 0.35f + AimLineLength * 0.5f), shownAngle, AimLineLength, 0.14f,
                With(color, 0.35f + 0.25f * beat));
        else aimLine.enabled = false;
    }

    private void DrawBeam()
    {
        if (!hasBeam)
        {
            glow.enabled = beam.enabled = core.enabled = flare.enabled = false;
            glowCap.enabled = beamCap.enabled = coreCap.enabled = false;
            foreach (var streak in streaks) streak.enabled = false;
            return;
        }
        float open = phase == Nova.VisualPhase.Beam ? Mathf.Clamp01((phaseTime + 0.02f) / 0.1f) : 1f;
        float alpha = Mathf.Clamp01(fade), shape = open * alpha;
        float shake = 1f + 0.05f * Mathf.Sin(phaseTime * 70f) + 0.03f * Mathf.Sin(phaseTime * 113f);
        float width = beamWidth * shape * shake;
        var direction = Direction(beamAngle);
        var side = new Vector2(-direction.y, direction.x);
        float length = beamLength - Nova.VisualBeamStart;
        var start = origin + direction * Nova.VisualBeamStart;
        var middle = start + direction * (length * 0.5f);

        Bar(glow, glowCap, width + 1.1f * shape, With(Cyan, 0.55f * alpha));
        Bar(beam, beamCap, width, With(Cyan, 0.95f * alpha));
        Bar(core, coreCap, width * 0.5f, With(Color.white, alpha));
        void Bar(SpriteRenderer bar, SpriteRenderer cap, float thick, Color color)
        {
            Place(bar, middle, beamAngle, length, thick, color);
            Place(cap, start - direction * (thick * 0.25f), beamAngle, thick, thick, color);
        }

        float flareSize = beamWidth * 1.7f * shape * shake + 0.5f * shape;
        Place(flare, start, phaseTime * 200f, flareSize, flareSize, With(Color.white, alpha));

        // ビームの中を光の筋が流れる。画面に入る手前 24 の範囲に集める (先まで均等に散らすと、まばらになる)
        float span = Mathf.Min(length, 24f);
        for (int i = 0; i < streaks.Length; i++)
        {
            float seed = i * 0.618034f % 1f;
            float along = Mathf.Repeat(seed * span + phaseTime * StreakSpeed * (0.8f + 0.4f * seed), span);
            float offset = ((i * 0.414214f % 1f) - 0.5f) * width * 0.8f;
            Place(streaks[i], start + direction * along + side * offset, beamAngle, 1.1f + 1.5f * seed, 0.1f + 0.1f * seed, With(Color.white, 0.7f * alpha));
        }
    }

    private static Color With(Color color, float alpha) => new(color.r, color.g, color.b, alpha);
}
