#if SHELL_ANDROID
using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace TownOfHost;

// Android 版の Among Us では UnityEngine.ColorUtility.TryParseHtmlString の中身(ネイティブ関数 DoTryParseHtmlColor)が削られていて呼ぶと例外になる。
// Android 用ビルドだけ、TownOfHost 名前空間の中から ColorUtility と書いた呼び出しがこのクラスに向くようにして、文字列の解釈を C# で行う。
// 受け付ける形は Unity と同じ: #RGB / #RGBA / #RRGGBB / #RRGGBBAA と、Unity が知っている色の名前。
public static class ColorUtility
{
    private static readonly Dictionary<string, Color32> NamedColors = new(StringComparer.OrdinalIgnoreCase)
    {
        ["red"] = new Color32(255, 0, 0, 255),
        ["cyan"] = new Color32(0, 255, 255, 255),
        ["blue"] = new Color32(0, 0, 255, 255),
        ["darkblue"] = new Color32(0, 0, 160, 255),
        ["lightblue"] = new Color32(173, 216, 230, 255),
        ["purple"] = new Color32(128, 0, 128, 255),
        ["yellow"] = new Color32(255, 255, 0, 255),
        ["lime"] = new Color32(0, 255, 0, 255),
        ["fuchsia"] = new Color32(255, 0, 255, 255),
        ["white"] = new Color32(255, 255, 255, 255),
        ["silver"] = new Color32(192, 192, 192, 255),
        ["grey"] = new Color32(128, 128, 128, 255),
        ["black"] = new Color32(0, 0, 0, 255),
        ["orange"] = new Color32(255, 165, 0, 255),
        ["brown"] = new Color32(165, 42, 42, 255),
        ["maroon"] = new Color32(128, 0, 0, 255),
        ["green"] = new Color32(0, 128, 0, 255),
        ["olive"] = new Color32(128, 128, 0, 255),
        ["navy"] = new Color32(0, 0, 128, 255),
        ["teal"] = new Color32(0, 128, 128, 255),
        ["aqua"] = new Color32(0, 255, 255, 255),
        ["magenta"] = new Color32(255, 0, 255, 255),
    };

    public static bool TryParseHtmlString(string htmlString, out Color color)
    {
        color = new Color(1f, 1f, 1f, 1f);
        if (!TryParse(htmlString, out var c32)) return false;
        color = c32;
        return true;
    }

    public static string ToHtmlStringRGB(Color color) => UnityEngine.ColorUtility.ToHtmlStringRGB(color);
    public static string ToHtmlStringRGBA(Color color) => UnityEngine.ColorUtility.ToHtmlStringRGBA(color);

    private static bool TryParse(string text, out Color32 result)
    {
        result = new Color32(255, 255, 255, 255);
        if (string.IsNullOrEmpty(text)) return false;
        if (text[0] != '#') return NamedColors.TryGetValue(text, out result);

        var hex = text.AsSpan(1);
        foreach (var ch in hex)
            if (!Uri.IsHexDigit(ch)) return false;

        switch (hex.Length)
        {
            case 3:
            case 4:
                byte r = Short(hex[0]), g = Short(hex[1]), b = Short(hex[2]);
                byte a = hex.Length == 4 ? Short(hex[3]) : (byte)255;
                result = new Color32(r, g, b, a);
                return true;
            case 6:
            case 8:
                result = new Color32(Long(hex, 0), Long(hex, 2), Long(hex, 4), hex.Length == 8 ? Long(hex, 6) : (byte)255);
                return true;
            default:
                return false;
        }
    }

    private static byte Short(char c)
    {
        var v = byte.Parse(c.ToString(), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return (byte)(v * 17);
    }

    private static byte Long(ReadOnlySpan<char> hex, int start)
        => byte.Parse(hex.Slice(start, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
}
#endif
