using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using TownOfHost.Modules;

namespace TownOfHost.Roles.Impostor;

// ガンブレイダーの、ゲーム本体に触らない部分(弾とポイントの数え方・当たり判定・ドット絵)。
// tests/Gunblader.Tests がこのファイルをそのまま読み込んで確かめる。

public enum GunbladeWeapon : byte { Stowed, Sword, Gun }

public enum GunbladePowerKind { GunbladerPowerByWeapon, GunbladerPowerSwordOnly, GunbladerPowerShotOnly }

/// <summary>弾とポイント。剣で倒した人数だけ弾が増え、剣でも銃でも1キルで1ポイント。強化攻撃のキルではポイントは増えない</summary>
public sealed class GunbladeGauge
{
    readonly int maxAmmo, needPoints;
    readonly bool powerEnabled;
    readonly GunbladePowerKind kind;

    public int Ammo { get; private set; }
    public int Points { get; private set; }
    public int MaxAmmo => maxAmmo;
    public int NeedPoints => needPoints;
    public bool PowerEnabled => powerEnabled;

    public GunbladeGauge(int startAmmo, int maxAmmo, bool powerEnabled, int needPoints, GunbladePowerKind kind)
    {
        this.maxAmmo = Math.Max(1, maxAmmo);
        this.needPoints = Math.Max(1, needPoints);
        this.powerEnabled = powerEnabled;
        this.kind = kind;
        Ammo = Math.Clamp(startAmmo, 0, this.maxAmmo);
    }

    public bool Full => powerEnabled && Points >= needPoints;

    /// <summary>その武器で今攻撃すると、強化攻撃になるか</summary>
    public bool Powered(GunbladeWeapon weapon) => Full && weapon switch
    {
        GunbladeWeapon.Sword => kind != GunbladePowerKind.GunbladerPowerShotOnly,
        GunbladeWeapon.Gun => kind != GunbladePowerKind.GunbladerPowerSwordOnly,
        _ => false,
    };

    /// <summary>斬る。強化するならポイントを使う(空振りでも戻る)</summary>
    public void BeginSlash(out bool powered)
    {
        powered = Powered(GunbladeWeapon.Sword);
        if (powered) Points = 0;
    }

    /// <summary>撃つ。スーパーショットはポイントだけ、普通の弾は弾を1発使う。撃てない時は何も減らさない</summary>
    public bool TryShoot(out bool powered)
    {
        powered = Powered(GunbladeWeapon.Gun);
        if (powered) { Points = 0; return true; }
        if (Ammo <= 0) return false;
        Ammo--;
        return true;
    }

    public void OnSlashKill(bool powered)
    {
        Ammo = Math.Min(maxAmmo, Ammo + 1);
        AddPoint(powered);
    }

    public void OnShotKill(bool powered) => AddPoint(powered);

    void AddPoint(bool powered)
    {
        if (powered || !powerEnabled) return;
        Points = Math.Min(needPoints, Points + 1);
    }

    /// <summary>ホストから届いた値を、そのまま表示用に入れる</summary>
    public void Apply(int ammo, int points)
    {
        Ammo = Math.Clamp(ammo, 0, maxAmmo);
        Points = Math.Clamp(points, 0, needPoints);
    }
}

/// <summary>当たり判定</summary>
public static class GunbladeMath
{
    /// <summary>
    /// 剣の軌道(扇形)に入ったか。from から sweep 度(+は反時計回り)振った範囲。体の半径の分だけ左右と先に広げる。
    /// 1コマごとの刃の線ではなく扇形で見るので、大きい剣でもコマの間をすり抜けない。
    /// </summary>
    public static bool InSweep(Vector2 origin, Vector2 target, float from, float sweep, float length, float bodyRadius)
    {
        var d = target - origin;
        var distance = d.magnitude;
        if (distance > length + bodyRadius) return false;
        if (distance <= bodyRadius) return true;
        var margin = Mathf.Asin(Mathf.Clamp01(bodyRadius / distance)) * Mathf.Rad2Deg;
        var half = Mathf.Abs(sweep) * 0.5f;
        var delta = Mathf.Abs(Mathf.DeltaAngle(from + sweep * 0.5f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg));
        return delta <= half + margin;
    }

    /// <summary>弾が a から b へ進む間に、半径 radius で触れるか。along は a からどれだけ進んだ所か(近い人から当てるため)</summary>
    public static bool HitsPath(Vector2 a, Vector2 b, Vector2 target, float radius, out float along)
    {
        var ab = b - a;
        var length = ab.magnitude;
        var t = length > 0f ? Mathf.Clamp01(Vector2.Dot(target - a, ab) / (length * length)) : 0f;
        along = t * length;
        return (target - (a + ab * t)).magnitude <= radius;
    }

