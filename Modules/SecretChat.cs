using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using Object = UnityEngine.Object;

namespace TownOfHost.Modules;

// 個人秘匿モード (2026-12-28 ユーザー指示)。チャット画面の通報マークの上のボタンから相手を選ぶと、
// そのあと打った文は全部その人だけに届く。届け方は前からある /cmd pm と同じ (ホストの設定「個人メッセージを有効にする」がONの時だけ)。
// ホストモードの会議では、自分が入っているグループ (インポスターなど) も選べる。文は前からある /sc などで届く (2026-12-29 ユーザー指示)。
// ボタンが出るのは MOD を入れた人だけ。クライアントモードでは全員が MOD 入りなので、全員に出る。
public static class SecretChat
{
    private const string ImagePath = "TownOfHost.Resources.SecretChat.";
    private static readonly Color Purple = new(0.545f, 0.247f, 0.839f), Lavender = new(0.925f, 0.863f, 1f);

    private static byte target = byte.MaxValue;
    private static PhoneThread? circle; // グループに送る時
    private static bool wasMeeting;
    // 会議の外で一覧を出す時、まだ知られていない死亡を見せないため、最後の会議で死んでいた人だけを外す
    private static readonly HashSet<byte> knownDead = new();

    private static ChatController owner;
    private static GameObject button, picker, band;
    private static SpriteRenderer buttonImage;
    private static TextMeshPro bandText;
    private static bool failed, tinted;
    private static readonly List<(SpriteRenderer Renderer, Color Color)> originals = new();

    public static bool Active => target != byte.MaxValue || circle != null;

    private static bool CanPrivate => Options.OptionGameChatHideChat?.GetBool() == true;
    private static bool Usable => !PhoneChat.Shown && (CanPrivate || PhoneChat.SideGroups.Count > 0)
        && PlayerControl.LocalPlayer != null && PlayerControl.LocalPlayer.Data != null && PlayerControl.LocalPlayer.IsAlive();

    /// <summary>「/pm #3 本文」の相手</summary>
    public static PlayerControl FindTarget(string text)
        => SecretChatText.TryParseTarget(text, out var id) ? PlayerCatch.AllPlayerControls.FirstOrDefault(pc => pc.PlayerId == id && Present(pc)) : null;

    private static bool Present(PlayerControl pc) => pc != null && pc.Data != null && !pc.Data.Disconnected;

    internal static string NameOf(PlayerControl pc) => pc.Data.GetLogPlayerName().RemoveHtmlTags().Replace("\n", " ").Trim();

    private static List<PlayerControl> Candidates()
        => PlayerCatch.AllPlayerControls.Where(pc => Present(pc) && pc != PlayerControl.LocalPlayer && !Gone(pc))
            .OrderBy(pc => pc.PlayerId).ToList();

    private static bool Gone(PlayerControl pc)
    {
        if (GameStates.IsLobby) return false;
        return GameStates.IsMeeting ? !pc.IsAlive() : knownDead.Contains(pc.PlayerId);
    }

    // 選んだ相手に、もう送れないか
    private static bool Lost()
    {
        if (circle is { } group) return !PhoneChat.SideGroups.Contains(group);
        var to = PlayerCatch.AllPlayerControls.FirstOrDefault(pc => pc.PlayerId == target);
        return !CanPrivate || !Present(to) || Gone(to);
    }

    // ---- 送る ----

