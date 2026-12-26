using System;

namespace TownOfHost.Modules.Island;

// 場所に合わない機械の代わりに作った3つのタスクの遊び方 (2026-12-25 ユーザーの指示)。決まりごとは IslandTaskRules.cs の最初を見る。

/// <summary>地底の湖: 押している間だけ糸を下ろし、魚が掛かったら離して引き上げる</summary>
internal sealed class FishingRules : IslandTaskRules
{
    internal const int Fishes = 5, Need = 3, Kinds = 3;
    internal const float HookX = 330f, Top = 150f;
    private const float Down = 250f, Up = 330f, BucketX = 700f, BucketY = 92f;

    private readonly float[] fishX = new float[Fishes], fishY = new float[Fishes], speed = new float[Fishes];
    private readonly int[] state = new int[Fishes]; // 0 = 泳いでいる、1 = 掛かった、2 = つれた
    private float time;

    internal FishingRules(int seed)
    {
        var random = new Random(seed);
        for (int i = 0; i < Fishes; i++)
        {
            fishX[i] = 90f + (float)random.NextDouble() * 660f;
            fishY[i] = 235f + i * 62f;
            speed[i] = (95f + (float)random.NextDouble() * 70f) * (random.Next(2) == 0 ? 1f : -1f);
        }
    }

    internal float HookY { get; private set; } = Top;
    internal int Caught { get; private set; }
    /// <summary>掛かっている魚。いなければ -1</summary>
    internal int Hooked => Array.IndexOf(state, 1);

    private protected override void Step(float deltaTime, bool down, bool held, float x, float y)
    {
        time += deltaTime;
        if (Done) return;
        int hooked = Hooked;
        // 残っている魚の中で一番深い所で止まるので、押したまま待てば必ず掛かる。掛かったら、押したままでも上がる
        float deepest = Top;
        for (int i = 0; i < Fishes; i++) if (state[i] != 2) deepest = MathF.Max(deepest, fishY[i]);
        HookY = Clamp(HookY + (held && hooked < 0 ? Down : -Up) * deltaTime, Top, deepest);
        for (int i = 0; i < Fishes; i++)
        {
            if (state[i] != 0) continue;
            fishX[i] += speed[i] * deltaTime;
            if (fishX[i] < 80f) { fishX[i] = 80f; speed[i] = MathF.Abs(speed[i]); }
            if (fishX[i] > Width - 80f) { fishX[i] = Width - 80f; speed[i] = -MathF.Abs(speed[i]); }
            if (hooked >= 0 || HookY <= Top + 20f || !In(HookX, HookY, fishX[i], fishY[i], 88f, 46f)) continue;
            state[i] = 1;
            hooked = i;
            Moved = true;
        }
        if (hooked < 0) return;
        fishX[hooked] = HookX; fishY[hooked] = HookY + 34f;
        if (HookY > Top) return;
        state[hooked] = 2;
        Moved = true;
        Done = ++Caught == Need;
    }

    private protected override void Draw()
    {
        Parts.Add(new("Lake", Width / 2f, Height / 2f));
        int shown = 0;
        for (int i = 0; i < Fishes; i++)
        {
            string kind = (speed[i] > 0f ? "FishR" : "FishL") + i % Kinds;
            if (state[i] == 0) Parts.Add(new(kind, fishX[i], fishY[i] + 5f * MathF.Sin(time * 3f + i * 1.7f)));
            if (state[i] == 2) Parts.Add(new("FishR" + i % Kinds, BucketX - 46f + shown++ * 46f, BucketY - 34f, 0.55f, 62f));
        }
        Parts.Add(new("Bucket", BucketX, BucketY + 14f));
        for (float y = HookY - 60f; y > 20f; y -= 90f) Parts.Add(new("FishLine", HookX, y));
        Parts.Add(new("Hook", HookX, HookY));
        int hooked = Hooked;
        if (hooked >= 0) Parts.Add(new("FishR" + hooked % Kinds, HookX, fishY[hooked], 1f, 80f + 8f * MathF.Sin(time * 22f)));
        Parts.Add(new("Rod", 176f, 84f));
    }
}

/// <summary>水晶の間: 水晶を持って動かし、左から小さい順に並べる</summary>
internal sealed class CrystalRules : IslandTaskRules
{
    internal const int Crystals = 5;
    internal const float BaseY = 470f;
    private const float Tall = 250f;

