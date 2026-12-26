using System;
using System.Collections.Generic;
using Hazel;
using UnityEngine;

namespace TownOfHost.Modules;

// 狙い (クライアントモードだけ)。PC はマウスの方、スマホは指で触った方を狙う。
// 役 (ホスト) が Want で頼むと、本人の画面が向きを読んで送り返し、役は TryGet で使う。
// ホストモードでは Want も TryGet も何もしないので、今までの狙い方のまま。
// スマホの考え方は SuperNewRoles (GPL-3.0) の AndroidRightStickAim を参考にした。
internal static class ClientAim
{
    private enum Message : byte { Start, Stop, Turn, Press }

    private const float KeepSeconds = 0.4f; // 役が頼むのをやめてから、終わりにするまで

    private sealed class Session
    {
        internal PlayerControl Player;
        internal AimStyle Style;
        internal Action Press;
        internal float Until, Angle;
        internal bool HasAngle;
    }

    // ===== ホスト =====
    private static readonly Dictionary<byte, Session> sessions = new();
    private static readonly List<byte> ended = new();

    /// <summary>狙いを使う間、役が呼び続ける。press を渡すと、能力ボタンは普段の動きの代わりに press を呼ぶ</summary>
    internal static void Want(PlayerControl player, AimStyle style, Action press = null)
    {
        if (!ClientMode.Active || player == null || !player.IsAlive()) return;
        if (!sessions.TryGetValue(player.PlayerId, out var session) || session.Player != player)
            sessions[player.PlayerId] = session = new Session { Player = player, Style = (AimStyle)byte.MaxValue };
        bool changed = session.Style != style || session.Press == null != (press == null);
        session.Until = Time.time + KeepSeconds;
        session.Press = press;
        if (!changed) return;
        session.Style = style;
        Tell(player, Message.Start, style, press != null);
    }

    /// <summary>この人が狙っている向き。まだ分からない時や、ホストモードでは false</summary>
    internal static bool TryGet(PlayerControl player, out Vector2 direction)
    {
        direction = default;
        if (!ClientMode.Active || player == null || !sessions.TryGetValue(player.PlayerId, out var session)
            || session.Player != player || !session.HasAngle) return false;
        direction = Direction(session.Angle);
        return true;
    }

    private static void Tell(PlayerControl player, Message message, AimStyle style, bool trigger)
    {
        if (player == PlayerControl.LocalPlayer) { Apply(message, style, trigger); return; }
        int client = player.GetClientId();
        if (client < 0) return;
        var writer = AmongUsClient.Instance.StartRpcImmediately(PlayerControl.LocalPlayer.NetId, (byte)CustomRPC.ClientModeAim, SendOption.Reliable, client);
        writer.Write((byte)message);
        writer.Write((byte)style);
        writer.Write(trigger);
        AmongUsClient.Instance.FinishRpcImmediately(writer);
    }

    private static void Hear(PlayerControl from, Message message, float angle)
    {
        // 頼んでいない人の分は使わない
        if (from == null || !sessions.TryGetValue(from.PlayerId, out var session) || session.Player != from || !from.IsAlive()) return;
        session.Angle = angle;
        session.HasAngle = true;
        if (message != Message.Press || session.Press == null) return;
        if (!GameStates.IsInTask || GameStates.IsMeeting || GameStates.CalledMeeting) return;
        session.Press();
    }

    // ===== 通信 =====
    /// <summary>
    /// 参加者からの狙いの通信を受け取ってよいか。クライアントモードの部屋のホストだけ true になる。
    /// 試合が終わった直後にも遅れて届くので、試合中かどうかでは決めない (受け取ってから Hear で捨てる)
    /// </summary>
    internal static bool Accepts(byte callId) => callId == (byte)CustomRPC.ClientModeAim && ClientMode.RoomActive;

    internal static void Receive(PlayerControl sender, MessageReader reader, bool fromHost)
    {
        var message = (Message)reader.ReadByte();
        if (message is Message.Start or Message.Stop)
        {
            var style = (AimStyle)reader.ReadByte();
            bool trigger = reader.ReadBoolean();
            if (fromHost && !AmongUsClient.Instance.AmHost) Apply(message, style, trigger);
        }
        else
        {
            float angle = ClientAimRules.Unpack(reader.ReadUInt16());
            if (ClientMode.Active) Hear(sender, message, angle);
        }
    }

