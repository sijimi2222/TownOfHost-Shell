using System;
using System.Collections.Generic;

namespace TownOfHost.Modules.Island;

/// <summary>画面に出す絵1枚。X・Y は中心で、左上を 0,0 とした点 (IslandTaskArt.Density で1マス)。Shade は明るさ、Alpha は濃さ</summary>
internal readonly record struct TaskPart(string Image, float X, float Y, float Scale = 1f, float Angle = 0f, float Shade = 1f, float Alpha = 1f);

// 温泉街だけのタスクの遊び方。ゲームの部品は使わず、指 (マウス) の場所から、出す絵と終わったかだけを決める。
// 点の大きさは絵 (../island-map-20261225/tasks.py) と同じ。
internal abstract class IslandTaskRules
{
    internal const float Width = 840f, Height = 588f;

    internal bool Done { get; private protected set; }

    /// <summary>奥から手前の順に並んだ絵</summary>
    internal readonly List<TaskPart> Parts = new();

    /// <summary>何か進んだ時に true になる。音を鳴らしたら呼んだ側で戻す</summary>
    internal bool Moved;

    private bool wasHeld;

    internal void Tick(float deltaTime, bool held, float x, float y)
    {
        Step(deltaTime, held && !wasHeld, held, x, y);
        wasHeld = held;
        Parts.Clear();
        Draw();
    }

    private protected abstract void Step(float deltaTime, bool down, bool held, float x, float y);
    private protected abstract void Draw();

    private protected static bool In(float x, float y, float centerX, float centerY, float width, float height)
        => MathF.Abs(x - centerX) <= width / 2f && MathF.Abs(y - centerY) <= height / 2f;

    private protected static float Clamp(float value, float min, float max) => MathF.Min(MathF.Max(value, min), max);
}

/// <summary>布団をしまう: 枕をどけ、布団を2回押してたたみ、押し入れへ運ぶ</summary>
internal sealed class FutonRules : IslandTaskRules
{
    private const float ClosetX = 137f, ClosetWidth = 262f, FutonTop = 146f, InCloset = 0.92f;
    private static readonly float[] FutonX = { 422f, 680f }, BoardY = { 244f, 506f };
    private static readonly float[] FutonHeight = { 368f, 232f, 138f };

    private readonly int[] folds = new int[2];
    private readonly int[] futonShelf = { -1, -1 }, pillowShelf = { -1, -1 };
    private int grabbed = -1; // 0・1 = 布団、2・3 = 枕
    private float grabX, grabY, handX, handY;

    private float FutonY(int i) => FutonTop + FutonHeight[folds[i]] / 2f;
    private const float PillowY = FutonTop + 54f;

    private protected override void Step(float deltaTime, bool down, bool held, float x, float y)
    {
        handX = Clamp(x, 0f, Width); handY = Clamp(y, 0f, Height);
        if (down) Grab(x, y);
        else if (!held && grabbed >= 0) Drop();
    }

    private void Grab(float x, float y)
    {
        for (int i = 0; i < 2; i++)
        {
            if (pillowShelf[i] < 0 && In(x, y, FutonX[i], PillowY, 170f, 110f)) { Hold(i + 2, FutonX[i] - x, PillowY - y); return; }
            if (futonShelf[i] >= 0 || !In(x, y, FutonX[i], FutonY(i), 214f, FutonHeight[folds[i]])) continue;
            if (pillowShelf[i] < 0) return; // 枕がのっている間はたためない
            if (folds[i] == 2) Hold(i, FutonX[i] - x, FutonY(i) - y);
            else { folds[i]++; Moved = true; }
            return;
        }
    }

    private void Hold(int thing, float dx, float dy) { grabbed = thing; grabX = dx; grabY = dy; }

    private void Drop()
    {
        int thing = grabbed, i = thing % 2;
        grabbed = -1;
        if (handX + MathF.Min(grabX, 0f) > ClosetWidth) return; // 元の所へ戻る
        var shelf = thing < 2 ? futonShelf : pillowShelf;
        int near = handY < 288f ? 0 : 1;
        shelf[i] = shelf[1 - i] == near ? 1 - near : near;
        Moved = true;
        Done = futonShelf[0] >= 0 && futonShelf[1] >= 0 && pillowShelf[0] >= 0 && pillowShelf[1] >= 0;
    }

    private static string Futon(int i, int fold) => (i == 0 ? "FutonBlue" : "FutonRed") + fold;

