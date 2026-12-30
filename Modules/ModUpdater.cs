using System;

using System.Collections.Generic;

using System.IO;

using System.Net;

using System.Net.Http;

using System.Linq;

using System.Reflection;

using System.Text.Json;

using System.Text.Json.Serialization;

using System.Threading.Tasks;

using BepInEx.Unity.IL2CPP.Utils.Collections;
using HarmonyLib;

using UnityEngine;



using TownOfHost.Templates;

using static TownOfHost.Translator;



namespace TownOfHost

{

    [HarmonyPatch]

    public class ModUpdater

    {

        private static readonly string URL = "https://api.github.com/repos/sijimi2222/TownOfHost-Shell";

        public static bool hasUpdate = false;

        public static bool isBroken = false;

        public static bool isChecked = false;

        public static bool isSubUpdata = false;

        public static Version latestVersion = null;

        public static string latestTitle = null;

        public static string downloadUrl = null;

        public static GenericPopup InfoPopup;

        public static bool? BlockPublicRoom = null;

        public static string body = "詳細のチェックに失敗しました\nFailed to verify the details.";

        public static List<Release> releases = new();

        public static List<Release> snapshots = new();



        [HarmonyPatch(typeof(MainMenuManager), nameof(MainMenuManager.Start)), HarmonyPostfix, HarmonyPriority(Priority.LowerThanNormal)]

        public static void StartPostfix()

        {

            // ===== 例外がMainMenuManager.Start全体に波及しないようにする =====

            // CheckRelease内部のJSON解析(Newtonsoft.Json)がIl2Cppの相互運用境界で

            // 例外を起こすことがあり、その場合は内部のtry/catchが効かず、

            // MainMenuManager.Startの残りの処理(ゲーム本体の初期化処理を含む)まで

            // 巻き込んで止めてしまう可能性がある。そのため、このPostfix全体を

            // try/catchで確実に囲み、失敗しても他のStartPostfixパッチの実行や

            // バニラ側の処理を妨げないようにする。

            try

            {

                DeleteOldDLL();

                InfoPopup = UnityEngine.Object.Instantiate(Twitch.TwitchManager.Instance.TwitchPopup);

                InfoPopup.name = "InfoPopup";

                InfoPopup.TextAreaTMP.GetComponent<RectTransform>().sizeDelta = new(2.5f, 2f);

                if (!isChecked)

                {

                    CheckRelease(Main.BetaBuildURL.Value != "").GetAwaiter().GetResult();

                }

                MainMenuManagerPatch.UpdateButton.Button.gameObject.SetActive(hasUpdate);

                MainMenuManagerPatch.UpdateButton.Button.transform.Find("FontPlacer/Text_TMP").GetComponent<TMPro.TMP_Text>().SetText($"{GetString("updateButton")}\n{latestTitle}");

                MainMenuManagerPatch.UpdateButton2.Button.gameObject.SetActive(hasUpdate);

            }

            catch (Exception ex)

            {

                Logger.Error($"アップデートチェック処理中に予期しないエラーが発生しました。\n{ex}", "CheckRelease", false);

            }

        }

        /// <param name="all">1ページ分のリリースをすべて取得し、releasesとsnapshotsを更新します</param>

        /// <param name="forced">allパラメータと同時に使用します / キャッシュを使用せずもう一度取得します</param>

        /// <returns></returns>

        public static Task<bool> CheckRelease(bool beta = false, bool all = false, bool forced = false)

        {

            // NOTE: 呼び出し元は全て .GetAwaiter().GetResult() で同期的に待っているため、

            // 本メソッドは意図的に async/await を使わず同期実行にしている。

            // 以前は await の継続処理（JObject.Parse を含む）が IL2CPP 非対応のスレッドプールスレッド上で

            // 実行されてしまい、ネイティブクラッシュ(0xC0000005)を引き起こしていたための対策。

            return Task.FromResult(CheckReleaseSync(beta, all, forced));

        }



        private static bool CheckReleaseSync(bool beta, bool all, bool forced)