    // ===== 本人の画面 =====
    private static bool on, trigger, sentOnce, hinted, broken;
    private static AimStyle shownStyle;
    private static float angle, sentAngle, sentAt, touchedAt = -99f, touchAngle, distance = 5f;
    private static int finger = -1;
    private static float awayAt = -99f; // ゲームの窓から離れていた最後の時
    private static bool touched;
    // 触っている指と、触り始めた所。狙い始める前から触っている指 (スティックなど) も見分けられるように、いつも覚える
    private static readonly Dictionary<int, Vector2> fingers = new();
    private static readonly List<int> lifted = new();
    private static readonly HashSet<string> blockers = new(); // ログに出し終わった物
    private static AimVisual visual;

    internal static AimStyle Style => on ? shownStyle : AimStyle.None;
    /// <summary>照準を出す距離。PC ではマウスの所</summary>
    internal static float Distance => distance;

    /// <summary>自分が今狙っている向き (度)。自分の画面の絵を、通信を待たずに動かす時に使う</summary>
    internal static bool TryLocal(out float degrees)
    {
        degrees = angle;
        return on && shownStyle != AimStyle.None;
    }

    private static void Apply(Message message, AimStyle style, bool withTrigger)
    {
        if (!on && message == Message.Start) Logger.Info($"狙いを始める : {style}", "ClientAim");
        if (message == Message.Stop) { on = trigger = false; return; }
        if (!on || shownStyle == AimStyle.None)
        {
            // 狙い始め。前の狙いは忘れて、歩いた向きから始める
            sentOnce = touched = false;
            finger = -1;
            angle = PlayerControl.LocalPlayer.cosmetics.FlipX ? 180f : 0f;
        }
        on = true;
        shownStyle = style;
        trigger = withTrigger;
    }

    /// <summary>指やマウスを読めなかった時。毎フレーム失敗し続けて固まらないように、この試合では読むのをやめる (歩く向きで狙える)</summary>
    internal static void Break(Exception e)
    {
        if (!broken) Logger.Exception(e, "ClientAim");
        broken = true;
    }

    internal static void Reset()
    {
        sessions.Clear();
        on = trigger = hinted = broken = false;
    }

    /// <summary>能力ボタンを押した時。狙いを使う役なら、向きと一緒にホストへ知らせて true を返す</summary>
    internal static bool Press(AbilityButton button)
    {
        if (!on || !trigger) return false;
        var me = PlayerControl.LocalPlayer;
        if (button.isCoolingDown || !me.CanMove || !me.IsAlive() || me.inVent) return true;
        ReadAim(me);
        button.OverrideColor(Palette.DisabledGrey);
        _ = new LateTask(() => { if (button != null) button.OverrideColor(Palette.EnabledColor); }, 0.07f, "", true);
        Send(Message.Press);
        return true;
    }

    internal static void Tick()
    {
        if (sessions.Count > 0)
        {
            foreach (var (id, session) in sessions)
                if (Time.time > session.Until || session.Player == null) ended.Add(id);
            foreach (byte id in ended)
            {
                if (sessions.Remove(id, out var session) && session.Player != null && ClientMode.Active) Tell(session.Player, Message.Stop, AimStyle.None, false);
            }
            ended.Clear();
        }
        if (broken) return;
        if (Main.IsAndroid()) TrackFingers();
        if (!Application.isFocused) awayAt = Time.unscaledTime;
        if (!on) return;
        var me = PlayerControl.LocalPlayer;
        // 役が頼み始めるのは、試合の準備が終わる (InGame になる) より前。ここで on を消すと、
        // ホストは伝え終わったつもりなので、その試合の間ずっと狙えなくなる。消すのは Stop と Reset だけ
        if (me == null || !GameStates.InGame || ShipStatus.Instance == null) return;
        if (shownStyle == AimStyle.None || !me.IsAlive() || !GameStates.IsInTask || MeetingHud.Instance != null) return;
        if (!hinted)
        {
            hinted = true;
            Logger.seeingame(Translator.GetString(Main.IsAndroid() ? "ClientAimTouch" : "ClientAimMouse"));
        }
        if (shownStyle != AimStyle.Hidden && (visual == null || visual.Gone)) ClientVisuals.Add(visual = new AimVisual());
        ReadAim(me);
        if (Clicked(me))
        {
            // ボタンまでカーソルを動かすと向きも動くので、その場でクリックして使えるようにする。
            // 今の向きを先に送ってから、ボタンを押したのと同じ道を通す
            Send(Message.Turn);
            HudManager.Instance.AbilityButton.DoClick();
            return;
        }
        // 使えない間は送らない。使えるようになった時に、今の向きが届く
        if (shownStyle == AimStyle.Guide && HudManager.Instance.AbilityButton.isCoolingDown) return;
        if (!ClientAimRules.ShouldSend(!sentOnce, sentAngle, angle, Time.time - sentAt)) return;
        Send(Message.Turn);
    }

