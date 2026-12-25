// 本体の GunbladerParts.cs が使う分だけの UnityEngine の代わり
namespace UnityEngine;

public struct Vector2
{
    public float x, y;
    public Vector2(float x, float y) { this.x = x; this.y = y; }
    public float magnitude => MathF.Sqrt(x * x + y * y);
    public static float Dot(Vector2 a, Vector2 b) => a.x * b.x + a.y * b.y;
    public static Vector2 operator +(Vector2 a, Vector2 b) => new(a.x + b.x, a.y + b.y);
    public static Vector2 operator -(Vector2 a, Vector2 b) => new(a.x - b.x, a.y - b.y);
    public static Vector2 operator *(Vector2 a, float s) => new(a.x * s, a.y * s);
}

public static class Mathf
{
    public const float Deg2Rad = MathF.PI / 180f, Rad2Deg = 180f / MathF.PI;
    public static float Abs(float v) => MathF.Abs(v);
    public static float Cos(float v) => MathF.Cos(v);
    public static float Sin(float v) => MathF.Sin(v);
    public static float Asin(float v) => MathF.Asin(v);
    public static float Atan2(float y, float x) => MathF.Atan2(y, x);
    public static float Clamp(float v, float a, float b) => Math.Clamp(v, a, b);
    public static float Clamp01(float v) => Math.Clamp(v, 0f, 1f);
    public static int RoundToInt(float v) => (int)MathF.Round(v);
    public static float DeltaAngle(float a, float b)
    {
        var d = (b - a) % 360f;
        if (d < 0f) d += 360f;
        return d > 180f ? d - 360f : d;
    }
}
