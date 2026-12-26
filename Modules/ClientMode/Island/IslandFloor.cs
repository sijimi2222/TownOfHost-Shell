using System.IO;
using System.IO.Compression;
using UnityEngine;

namespace TownOfHost.Modules.Island;

/// <summary>地下の床の高さ (0〜0.4)。水面からの差が、その場所の水の深さになる。全員が同じ表を使うので、通信は要らない</summary>
internal sealed class IslandFloor
{
    internal readonly byte[] Cells = new byte[IslandFloorData.Width * IslandFloorData.Height]; // 0 = 床ではない

    internal IslandFloor(Stream packed)
    {
        using var stream = new DeflateStream(packed, CompressionMode.Decompress);
        var head = new byte[4];
        Read(stream, head);
        if ((head[0] | head[1] << 8) != IslandFloorData.Width || (head[2] | head[3] << 8) != IslandFloorData.Height) throw new InvalidDataException("UnderFloor");
        Read(stream, Cells);
    }

    private static void Read(Stream stream, byte[] to)
    {
        for (int at = 0; at < to.Length;)
        {
            int count = stream.Read(to, at, to.Length - at);
            if (count <= 0) throw new EndOfStreamException("UnderFloor");
            at += count;
        }
    }

    internal static float Height(byte cell) => (cell - 1) / 254f * IslandFloorData.Highest;

    /// <summary>その場所の水の深さ。床でなければ 0</summary>
    internal float Depth(Vector2 position, float level)
    {
        float x = (position.x - IslandFloorData.Left) * IslandFloorData.Density, y = (position.y - IslandFloorData.Bottom) * IslandFloorData.Density;
        if (x < 0f || y < 0f || x >= IslandFloorData.Width || y >= IslandFloorData.Height) return 0f;
        byte cell = Cells[(int)y * IslandFloorData.Width + (int)x];
        float depth = cell == 0 ? 0f : level - Height(cell);
        return depth > 0f ? depth : 0f;
    }
}
