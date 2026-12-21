using AmongUs.Data;
using HarmonyLib;
using TownOfHost.Modules.ChatManager;
using UnityEngine;

namespace TownOfHost
{
    [HarmonyPatch(typeof(ChatController), nameof(ChatController.Update))]
    class ChatControllerUpdatePatch
    {
        public static int CurrentHistorySelection = -1;
        public static bool IsQuickChatOnly;
        public static void Prefix()
        {
            if (AmongUsClient.Instance.AmHost && DataManager.Settings.Multiplayer.ChatMode == InnerNet.QuickChatModes.QuickChatOnly)
            {
                IsQuickChatOnly = true;
                DataManager.Settings.Multiplayer.ChatMode = InnerNet.QuickChatModes.FreeChatOrQuickChat; //コマンドを打つためにホストのみ常時フリーチャット開放
            }
        }
        public static void Postfix(ChatController __instance)
        {
            AllowAllChatCharacters(__instance);
            Modules.MatchmakingWordManager.TickChatUiRefresh();
            if (Modules.MatchmakingWordManager.TryHandleEditorHotkeys()) return;
            if ((Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl)) && Input.GetKeyDown(KeyCode.C))
                ClipboardHelper.PutClipboardString(__instance.freeChatField.textArea.text);
            if ((Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl)) && Input.GetKeyDown(KeyCode.V))
                __instance.freeChatField.textArea.SetText(__instance.freeChatField.textArea.text + GUIUtility.systemCopyBuffer);
            if ((Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl)) && Input.GetKeyDown(KeyCode.X))
            {
                ClipboardHelper.PutClipboardString(__instance.freeChatField.textArea.text);
                __instance.freeChatField.textArea.SetText("");
            }
            if (Input.GetKeyDown(KeyCode.UpArrow) && ChatCommands.ChatHistory.Count > 0)
            {
                CurrentHistorySelection = Mathf.Clamp(--CurrentHistorySelection, 0, ChatCommands.ChatHistory.Count - 1);
                __instance.freeChatField.textArea.SetText(ChatCommands.ChatHistory[CurrentHistorySelection]);
            }
            if (Input.GetKeyDown(KeyCode.DownArrow) && ChatCommands.ChatHistory.Count > 0)
            {
                CurrentHistorySelection++;
                if (CurrentHistorySelection < ChatCommands.ChatHistory.Count)
                    __instance.freeChatField.textArea.SetText(ChatCommands.ChatHistory[CurrentHistorySelection]);
                else __instance.freeChatField.textArea.SetText("");
            }
        }

        // チャット欄で < や @ などの記号も打てるようにする (MOD を入れた人の手元だけ)。
        // PC は ShellTextBoxPatch (IsCharAllowed の差し替え) で通るが、スマホではその差し替えが効かず、打った記号が次の文字で消えていた (2026-12-22 報告・画面で確認)。
        // 入力欄の「記号を許す」(AllowSymbols) を ON にし、本体が見る記号の一覧 (TextBoxTMP.SymbolChars、全部の入力欄で共有) に、
        // チャット欄を使っている間だけ記号を足す (名前の欄などには足さないよう、チャット欄を離れたら外す)。
        // 足した文字は本体の判定がそのまま通すので、判定の差し替えが効かない環境でも効くはず
        static readonly System.Collections.Generic.List<char> addedChatChars = new();
        static bool chatCharsAdded;
        static bool chatCharsLogged;

        static System.Collections.Generic.IEnumerable<char> ExtraChatChars()
        {
            for (char c = '!'; c <= '~'; c++) if (c != '[') yield return c; // ASCII の記号 ([ は PC と同じく通さない)
            for (char c = '‐'; c <= '➿'; c++) yield return c;     // 句読点・矢印・記号・♪★など
            for (char c = '　'; c <= '〿'; c++) yield return c;     // 「」『』【】、。〜 など
            for (char c = '！'; c <= '｠'; c++) yield return c;     // 全角の記号・英数字
        }

        static void AllowAllChatCharacters(ChatController chat)
        {
            try
            {
                var area = chat?.freeChatField?.textArea;
                bool want = area != null && (area.hasFocus || (area.keyboard != null && area.keyboard.active));
                if (area != null && !(area.AllowSymbols && area.AllowEmail))
                {
                    area.AllowSymbols = true;
                    area.AllowEmail = true;
                }
                if (want == chatCharsAdded) return;
                var set = TextBoxTMP.SymbolChars;
                if (set == null) return;
                if (want)
                {
                    foreach (var c in ExtraChatChars())
                    {
                        if (set.Contains(c)) continue;
                        set.Add(c);
                        addedChatChars.Add(c);
                    }
                    if (!chatCharsLogged)
                    {
                        chatCharsLogged = true;
                        // スマホでは BepInEx のログが外から読めないので、Unity のログ (adb logcat) にも1回だけ出す
                        Debug.Log($"[ShellChatChars] added={addedChatChars.Count} allow<={area.IsCharAllowed('<')} allow@={area.IsCharAllowed('@')}");
                    }
                }
                else
                {
                    foreach (var c in addedChatChars) set.Remove(c);
                    addedChatChars.Clear();
                }
                chatCharsAdded = want;
            }
            catch (System.Exception e) { Logger.Warn($"チャット欄の文字の設定に失敗: {e.Message}", "ChatChars"); }
        }
    }

    [HarmonyPatch(typeof(ChatController), nameof(ChatController.ForceClosed))]
    class ChatControllerForceClosedPatch
    {
        public static bool Prefix()
        {
            return !ChatManager.IsForceSend;
        }
    }
}