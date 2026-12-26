using System;

namespace TownOfHost.Modules.Island;

// あとから足した5つのタスクの遊び方 (2026-12-25)。決まりごとは IslandTaskRules.cs の最初を見る。

/// <summary>露天風呂: 熱いお湯と水の蛇口を押して、温度計を緑の所に合わせる</summary>
internal sealed class OnsenRules : IslandTaskRules
{
    internal const float Low = 38.5f, High = 43.5f, HotY = 190f, ColdY = 402f, TapX = 720f;
    private const float Coldest = 29f, Hottest = 59f, Power = 13f, Keep = 1f, ThermoX = 592f, ThermoTop = 74f, Bulb = 398f;

    private float speed, stay, hotAngle, coldAngle, time;
    private int turning; // 1 = お湯、-1 = 水
    private bool wasGood;

    internal OnsenRules(int seed)
    {
        var random = new Random(seed);
        Heat = random.Next(2) == 0 ? 30f + (float)random.NextDouble() * 3f : 51f + (float)random.NextDouble() * 5f;
    }

    internal float Heat { get; private set; }
    private bool Good => Heat is >= Low and <= High;

    private protected override void Step(float deltaTime, bool down, bool held, float x, float y)
    {
        time += deltaTime;
        if (down) turning = In(x, y, TapX, HotY, 156f, 170f) ? 1 : In(x, y, TapX, ColdY, 156f, 170f) ? -1 : 0;
        if (!held || Done) turning = 0;
        speed += (turning * Power - speed) * (1f - MathF.Exp(-5f * deltaTime)); // 離しても、少しだけ行きすぎる
        Heat = Clamp(Heat + speed * deltaTime, Coldest, Hottest);
        if (turning > 0) hotAngle -= 200f * deltaTime;
        if (turning < 0) coldAngle -= 200f * deltaTime;
        if (Good && !wasGood) Moved = true;
        wasGood = Good;
        stay = Good && turning == 0 ? stay + deltaTime : 0f;
        if (stay >= Keep) Done = true;
    }

    private protected override void Draw()
    {
        Parts.Add(new("Onsen", Width / 2f, Height / 2f));
        if (Heat > 36f) for (int i = 0; i < 3; i++) Parts.Add(new("Steam", 130f + i * 140f, 330f - (time * 26f + i * 17f) % 50f, 1f, 0f, 1f, Clamp((Heat - 36f) / 8f, 0f, 0.85f)));
        if (Good) Parts.Add(new("Shine", ThermoX, ThermoTop + 196f, 1.25f, 0f, 1f, 0.55f + 0.45f * Clamp(stay / Keep, 0f, 1f)));
        Parts.Add(new("Thermo", ThermoX, ThermoTop + 220f));
        float top = 370f - (Heat - 20f) * 8.25f;
        for (float y = top; ; y += 96f) // 赤い棒は、短い絵をつないで伸ばす
        {
            bool last = y + 100f >= Bulb;
            Parts.Add(new("Mercury", ThermoX, ThermoTop + (last ? Bulb - 50f : y + 50f)));
            if (last) break;
        }
        Parts.Add(new("TapHot", TapX, HotY, turning > 0 ? 1.06f : 1f, hotAngle));
        Parts.Add(new("TapCold", TapX, ColdY, turning < 0 ? 1.06f : 1f, coldAngle));
    }
}

/// <summary>玄関: 部屋のかぎを、同じ印のかぎ掛けへ戻す</summary>
internal sealed class KeyRules : IslandTaskRules
{
    internal const int Keys = 4;
    private const float HungY = 250f, DeskY = 488f;

    private readonly int[] place = new int[Keys]; // 台の上の、左から何番目にあるか
    private readonly bool[] hung = new bool[Keys];
    private readonly float[] atX = new float[Keys], atY = new float[Keys];
    private int grabbed = -1, done;
    private float grabX, grabY;

    internal KeyRules(int seed)
    {
        var random = new Random(seed);
        do
        {
            for (int i = 0; i < Keys; i++) place[i] = i;
            for (int i = Keys - 1; i > 0; i--) { int k = random.Next(i + 1); (place[i], place[k]) = (place[k], place[i]); }
        }
        while (Array.TrueForAll(place, p => p == Array.IndexOf(place, p))); // はじめから順番どおりにはしない
        for (int i = 0; i < Keys; i++) (atX[i], atY[i]) = Home(i);
    }

