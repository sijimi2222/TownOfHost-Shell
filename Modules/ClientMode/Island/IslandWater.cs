using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;

namespace TownOfHost.Modules.Island;

// 「源泉があふれる」の水の見た目。水たまりが広がってつながり、深くなると人の足が水にかくれる。
// 画面に映る所だけを小さい絵に描くので、広い地下でも重くならない。
internal static class IslandWater
{
    private const int Wide = 264, High = 152; // 描く絵の大きさ (床の表の1マスが1点)
    private const float FrameTime = 0.1f, Behind = 4.4f, Front = -0.5f;

    private static IslandFloor floor;
    private static uint[] pixels;
    private static GCHandle pin;
    private static Texture2D texture;
    private static SpriteRenderer surface;
    private static readonly Dictionary<byte, SpriteRenderer> wades = new();
    private static float nextFrame, level;
    private static int left = int.MinValue, bottom, step;

    /// <summary>その場所の水の深さ</summary>
    internal static float DepthAt(Vector2 position) => floor == null || level <= 0f ? 0f : floor.Depth(position, level);

    internal static void Reset()
    {
        if (pin.IsAllocated) pin.Free();
        if (texture != null) UnityEngine.Object.Destroy(texture);
        floor = null; pixels = null; texture = null; surface = null;
        wades.Clear();
        level = nextFrame = 0f;
        left = int.MinValue;
    }

    internal static void Build(SpriteRenderer renderer)
    {
        using (var stream = typeof(IslandWater).Assembly.GetManifestResourceStream("TownOfHost.Resources.ClientMode.Island.UnderFloor.bin")) floor = new IslandFloor(stream);
        pixels = new uint[Wide * High];
        pin = GCHandle.Alloc(pixels, GCHandleType.Pinned);
        texture = new Texture2D(Wide, High, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        surface = renderer;
        surface.sprite = Sprite.Create(texture, new Rect(0f, 0f, Wide, High), Vector2.zero, IslandFloorData.Density, 0, SpriteMeshType.FullRect);
        IslandStage.Keep(surface.sprite);
        surface.color = Color.white;
        surface.enabled = false;
    }

    internal static void Tick(float now)
    {
        level = now;
        if (surface == null) return;
        var camera = Camera.main;
        surface.enabled = level > 0f && camera != null && camera.transform.position.y < 0f;
        if (surface.enabled) Draw(camera);
        foreach (var player in PlayerControl.AllPlayerControls) Wade(player);
    }

    // 赤・緑・青・濃さ
    private static uint Rgba(uint r, uint g, uint b, uint a) => r | g << 8 | b << 16 | a << 24;
    private static readonly uint None = Rgba(214, 240, 248, 0), Foam = Rgba(214, 240, 248, 205), Shallow = Rgba(105, 190, 205, 158), Middle = Rgba(70, 160, 180, 173), Deep = Rgba(45, 128, 150, 190);

    private static void Draw(Camera camera)
    {
        // ズームで広く見ている時は、粗くして同じ大きさの絵に収める
        float needWide = camera.orthographicSize * 2f * camera.aspect + 2f, needHigh = camera.orthographicSize * 2f + 2f;
        int cells = Mathf.Max(1, Mathf.CeilToInt(Mathf.Max(needWide * IslandFloorData.Density / Wide, needHigh * IslandFloorData.Density / High)));
        Vector2 center = camera.transform.position;
        int snap = (int)IslandFloorData.Density * cells; // 1マスずつ動かす
        int x0 = Mathf.FloorToInt(((center.x - IslandFloorData.Left) * IslandFloorData.Density - Wide * cells / 2f) / snap) * snap;
        int y0 = Mathf.FloorToInt(((center.y - IslandFloorData.Bottom) * IslandFloorData.Density - High * cells / 2f) / snap) * snap;
        if (Time.time < nextFrame && x0 == left && y0 == bottom && cells == step) return;
        nextFrame = Time.time + FrameTime;
        left = x0; bottom = y0; step = cells;

        // 床の高さ (1〜255) ごとの色を先に決めておく。少しだけ波打たせる
        Span<uint> colors = stackalloc uint[256];
        colors[0] = None;
        float wave = level + Mathf.Sin(Time.time * 2f) * 0.006f;
        for (int i = 1; i < 256; i++)
        {
            float depth = wave - IslandFloor.Height((byte)i);
            colors[i] = depth <= 0f ? None : depth < 0.02f ? Foam : depth < 0.18f ? Shallow : depth < 0.5f ? Middle : Deep;
        }
        var source = floor.Cells;
        for (int y = 0, at = 0; y < High; y++)
        {
            int row = y0 + y * cells;
            bool inside = row >= 0 && row < IslandFloorData.Height;
            for (int x = 0; x < Wide; x++, at++)
            {
                int column = x0 + x * cells;
                pixels[at] = inside && column >= 0 && column < IslandFloorData.Width ? colors[source[row * IslandFloorData.Width + column]] : None;
            }
        }
        texture.LoadRawTextureData(pin.AddrOfPinnedObject(), pixels.Length * 4);
        texture.Apply(false);
        surface.transform.position = new Vector3(IslandFloorData.Left + x0 / IslandFloorData.Density, IslandFloorData.Bottom + y0 / IslandFloorData.Density, level > IslandRules.DeepLevel ? Front : Behind);
        surface.transform.localScale = new Vector3(cells, cells, 1f);
    }

    // 浸かっている人の足もとに、体の前の水を重ねる。見えない人の居場所は教えない
    private static void Wade(PlayerControl player)
    {
        if (player == null) return;
        wades.TryGetValue(player.PlayerId, out var wade);
        var body = player.cosmetics == null || player.cosmetics.currentBodySprite == null ? null : player.cosmetics.currentBodySprite.BodySprite;
        bool seen = level > 0f && level <= IslandRules.DeepLevel && player.Visible && !player.inVent && player.Data != null && !player.Data.IsDead && body != null && body.enabled && body.color.a > 0.9f;
        Vector2 feet = seen ? player.GetTruePosition() : default;
        float depth = seen ? DepthAt(feet) : 0f;
        if (depth < 0.1f)
        {
            if (wade != null) wade.enabled = false;
            return;
        }
        if (wade == null)
        {
            var obj = new GameObject("Wade") { layer = player.gameObject.layer };
            obj.transform.SetParent(surface.transform.parent, false);
            wades[player.PlayerId] = wade = obj.AddComponent<SpriteRenderer>();
            wade.sprite = UtilsSprite.LoadSprite("TownOfHost.Resources.ClientMode.Island.Wade.png", 200f);
        }
        float tall = Mathf.Max(0.45f, (depth + 0.08f) / 0.31f);
        wade.enabled = true;
        wade.transform.localScale = new Vector3(0.85f, tall, 1f);
        wade.transform.position = new Vector3(feet.x, feet.y + depth - 0.08f * tall, player.transform.position.z - 0.0009f);
    }
}
