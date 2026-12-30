using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using TownOfHost.Roles.Core;
using Object = UnityEngine.Object;

namespace TownOfHost.Modules;

// 「スマホ」の画面。会議中、チャットボタンの下のスマホを押すと右側に開く (左の投票の札は、開いたまま押せる)。
// 場所と大きさは完成図の点 (横 480 × 縦 868) で書き、At で画面の場所に直す
internal static class PhoneChatView
{
    private const string ImagePath = "TownOfHost.Resources.PhoneChat.";
    private const float Density = 868f / 5.72f, ToastSeconds = 4f;
    private const float ListTop = 122f, ListBottom = 816f, TalkTop = 142f, TalkBottom = 748f, RowHeight = 92f, HeadingHeight = 34f;
    private static readonly Color Green = new(0.133f, 0.71f, 0.45f), Ink = new(0.07f, 0.07f, 0.07f), Gray = new(0.47f, 0.51f, 0.55f);

    private static GameObject button, badge, phone, content, toast;
    private static SpriteRenderer buttonImage;
    private static TextMeshPro badgeText, inputText;
    private static FreeChatInputField field;
    private static Renderer[] fieldArt = Array.Empty<Renderer>();
    private static PhoneThread? open;
    private static PhoneThread toastThread;
    private static int skip, drawn, lastSkip;
    private static bool failed, dragged, held;
    private static float dragY, toastUntil, sendAt;
    // 人の絵は作るのが重いので、使い回す
    private static readonly Dictionary<byte, List<GameObject>> portraits = new();
    private static readonly Dictionary<byte, int> usedPortraits = new();

    internal static bool IsReading(PhoneThread thread) => phone != null && open == thread && skip == 0;

    /// <summary>スマホの入力欄か (使える文字を、いつものチャットと同じにするため)</summary>
    internal static bool IsField(TextBoxTMP box) => field != null && field.textArea == box;

    // ---- 毎フレーム ----

    internal static void Tick(MeetingHud meeting)
    {
        if (failed) return;
        try
        {
            var hud = HudManager.Instance;
            var chat = hud?.Chat;
            bool usable = PhoneChat.Shown && PhoneChat.CanTalk(meeting) && chat != null && !chat.IsOpenOrOpening;
            if (!usable) { ClosePhone(); CloseToast(); if (button != null && button.activeSelf) button.SetActive(false); return; }
            if (button == null) BuildButton(hud);
            if (!button.activeSelf) button.SetActive(true);
            PlaceButton(hud);
            if (toast != null && Time.time > toastUntil) CloseToast();
            if (phone == null) return;
            if (open is { } thread && !Visible(thread)) Open(null); // グループから外れた時
            Scroll();
            if (drawn != PhoneChat.Revision) Draw();
            ShowInput();
        }
        catch (Exception e)
        {
            // 会議は止めない
            failed = true;
            Close();
            Logger.Exception(e, "PhoneChat");
        }
    }

    /// <summary>会議が終わった時。次の会議でまた作り直す</summary>
    internal static void Close()
    {
        ClosePhone();
        CloseToast();
        if (button != null) Object.Destroy(button);
        button = badge = null;
        open = null;
    }

    internal static void Recover() => failed = false;

    private static void ClosePhone()
    {
        if (phone == null) return;
        if (field != null && field.textArea != null && field.textArea.hasFocus) field.textArea.LoseFocus();
        Object.Destroy(phone);
        phone = content = null;
        field = null;
        inputText = null;
        portraits.Clear();
        usedPortraits.Clear();
    }

    private static void CloseToast()
    {
        if (toast != null) Object.Destroy(toast);
        toast = null;
    }

    // ---- ボタンと、届いた知らせ ----