    private static void Send(Message message)
    {
        sentOnce = true;
        sentAngle = angle;
        sentAt = Time.time;
        var me = PlayerControl.LocalPlayer;
        if (AmongUsClient.Instance.AmHost) { Hear(me, message, angle); return; }
        var writer = AmongUsClient.Instance.StartRpcImmediately(me.NetId, (byte)CustomRPC.ClientModeAim, SendOption.Reliable, AmongUsClient.Instance.HostId);
        writer.Write((byte)message);
        writer.Write(ClientAimRules.Pack(angle));
        AmongUsClient.Instance.FinishRpcImmediately(writer);
    }

    private static void ReadAim(PlayerControl me)
    {
        var camera = Camera.main;
        // タスクやチャットを開いている間は、前の向きのまま
        if (camera == null || !me.CanMove) return;
        Vector2 body = camera.WorldToScreenPoint(me.transform.position);
        float unit = Screen.height / (camera.orthographicSize * 2f); // 画面の点が、1マスにいくつ入るか
        if (!Main.IsAndroid())
        {
            Vector2 mouse = (Vector2)Input.mousePosition - body;
            if (mouse.sqrMagnitude < 64f) return; // 自分の真上では向きが決まらない
            angle = Degrees(mouse);
            distance = Mathf.Clamp(mouse.magnitude / unit, 1.6f, 9f);
            return;
        }
        if (Touching(out var at) && (at - body).sqrMagnitude > 64f)
        {
            touched = true;
            touchedAt = Time.time;
            touchAngle = Degrees(at - body);
            distance = Mathf.Clamp((at - body).magnitude / unit, 1.6f, 9f);
        }
        Vector2 walk = me.MyPhysics.body.velocity;
        bool walking = walk.sqrMagnitude > 0.0025f;
        if (touched && finger < 0 && !ClientAimRules.Holds(Time.time - touchedAt, walking)) touched = false;
        if (touched) angle = touchAngle;
        else if (walking) { angle = Degrees(walk); distance = 5f; }
    }

    // PC で、画面のボタンや地図ではない所をクリックしたか
    private static bool Clicked(PlayerControl me)
    {
        if (Main.IsAndroid() || !Input.GetMouseButtonDown(0)) return false;
        // 別の窓から戻ってきた時のクリックでは撃たない
        if (Time.unscaledTime - awayAt < 0.3f || !me.CanMove || me.inVent) return false;
        var hud = HudManager.Instance;
        if (!hud.AbilityButton.isActiveAndEnabled || hud.AbilityButton.isCoolingDown) return false;
        // マウスで歩く設定の人は、クリックが歩く操作なのでボタンで使う
        if (hud.joystick == null || hud.joystick.TryCast<KeyboardJoystick>() == null) return false;
        if (MapBehaviour.Instance != null && MapBehaviour.Instance.IsOpen) return false;
        return !OnControls(Input.mousePosition);
    }

    private static void TrackFingers()
    {
        int count = Input.touchCount;
        if (count == 0) { if (fingers.Count > 0) fingers.Clear(); return; }
        foreach (int id in fingers.Keys) lifted.Add(id);
        for (int i = 0; i < count; i++)
        {
            var touch = Input.GetTouch(i);
            if (touch.phase is TouchPhase.Ended or TouchPhase.Canceled) continue;
            // 離した次のフレームに同じ番号で触り直した時は、始めた所を取り直す
            if (touch.phase == TouchPhase.Began || !fingers.ContainsKey(touch.fingerId)) fingers[touch.fingerId] = touch.position;
            lifted.Remove(touch.fingerId);
        }
        foreach (int id in lifted) fingers.Remove(id);
        lifted.Clear();
    }