    /// <summary>秘匿中なら、打った文を相手だけに送る。true なら本体には送らせない</summary>
    internal static bool TrySend(ChatController chat)
    {
        if (!Active || chat == null || AmongUsClient.Instance == null || PlayerControl.LocalPlayer == null) return false;
        // 定型文は秘匿で送れない。全員に見えてしまうので止める
        if (chat.quickChatField != null && chat.quickChatField.Visible) return true;
        var area = chat.freeChatField?.textArea;
        if (area == null || !SecretChatText.IsSecretBody(area.text)) return false;
        var message = area.text.Trim();
        area.Clear(); // 先に消す。ほかの送信処理が続けて動いても、全体には何も送られない
        var to = PlayerCatch.AllPlayerControls.FirstOrDefault(pc => pc.PlayerId == target);
        if (!Usable || Lost())
        {
            Stop();
            area.SetText(message);
            chat.AddChat(PlayerControl.LocalPlayer, Translator.GetString("SecretChatLost"));
            return true;
        }
        if (circle is { } group)
        {
            var role = (Roles.Core.CustomRoles)group.Role;
            var command = SecretChatText.GroupCommand(PhoneChat.KindOf(role), message);
            if (AmongUsClient.Instance.AmHost)
            {
                // 部屋主は、いつものチャットに /sc などと打ったのと同じ道を通す。命令の分だけ、字数の上限を一時的に広げる
                int limit = area.characterLimit;
                area.characterLimit = Mathf.Max(limit, command.Length);
                area.SetText(command);
                area.characterLimit = limit;
                PracticeDummy.AnswerGroup(role, message);
                return false;
            }
            ChatCommands.ChatHistory.Add(message);
            ChatControllerUpdatePatch.CurrentHistorySelection = ChatCommands.ChatHistory.Count;
            ChatCommands.RequestCommandProcessingFromHost("/cmd " + command[1..]);
            return true;
        }
        ChatCommands.ChatHistory.Add(message);
        ChatControllerUpdatePatch.CurrentHistorySelection = ChatCommands.ChatHistory.Count;
        if (AmongUsClient.Instance.AmHost) Deliver(PlayerControl.LocalPlayer, to, message);
        else ChatCommands.RequestCommandProcessingFromHost(SecretChatText.Command(target, message));
        return true;
    }

    /// <summary>ホストが、相手と本人の2人だけに届ける</summary>
    internal static void Deliver(PlayerControl from, PlayerControl to, string message)
    {
        if (PhoneChat.Serving) { PhoneChat.Relay(from, PhoneThread.With(to.PlayerId), PhoneChatRules.Clean(message)); return; } // クライアントモードはスマホに届ける
        if (!to.isDummy) Utils.SendMessage(SecretChatText.Received(from.GetRealName(), message), to.PlayerId);
        if (!from.isDummy) Utils.SendMessage(SecretChatText.Sent(to.GetRealName(), message), from.PlayerId);
        PracticeDummy.Answer(from, to, message);
    }

    private static void Stop()
    {
        target = byte.MaxValue;
        circle = null;
        ClosePicker();
    }

    // 自動で全体に戻す時。相手だけに送るつもりで打ちかけた文が全員に届かないよう、入力欄は空にする (↑キーで戻せる)
    private static void Cancel(ChatController chat)
    {
        if (Active && chat.freeChatField?.textArea is { } area && SecretChatText.IsSecretBody(area.text))
        {
            ChatCommands.ChatHistory.Add(area.text);
            ChatControllerUpdatePatch.CurrentHistorySelection = ChatCommands.ChatHistory.Count;
            area.Clear();
        }
        Stop();
    }

    // ---- 画面 ----

    internal static void Tick(ChatController chat)
    {
        if (failed) return;
        try
        {
            bool meeting = GameStates.IsMeeting;
            if (GameStates.IsLobby || !GameStates.InGame) knownDead.Clear();
            else if (meeting)
                foreach (var pc in PlayerCatch.AllPlayerControls)
                    if (Present(pc) && !pc.IsAlive()) knownDead.Add(pc.PlayerId);
            // 会議が終わったら全体に戻す (次の会議で送り間違えないように)
            if (wasMeeting && !meeting) Cancel(chat);
            wasMeeting = meeting;

            bool usable = Usable;
            if (Active && (!usable || Lost())) Cancel(chat);

            if (owner != chat || button == null)
            {
                if (!usable || !chat.IsOpenOrOpening) return;
                Build(chat);
            }
            bool open = usable && chat.IsOpenOrOpening;
            if (button.activeSelf != open) button.SetActive(open);
            if (!open || !chat.IsOpenOrOpening || (chat.banButton != null && chat.banButton.ContentParent != null && chat.banButton.ContentParent.activeInHierarchy)) ClosePicker();
            if (open) Place(chat);
            Paint(chat, open && Active);
        }
        catch (Exception e)
        {
            // チャットは止めない。使えなくなった時は、秘匿のつもりで全体に送らないようにボタンごと消す
            failed = true;
            target = byte.MaxValue;
            circle = null;
            if (button != null) button.SetActive(false);
            if (band != null) band.SetActive(false);
            ClosePicker();
            Logger.Exception(e, "SecretChat");
        }
    }