    private static void BuildButton(HudManager hud)
    {
        button = new GameObject("TOH-Shell Phone Button") { layer = LayerMask.NameToLayer("UI") };
        button.transform.SetParent(hud.transform, false);
        buttonImage = button.AddComponent<SpriteRenderer>();
        buttonImage.sprite = Image("Button");
        Order(buttonImage, 60);
        SecretChat.Click(button, buttonImage.sprite.bounds.size, () => { if (phone != null) ClosePhone(); else Show(open is { } thread && Visible(thread) ? open : null); });
        badge = Sprite(button.transform, "Badge", 0f, 0f, 61).gameObject;
        badge.transform.localPosition = new Vector3(0.3f, 0.3f, -0.1f);
        badgeText = Text(badge.transform, 0f, 0f, 36f, 21f, "", Color.white, TextAlignmentOptions.Center, 62, true);
    }

    // チャットボタンの1つ下。間隔は、右上に並んでいるボタンに合わせる
    private static void PlaceButton(HudManager hud)
    {
        var at = hud.transform.InverseTransformPoint(hud.Chat.chatButton.transform.position);
        float gap = hud.SettingsButton != null ? Mathf.Abs(hud.transform.InverseTransformPoint(hud.SettingsButton.transform.position).x - at.x) : 0f;
        if (gap is < 0.45f or > 1.5f) gap = 0.78f;
        button.transform.localPosition = new Vector3(at.x, at.y - gap, at.z - 5f);
        button.transform.localScale = Vector3.one * (gap * 0.92f / buttonImage.sprite.bounds.size.x);

        var sprite = Image(phone != null ? "ButtonOn" : "Button");
        if (buttonImage.sprite != sprite) buttonImage.sprite = sprite;
        int unread = PhoneChat.Log.UnreadIn(Threads());
        if (badge.activeSelf != unread > 0) badge.SetActive(unread > 0);
        Set(badgeText, unread > 99 ? "99" : unread.ToString());
    }

    internal static void Arrive(PhoneThread thread, byte sender, string text, bool seen)
    {
        if (seen || failed || !PhoneChat.Shown || !Visible(thread)) return;
        try
        {
            var hud = HudManager.Instance;
            if (hud.Chat.messageSound != null) SoundManager.Instance.PlaySound(hud.Chat.messageSound, false, 1f);
            if (phone != null || button == null || !button.activeSelf) return;
            CloseToast();
            toast = new GameObject("TOH-Shell Phone Toast") { layer = button.layer };
            toast.transform.SetParent(hud.transform, false);
            const float width = 560f, height = 96f;
            var card = Sprite(toast.transform, "Card", 0f, 0f, 70, width, height);
            SecretChat.Click(card.gameObject, new Vector2(width, height) / Density, () => { CloseToast(); Show(toastThread); });
            Icon(toast.transform, thread, sender, -width / 2f + 50f, 0f, 30f, 71);
            Text(toast.transform, 40f, -20f, width - 120f, 24f, TitleOf(thread), Ink, TextAlignmentOptions.Left, 73, true);
            Text(toast.transform, 40f, 18f, width - 120f, 21f, thread.IsPrivate ? text : $"{NameOf(sender)}：{text}", Ink, TextAlignmentOptions.Left, 73);
            var at = button.transform.localPosition;
            float right = hud.UICamera.orthographicSize * hud.UICamera.aspect - 0.1f;
            toast.transform.localPosition = new Vector3(right - width / Density / 2f, at.y - 0.78f, at.z - 3f);
            toastThread = thread;
            toastUntil = Time.time + ToastSeconds;
        }
        catch (Exception e) { CloseToast(); Logger.Warn($"スマホの知らせを出せませんでした: {e.Message}", "PhoneChat"); }
    }

    // ---- 開く ----