        {

            //bool updateCheck = version != null && version.Update.Version != null;

            string url = beta ? Main.BetaBuildURL.Value : URL + "/releases" + (all ? "" : "/latest");

            if (all) url = url + "?page=1&per_page=100";



            //強制オプションが使用されていない & allオプションが使用されている & 既に取得済み

            if (!forced && all && releases.Any()) return true;

            if (Main.IsAndroid()) return true;



            try

            {

                string result;

                using (HttpClient client = new() { Timeout = TimeSpan.FromSeconds(10) }) // 返事が遅い時に、タイトルで長く止まらないように

                {

                    client.DefaultRequestHeaders.Add("User-Agent", "TownOfHost-Shell Updater");

                    // await ではなく同期呼び出しにすることで、常に呼び出し元と同じ(メイン)スレッドで実行させる

                    using var response = client.GetAsync(new Uri(url), HttpCompletionOption.ResponseContentRead).GetAwaiter().GetResult();

                    if (!response.IsSuccessStatusCode || response.Content == null)

                    {

                        Logger.Error($"ステータスコード: {response.StatusCode}", "CheckRelease");

                        return false;

                    }

                    result = response.Content.ReadAsStringAsync().GetAwaiter().GetResult();

                }

                string releaseBody = "";


                if (beta)

                {

                    if (!TownOfHost.Modules.ShellJsonData.TryReadBeta(result, out var betaName, out var betaUrl, out releaseBody))
                        return false;
                    latestTitle = betaName;
                    downloadUrl = betaUrl;

                    hasUpdate = latestTitle != ThisAssembly.Git.Commit;

                }

                else if (all)

                {

                    snapshots = new();

                    releases = JsonSerializer.Deserialize<List<Release>>(result);

                    foreach (var release in releases)

                    {

                        var tag = release.TagName;

                        var assets = release.Assets;

                        foreach (var asset in assets)

                        {

                            if (asset.Name == "TownOfHost-Shell_Steam.dll" && Constants.GetPlatformType() == Platforms.StandaloneSteamPC)

                            {

                                release.DownloadUrl = asset.DownloadUrl;

                                break;

                            }

                            if (asset.Name == "TownOfHost-Shell_Epic.dll" && Constants.GetPlatformType() == Platforms.StandaloneEpicPC)

                            {

                                release.DownloadUrl = asset.DownloadUrl;

                                break;

                            }

                            if (asset.Name == "TownOfHost-Shell.dll")

                                release.DownloadUrl = asset.DownloadUrl;

                        }

                        release.OpenURL = $"https://github.com/sijimi2222/TownOfHost-Shell/releases/tag/{tag}";



                        if (tag == null) continue;



                        // Use the same Shell tag parser as latest-release checks (including v2.2.2).
                        if (TownOfHost.Modules.ShellReleaseMetadata.ParseVersion(tag) == null) continue;

                        snapshots.Add(release);

                    }

                }

                else

                {

                    string platform = Constants.GetPlatformType() == Platforms.StandaloneSteamPC ? "Steam"
                        : Constants.GetPlatformType() == Platforms.StandaloneEpicPC ? "Epic" : "";
                    if (!TownOfHost.Modules.ShellReleaseMetadata.TryRead(result, platform, out var latest))
                    {
                        Logger.Warn("Shell release metadata is invalid or has no matching Shell asset.", "CheckRelease");
                        return false;
                    }
                    latestVersion = latest.Version;
                    latestTitle = latest.Title;
                    downloadUrl = latest.DownloadUrl;
                    releaseBody = latest.Body;
                    bool forceUpdate = releaseBody.Contains("IsforceUpdate");
                    hasUpdate = latestVersion.CompareTo(Main.ShellVersion) > 0
                        || (forceUpdate && latestVersion.CompareTo(Main.ShellVersion) != 0);

                }

                if (all) return true;

                if (downloadUrl == null)

                {

                    Logger.Error("ダウンロードURLを取得できませんでした。", "CheckRelease");

                    return false;

                }

                isChecked = true;

                isBroken = false;

                ApplyReleaseBody(releaseBody);

            }

            catch (TaskCanceledException)
            {
                Logger.Warn("更新の確認が時間切れになりました", "CheckRelease");
                return false;
            }
            catch (Exception ex)

            {

                isBroken = true;

                Logger.Error($"リリースのチェックに失敗しました。\n{ex}", "CheckRelease", false);

                return false;

            }

            return true;

        }

        // 更新情報 (UpdateButton2) に出す本文を、リリースの説明から作る。Android 版の確認 (AndroidUpdateCheck) からも使う

        internal static void ApplyReleaseBody(string releaseBody)

        {

            {

                var ages = releaseBody.Split("## ");

                for (var i = 0; i < ages.Length - 1; i++)

                {

                    if (i == 0)

                    {

                        body = ages[0] + "<size=80%>";

                        continue;

                    }

                    if (i == 1) continue;

                    var ages2 = ages[i].Split("\n");

                    for (var i2 = 0; i2 < ages2.Length; i2++)

                    {

                        if (i2 == 0)

                        {

                            body += $"<b><size=120%>{ages2[i2]}";

                            body += "</b></size>\n";

                            continue;

                        }

                        body += ages2[i2] + "\n";

                    }

                }

            }


        }