    private static void Build(ChatController chat)
    {
        if (button != null) Object.Destroy(button);
        if (band != null) Object.Destroy(band);
        ClosePicker();
        originals.Clear();
        tinted = false;
        owner = chat;

        button = new GameObject("TOH-Shell SecretChat") { layer = chat.chatScreen.layer };
        button.transform.SetParent(chat.chatScreen.transform, false);
        buttonImage = button.AddComponent<SpriteRenderer>();
        buttonImage.sprite = Image("button");
        Order(buttonImage, chat, 1);
        Click(button, buttonImage.sprite.bounds.size, Press);

        band = Box(chat, chat.chatScreen.transform, "TOH-Shell SecretChat Band", "band", 1f, 0.3f, 20);
        bandText = Label(chat, band.transform, "", 1.6f, 21, TextAlignmentOptions.Left);
        bandText.color = Color.white;
        band.SetActive(false);
    }

    // 通報マークの1つ上。並びの間隔は、今出ているボタンどうしの間に合わせる
    private static void Place(ChatController chat)
    {
        var screen = chat.chatScreen.transform;
        var report = chat.banButton.MenuButton.transform;
        var at = screen.InverseTransformPoint(report.position);
        float height = 0f;
        foreach (var part in report.GetComponentsInChildren<SpriteRenderer>())
            if (part.enabled && part.sprite != null) height = Mathf.Max(height, part.bounds.size.y / Mathf.Max(0.01f, screen.lossyScale.y));
        if (height is < 0.35f or > 0.9f) height = 0.56f;
        float gap = float.MaxValue;
        foreach (var other in new[] { chat.quickChatButton != null ? chat.quickChatButton.transform : null, chat.openKeyboardButton != null ? chat.openKeyboardButton.transform : null })
        {
            if (other == null || !other.gameObject.activeInHierarchy) continue;
            float below = at.y - screen.InverseTransformPoint(other.position).y;
            if (below > height * 0.8f) gap = Mathf.Min(gap, below);
        }
        if (gap > height * 1.7f) gap = height * 1.2f;
        button.transform.localPosition = new Vector3(at.x, at.y + gap, at.z);
        button.transform.localScale = Vector3.one * (height / buttonImage.sprite.bounds.size.y);

        var field = chat.freeChatField.Background != null && chat.freeChatField.Visible ? chat.freeChatField.Background : chat.quickChatField.Background;
        if (field == null || !band.activeSelf) return;
        var area = field.bounds;
        var corner = screen.InverseTransformPoint(new Vector3(area.min.x, area.max.y, area.center.z));
        const float width = 4f;
        band.GetComponent<SpriteRenderer>().size = new Vector2(width, 0.3f);
        band.transform.localPosition = new Vector3(corner.x + width / 2f, corner.y + 0.17f, FrontOf(chat) - 1f);
        bandText.rectTransform.sizeDelta = new Vector2(width - 0.3f, 0.28f);
    }

    // チャットの中でいちばん手前にある物の奥行き。通報ボタンは背景よりずっと奥 (z=45) にあるので、それに合わせると
    // 画面がチャットの裏に隠れて押せない (2026-12-29 PC で確認。背景 1、吹き出し -1、入力欄 -5、定型文の欄 -6)
    private static float FrontOf(ChatController chat)
    {
        var screen = chat.chatScreen.transform;
        float front = 0f;
        foreach (var part in new[] { chat.backgroundImage != null ? chat.backgroundImage.transform : null, chat.scroller != null ? chat.scroller.transform : null,
            chat.freeChatField != null ? chat.freeChatField.transform : null, chat.quickChatField != null ? chat.quickChatField.transform : null })
            if (part != null) front = Mathf.Min(front, screen.InverseTransformPoint(part.position).z);
        return front;
    }

    private static void Paint(ChatController chat, bool on)
    {
        var sprite = Image(on || picker != null ? "button_on" : "button");
        if (buttonImage.sprite != sprite) buttonImage.sprite = sprite;
        if (band.activeSelf != on) band.SetActive(on);
        if (on)
        {
            var to = PlayerCatch.AllPlayerControls.FirstOrDefault(pc => pc.PlayerId == target);
            var text = chat.quickChatField != null && chat.quickChatField.Visible ? Translator.GetString("SecretChatQuick")
                : circle is { } group ? string.Format(Translator.GetString("SecretChatNowGroup"), PhoneChat.NameOf(group))
                : string.Format(Translator.GetString("SecretChatNow"), NameOf(to));
            if (bandText.text != text) bandText.text = text;
            if (!tinted)
            {
                tinted = true;
                originals.Clear();
                Remember(chat.freeChatField.Background);
                var send = chat.freeChatField.submitButton;
                if (send != null && send.backgroundSprites != null) foreach (var part in send.backgroundSprites) Remember(part);
            }
            for (int i = 0; i < originals.Count; i++)
                if (originals[i].Renderer != null) originals[i].Renderer.color = i == 0 ? Lavender : Purple;
        }
        else if (tinted)
        {
            tinted = false;
            foreach (var (renderer, color) in originals) if (renderer != null) renderer.color = color;
            originals.Clear();
        }

        static void Remember(SpriteRenderer renderer) { if (renderer != null) originals.Add((renderer, renderer.color)); }
    }