    private static void Show(PhoneThread? thread)
    {
        CloseToast();
        var hud = HudManager.Instance;
        phone = new GameObject("TOH-Shell Phone") { layer = LayerMask.NameToLayer("UI") };
        phone.transform.SetParent(hud.transform, false);
        float half = hud.UICamera.orthographicSize * hud.UICamera.aspect;
        phone.transform.localPosition = new Vector3(Mathf.Max(0f, half - 0.35f - 240f / Density), 0f, button.transform.localPosition.z - 10f);
        Sprite(phone.transform, "Body", 240f, 434f, 80, local: false);
        // 後ろの投票の札が押されないようにする
        SecretChat.Click(phone, new Vector2(480f, 868f) / Density, null);
        BuildField(hud.Chat);
        held = true; // 開いた時の指では送らない
        Open(thread);
    }

    private static void Open(PhoneThread? thread)
    {
        open = thread;
        skip = 0;
        if (field != null)
        {
            field.textArea.Clear();
            if (field.textArea.hasFocus) field.textArea.LoseFocus();
        }
        Draw();
    }

    // 文字を打つ所は、いつもの入力欄を見えない形で借りる (日本語の変換とスマホのキーボードがそのまま使える)
    private static void BuildField(ChatController chat)
    {
        field = Object.Instantiate(chat.freeChatField, phone.transform);
        field.name = "TOH-Shell Phone Field";
        foreach (var aspect in field.GetComponentsInChildren<AspectPosition>(true)) Object.DestroyImmediate(aspect);
        field.gameObject.SetActive(true);
        if (field.submitButton != null) field.submitButton.gameObject.SetActive(false);
        if (field.charCountText != null) field.charCountText.gameObject.SetActive(false);
        fieldArt = field.GetComponentsInChildren<Renderer>(true);
        HideFieldArt();
        var box = field.textArea;
        if (box.Pipe != null) box.Pipe.transform.localScale = Vector3.zero;
        foreach (var old in field.GetComponentsInChildren<Collider2D>(true)) Object.DestroyImmediate(old);
        box.transform.position = phone.transform.TransformPoint(At(194f, 805f, -0.5f));
        var scale = box.transform.lossyScale;
        var area = box.gameObject.AddComponent<BoxCollider2D>(); // 押すと打てる広さ。ゲームが次のフレームで登録する
        area.size = new Vector2(316f / Density / Mathf.Max(0.01f, Mathf.Abs(scale.x)), 70f / Density / Mathf.Max(0.01f, Mathf.Abs(scale.y)));
        if (field.fieldButton != null) field.fieldButton.Colliders = new Collider2D[] { area };
        box.characterLimit = PhoneChatRules.MaxLength;
        box.ClearOnFocus = false;
        box.OnEnter = new();
        box.OnEnter.AddListener((UnityAction)Submit);
        box.Clear();
    }

    // 選んだ時・離れた時に、ゲームが絵を出し直すことがある
    private static void HideFieldArt() { foreach (var art in fieldArt) if (art != null && art.enabled) art.enabled = false; }

    // ---- 打つ ----

    private static bool CanWrite => open is { } thread && PlayerControl.LocalPlayer.IsAlive()
        && (thread.IsPrivate ? PhoneChat.State.CanPrivate && PlayerCatch.GetPlayerById(thread.Key) is { } to && Present(to) && to.IsAlive()
            : PhoneChat.State.Groups.Any(group => group.Thread == thread && group.CanWrite));

    private static void Submit()
    {
        if (field == null || open is not { } thread || !CanWrite || Time.time < sendAt) return;
        var text = PhoneChatRules.Clean(field.textArea.text);
        if (text == "") return;
        sendAt = Time.time + PhoneChatRules.SendInterval;
        field.textArea.Clear();
        skip = 0;
        PhoneChat.Say(thread, text);
        if (!field.textArea.hasFocus && !TouchScreenKeyboard.isSupported) field.textArea.GiveFocus(); // PCは続けて打てるように
    }

