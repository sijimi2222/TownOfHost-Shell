using System;
using System.IO;
using System.Reflection;

namespace TownOfHost.Modules;

// バグ報告の送信先と受付キーを決める。
// 1. BepInEx設定の [Bug Reports] に有効な EndpointUrl / AccessKey があればそれを使う(運用者の試験用)。
// 2. 無ければ、公開DLLに組み込んだ送信先と公開用キーを使う(全員用)。
//    公開用キーは Git に入れない Resources/BugReportPublicKey.txt からビルド時に埋め込む。
//    ファイルが無いビルドでは従来どおり「報告先は未設定」になる。
internal static class BugReportEndpoint
{
    internal const string DefaultEndpoint = "https://toh-shell-bug-report-relay.toh-shell.workers.dev/v1/bug-reports";
    const string PublicKeyResource = "TownOfHost.Resources.BugReportPublicKey.txt";
    static string publicKey;
    static bool publicKeyLoaded;

    internal static bool TryResolve(out Uri endpoint, out string accessKey)
    {
        var config = Main.Instance.Config;
        accessKey = config.Bind("Bug Reports", "AccessKey", "", "Private intake key supplied by the report operator.").Value;
        var url = config.Bind("Bug Reports", "EndpointUrl", "", "HTTPS address of the Shell report intake.").Value;
        if (BugReportSubmission.TryConfigure(url, accessKey, out endpoint)) return true;

        accessKey = PublicKey();
        if (BugReportSubmission.TryConfigure(DefaultEndpoint, accessKey, out endpoint)) return true;
        accessKey = null;
        endpoint = null;
        return false;
    }

    static string PublicKey()
    {
        if (publicKeyLoaded) return publicKey;
        publicKeyLoaded = true;
        try
        {
            using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(PublicKeyResource);
            if (stream == null) return null;
            using var reader = new StreamReader(stream);
            publicKey = reader.ReadToEnd().Trim();
        }
        catch (Exception e)
        {
            Logger.Warn($"公開用の受付キーを読み込めません: {e.GetType().Name}", "BugReportEndpoint");
            publicKey = null;
        }
        return publicKey;
    }
}
