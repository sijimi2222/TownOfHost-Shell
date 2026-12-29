using System;
using System.Collections.Generic;

namespace TownOfHost.Modules.PingPong;

/// <summary>ロビーの床のうち、台を置ける所を探す。壁や荷物に重ねない (tests/PingPong.Tests)</summary>
public static class PingPongPlace
{
    public const float Cell = 0.3f;
    /// <summary>台と、左右に立つ人の分 (倍率1の時の半分の幅と、上下)</summary>
    public const float HalfWide = 1.55f, HalfHigh = 0.45f;
    private static readonly float[] scales = { 1f, 0.85f, 0.7f };

    /// <summary>free = 物が無いマス。starts から歩いて行けるマスだけを床と数え、床の真ん中に一番近い所を選ぶ</summary>
    public static bool Find(bool[,] free, IEnumerable<(int X, int Y)> starts, out float x, out float y, out float scale)
    {
        int width = free.GetLength(0), height = free.GetLength(1), count = 0;
        var floor = new bool[width, height];
        var queue = new Queue<(int X, int Y)>();
        float middleX = 0f, middleY = 0f;
        void Visit(int cx, int cy)
        {
            if (cx < 0 || cy < 0 || cx >= width || cy >= height || !free[cx, cy] || floor[cx, cy]) return;
            floor[cx, cy] = true;
            queue.Enqueue((cx, cy));
            middleX += cx; middleY += cy; count++;
        }
        foreach (var (sx, sy) in starts) Visit(sx, sy);
        while (queue.Count > 0)
        {
            var (cx, cy) = queue.Dequeue();
            Visit(cx + 1, cy); Visit(cx - 1, cy); Visit(cx, cy + 1); Visit(cx, cy - 1);
        }
        x = y = 0f; scale = 1f;
        if (count == 0) return false;
        middleX /= count; middleY /= count;
        foreach (float size in scales)
        {
            int wide = (int)MathF.Ceiling(HalfWide * size / Cell), high = (int)MathF.Ceiling(HalfHigh * size / Cell);
            float best = float.MaxValue;
            for (int cx = wide; cx < width - wide; cx++)
                for (int cy = high; cy < height - high; cy++)
                {
                    float away = (cx - middleX) * (cx - middleX) + (cy - middleY) * (cy - middleY);
                    if (away >= best || !Fits(floor, cx, cy, wide, high)) continue;
                    best = away; x = cx; y = cy; scale = size;
                }
            if (best < float.MaxValue) return true;
        }
        return false;
    }

    private static bool Fits(bool[,] floor, int x, int y, int wide, int high)
    {
        for (int cx = x - wide; cx <= x + wide; cx++)
            for (int cy = y - high; cy <= y + high; cy++)
                if (!floor[cx, cy]) return false;
        return true;
    }
}