    private static void ShowInput()
    {
        if (field == null) return;
        HideFieldArt();
        var box = field.textArea;
        bool writes = CanWrite;
        if (box.enabled != writes) box.enabled = writes;
        if (!writes && box.hasFocus) box.LoseFocus();
        if (inputText == null) return;
#if SHELL_ANDROID
        int at = box.text.Length; // スマホ版のゲームには、文の途中のカーソルが無い
#else
        int at = Math.Clamp(box.caretPos, 0, box.text.Length);
#endif
        var converting = box.hasFocus ? Input.compositionString ?? "" : ""; // 日本語の変換の途中
        var typing = box.text.Insert(at, converting);
        if (typing.Length == 0 && !box.hasFocus)
        {
            Set(inputText, Translator.GetString(writes ? "PhoneChatHint" : "PhoneChatReadOnly"));
            inputText.color = Gray;
            return;
        }
        var (shown, caret) = PhoneChatRules.Window(typing, at + converting.Length, 11f);
        Set(inputText, box.hasFocus && Time.time % 1f < 0.6f ? shown.Insert(caret, "|") : shown);
        inputText.color = Ink;
    }

    // ---- 送る (上下) ----

    private static void Scroll()
    {
        Vector2 pointer = phone.transform.InverseTransformPoint(HudManager.Instance.UICamera.ScreenToWorldPoint(Input.mousePosition));
        bool inside = Mathf.Abs(pointer.x) < 240f / Density && Mathf.Abs(pointer.y) < 434f / Density;
        int step = 0;
        if (Input.GetMouseButton(0))
        {
            if (!held) { held = true; dragged = false; dragY = pointer.y; }
            float moved = (pointer.y - dragY) * Density;
            if (inside && Mathf.Abs(moved) > 46f) { step = moved > 0f ? 1 : -1; dragY = pointer.y; dragged = true; }
        }
        else held = false;
        if (inside && Input.mouseScrollDelta.y != 0f) step = Input.mouseScrollDelta.y > 0f ? -1 : 1;
        // 会話は下から数えるので、向きが逆になる
        if (step != 0) Move(open == null ? step : -step);
    }

    private static void Move(int step)
    {
        int to = Math.Clamp(skip + step, 0, lastSkip);
        if (to == skip) return;
        skip = to;
        Draw();
    }

    private static Action Tap(Action action) => () => { if (!dragged) action(); };

    // ---- 描く ----

    private static void Draw()
    {
        drawn = PhoneChat.Revision;
        if (content != null) Object.Destroy(content);
        content = new GameObject("Content") { layer = phone.layer };
        content.transform.SetParent(phone.transform, false);
        inputText = null;
        usedPortraits.Clear();
        foreach (var list in portraits.Values) foreach (var portrait in list) if (portrait != null) portrait.SetActive(false);
        if (open is { } thread) DrawTalk(thread); else DrawList();
    }

    private static void Head(string title, string note, Color color, bool back)
    {
        var root = content.transform;
        Sprite(root, "Head", 240f, 64f, 82, local: false).color = color;
        float left = back ? 82f : 44f;
        PhoneText(left, note == "" ? 66f : 52f, 390f - left, 30f, title, Color.white, TextAlignmentOptions.Left, 84, true);
        if (note != "") PhoneText(left, 88f, 390f - left, 18f, note, new Color(1f, 1f, 1f, 0.9f), TextAlignmentOptions.Left, 84);
        var cross = Sprite(root, "Cross", 424f, 66f, 84, local: false).gameObject;
        SecretChat.Click(cross, new Vector2(70f, 70f) / Density, ClosePhone);
        if (!back) return;
        var arrow = Sprite(root, "Back", 50f, 66f, 84, local: false).gameObject;
        SecretChat.Click(arrow, new Vector2(64f, 80f) / Density, () => Open(null));
    }