    private protected override void Draw()
    {
        Parts.Add(new("FutonRoom", Width / 2f, Height / 2f));
        for (int i = 0; i < 2; i++)
        {
            if (futonShelf[i] >= 0) Parts.Add(new(Futon(i, 2), ClosetX, BoardY[futonShelf[i]] - 62f, InCloset));
            else if (grabbed != i) Parts.Add(new(Futon(i, folds[i]), FutonX[i], FutonY(i)));
        }
        for (int i = 0; i < 2; i++)
        {
            if (pillowShelf[i] >= 0)
            {
                bool onFuton = futonShelf[0] == pillowShelf[i] || futonShelf[1] == pillowShelf[i];
                Parts.Add(new("Pillow", ClosetX, BoardY[pillowShelf[i]] - (onFuton ? 158f : 36f), InCloset));
            }
            else if (grabbed != i + 2) Parts.Add(new("Pillow", FutonX[i], PillowY));
        }
        if (grabbed >= 0) Parts.Add(new(grabbed < 2 ? Futon(grabbed, 2) : "Pillow", handX + grabX, handY + grabY, 1.06f));
    }
}

/// <summary>射的: 動く景品をねらって押し、5つ落とす</summary>
internal sealed class ShootingRules : IslandTaskRules
{
    internal const int Needed = 5;
    private const float FlyTime = 0.2f, Reload = 0.45f, FallTime = 0.35f, Reach = 330f, CounterY = 506f;
    private static readonly float[] ShelfY = { 206f, 322f, 438f }, Speed = { 0.9f, -1.15f, 0.7f };

    private readonly int[] kinds = new int[9];
    private readonly float[] fallen = new float[9]; // 当たってからの時間。まだなら 0
    private readonly float phase;
    private float time, rest, flying = -1f, aimX = Width / 2f, aimY = 300f, targetX, targetY;
    private int hits;

    internal ShootingRules(int seed)
    {
        var random = new Random(seed);
        for (int i = 0; i < kinds.Length; i++) kinds[i] = random.Next(4);
        phase = (float)random.NextDouble() * 6f;
    }

    /// <summary>i 番目の景品の中心</summary>
    internal (float X, float Y) Prize(int i)
        => (Width / 2f + (i % 3 - 1) * 220f + MathF.Sin(phase + time * Speed[i / 3]) * (Reach - 220f), ShelfY[i / 3] - 48f);

    internal bool Standing(int i) => fallen[i] <= 0f;

    private static float Left(float x) => Clamp(x, 60f, Width - 60f);

    private protected override void Step(float deltaTime, bool down, bool held, float x, float y)
    {
        time += deltaTime;
        rest -= deltaTime;
        if (x >= 0f && x <= Width && y >= 0f && y <= Height) { aimX = x; aimY = MathF.Min(y, CounterY - 20f); }
        for (int i = 0; i < fallen.Length; i++) if (fallen[i] > 0f) fallen[i] += deltaTime;
        if (flying >= 0f && (flying += deltaTime) >= FlyTime) Land();
        if (!down || rest > 0f || Done || x < 0f || x > Width || y < 0f || y > CounterY) return;
        rest = Reload; flying = 0f; targetX = aimX; targetY = aimY;
        Moved = true;
    }

    private void Land()
    {
        flying = -1f;
        for (int i = 0; i < kinds.Length; i++)
        {
            var (x, y) = Prize(i);
            if (!Standing(i) || !In(targetX, targetY, x, y, 104f, 112f)) continue;
            fallen[i] = 0.001f;
            Moved = true;
            Done = ++hits >= Needed;
            return;
        }
    }

    private protected override void Draw()
    {
        Parts.Add(new("Stall", Width / 2f, Height / 2f));
        for (int i = 0; i < kinds.Length; i++)
        {
            float fall = fallen[i] / FallTime;
            if (fall >= 1f) continue;
            var (x, y) = Prize(i);
            Parts.Add(new("Prize" + kinds[i], x, y + fall * 34f, 1f - fall * 0.35f, fall * -70f, 1f, 1f - fall));
        }
        for (int i = 0; i < Needed; i++) Parts.Add(new("Mark", 60f + i * 50f, 536f, 0.85f, 0f, i < hits ? 1f : 0.35f));
        float gunX = Left(Width / 2f + (aimX - Width / 2f) * 0.45f), gunY = 486f;
        float angle = MathF.Atan2(aimX - gunX, gunY - aimY);
        if (flying >= 0f)
        {
            float t = flying / FlyTime;
            float startX = gunX + MathF.Sin(angle) * 90f, startY = gunY - MathF.Cos(angle) * 90f;
            Parts.Add(new("Cork", startX + (targetX - startX) * t, startY + (targetY - startY) * t, 1f - t * 0.4f));
        }
        float kick = rest > Reload - 0.1f ? 14f : 0f;
        Parts.Add(new("Gun", gunX, gunY + kick, 0.7f, -angle * 180f / MathF.PI));
        Parts.Add(new("Reticle", aimX, aimY, 0.8f, 0f, 1f, rest > 0f ? 0.45f : 1f));
    }
}