        // Android 版は DLL だけを差し替えられないので、新しい版のランチャーの APK をブラウザでダウンロードしてもらう (2026-12-20)
        // 同じ署名鍵の APK なので上書きで入り、データは残る。インストールは Android の決まりで本人が操作する
        public static void OpenAndroidUpdate()
        {
            string url = downloadUrl ?? "https://github.com/sijimi2222/TownOfHost-Shell/releases/latest";
            Application.OpenURL(url);
            ShowPopup("ブラウザで新しい版の APK をダウンロードします。\nダウンロードが終わったら APK を開いて、上書きでインストールしてください。\n(今のデータはそのまま残ります)");
        }

        private static bool updating;

        public static void StartUpdate(string url, string openurl = "")
        {
            if (updating) return;
            updating = true;
            ShowPopup(GetString("updatePleaseWait"));
            AmongUsClient.Instance.StartCoroutine(CoUpdate(url, openurl).WrapToIl2Cpp());
        }

        // ダウンロードだけ別のスレッドで行い、画面に触るのはゲームのスレッドだけにする (別のスレッドから触るとゲームが落ちる)。
        // 元の DLL は、新しい物が全部届いてから入れ替える (2026-12-29)
        private static System.Collections.IEnumerator CoUpdate(string url, string openurl)
        {
            string dll = Assembly.GetExecutingAssembly().Location;
            var download = Task.Run(() => Download(url));
            while (!download.IsCompleted) yield return null;

            bool done = false;
            if (download.IsCompletedSuccessfully) done = TownOfHost.Modules.DllSwap.Replace(dll, download.Result);
            else Logger.Error($"ダウンロードに失敗しました。\n{download.Exception?.GetBaseException()}", "StartUpdate", false);

            Logger.Info($"更新 : {(done ? "入れ替えました" : "失敗。元の DLL のままです")}", "StartUpdate");
            updating = false;
            ShowPopup(GetString(done ? "updateRestart" : "updateManually"), true, openurl);
        }

        private static byte[] Download(string url)
        {
            using HttpClient client = new() { Timeout = TimeSpan.FromMinutes(10) };
            client.DefaultRequestHeaders.Add("User-Agent", "TownOfHost-Shell Updater");
            return client.GetByteArrayAsync(url).GetAwaiter().GetResult();
        }

        public static void DeleteOldDLL()

        {

            try

            {

                foreach (var path in Directory.EnumerateFiles(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location), "*.bak"))

                {

                    Logger.Info($"{Path.GetFileName(path)}を削除", "DeleteOldDLL");

                    File.Delete(path);

                }

            }

            catch

            {

                Logger.Error("削除に失敗しました", "DeleteOldDLL");

            }

            return;

        }

        private static void DownloadCallBack(object sender, DownloadProgressChangedEventArgs e)

        {

            ShowPopup($"{GetString("updateInProgress")}\n{e.BytesReceived}/{e.TotalBytesToReceive}({e.ProgressPercentage}%)");

        }

        private static void ShowPopup(string message, bool showButton = false, string OpenURL = "")

        {

            if (InfoPopup != null)

            {

                InfoPopup.Show(message);

                var button = InfoPopup.transform.FindChild("ExitGame");

                if (button != null)

                {

                    button.gameObject.SetActive(showButton);

                    button.GetComponentInChildren<TextTranslatorTMP>().TargetText = StringNames.QuitLabel;

                    button.GetComponent<PassiveButton>().OnClick = new();

                    button.GetComponent<PassiveButton>().OnClick.AddListener((Action)(() =>

                    {

                        Application.OpenURL(OpenURL == "" ? "https://github.com/sijimi2222/TownOfHost-Shell/releases/latest" : OpenURL);

                        Application.Quit();

                    }));

                }

            }

        }

        public class Release

        {

            [JsonPropertyName("tag_name")]

            public string TagName { get; set; }

            [JsonPropertyName("assets")]

            public List<Asset> Assets { get; set; }

            [JsonPropertyName("body")]

            public string body { get; set; }



            public string DownloadUrl { get; set; }

            public string OpenURL { get; set; }

            public string Info { get; set; }



            public class Asset

            {

                [JsonPropertyName("name")]

                public string Name { get; set; }

                [JsonPropertyName("browser_download_url")]

                public string DownloadUrl { get; set; }

            }

        }

    }

}