    private static void DrawList()
    {
        Head(Translator.GetString("PhoneChatTitle"), "", Green, false);
        var rows = new List<(PhoneThread? Thread, string Heading)>();
        var threads = Threads();
        if (threads.Any(thread => !thread.IsPrivate)) rows.Add((null, "PhoneChatGroups"));
        rows.AddRange(threads.Where(thread => !thread.IsPrivate).Select(thread => ((PhoneThread?)thread, "")));
        if (threads.Any(thread => thread.IsPrivate)) rows.Add((null, "PhoneChatPeople"));
        rows.AddRange(threads.Where(thread => thread.IsPrivate).Select(thread => ((PhoneThread?)thread, "")));
        var heights = rows.Select(row => row.Thread == null ? HeadingHeight : RowHeight).ToList();
        lastSkip = PhoneChatRules.LastSkip(heights, ListBottom - ListTop);
        skip = Math.Min(skip, lastSkip);
        int count = PhoneChatRules.Fit(heights, skip, ListBottom - ListTop);
        float y = ListTop;
        for (int i = skip; i < skip + count; i++)
        {
            if (rows[i].Thread is { } thread) Row(thread, y);
            else PhoneText(36f, y + HeadingHeight / 2f, 300f, 19f, Translator.GetString(rows[i].Heading), Gray, TextAlignmentOptions.Left, 84, true);
            y += heights[i];
        }
        if (rows.Count == 0) PhoneText(40f, 430f, 400f, 24f, Translator.GetString("PhoneChatEmpty"), Gray, TextAlignmentOptions.Center, 84);
        More(skip > 0, skip < lastSkip, 1);
    }

    private static void Row(PhoneThread thread, float top)
    {
        var root = content.transform;
        float middle = top + RowHeight / 2f;
        int unread = PhoneChat.Log.Unread(thread);
        var plate = Sprite(root, "Pixel", 240f, middle, 81, 448f, RowHeight - 2f, false);
        if (unread > 0) plate.color = new Color(0.85f, 0.953f, 0.9f);
        SecretChat.Click(plate.gameObject, new Vector2(8f, 8f) / Density, Tap(() => Open(thread)));
        Icon(root, thread, thread.Key, 64f, middle, 30f, 83, false);
        PhoneText(112f, top + 31f, 250f, 25f, TitleOf(thread), Ink, TextAlignmentOptions.Left, 84, true);
        var messages = PhoneChat.Log.Read(thread);
        string last = Translator.GetString("PhoneChatStart"), day = "";
        if (messages.Count > 0)
        {
            var message = messages[^1];
            last = message.Sender == PlayerControl.LocalPlayer.PlayerId ? $"{Translator.GetString("PhoneChatYou")}：{message.Text}"
                : thread.IsPrivate ? message.Text : $"{NameOf(message.Sender)}：{message.Text}";
            day = message.Day == PhoneChat.State.Day ? Translator.GetString("PhoneChatNow") : string.Format(Translator.GetString("PhoneChatDay"), message.Day);
        }
        PhoneText(112f, top + 65f, 290f, 19f, last, Gray, TextAlignmentOptions.Left, 84);
        PhoneText(368f, top + 28f, 80f, 16f, day, Gray, TextAlignmentOptions.Right, 84);
        if (unread == 0) return;
        Sprite(root, "Badge", 430f, top + 62f, 84, local: false);
        PhoneText(412f, top + 62f, 36f, 21f, unread > 99 ? "99" : unread.ToString(), Color.white, TextAlignmentOptions.Center, 85, true);
    }