    private static void Press()
    {
        if (Active) { Stop(); return; }
        if (picker != null) { ClosePicker(); return; }
        try { OpenPicker(owner); }
        catch (Exception e) { ClosePicker(); Logger.Exception(e, "SecretChat"); }
    }

    private static void ClosePicker()
    {
        if (picker != null) Object.Destroy(picker);
        picker = null;
    }

    private static void OpenPicker(ChatController chat)
    {
        if (chat == null || !Usable) return;
        var input = chat.freeChatField?.textArea;
        if (input != null && input.hasFocus) input.LoseFocus();

        var screen = chat.chatScreen.transform;
        var window = chat.backgroundImage.bounds;
        Vector3 low = screen.InverseTransformPoint(window.min), high = screen.InverseTransformPoint(window.max);
        float width = Mathf.Clamp((high.x - low.x) * 0.86f, 4.6f, 7f), height = Mathf.Clamp((high.y - low.y) * 0.68f, 3f, 4.2f);

        picker = Box(chat, screen, "TOH-Shell SecretChat Picker", "panel", width, height, 40);
        picker.transform.localPosition = new Vector3((low.x + high.x) / 2f, (low.y + high.y) / 2f + 0.15f, FrontOf(chat) - 4f);
        Click(picker, new Vector2(width, height), null); // 後ろの吹き出しが押されないようにする

        var title = Label(chat, picker.transform, Translator.GetString("SecretChatTitle"), 2.2f, 42, TextAlignmentOptions.Left);
        title.color = Color.white;
        title.rectTransform.sizeDelta = new Vector2(width * 0.5f, 0.4f);
        title.transform.localPosition = new Vector3(-width / 4f + 0.2f, height / 2f - 0.34f, -0.2f);
        var note = Label(chat, picker.transform, Translator.GetString("SecretChatAlive"), 1.3f, 42, TextAlignmentOptions.Right);
        note.color = new Color(0.8f, 0.72f, 0.92f);
        note.rectTransform.sizeDelta = new Vector2(width * 0.45f, 0.4f);
        note.transform.localPosition = new Vector3(width / 4f - 0.2f, height / 2f - 0.34f, -0.2f);

        // グループが先、その後に人
        var groups = PhoneChat.SideGroups;
        var people = CanPrivate ? Candidates() : new List<PlayerControl>();
        int count = groups.Count + people.Count;
        var (columns, rows) = SecretChatText.Grid(count);
        const float margin = 0.2f, header = 0.6f, footer = 0.62f, space = 0.08f;
        float cellWidth = (width - margin * 2f - space * (columns - 1)) / columns;
        float cellHeight = Mathf.Min(0.56f, (height - header - footer - space * (rows - 1)) / rows);
        for (int i = 0; i < count; i++)
        {
            var group = i < groups.Count ? groups[i] : default;
            var person = i < groups.Count ? null : people[i - groups.Count];
            byte id = person != null ? person.PlayerId : byte.MaxValue;
            var cell = Box(chat, picker.transform, person != null ? $"Player {id}" : $"Group {group.Role}", "row", cellWidth, cellHeight, 41);
            cell.transform.localPosition = new Vector3(
                -width / 2f + margin + cellWidth / 2f + i % columns * (cellWidth + space),
                height / 2f - header - cellHeight / 2f - i / columns * (cellHeight + space), -0.2f);
            var image = cell.GetComponent<SpriteRenderer>();
            var click = Click(cell, new Vector2(cellWidth, cellHeight), () => Choose(id, person != null ? null : group));
            click.OnMouseOver.AddListener((UnityAction)(() => { if (image != null) image.color = Lavender; }));
            click.OnMouseOut.AddListener((UnityAction)(() => { if (image != null) image.color = Color.white; }));

            var place = new Vector3(-cellWidth / 2f + 0.3f, 0f, -0.1f);
            if (person != null) Portrait(chat, cell.transform, person, place, cellHeight);
            else Mark(chat, cell.transform, (Roles.Core.CustomRoles)group.Role, place, cellHeight * 0.62f);
            float textWidth = cellWidth - 0.7f;
            var name = Label(chat, cell.transform, person != null ? NameOf(person) : PhoneChat.NameOf(group), 1.5f, 43, TextAlignmentOptions.Left);
            name.rectTransform.sizeDelta = new Vector2(textWidth, cellHeight * 0.55f);
            name.transform.localPosition = new Vector3(0.28f, cellHeight * 0.16f, -0.2f);
            var color = Label(chat, cell.transform, person != null ? Palette.GetColorName(person.Data.DefaultOutfit.ColorId) : Translator.GetString("SecretChatGroup"), 1f, 43, TextAlignmentOptions.Left);
            color.color = new Color(0.4f, 0.4f, 0.4f);
            color.rectTransform.sizeDelta = new Vector2(textWidth, cellHeight * 0.36f);
            color.transform.localPosition = new Vector3(0.28f, -cellHeight * 0.24f, -0.2f);
        }
        if (count == 0)
        {
            var none = Label(chat, picker.transform, Translator.GetString("SecretChatNobody"), 1.6f, 42, TextAlignmentOptions.Center);
            none.color = Color.white;
            none.rectTransform.sizeDelta = new Vector2(width - 0.4f, 0.4f);
            none.transform.localPosition = new Vector3(0f, 0f, -0.2f);
        }

        var back = Box(chat, picker.transform, "Back", "row", 2.6f, 0.42f, 41);
        back.GetComponent<SpriteRenderer>().color = new Color(0.55f, 0.6f, 0.66f);
        back.transform.localPosition = new Vector3(0f, -height / 2f + 0.34f, -0.2f);
        Click(back, new Vector2(2.6f, 0.42f), Stop);
        var backText = Label(chat, back.transform, Translator.GetString("SecretChatBack"), 1.5f, 43, TextAlignmentOptions.Center);
        backText.color = Color.white;
        backText.rectTransform.sizeDelta = new Vector2(2.4f, 0.36f);
        backText.transform.localPosition = new Vector3(0f, 0f, -0.2f);
    }