/// <summary>トロッコ: 金だけを4つ積み (石は戻される)、右の坑道へ押す</summary>
internal sealed class MinecartRules : IslandTaskRules
{
    internal const int Gold = 4, Things = 7;
    private const float CartStart = 200f, CartEnd = 640f, CartY = 393f, ThingY = 178f;
    private static readonly float[] SlotX = { -78f, -26f, 28f, 80f };

    private readonly bool[] gold = new bool[Things];
    private readonly int[] slot = new int[Things];
    private readonly float[] homeX = new float[Things], homeY = new float[Things], atX = new float[Things], atY = new float[Things];
    private int loaded, grabbed = -1;
    private bool pushing;
    private float cart = CartStart, grabX, grabY, time;

    internal MinecartRules(int seed)
    {
        var random = new Random(seed);
        var order = new int[Things];
        for (int i = 0; i < Things; i++) order[i] = i;
        for (int i = Things - 1; i > 0; i--) { int k = random.Next(i + 1); (order[i], order[k]) = (order[k], order[i]); }
        for (int i = 0; i < Things; i++)
        {
            gold[order[i]] = i < Gold;
            slot[i] = -1;
            homeX[i] = atX[i] = 90f + i * 88f;
            homeY[i] = atY[i] = ThingY + (i % 2 == 0 ? -46f : 42f) + random.Next(-10, 11);
        }
    }

    internal bool IsGold(int i) => gold[i];
    internal (float X, float Y) Home(int i) => (homeX[i], homeY[i]);
    internal bool Full => loaded >= Gold;
    internal (float X, float Y) Cart => (cart, CartY);

    private protected override void Step(float deltaTime, bool down, bool held, float x, float y)
    {
        time += deltaTime;
        for (int i = 0; i < Things; i++)
        {
            if (i == grabbed || slot[i] >= 0) continue;
            float back = 1f - MathF.Exp(-14f * deltaTime); // 離した物は元の所へすべって戻る
            atX[i] += (homeX[i] - atX[i]) * back; atY[i] += (homeY[i] - atY[i]) * back;
        }
        if (down) Grab(x, y);
        if (!held) { Drop(); pushing = false; }
        if (grabbed >= 0) { atX[grabbed] = Clamp(x + grabX, 40f, Width - 40f); atY[grabbed] = Clamp(y + grabY, 40f, Height - 40f); }
        if (!pushing || Done) return;
        float to = Clamp(x + grabX, cart, CartEnd); // 前にしか進まない
        cart = MathF.Min(to, cart + 900f * deltaTime);
        if (cart < CartEnd - 1f) return;
        Done = true;
        Moved = true;
    }

    private void Grab(float x, float y)
    {
        for (int i = Things - 1; i >= 0; i--)
        {
            if (slot[i] >= 0 || !In(x, y, atX[i], atY[i], 104f, 92f)) continue;
            grabbed = i; grabX = atX[i] - x; grabY = atY[i] - y;
            return;
        }
        if (!Full || !In(x, y, cart, CartY - 20f, 320f, 270f)) return;
        pushing = true; grabX = cart - x;
    }

    private void Drop()
    {
        if (grabbed < 0) return;
        int i = grabbed;
        grabbed = -1;
        if (!gold[i] || !In(atX[i], atY[i], cart, CartY - 40f, 340f, 270f)) return;
        slot[i] = loaded++;
        Moved = true;
    }

    private void DrawThing(int i, float x, float y, float scale, float shade) => Parts.Add(new(gold[i] ? "Gold" : "Stone", x, y, scale, 0f, shade));

    private protected override void Draw()
    {
        Parts.Add(new("Mine", Width / 2f, Height / 2f));
        for (int i = 0; i < Things; i++) if (slot[i] < 0 && i != grabbed) DrawThing(i, atX[i], atY[i], 1f, 1f);
        float dark = 1f - 0.5f * Clamp((cart - 480f) / (CartEnd - 480f), 0f, 1f);
        for (int i = 0; i < Things; i++) if (slot[i] >= 0) DrawThing(i, cart + SlotX[slot[i]], CartY - 104f + slot[i] % 2 * 8f, 0.95f, dark);
        Parts.Add(new("Cart", cart, CartY, 1f, 0f, dark));
        Parts.Add(new("Tunnel", 737f, 345f));
        if (Full && !pushing && cart < 420f) Parts.Add(new("Arrow", cart + 205f + MathF.Sin(time * 6f) * 8f, CartY - 10f));
        if (grabbed >= 0) DrawThing(grabbed, atX[grabbed], atY[grabbed], 1.08f, 1f);
    }
}