    private static void DrawTalk(PhoneThread thread)
    {
        var root = content.transform;
        var color = ColorOf(thread);
        Head(TitleOf(thread), NoteOf(thread), color, true);
        var messages = PhoneChat.Log.Read(thread);
        byte me = PlayerControl.LocalPlayer.PlayerId;
        skip = Math.Min(skip, Math.Max(0, messages.Count - 1));
        var bubbles = PhoneChatRules.Talk(messages, me, skip, TalkBottom - TalkTop);
        bool older = bubbles.Count > 0 && bubbles[0].Index > 0;
        lastSkip = older ? messages.Count - 1 : skip;
        if (skip == 0) PhoneChat.Log.See(thread);
        foreach (var bubble in bubbles) Speak(bubble, messages[bubble.Index], me, color);
        if (messages.Count == 0) PhoneText(40f, 430f, 400f, 22f, Translator.GetString("PhoneChatFirst"), Gray, TextAlignmentOptions.Center, 84);

        Sprite(root, "Foot", 240f, 806f, 82, local: false);
        var input = Sprite(root, "Pill", 194f, 805f, 83, 316f, 54f, false);
        input.color = new Color(0.9f, 0.925f, 0.945f);
        inputText = PhoneText(58f, 805f, 272f, 22f, "", Ink, TextAlignmentOptions.Left, 84);
        var send = Sprite(root, "Pill", 406f, 805f, 83, 80f, 54f, false);
        send.color = CanWrite ? color : new Color(0.7f, 0.74f, 0.78f);
        SecretChat.Click(send.gameObject, new Vector2(84f, 70f) / Density, Submit);
        Sprite(root, "Send", 408f, 805f, 84, local: false);
        More(older, skip > 0, -1);
    }

    private static void Speak(PhoneChatRules.Bubble bubble, PhoneMessage message, byte me, Color color)
    {
        var root = content.transform;
        bool mine = message.Sender == me;
        float top = TalkTop + bubble.Top;
        if (bubble.ShowDay) PhoneText(40f, top + 20f, 400f, 17f, $"― {string.Format(Translator.GetString("PhoneChatDay"), message.Day)} ―", Gray, TextAlignmentOptions.Center, 84);
        float y = TalkTop + bubble.BodyTop, height = bubble.BodyHeight;
        float width = Math.Max(50f, bubble.Lines.Max(PhoneChatRules.Width) * 25f + 38f);
        float left = mine ? 446f - width : 90f;
        var paint = mine ? Color.Lerp(color, Color.white, 0.62f) : Color.white;
        var body = Sprite(root, "Round", left + width / 2f, y + height / 2f, 82, width, height, false);
        body.color = paint;
        var tail = Sprite(root, "Tail", mine ? left + width + 5f : left - 5f, y + 20f, 82, local: false);
        tail.color = paint;
        tail.flipX = mine;
        if (!mine)
        {
            Icon(root, PhoneThread.With(message.Sender), message.Sender, 50f, y + 10f, 25f, 83, false);
            PhoneText(88f, y - 13f, 330f, 18f, NameOf(message.Sender), Gray, TextAlignmentOptions.Left, 84, true);
        }
        for (int i = 0; i < bubble.Lines.Count; i++)
            PhoneText(left + 18f, y + PhoneChatRules.Pad / 2f + PhoneChatRules.LineHeight * (i + 0.5f), width - 30f, 24f, bubble.Lines[i], Ink, TextAlignmentOptions.Left, 84);
    }

    // まだ上や下がある時の印。押しても送れる
    private static void More(bool up, bool down, int direction)
    {
        float bottom = open == null ? ListBottom + 20f : TalkBottom - 8f;
        if (up) Arrow(open == null ? ListTop + 4f : TalkTop - 15f, 90f, () => Move(-3 * direction));
        if (down) Arrow(bottom, -90f, () => Move(3 * direction));

        void Arrow(float y, float angle, Action action)
        {
            var pill = Sprite(content.transform, "Pill", 240f, y, 86, 92f, 54f, false);
            pill.transform.localScale = Vector3.one * 0.62f;
            pill.color = new Color(0.25f, 0.29f, 0.33f, 0.88f);
            SecretChat.Click(pill.gameObject, new Vector2(150f, 70f) / Density, action);
            var arrow = Sprite(content.transform, "Back", 240f, y, 87, local: false);
            arrow.transform.localScale = Vector3.one * 0.42f;
            arrow.transform.localEulerAngles = new Vector3(0f, 0f, -angle);
        }
    }