    private readonly int[] at = new int[Crystals]; // 台の番号 → そこにある水晶 (0 が一番小さい)
    private readonly float[] nowX = new float[Crystals];
    private int grabbed = -1;
    private float grabX, handX, handY;

    internal CrystalRules(int seed)
    {
        var random = new Random(seed);
        int wrong;
        do
        {
            for (int i = 0; i < Crystals; i++) at[i] = i;
            for (int i = Crystals - 1; i > 0; i--) { int k = random.Next(i + 1); (at[i], at[k]) = (at[k], at[i]); }
            wrong = 0;
            for (int i = 0; i < Crystals; i++) if (at[i] != i) wrong++;
        }
        while (wrong < 4); // はじめから、ほとんど並んでいることがないように
        for (int i = 0; i < Crystals; i++) nowX[at[i]] = X(i);
    }

    internal int At(int slot) => at[slot];
    internal static float X(int slot) => 124f + slot * 148f;
    private static float Scale(int crystal) => 0.5f + crystal * 0.125f;

    private protected override void Step(float deltaTime, bool down, bool held, float x, float y)
    {
        float back = 1f - MathF.Exp(-14f * deltaTime);
        for (int i = 0; i < Crystals; i++) if (at[i] != grabbed) nowX[at[i]] += (X(i) - nowX[at[i]]) * back;
        if (Done) return;
        if (down)
            for (int i = 0; i < Crystals; i++)
                if (In(x, y, X(i), BaseY - 120f, 140f, 340f)) { grabbed = at[i]; grabX = X(i) - x; }
        if (grabbed < 0) return;
        handX = Clamp(x + grabX, 60f, Width - 60f); handY = Clamp(y, 120f, Height);
        if (held) { nowX[grabbed] = handX; return; }
        int from = Array.IndexOf(at, grabbed), to = from;
        for (int i = 0; i < Crystals; i++) if (MathF.Abs(nowX[grabbed] - X(i)) < 74f) to = i;
        grabbed = -1;
        if (to == from) return;
        (at[from], at[to]) = (at[to], at[from]); // 置いた所の水晶と入れ替わる
        Moved = true;
        Done = true;
        for (int i = 0; i < Crystals; i++) Done &= at[i] == i;
    }

    private protected override void Draw()
    {
        Parts.Add(new("Geode", Width / 2f, Height / 2f));
        for (int i = 0; i < Crystals; i++)
        {
            int crystal = at[i];
            if (Done) Parts.Add(new("Shine", X(i), BaseY - Tall * Scale(crystal) / 2f, 0.8f));
            if (crystal != grabbed) Parts.Add(new("Crystal" + crystal, nowX[crystal], BaseY - Tall * Scale(crystal) / 2f, Scale(crystal)));
        }
        if (grabbed >= 0) Parts.Add(new("Crystal" + grabbed, nowX[grabbed], BaseY - 26f - Tall * Scale(grabbed) / 2f, Scale(grabbed) * 1.06f));
    }
}

/// <summary>神社: おさい銭を箱に入れて、鈴の綱を2回引く</summary>
internal sealed class PrayerRules : IslandTaskRules
{
    internal const int Rings = 2;
    internal const float CoinX = 130f, CoinY = 470f, BoxX = 420f, BoxY = 482f, RopeX = 420f, RopeY = 262f;
    private const float PullDown = 62f, Farthest = 84f;

    private float coinX = CoinX, coinY = CoinY, grabX, grabY, pull, swing, time;
    private bool holdingCoin, holdingRope, rang;
    private int rings;

    internal bool Paid { get; private set; }

    private protected override void Step(float deltaTime, bool down, bool held, float x, float y)
    {
        time += deltaTime;
        swing *= MathF.Exp(-1.6f * deltaTime);
        if (down && !Done)
        {
            if (!Paid && In(x, y, coinX, coinY, 140f, 140f)) { holdingCoin = true; grabX = coinX - x; grabY = coinY - y; }
            else if (Paid && In(x, y, RopeX, RopeY, 150f, 260f)) { holdingRope = true; rang = false; grabY = y; }
        }
        if (holdingCoin)
        {
            if (held) { coinX = Clamp(x + grabX, 40f, Width - 40f); coinY = Clamp(y + grabY, 60f, Height - 40f); }
            else
            {
                holdingCoin = false;
                if (In(coinX, coinY, BoxX, BoxY - 20f, 320f, 190f)) Paid = Moved = true;
            }
        }
        else if (!Paid)
        {
            float back = 1f - MathF.Exp(-12f * deltaTime);
            coinX += (CoinX - coinX) * back; coinY += (CoinY - coinY) * back;
        }
        if (holdingRope && held) pull = Clamp(y - grabY, 0f, Farthest);
        else { holdingRope = false; pull *= MathF.Exp(-14f * deltaTime); }
        if (!holdingRope || rang || pull < PullDown) return;
        rang = true; // 1回引くごとに、手を離してもらう
        swing = 1f;
        Moved = true;
        Done = ++rings == Rings;
    }