    /// <summary>5度刻み(ハイパーソー・欲張りサンタと同じ)</summary>
    public static int Quantize(float angle) => ((Mathf.RoundToInt(angle / 5f) * 5) % 360 + 360) % 360;
}

/// <summary>武器と弾のドット絵。ダミーを1個で済ませるため、どの角度でも1枚(名前の上限の中)に収まる大きさで描く</summary>
public static class GunbladeArt
{
    public sealed class Picture
    {
        public string Text;
        public Vector2 CenterCells;  // 手元から絵の中心まで(マス、上が+)
        public int WidthCells;
        public float CellsPerUnit;   // 長さ1(手元から先まで)が何マスか
        public float FallbackCell;   // 1マスの大きさを測れない時の値(ワールド座標)
    }

    const int N = 15;                  // マス数
    const float Span = 1.06f;          // マス目の範囲(長さ1に対して)
    public const int ByteLimit = 760;  // 名前の上限(800)から、体を離す空行(NameArtLift)と余裕を引いた値
    const float SizeBase = 1150f;      // 大きさ1の時の、絵全体の文字の大きさ(%)

    // 剣 h:持ち手 c:弾倉 g:刃 G:刃(強化)
    // 銃 w:木の持ち手 f:本体と銃身 F:本体と銃身(強化) y:弾倉。色の切り替えが多いと名前の上限を超えるので、3色にしている
    static readonly Dictionary<char, string> Colors = new()
    {
        ['h'] = "#543", ['c'] = "#789", ['g'] = "#cde", ['G'] = "#fc3", 
        ['w'] = "#a52", ['f'] = "#567", ['F'] = "#fc3", ['y'] = "#def",
    };

    // 銃(横から見たリボルバー、右向き)。左を向いた時は上下を裏返して、持ち手が下に来るようにする
    static readonly string[] GunRows =
    {
        "..f..........f",
        "..ffffffffffff",
        ".ffyyyffffffff",
        ".ffyyyfff.....",
        ".ww.f.f.......",
        ".wwwfff.......",
        "www...........",
        "www...........",
    };
    const float GunHandX = 1.5f, GunHandY = 5f;  // 手で持つ所(GunRows のマス、左上から)
    const int GunPercent = 48;                   // 1マスの文字の大きさ(%)

    // クライアントモードの大きさ(ワールド)。文字の絵と同じ長さにする
    public static float SwordCell(float size) => Mathf.RoundToInt(SizeBase * size / N) * NameArtLift.CellPerPercent;
    public static ClientLook Look(GunbladeWeapon weapon, bool powered, int angle, float size)
        => weapon == GunbladeWeapon.Gun
            ? new(ClientArt.Gun, GunRows[0].Length * Mathf.RoundToInt(GunPercent * size) * NameArtLift.CellPerPercent, angle, 0xffcc33, Flag: powered)
            : new(ClientArt.Sword, N / Span * SwordCell(size), angle, 0xffcc33, Flag: powered);
    public static ClientLook BulletLook(bool powered, float thickness, float angle)
        => new(ClientArt.Bullet, 0.2f * Mathf.Clamp(thickness, 0.5f, 5f), angle, powered ? 0x66ddffu : 0xffcc33u, Flag: powered);

    static readonly Dictionary<string, Picture> Cache = new();

    public static Picture Weapon(GunbladeWeapon weapon, bool powered, int angle, float size)
    {
        var key = $"{weapon}:{powered}:{angle}:{size:0.00}";
        if (Cache.TryGetValue(key, out var picture)) return picture;
        if (Cache.Count > 300) Cache.Clear();
        picture = weapon == GunbladeWeapon.Gun ? RenderGun(powered, angle, size) : RenderSword(powered, angle, size);
        Cache[key] = picture;
        return picture;
    }

    // u: 手元(0)から先(1)へ、v: 横方向
    static char Sample(bool powered, float u, float v)
    {
        v = Mathf.Abs(v);
        if (u < 0f || u > 1f) return '.';
        if (u < 0.18f) return v <= 0.05f ? 'h' : '.';
        if (u < 0.36f) return v <= 0.145f ? 'c' : '.';
        return v <= (u > 0.9f ? 0.04f : 0.075f) ? (powered ? 'G' : 'g') : '.';
    }