    internal (float X, float Y) Home(int key) => (Hook(place[key]), DeskY);
    internal static float Hook(int key) => 150f + key * 180f;

    private protected override void Step(float deltaTime, bool down, bool held, float x, float y)
    {
        float back = 1f - MathF.Exp(-14f * deltaTime);
        for (int i = 0; i < Keys; i++)
        {
            if (i == grabbed || hung[i]) continue;
            var (homeX, homeY) = Home(i);
            atX[i] += (homeX - atX[i]) * back; atY[i] += (homeY - atY[i]) * back;
        }
        if (down)
            for (int i = 0; i < Keys && grabbed < 0; i++)
                if (!hung[i] && In(x, y, atX[i], atY[i], 130f, 180f)) { grabbed = i; grabX = atX[i] - x; grabY = atY[i] - y; }
        if (grabbed < 0) return;
        if (held) { atX[grabbed] = Clamp(x + grabX, 40f, Width - 40f); atY[grabbed] = Clamp(y + grabY, 60f, Height - 60f); return; }
        int key = grabbed;
        grabbed = -1;
        if (!In(atX[key], atY[key], Hook(key), HungY, 150f, 210f)) return; // ちがう所なら台へ戻る
        hung[key] = true;
        atX[key] = Hook(key); atY[key] = HungY;
        Moved = true;
        Done = ++done == Keys;
    }

    private protected override void Draw()
    {
        Parts.Add(new("KeyRack", Width / 2f, Height / 2f));
        for (int i = 0; i < Keys; i++) if (i != grabbed) Parts.Add(new("Key" + i, atX[i], atY[i]));
        if (grabbed >= 0) Parts.Add(new("Key" + grabbed, atX[grabbed], atY[grabbed], 1.08f));
    }
}

/// <summary>キノコの洞: 光った順番を覚えて、同じ順番で押す</summary>
internal sealed class MushroomRules : IslandTaskRules
{
    internal const int Length = 4, Kinds = 4;
    internal const float MushroomY = 390f;
    private const float Wait = 0.7f, Each = 0.65f, Lit = 0.45f;

    private readonly int[] order = new int[Length];
    private readonly float[] glow = new float[Kinds];
    private float clock = -Wait; // 見せ始めてからの時間
    private int shown, answered;
    private float wrong;

    internal MushroomRules(int seed)
    {
        var random = new Random(seed);
        for (int i = 0; i < Length; i++)
            do order[i] = random.Next(Kinds); while (i > 0 && order[i] == order[i - 1]); // 同じ物が続くと分かりにくい
    }

    internal int Order(int i) => order[i];
    internal bool Asking => shown >= Length && clock >= Length * Each && wrong <= 0f;
    internal static float X(int kind) => 135f + kind * 190f;

    private protected override void Step(float deltaTime, bool down, bool held, float x, float y)
    {
        for (int i = 0; i < Kinds; i++) glow[i] -= deltaTime;
        if (wrong > 0f)
        {
            if ((wrong -= deltaTime) <= 0f) { clock = -Wait; shown = answered = 0; } // もう一度見せる
            return;
        }
        if (Done) return;
        if (!Asking)
        {
            clock += deltaTime;
            if (shown < Length && clock >= shown * Each) glow[order[shown++]] = Lit;
            return;
        }
        if (!down) return;
        for (int i = 0; i < Kinds; i++)
        {
            if (!In(x, y, X(i), MushroomY, 180f, 220f)) continue;
            if (i != order[answered]) { wrong = 0.8f; return; }
            glow[i] = 0.3f;
            Moved = true;
            Done = ++answered == Length;
            return;
        }
    }

    private protected override void Draw()
    {
        Parts.Add(new("Glade", Width / 2f, Height / 2f));
        for (int i = 0; i < Kinds; i++)
        {
            bool lit = glow[i] > 0f || Done;
            if (lit) Parts.Add(new("Shine", X(i), MushroomY - 40f, 1.15f));
            float shake = wrong > 0f ? MathF.Sin(wrong * 45f) * 7f : 0f;
            Parts.Add(new("Shroom" + i, X(i) + shake, MushroomY, lit ? 1.08f : 1f, 0f, lit ? 1f : wrong > 0f ? 0.45f : 0.68f));
        }
        for (int i = 0; i < Length; i++) Parts.Add(new("Mark", 345f + i * 50f, 536f, 0.85f, 0f, i < answered ? 1f : 0.35f));
    }
}