    private protected override void Draw()
    {
        Parts.Add(new("Shrine", Width / 2f, Height / 2f));
        float angle = 16f * swing * MathF.Sin(time * 17f);
        Parts.Add(new("Rope", RopeX, RopeY - 26f + pull, 1f, angle * 0.25f));
        if (swing > 0.25f) Parts.Add(new("Shine", RopeX, 92f, 0.8f, 0f, 1f, swing));
        Parts.Add(new("Bell", RopeX, 92f + pull * 0.15f, 1f, angle));
        Parts.Add(new("OfferBox", BoxX, BoxY));
        if (!Paid) Parts.Add(new("Coin", coinX, coinY, holdingCoin ? 1.08f : 1f));
        for (int i = 0; i < Rings; i++) Parts.Add(new("Mark", 690f + i * 54f, 92f, 0.95f, 0f, i < rings ? 1f : 0.35f));
    }
}

/// <summary>厨房: 冷蔵庫の具を鍋に入れ、ぐるぐる混ぜて、煮えるのを待ち、おわんによそう</summary>
internal sealed class CookingRules : IslandTaskRules
{
    internal enum Stage { Fill, Stir, Wait, Serve }

    internal const int Foods = 4, Turns = 3, Bowls = 2;
    internal const float FridgeX = 140f, PotX = 470f, PotY = 330f, BowlX = 742f, Boil = 4f;
    private const float SoupX = 92f, SoupY = 24f;

    private readonly int[] shelf = new int[Foods]; // 棚の段 → 具
    private readonly bool[] inside = new bool[Foods], full = new bool[Bowls];
    private readonly float[] atX = new float[Foods], atY = new float[Foods];
    private int grabbed = -1;
    private float grabX, grabY, angle = -90f, lastAngle = float.NaN, turned, waited, time, ladleX, ladleY;
    private bool stirring, carrying;

    internal CookingRules(int seed)
    {
        var random = new Random(seed);
        for (int i = 0; i < Foods; i++) shelf[i] = i;
        for (int i = Foods - 1; i > 0; i--) { int k = random.Next(i + 1); (shelf[i], shelf[k]) = (shelf[k], shelf[i]); }
        for (int i = 0; i < Foods; i++) (atX[i], atY[i]) = Home(i);
    }

    internal Stage Now { get; private set; }
    internal (float X, float Y) Home(int food) => (FridgeX, 118f + Array.IndexOf(shelf, food) * 118f);
    internal static float BowlY(int bowl) => 300f + bowl * 150f;

    private protected override void Step(float deltaTime, bool down, bool held, float x, float y)
    {
        time += deltaTime;
        if (Done) return;
        switch (Now)
        {
            case Stage.Fill: Fill(deltaTime, down, held, x, y); break;
            case Stage.Stir: Stir(down, held, x, y); break;
            case Stage.Wait:
                if ((waited += deltaTime) < Boil) break;
                Now = Stage.Serve;
                Moved = true;
                break;
            case Stage.Serve: Serve(down, held, x, y); break;
        }
    }

    private void Fill(float deltaTime, bool down, bool held, float x, float y)
    {
        float back = 1f - MathF.Exp(-14f * deltaTime);
        for (int i = 0; i < Foods; i++)
        {
            if (i == grabbed || inside[i]) continue;
            var (homeX, homeY) = Home(i);
            atX[i] += (homeX - atX[i]) * back; atY[i] += (homeY - atY[i]) * back;
        }
        if (down)
            for (int i = 0; i < Foods && grabbed < 0; i++)
                if (!inside[i] && In(x, y, atX[i], atY[i], 170f, 112f)) { grabbed = i; grabX = atX[i] - x; grabY = atY[i] - y; }
        if (grabbed < 0) return;
        if (held) { atX[grabbed] = Clamp(x + grabX, 40f, Width - 40f); atY[grabbed] = Clamp(y + grabY, 40f, Height - 40f); return; }
        int food = grabbed;
        grabbed = -1;
        if (!In(atX[food], atY[food], PotX, PotY, 310f, 260f)) return; // 鍋の外なら冷蔵庫へ戻る
        inside[food] = Moved = true;
        if (Array.TrueForAll(inside, i => i)) Now = Stage.Stir;
    }