    static Picture RenderSword(bool powered, int angle, float size)
    {
        var rad = angle * Mathf.Deg2Rad;
        float c = Mathf.Cos(rad), s = Mathf.Sin(rad);
        var grid = new char[N, N];
        for (var y = 0; y < N; y++)
            for (var x = 0; x < N; x++)
            {
                var px = ((x + 0.5f) / N - 0.5f) * Span;
                var py = -(((y + 0.5f) / N - 0.5f) * Span);
                grid[y, x] = Sample(powered, px * c + py * s + 0.5f, -px * s + py * c);
            }
        var cellsPerUnit = N / Span;
        return Crop(grid, Mathf.RoundToInt(SizeBase * size / N), cellsPerUnit, new Vector2(c, s) * (0.5f * cellsPerUnit));
    }

    static Picture RenderGun(bool powered, int angle, float size)
    {
        var rad = angle * Mathf.Deg2Rad;
        float c = Mathf.Cos(rad), s = Mathf.Sin(rad);
        var flip = c < -0.001f ? -1f : 1f;
        // 手元を真ん中にした、どの角度でも入る大きさのマス目
        const int M = 33;
        var grid = new char[M, M];
        for (var y = 0; y < M; y++)
            for (var x = 0; x < M; x++)
            {
                float px = x + 0.5f - M * 0.5f, py = M * 0.5f - (y + 0.5f);
                var column = (int)MathF.Floor(px * c + py * s + GunHandX);
                var row = (int)MathF.Floor(GunHandY - flip * (-px * s + py * c));
                var k = row >= 0 && row < GunRows.Length && column >= 0 && column < GunRows[row].Length ? GunRows[row][column] : '.';
                grid[y, x] = powered && k == 'f' ? 'F' : k;
            }
        return Crop(grid, Mathf.RoundToInt(GunPercent * size), GunRows[0].Length - GunHandX, new Vector2(0f, 0f));
    }

    // 使った範囲だけを切り出す。gridCenter は手元から見たマス目の中心
    static Picture Crop(char[,] grid, int percent, float cellsPerUnit, Vector2 gridCenter)
    {
        var n = grid.GetLength(0);
        int minX = n, maxX = -1, minY = n, maxY = -1;
        for (var y = 0; y < n; y++)
            for (var x = 0; x < n; x++)
            {
                if (grid[y, x] == '.') continue;
                minX = Math.Min(minX, x);
                maxX = Math.Max(maxX, x);
                minY = Math.Min(minY, y);
                maxY = Math.Max(maxY, y);
            }
        var width = maxX - minX + 1;
        var height = maxY - minY + 1;
        var rows = new string[height];
        for (var y = 0; y < height; y++)
        {
            var row = new char[width];
            for (var x = 0; x < width; x++) row[x] = grid[minY + y, minX + x];
            rows[y] = new string(row);
        }
        // 手元から見た、使った範囲の中心
        var center = new Vector2(minX + width * 0.5f - n * 0.5f, n * 0.5f - (minY + height * 0.5f)) + gridCenter;
        return new Picture
        {
            Text = Draw(rows, percent, Colors),
            CenterCells = center,
            WidthCells = width,
            CellsPerUnit = cellsPerUnit,
            FallbackCell = percent * 0.0011f,
        };
    }

    public const int BulletCells = 5;
    static readonly string[] BulletRows = { ".ooo.", "oyyyo", "oywyo", "oyyyo", ".ooo." };
    static readonly Dictionary<char, string> BulletColors = new() { ['o'] = "#b70", ['y'] = "#fc3", ['w'] = "#fff" };
    static readonly Dictionary<char, string> SuperColors = new() { ['o'] = "#06f", ['y'] = "#6df", ['w'] = "#fff" };

    /// <summary>弾。thickness は太さの倍率</summary>
    public static string Bullet(bool powered, float thickness)
        => Draw(BulletRows, Mathf.RoundToInt(45f * Mathf.Clamp(thickness, 0.5f, 5f)), powered ? SuperColors : BulletColors);

    // 色付きの■を並べる。右端まで透明マスで埋めて、中央寄せでも行がずれないようにする
    static string Draw(string[] rows, int percent, Dictionary<char, string> colors)
    {
        var sb = new StringBuilder($"<size={percent}%><line-height=0.8em><mspace=0.8em>");
        for (var i = 0; i < rows.Length; i++)
        {
            if (i > 0) sb.Append('\n');
            char? current = null;
            foreach (var k in rows[i])
            {
                if (current != k)
                {
                    sb.Append(k == '.' ? "<#0000>" : $"<{colors[k]}>");
                    current = k;
                }
                sb.Append(k == '.' ? '.' : '■');
            }
        }
        return sb.Append("</mspace></line-height></size>").ToString();
    }
}