    // グループの印。役の色の丸
    private static void Mark(ChatController chat, Transform parent, Roles.Core.CustomRoles role, Vector3 position, float size)
    {
        var mark = new GameObject("Mark") { layer = parent.gameObject.layer };
        mark.transform.SetParent(parent, false);
        mark.transform.localPosition = position;
        var renderer = mark.AddComponent<SpriteRenderer>();
        renderer.sprite = UtilsSprite.LoadSprite("TownOfHost.Resources.PhoneChat.Circle.png", 100f);
        renderer.color = UtilsRoleText.GetRoleColor(role);
        if (renderer.sprite != null) mark.transform.localScale = Vector3.one * (size / renderer.sprite.bounds.size.y);
        Order(renderer, chat, 42);
    }

    private static void Choose(byte id, PhoneThread? group)
    {
        target = id;
        circle = group;
        ClosePicker();
        owner?.freeChatField?.textArea?.GiveFocus();
    }

    internal static GameObject Portrait(ChatController chat, Transform parent, PlayerControl person, Vector3 position, float cellHeight, int above = 42)
    {
        try
        {
            var prefab = HudManager.Instance.IntroPrefab.PlayerPrefab;
            var icon = Object.Instantiate(prefab, parent);
            icon.transform.localPosition = position;
            icon.transform.localScale = Vector3.one * (cellHeight * 0.5f);
            // まだ知られていない死亡が絵で分からないよう、いつも生きている姿で出す
            icon.UpdateFromPlayerData(person.Data, PlayerOutfitType.Default, PlayerMaterial.MaskType.None, false, null, true);
            // キャラの材質は、下に書かれたマスクの番号以上の時だけ描かれる。チャットの吹き出しが 51 以上を書いているので、0 のままだと隠れる
            icon.SetMaskLayer(byte.MaxValue);
            icon.ToggleName(false);
            icon.cosmetics.SetEnabledColorblind(false);
            foreach (var part in icon.GetComponentsInChildren<Renderer>(true))
            {
                part.gameObject.layer = parent.gameObject.layer;
                part.sortingLayerID = chat.backgroundImage.sortingLayerID;
                part.sortingOrder = chat.backgroundImage.sortingOrder + above;
            }
            return icon.gameObject;
        }
        catch (Exception e)
        {
            // 絵が出せなくても名前で選べる
            Logger.Warn($"相手の絵を出せませんでした: {e.Message}", "SecretChat");
            return null;
        }
    }

