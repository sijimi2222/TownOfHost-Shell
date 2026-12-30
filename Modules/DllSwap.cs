using System;
using System.IO;

namespace TownOfHost.Modules;

/// <summary>更新の時の DLL の入れ替え。全部そろってから入れ替え、失敗したら元の DLL に戻す (tests/Hamo440.Regression.Tests で確認する)</summary>
internal static class DllSwap
{
    internal const int Smallest = 1024 * 1024;

    /// <summary>ダウンロードした物が DLL らしいか。エラーの画面や途中で切れた物を入れない</summary>
    internal static bool LooksRight(byte[] data) => data != null && data.Length >= Smallest && data[0] == (byte)'M' && data[1] == (byte)'Z';

    internal static bool Replace(string dll, byte[] data)
    {
        if (!LooksRight(data)) return false;
        string fresh = dll + ".new", old = dll + ".bak";
        try
        {
            File.WriteAllBytes(fresh, data);
            File.Move(dll, old, true); // 使っている最中の DLL は上書きできないが、名前は変えられる。次の起動で消える
        }
        catch
        {
            TryDelete(fresh);
            return false;
        }
        try
        {
            File.Move(fresh, dll);
            return true;
        }
        catch
        {
            if (!File.Exists(dll)) File.Move(old, dll);
            TryDelete(fresh);
            return false;
        }
    }

    static void TryDelete(string path)
    {
        try { File.Delete(path); } catch { }
    }
}