/// <summary>お宝の間: 3つの絵を、紙に書いてあるとおりに合わせる</summary>
internal sealed class ChestRules : IslandTaskRules
{
    internal const int Dials = 3, Symbols = 5;
    internal const float DialY = 370f;

    private readonly int[] answer = new int[Dials], now = new int[Dials];
    private readonly float[] pop = new float[Dials];

    internal ChestRules(int seed)
    {
        var random = new Random(seed);
        for (int i = 0; i < Dials; i++) { answer[i] = random.Next(Symbols); now[i] = (answer[i] + random.Next(1, Symbols)) % Symbols; }
    }

    internal int Left(int dial) => (answer[dial] - now[dial] + Symbols) % Symbols;
    internal static float X(int dial) => 300f + dial * 120f;

    private protected override void Step(float deltaTime, bool down, bool held, float x, float y)
    {
        for (int i = 0; i < Dials; i++) pop[i] = MathF.Max(0f, pop[i] - deltaTime * 6f);
        if (!down || Done) return;
        for (int i = 0; i < Dials; i++)
        {
            if (!In(x, y, X(i), DialY + 20f, 116f, 200f)) continue;
            now[i] = (now[i] + 1) % Symbols;
            pop[i] = 1f;
            Moved = true;
        }
        Done = Left(0) == 0 && Left(1) == 0 && Left(2) == 0;
    }

    private protected override void Draw()
    {
        Parts.Add(new("Chest", Width / 2f, Height / 2f));
        for (int i = 0; i < Dials; i++)
        {
            Parts.Add(new("Sym" + answer[i], X(i), 104f, 1.2f));
            if (Done) Parts.Add(new("Shine", X(i), DialY, 0.62f));
            Parts.Add(new("Sym" + now[i], X(i), DialY - pop[i] * 10f, 0.95f - pop[i] * 0.15f));
        }
    }
}

/// <summary>墓地: ブラシでこすって、お墓のコケを落とす</summary>
internal sealed class GraveRules : IslandTaskRules
{
    internal const int Mosses = 3;
    private const float Rubbing = 620f, RestX = 135f, RestY = 330f;
    private static readonly (float X, float Y)[] Spots = { (350f, 190f), (492f, 180f), (420f, 300f), (346f, 400f), (496f, 390f) };

    private readonly int[] spot = new int[Mosses];
    private readonly float[] left = { 1f, 1f, 1f };
    private float brushX = RestX, brushY = RestY, lastX, lastY;
    private bool rubbing;

    internal GraveRules(int seed)
    {
        var random = new Random(seed);
        for (int i = 0; i < Mosses; i++)
            do spot[i] = random.Next(Spots.Length); while (Array.IndexOf(spot, spot[i], 0, i) >= 0);
    }

    internal (float X, float Y) Moss(int i) => Spots[spot[i]];
    internal bool Clean(int i) => left[i] <= 0f;

    private protected override void Step(float deltaTime, bool down, bool held, float x, float y)
    {
        if (down) { lastX = x; lastY = y; }
        rubbing = held && x >= 0f && x <= Width && y >= 0f && y <= Height;
        if (!rubbing || Done)
        {
            float back = 1f - MathF.Exp(-10f * deltaTime);
            brushX += (RestX - brushX) * back; brushY += (RestY - brushY) * back;
            lastX = x; lastY = y;
            return;
        }
        brushX = x; brushY = y;
        float moved = MathF.Min(MathF.Sqrt((x - lastX) * (x - lastX) + (y - lastY) * (y - lastY)), 160f);
        lastX = x; lastY = y;
        bool all = true;
        for (int i = 0; i < Mosses; i++)
        {
            var (mossX, mossY) = Moss(i);
            if (left[i] > 0f && In(x, y, mossX, mossY, 170f, 150f) && (left[i] -= moved / Rubbing) <= 0f) Moved = true;
            all &= left[i] <= 0f;
        }
        Done = all;
    }

    private protected override void Draw()
    {
        Parts.Add(new("Grave", Width / 2f, Height / 2f));
        for (int i = 0; i < Mosses; i++)
        {
            if (left[i] <= 0f) continue;
            var (x, y) = Moss(i);
            Parts.Add(new("Moss" + i, x, y, 0.7f + 0.3f * left[i], 0f, 1f, 0.35f + 0.65f * left[i]));
        }
        Parts.Add(new("Brush", brushX, brushY - (rubbing ? 62f : 0f), 1f, rubbing ? 12f : 0f)); // こする時は、毛先が指の所に来る
    }
}