    // ---- 部品 ----

    private static Sprite Image(string name) => name is "button" or "button_on"
        ? UtilsSprite.LoadSprite($"{ImagePath}{name}.png", 200f)
        : UtilsSprite.LoadSprite($"{ImagePath}{name}.png", 250f, new Vector4(40, 40, 40, 40));

    internal static void Order(Renderer renderer, ChatController chat, int above)
    {
        renderer.sortingLayerID = chat.backgroundImage.sortingLayerID;
        renderer.sortingOrder = chat.backgroundImage.sortingOrder + above;
    }

    private static GameObject Box(ChatController chat, Transform parent, string name, string image, float width, float height, int above)
    {
        var box = new GameObject(name) { layer = parent.gameObject.layer };
        box.transform.SetParent(parent, false);
        var renderer = box.AddComponent<SpriteRenderer>();
        renderer.sprite = Image(image);
        renderer.drawMode = SpriteDrawMode.Sliced;
        renderer.size = new Vector2(width, height);
        Order(renderer, chat, above);
        return box;
    }

    internal static TextMeshPro Label(ChatController chat, Transform parent, string text, float size, int above, TextAlignmentOptions align)
    {
        var obj = new GameObject("Text") { layer = parent.gameObject.layer };
        obj.transform.SetParent(parent, false);
        obj.transform.localPosition = new Vector3(0f, 0f, -0.2f);
        var label = obj.AddComponent<TextMeshPro>();
        var known = chat.freeChatField?.textArea?.outputText; // 日本語が出る字体
        if (known != null && known.font != null) label.font = known.font;
        label.richText = false;
        label.text = text;
        label.fontStyle = FontStyles.Bold;
        label.alignment = align;
        label.color = new Color(0.08f, 0.08f, 0.08f);
        label.enableWordWrapping = false;
        label.overflowMode = TextOverflowModes.Ellipsis;
        label.enableAutoSizing = true;
        label.fontSizeMin = size * 0.6f;
        label.fontSizeMax = size;
        label.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        label.sortingLayerID = chat.backgroundImage.sortingLayerID;
        label.sortingOrder = chat.backgroundImage.sortingOrder + above;
        return label;
    }

    internal static PassiveButton Click(GameObject obj, Vector2 size, Action click)
    {
        var collider = obj.AddComponent<BoxCollider2D>();
        collider.size = size;
        var passive = obj.AddComponent<PassiveButton>();
        passive.Colliders = new Collider2D[] { collider };
        passive.OnClick = new();
        if (click != null) passive.OnClick.AddListener((UnityAction)(() => click()));
        passive.OnMouseOut = new();
        passive.OnMouseOver = new();
        return passive;
    }

    // ---- 届いた吹き出し (MOD 入りの人の画面だけ紫にする。MOD の無い人には、いつもの文で届く) ----

    private static readonly Dictionary<IntPtr, (Color Before, Color Now)> painted = new();
    private static bool rewriting;

    internal static void Decorate(ChatBubble bubble, string text)
    {
        if (rewriting || bubble == null || bubble.Background == null) return;
        if (painted.Remove(bubble.Pointer, out var old) && bubble.Background.color == old.Now) bubble.Background.color = old.Before;
        if (!SecretChatText.TryRead(bubble.NameText.text, text, out var sent, out var other, out var message))
        {
            if (SecretChatText.TryReadGroup(bubble.NameText.text, text, out var line)) DecorateGroup(bubble, line);
            return;
        }
        rewriting = true;
        try
        {
            var from = sent ? PlayerControl.LocalPlayer : PlayerCatch.AllPlayerControls.FirstOrDefault(pc => Present(pc) && NameOf(pc) == other);
            if (sent) bubble.SetRight();
            if (Present(from)) bubble.SetCosmetics(from.Data);
            bubble.NameText.text = $"<#7a22cc>{string.Format(Translator.GetString(sent ? "SecretChatTo" : "SecretChatFrom"), other)}</color>";
            Paint(bubble, Lavender);
            bubble.SetText(message);
        }
        finally { rewriting = false; }
    }