    // ---- だれ・どのグループ ----

    private static bool Present(PlayerControl pc) => pc != null && pc.Data != null && !pc.Data.Disconnected;

    private static string NameOf(byte id) => PlayerCatch.GetPlayerById(id) is { } pc && pc.Data != null ? SecretChat.NameOf(pc) : "???";

    private static bool Visible(PhoneThread thread) => Threads().Contains(thread);

    /// <summary>一覧に出す順。グループが先、そのあとに個人 (新しい会話が上)</summary>
    private static List<PhoneThread> Threads()
    {
        var state = PhoneChat.State;
        if (state == null || PlayerControl.LocalPlayer == null) return new();
        var threads = state.Groups.Select(group => group.Thread).ToList();
        if (!state.CanPrivate) return threads;
        bool alive = PlayerControl.LocalPlayer.IsAlive();
        threads.AddRange(PlayerCatch.AllPlayerControls
            .Where(pc => Present(pc) && pc != PlayerControl.LocalPlayer)
            .Where(pc => alive && pc.IsAlive() || PhoneChat.Log.Read(PhoneThread.With(pc.PlayerId)).Count > 0)
            .Select(pc => PhoneThread.With(pc.PlayerId))
            .OrderByDescending(PhoneChat.Log.Latest).ThenBy(thread => thread.Key));
        return threads;
    }

    private static PhoneGroup GroupOf(PhoneThread thread) => PhoneChat.State?.Groups.FirstOrDefault(group => group.Thread == thread);

    private static string TitleOf(PhoneThread thread)
    {
        if (thread.IsPrivate) return NameOf(thread.Key);
        var name = UtilsRoleText.GetRoleName((CustomRoles)thread.Role).RemoveHtmlTags();
        return GroupOf(thread) is { Members.Length: > 1 } group ? $"{name}（{group.Members.Length}）" : name;
    }

    private static string NoteOf(PhoneThread thread)
        => thread.IsPrivate ? Translator.GetString("PhoneChatTwo") : string.Join("・", (GroupOf(thread)?.Members ?? Array.Empty<byte>()).Select(NameOf));

    // 白い字が読めるように、明るい色は少し暗くする
    private static Color ColorOf(PhoneThread thread)
    {
        if (thread.IsPrivate) return Green;
        var color = UtilsRoleText.GetRoleColor((CustomRoles)thread.Role);
        float light = color.r * 0.3f + color.g * 0.59f + color.b * 0.11f;
        return light > 0.55f ? Color.Lerp(Color.black, color, 0.55f / light) : color;
    }

    private static void Icon(Transform root, PhoneThread thread, byte who, float x, float y, float radius, int order, bool local = true)
    {
        var circle = Sprite(root, "Circle", x, y, order, local: local);
        circle.transform.localScale = Vector3.one * (radius / 32f);
        if (thread.IsPrivate)
        {
            circle.color = new Color(0.81f, 0.85f, 0.89f);
            Portrait(root, who, circle.transform.localPosition + new Vector3(0f, -radius * 0.25f / Density, -0.05f), radius * 2.4f / Density, order + 1);
            return;
        }
        circle.color = ColorOf(thread);
        var role = (CustomRoles)thread.Role;
        var name = UtilsRoleText.GetRoleName(role).RemoveHtmlTags();
        var label = Text(root, x, y, radius * 1.6f, radius, role.IsLovers() ? "♥" : name.Length > 0 ? name[..1] : "", Color.white, TextAlignmentOptions.Center, order + 1, true);
        if (!local) label.transform.localPosition = At(x, y, -0.3f);
    }

