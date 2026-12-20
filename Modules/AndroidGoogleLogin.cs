#if SHELL_ANDROID
// Google の ID トークンで Epic にログインする処理は More Roles Plus の src/Platform/ItchLogin.cs (GPL-3.0、
// https://github.com/haru03741-glitch/More-Roles-Plus) の Google の部分を移植したもの。itch.io の部分は入れていない。
using System;
using System.IO;
using Epic.OnlineServices;
using HarmonyLib;
using Il2CppInterop.Runtime;
using Connect = Epic.OnlineServices.Connect;

namespace TownOfHost.Modules;

// Android 版はランチャーの中で動くので、本編の Google Play Games のログインが通らずゲストになる。
// ランチャーが Among Us のアカウントのサイトで受け取った Google の ID トークン(1 時間で切れる)を使って、
// 本編と同じ Epic のアカウントにログインする。トークンが無い・切れている・失敗が続く時は本編の流れに任せる。
internal static class AndroidGoogleLogin
{
    // ランチャー (GoogleAuth.java) との約束の名前。変える時は両方そろえる
    private const string TokenEnv = "TOH_SHELL_GOOGLE_ID_TOKEN";
    private const string LiveFileName = "TOHShell.GoogleIdToken.live";
    private const int MaxAttempts = 3;
    private static int attempts;

    private static long NowSec => DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    private static string PrivateDir => Environment.GetEnvironmentVariable("FUSION_APP_DATA_DIR");

    // ID トークン (JWT) の中身の exp だけを読む。署名は Epic が確かめるのでここでは見ない。トークンそのものはログに出さない
    private static long TokenExp(string token)
    {
        try
        {
            var parts = token.Split('.');
            if (parts.Length != 3) return 0;
            string b = parts[1].Replace('-', '+').Replace('_', '/');
            b = b.PadRight(b.Length + (4 - b.Length % 4) % 4, '=');
            string json = System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(b));
            int i = json.IndexOf("\"exp\"", StringComparison.Ordinal);
            if (i < 0) return 0;
            i = json.IndexOf(':', i) + 1;
            while (i < json.Length && json[i] == ' ') i++;
            int j = i;
            while (j < json.Length && char.IsDigit(json[j])) j++;
            return long.TryParse(json.Substring(i, j - i), out var exp) ? exp : 0;
        }
        catch { return 0; }
    }

    private static string ReadLive()
    {
        try
        {
            var dir = PrivateDir;
            if (string.IsNullOrEmpty(dir)) return null;
            var path = Path.Combine(dir, LiveFileName);
            return File.Exists(path) ? File.ReadAllText(path).Trim() : null;
        }
        catch { return null; }
    }

    // 起動時の環境変数と、ランチャーが置く受け渡しファイルのうち期限の遅い方。残り 60 秒未満は使わない
    private static string ReadToken(out long exp)
    {
        string best = null; exp = 0;
        foreach (var t in new[] { Environment.GetEnvironmentVariable(TokenEnv), ReadLive() })
        {
            if (string.IsNullOrWhiteSpace(t)) continue;
            long e = TokenExp(t.Trim());
            if (e > exp) { exp = e; best = t.Trim(); }
        }
        if (best == null || exp - NowSec < 60) { exp = 0; return null; }
        return best;
    }

    // interop の ConnectInterface.Login(ref LoginOptions) は箱詰めの構造体を開かずに渡して実機で落ちるので、開いた値のポインタで直接呼ぶ (MRP と同じ)
    private static unsafe void InvokeConnectLogin(Connect.ConnectInterface connect, Connect.LoginOptions opts, Connect.OnLoginCallback cb)
    {
        var fi = typeof(Connect.ConnectInterface).GetField("NativeMethodInfoPtr_Login_Public_Void_byref_LoginOptions_Object_OnLoginCallback_0",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        if (fi == null) throw new InvalidOperationException("Connect.Login native method pointer not found in interop");
        var method = (IntPtr)fi.GetValue(null);
        IntPtr* args = stackalloc IntPtr[3];
        args[0] = IL2CPP.il2cpp_object_unbox(IL2CPP.Il2CppObjectBaseToPtrNotNull(opts));
        args[1] = IntPtr.Zero;
        args[2] = IL2CPP.Il2CppObjectBaseToPtr(cb);
        IntPtr exc = IntPtr.Zero;
        IL2CPP.il2cpp_runtime_invoke(method, IL2CPP.Il2CppObjectBaseToPtrNotNull(connect), (void**)args, ref exc);
        Il2CppException.RaiseExceptionIfNecessary(exc);
    }

    private static void Login(EOSManager eos, Connect.OnLoginCallback callback, string token)
    {
        // Il2CppSystem.Nullable<T>(T) のコンストラクタは箱詰めの値型を壊すので、value / hasValue を直接書く (MRP と同じ)
        var cred = new Connect.Credentials();
        cred._Token_k__BackingField = new Utf8String(token);
        cred._Type_k__BackingField = ExternalCredentialType.GoogleIdToken;
        var credNullable = new Il2CppSystem.Nullable<Connect.Credentials>();
        credNullable.value = cred;
        credNullable.hasValue = true;
        var opts = new Connect.LoginOptions();
        opts._Credentials_k__BackingField = credNullable;
        // Google の ID トークンでは表示名が要る。アカウントを作る時だけの仮の名前で、遊ぶ時の名前とは別
        var info = new Connect.UserLoginInfo();
        info._DisplayName_k__BackingField = new Utf8String("Player");
        var infoNullable = new Il2CppSystem.Nullable<Connect.UserLoginInfo>();
        infoNullable.value = info;
        infoNullable.hasValue = true;
        opts._UserLoginInfo_k__BackingField = infoNullable;
        InvokeConnectLogin(eos.PlatformInterface.GetConnectInterface(), opts, callback);
    }

    [HarmonyPatch(typeof(EOSManager), nameof(EOSManager.LoginWithCorrectPlatformImpl))]
    private static class LoginPatch
    {
        public static bool Prefix(EOSManager __instance, [HarmonyArgument(0)] Connect.OnLoginCallback successCallbackIn)
        {
            var token = ReadToken(out var exp);
            if (token == null) { Logger.Info("ANDROID_LOGIN no_token -> vanilla", "AndroidLogin"); return true; }
            if (++attempts > MaxAttempts) { Logger.Warn($"ANDROID_LOGIN failed {MaxAttempts} times -> vanilla", "AndroidLogin"); return true; }
            try
            {
                Login(__instance, successCallbackIn, token);
                Logger.Info($"ANDROID_LOGIN google issued left={exp - NowSec}s attempt={attempts}", "AndroidLogin");
                return false;
            }
            catch (Exception e) { Logger.Error("ANDROID_LOGIN google threw " + e.GetType().Name + ": " + e.Message, "AndroidLogin"); return true; }
        }
    }

    [HarmonyPatch(typeof(EOSManager), nameof(EOSManager.EndFinalPartsOfLoginFlowFullAccount))]
    private static class FullAccountPatch
    {
        public static void Postfix() { attempts = 0; Logger.Info("ANDROID_LOGIN full_account", "AndroidLogin"); }
    }

    [HarmonyPatch(typeof(EOSManager), nameof(EOSManager.EndFinalPartsOfLoginFlowTempAccount))]
    private static class TempAccountPatch
    {
        public static void Postfix() => Logger.Warn("ANDROID_LOGIN guest_account", "AndroidLogin");
    }
}
#endif
