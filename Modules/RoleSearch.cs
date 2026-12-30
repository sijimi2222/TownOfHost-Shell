using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace TownOfHost;

/// <summary>役職ガイドの検索。ひらがな・カタカナ・半角カナ・大文字小文字の違いと、のばす棒や空白の有無を気にしない</summary>
internal static class RoleSearch
{
    /// <param name="reading">読みがな。古い表には濁点や小さい字の無いものがある</param>
    internal static bool Matches(string query, string reading, params string[] names)
    {
        var key = Key(query);
        if (key == "") return string.IsNullOrWhiteSpace(query);
        if (names.Any(name => Key(name).Contains(key))) return true;
        if (Key(reading).Contains(key)) return true;
        // 漢字の名前は読みでしか探せないので、濁点と小さい字の違いも許す
        return names.Any(name => (name ?? "").Any(c => c is >= '\u4e00' and <= '\u9fff')) && Loose(Key(reading)).Contains(Loose(key));
    }

    private static string Key(string text)
    {
        text = Regex.Replace(text ?? "", "<[^>]*>", "").Normalize(NormalizationForm.FormKC).ToLowerInvariant();
        var result = new StringBuilder(text.Length);
        foreach (char c in text)
        {
            if (char.IsWhiteSpace(c) || c is 'ー' or '・' or '-') continue;
            result.Append(c is >= '\u30a1' and <= '\u30f6' ? (char)(c - 0x60) : c);
        }
        return result.ToString();
    }

    private static string Loose(string key)
    {
        const string small = "ぁぃぅぇぉっゃゅょゎ", large = "あいうえおつやゆよわ";
        var result = new StringBuilder(key.Length);
        foreach (char c in key.Normalize(NormalizationForm.FormD))
        {
            if (c is '\u3099' or '\u309a') continue;
            int index = small.IndexOf(c);
            result.Append(index >= 0 ? large[index] : c);
        }
        return result.ToString();
    }
}