    private static void Portrait(Transform root, byte id, Vector3 position, float height, int order)
    {
        if (PlayerCatch.GetPlayerById(id) is not { } person || person.Data == null) return;
        if (phone == null) { SecretChat.Portrait(HudManager.Instance.Chat, root, person, position, height, order); return; } // 届いた知らせの絵
        if (!portraits.TryGetValue(id, out var list)) portraits[id] = list = new();
        usedPortraits.TryGetValue(id, out int used);
        if (used >= list.Count) list.Add(SecretChat.Portrait(HudManager.Instance.Chat, phone.transform, person, position, height, order));
        usedPortraits[id] = used + 1;
        var icon = list[used];
        if (icon == null) return;
        icon.SetActive(true);
        icon.transform.localPosition = position;
        icon.transform.localScale = Vector3.one * (height * 0.5f);
    }

    // ---- 部品 ----

    private static Vector3 At(float x, float y, float z) => new((x - 240f) / Density, (434f - y) / Density, z);

    private static Sprite Image(string name) => UtilsSprite.LoadSprite($"{ImagePath}{name}.png", Density * 1.5f, name switch
    {
        "Round" => new Vector4(32, 32, 32, 32),
        "Pill" => new Vector4(39, 39, 39, 39),
        "Card" => new Vector4(40, 40, 40, 40),
        _ => default
    });

    private static void Order(Renderer renderer, int above) => SecretChat.Order(renderer, HudManager.Instance.Chat, above);

    /// <summary>local なら親の中心から (右と下が正)、そうでなければスマホの左上からの場所</summary>
    private static SpriteRenderer Sprite(Transform parent, string image, float x, float y, int order, float width = 0f, float height = 0f, bool local = true)
    {
        var obj = new GameObject(image) { layer = parent.gameObject.layer };
        obj.transform.SetParent(parent, false);
        float z = -(order - 60) * 0.02f;
        obj.transform.localPosition = local ? new Vector3(x / Density, -y / Density, z) : At(x, y, z);
        var renderer = obj.AddComponent<SpriteRenderer>();
        renderer.sprite = Image(image);
        if (width > 0f)
        {
            if (image == "Pixel") obj.transform.localScale = new Vector3(width / 8f, height / 8f, 1f);
            else { renderer.drawMode = SpriteDrawMode.Sliced; renderer.size = new Vector2(width, height) / Density; }
        }
        Order(renderer, order);
        return renderer;
    }

    private static TextMeshPro Text(Transform parent, float x, float y, float width, float size, string text, Color color, TextAlignmentOptions align, int order, bool bold = false)
    {
        var label = SecretChat.Label(HudManager.Instance.Chat, parent, text, size / Density * 10f, order, align);
        label.fontStyle = bold ? FontStyles.Bold : FontStyles.Normal;
        label.color = color;
        label.rectTransform.sizeDelta = new Vector2(width, size * 1.7f) / Density;
        label.transform.localPosition = new Vector3(x / Density, -y / Density, -(order - 60) * 0.02f);
        return label;
    }

    /// <summary>スマホの左上からの場所に、左端をそろえて書く</summary>
    private static TextMeshPro PhoneText(float left, float y, float width, float size, string text, Color color, TextAlignmentOptions align, int order, bool bold = false)
    {
        var label = Text(content.transform, 0f, 0f, width, size, text, color, align, order, bold);
        label.transform.localPosition = At(left + width / 2f, y, -(order - 60) * 0.02f);
        return label;
    }

    private static void Set(TextMeshPro label, string value) { if (label != null && label.text != value) label.text = value; }
}

[HarmonyPatch(typeof(MeetingHud), nameof(MeetingHud.Update))]
static class PhoneChatMeetingPatch
{
    static void Postfix(MeetingHud __instance)
    {
        PhoneChat.HostTick();
        PhoneChat.SideTick();
        PhoneChatView.Tick(__instance);
    }
}

[HarmonyPatch(typeof(MeetingHud), nameof(MeetingHud.OnDestroy))]
static class PhoneChatMeetingEndPatch
{
    static void Postfix()
    {
        PhoneChat.EndMeeting();
        PhoneChatView.Recover();
    }
}