    // 陣営チャット。陣営の色で塗り、自分の文は右に出す。前はホストの絵と「Φ名前Φ」で左に出て、自分の文だと分からなかった (2026-12-31 報告)
    private static void DecorateGroup(ChatBubble bubble, SecretChatText.GroupLine line)
    {
        rewriting = true;
        try
        {
            // 同じ名前の人がいる時は、名前の色で選ぶ
            var named = PlayerCatch.AllPlayerControls.Where(pc => Present(pc) && NameOf(pc) == line.Name).ToArray();
            var from = named.FirstOrDefault(pc => Main.PlayerColors.TryGetValue(pc.PlayerId, out var own) && Hex(own) == line.NameColor) ?? named.FirstOrDefault();
            bool sent = from != null && from == PlayerControl.LocalPlayer;
            var (group, color) = GroupOf(line);
            if (sent) bubble.SetRight();
            if (from != null) bubble.SetCosmetics(from.Data);
            var title = string.Format(Translator.GetString(sent ? "SecretChatToGroup" : "SecretChatFromGroup"), group, line.Name);
            bubble.NameText.text = $"<#{Hex(Color.Lerp(color, Color.black, 0.45f))}>{title}</color>"; // 薄い色の陣営でも読めるように濃くする
            Paint(bubble, Color.Lerp(Color.white, color, 0.28f));
            bubble.SetText(line.Message);
        }
        finally { rewriting = false; }
    }

    private static void Paint(ChatBubble bubble, Color color)
    {
        painted[bubble.Pointer] = (bubble.Background.color, color);
        bubble.Background.color = color;
    }

    private static string Hex(Color32 color) => $"{color.r:x2}{color.g:x2}{color.b:x2}";

    // 印と色から、どの陣営か。同じ印を使う役 (ラバーズの種類、双子と三つ子) は色で見分ける
    private static (string Name, Color Color) GroupOf(SecretChatText.GroupLine line)
    {
        var roles = line.Mark switch
        {
            'Φ' => new[] { Roles.Core.CustomRoles.Jackal },
            'O' => new[] { Roles.Core.CustomRoles.Onmyoji },
            '$' => new[] { Roles.Core.CustomRoles.PavlovDog },
            '%' => new[] { Roles.Core.CustomRoles.StandMaster },
            '&' => new[] { Roles.Core.CustomRoles.RaccoonParent },
            '♥' => Enum.GetValues<Roles.Core.CustomRoles>().Where(role => role.IsLovers()).Prepend(Roles.Core.CustomRoles.Lovers).ToArray(),
            '∈' => new[] { Roles.Core.CustomRoles.Twins, Roles.Core.CustomRoles.Triplets },
            'Ψ' => new[] { Roles.Core.CustomRoles.Connecting },
            '#' => new[] { Roles.Core.CustomRoles.Freeter },
            '♡' => new[] { Roles.Core.CustomRoles.Romeo },
            _ => new[] { Roles.Core.CustomRoles.Impostor },
        };
        var found = roles.Where(role => Hex(UtilsRoleText.GetRoleColor(role)) == line.GroupColor).DefaultIfEmpty(roles[0]).First();
        return (UtilsRoleText.GetRoleName(found).RemoveHtmlTags(), UtilsRoleText.GetRoleColor(found));
    }
}

// 全体に送る処理より必ず先に見る
[HarmonyPatch(typeof(ChatController), nameof(ChatController.SendChat))]
[HarmonyPriority(900)]
static class SecretChatSendPatch
{
    static bool Prefix(ChatController __instance) => !Roles.Impostor.MochiMaker.StopsTyping(__instance) && !SecretChat.TrySend(__instance);
}

[HarmonyPatch(typeof(ChatController), nameof(ChatController.Update))]
static class SecretChatUpdatePatch
{
    static void Postfix(ChatController __instance) => SecretChat.Tick(__instance);
}

[HarmonyPatch(typeof(ChatBubble), nameof(ChatBubble.SetText))]
static class SecretChatBubblePatch
{
    static void Postfix(ChatBubble __instance, string chatText)
    {
        try { SecretChat.Decorate(__instance, chatText); }
        catch (Exception e) { Logger.Warn($"秘匿の吹き出しを塗れませんでした: {e.Message}", "SecretChat"); }
    }
}