    // 狙いに使う指を1本決めて、離すまで追いかける。スティックやボタンの上から触り始めた指は使わない
    private static bool Touching(out Vector2 at)
    {
        at = default;
        if (!fingers.ContainsKey(finger)) finger = -1;
        for (int i = 0; i < Input.touchCount; i++)
        {
            var touch = Input.GetTouch(i);
            if (!fingers.TryGetValue(touch.fingerId, out var start)) continue;
            if (finger < 0)
            {
                if (OnControls(start)) continue;
                finger = touch.fingerId;
            }
            if (finger != touch.fingerId) continue;
            at = touch.position;
            return true;
        }
        return false;
    }

    // スティックか、画面のボタンの上か
    private static bool OnControls(Vector2 screen)
    {
        var hud = HudManager.Instance;
        if (hud == null || hud.UICamera == null) return false;
        Vector2 at = hud.UICamera.ScreenToWorldPoint(screen);
        var stick = hud.joystick == null ? null : hud.joystick.TryCast<VirtualJoystick>();
        if (stick != null && stick.isActiveAndEnabled && Vector2.Distance(stick.transform.position, at) < stick.OuterRadius * 1.4f) return true;
        int layer = LayerMask.NameToLayer("UI");
        // OverlapPointAll はスマホのゲーム本体に入っていない。呼ぶと毎フレーム失敗して、触っている間ずっと固まる (2026-12-25)
        foreach (var collider in Physics2D.OverlapCircleAll(at, 0.01f, 1 << layer))
        {
            // ステージの操作盤にもボタンの部品が付いているので、画面側の物だけを見る
            if (collider == null || !collider.isActiveAndEnabled || collider.gameObject.layer != layer || collider.GetComponentInParent<PassiveUiElement>() == null) continue;
            // 画面に広がる見えない部品はボタンではない。これも数えると、どこを触っても狙えない
            var size = collider.bounds.size;
            bool button = ClientAimRules.IsButtonSize(size.x, size.y);
            if (blockers.Count < 12 && blockers.Add(collider.name))
                Logger.Info($"狙いの指の下に {collider.name} ({size.x:F1}x{size.y:F1}) {(button ? "ボタンなので狙わない" : "大きいので無視")}", "ClientAim");
            if (button) return true;
        }
        return false;
    }

    internal static Vector2 Direction(float degrees) => new(Mathf.Cos(degrees * Mathf.Deg2Rad), Mathf.Sin(degrees * Mathf.Deg2Rad));
    internal static float Degrees(Vector2 direction) => Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
}

/// <summary>狙っている本人にだけ見える、向きの線と照準</summary>
internal sealed class AimVisual : ClientVisual
{
    private const float GuideLength = 2.6f, ScopeLength = 16f, Start = 0.7f;
    private static readonly Color GuideColor = new(1f, 1f, 1f, 0.5f), ScopeColor = new(1f, 0.28f, 0.24f, 0.75f);

    private readonly SpriteRenderer line, ring, dot;
    private float time;

    internal AimVisual() : base("AimVisual")
    {
        line = Add("AimLine", 64f, -1.00f);
        ring = Add("Ring", 128f, -1.05f);
        dot = Add("Star", 128f, -1.06f);
    }

    internal override bool Tick(float deltaTime)
    {
        time += deltaTime;
        var me = PlayerControl.LocalPlayer;
        if (me == null || !me.IsAlive() || !ClientAim.TryLocal(out float angle)) return false;
        bool scope = ClientAim.Style == AimStyle.Scope;
        bool show = scope || ClientAim.Style == AimStyle.Weapon || ClientAim.Style == AimStyle.Guide && !HudManager.Instance.AbilityButton.isCoolingDown;
        if (!show || me.inVent)
        {
            line.enabled = ring.enabled = dot.enabled = false;
            return true;
        }
        var way = ClientAim.Direction(angle);
        var body = (Vector2)me.transform.position;
        float length = scope ? ScopeLength : GuideLength, beat = 0.5f + 0.5f * Mathf.Sin(time * 5f);
        var color = scope ? ScopeColor : GuideColor;
        Place(line, body + way * (Start + length * 0.5f), angle, length, scope ? 0.09f : 0.13f, color);
        var target = body + way * (scope ? ClientAim.Distance : Start + GuideLength + 0.2f);
        float size = scope ? 0.95f + 0.06f * beat : 0.3f;
        if (scope) Place(ring, target, 0f, size, size, color);
        else ring.enabled = false;
        Place(dot, target, time * 60f, scope ? 0.24f : 0.3f, scope ? 0.24f : 0.3f, color);
        return true;
    }
}