    private void Stir(bool down, bool held, float x, float y)
    {
        if (down) stirring = In(x, y, PotX, PotY, 420f, 340f);
        if (!held) stirring = false;
        if (!stirring || MathF.Abs(x - PotX) + MathF.Abs(y - PotY) < 12f) { lastAngle = float.NaN; return; } // 真ん中では向きが決まらない
        float now = MathF.Atan2((y - PotY) * 1.6f, x - PotX) * 180f / MathF.PI;
        if (!float.IsNaN(lastAngle))
        {
            float moved = now - lastAngle;
            while (moved > 180f) moved -= 360f;
            while (moved < -180f) moved += 360f;
            if (MathF.Abs(moved) > 100f) moved = 0f; // 鍋を横切っただけ
            int before = Turned;
            turned += moved; // 逆に回すと戻る。どちら回りでもよい
            if (Turned > before && Turned < Turns) Moved = true;
        }
        angle = lastAngle = now;
        if (Turned < Turns) return;
        stirring = false;
        Moved = true;
        Now = Stage.Wait;
    }

    internal int Turned => (int)(MathF.Abs(turned) / 360f);

    private void Serve(bool down, bool held, float x, float y)
    {
        if (down && In(x, y, PotX, PotY - 40f, 340f, 330f)) carrying = true;
        if (!held) carrying = false;
        if (!carrying) return;
        ladleX = Clamp(x, 40f, Width - 40f); ladleY = Clamp(y, 60f, Height - 40f);
        for (int i = 0; i < Bowls; i++)
        {
            if (full[i] || !In(ladleX, ladleY, BowlX, BowlY(i), 160f, 120f)) continue;
            full[i] = Moved = true;
            carrying = false; // 1ぱいごとに、鍋からすくい直す
        }
        Done = Array.TrueForAll(full, i => i);
    }

    private protected override void Draw()
    {
        Parts.Add(new("Kitchen", Width / 2f, Height / 2f));
        Parts.Add(new("Pot", PotX, PotY + 48f));
        float spin = Now == Stage.Fill ? 0f : angle + 90f;
        for (int i = 0; i < Foods; i++)
        {
            if (!inside[i] || Now == Stage.Wait) continue;
            float way = (i * 90f + 45f + spin) * MathF.PI / 180f;
            Parts.Add(new("Food" + i, PotX + SoupX * 0.62f * MathF.Cos(way), PotY - 6f + SoupY * 0.7f * MathF.Sin(way) + 2f * MathF.Sin(time * 3f + i), 0.5f));
        }
        if (Now is Stage.Wait or Stage.Serve)
            for (int i = 0; i < 3; i++) Parts.Add(new("Steam", PotX - 70f + i * 70f, 215f - (time * 30f + i * 17f) % 40f, 1f, 0f, 1f, 0.75f));
        if (Now == Stage.Wait) Parts.Add(new("Lid", PotX, PotY - 28f + 3f * MathF.Sin(time * 26f)));
        for (int i = 0; i < Bowls; i++) Parts.Add(new(full[i] ? "BowlFull" : "Bowl", BowlX, BowlY(i)));
        if (Now == Stage.Stir)
        {
            float way = angle * MathF.PI / 180f;
            Parts.Add(new("Ladle", PotX + SoupX * MathF.Cos(way), PotY + SoupY * MathF.Sin(way) - 82f));
            for (int i = 0; i < Turns; i++) Parts.Add(new("Mark", PotX - 54f + i * 54f, 92f, 0.95f, 0f, i < Turned ? 1f : 0.35f));
        }
        if (Now == Stage.Wait)
        {
            Parts.Add(new("Clock", PotX, 92f));
            Parts.Add(new("ClockHand", PotX, 92f, 1f, -360f * Clamp(waited / Boil, 0f, 1f)));
        }
        if (Now == Stage.Serve && !Done) Parts.Add(carrying ? new("LadleFull", ladleX, ladleY - 82f) : new("Ladle", PotX + 40f, PotY - 82f));
        for (int i = 0; i < Foods; i++) if (!inside[i] && i != grabbed) Parts.Add(new("Food" + i, atX[i], atY[i]));
        if (grabbed >= 0) Parts.Add(new("Food" + grabbed, atX[grabbed], atY[grabbed], 1.08f));
    }
}
