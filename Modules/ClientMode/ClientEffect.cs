using System;
using System.Collections.Generic;
using TownOfHost.Roles.Core;
using UnityEngine;

namespace TownOfHost.Modules;

// ダミーを使っていない役にも、絵を足すための物 (クライアントモードだけ)。ホストモードでは何も作らない。
// 出している間は、役の今の状態を next で聞き続ける。null が返ったら消えるので、役の側で消す必要はない。
// ホストモードで分からないことが絵で分かってしまう時は、viewer で本人にだけ見せる。
internal sealed class ClientEffect : CustomNetObject
{
    private const float Interval = 0.05f; // 位置を送る間隔。間の動きは各自の画面でつなぐ
    private const float BeamLength = 60f, OrbShare = 0.35f;

    private readonly Func<(ClientLook Look, Vector2 At)?> next;
    private readonly byte viewer;
    private float nextCheck;

    protected override bool ClientDrawn => true;
    protected override byte ClientViewer => viewer;
    protected override bool CanCreate => ClientMode.Active;

    private ClientEffect(Func<(ClientLook, Vector2)?> next, byte viewer)
    {
        this.next = next;
        this.viewer = viewer;
        CreateNetObject(Vector2.zero);
    }

    protected override void OnDrawn()
    {
        live.Add(this);
        Step();
    }

    // CustomNetObject.FixedUpdate はどこからも呼ばれていない (呼ぶとホストモードのダミーの動きまで変わる)。
    // それに頼ると、出した絵が動かず消えもしないので、ここで自分たちの分だけを動かす
    private static readonly List<ClientEffect> live = new(), busy = new();

    /// <summary>毎フレーム。出している絵の場所と形を新しくし、終わった物を消す</summary>
    internal static void Tick()
    {
        if (live.Count == 0) return;
        live.RemoveAll(e => !AllObjects.Contains(e));
        busy.Clear();
        busy.AddRange(live); // Step の中で、増えたり減ったりする
        foreach (var effect in busy)
        {
            if (Time.fixedTime < effect.nextCheck) continue;
            effect.nextCheck = Time.fixedTime + Interval;
            effect.Step();
        }
    }

    private void Step()
    {
        (ClientLook Look, Vector2 At)? now = null;
        try { now = next(); }
        catch (Exception e) { Logger.Exception(e, "ClientEffect"); }
        if (now == null || now.Value.Look.Art == ClientArt.None || GameStates.IsMeeting && !now.Value.Look.Lasts) Despawn();
        else DrawAt(now.Value.Look, now.Value.At);
    }

    /// <summary>next が null を返すまで出し続ける</summary>
    internal static void Show(Func<(ClientLook Look, Vector2 At)?> next, byte viewer = ClientDraw.Everyone)
    {
        if (ClientMode.Active) _ = new ClientEffect(next, viewer);
    }

    /// <summary>決まった秒数だけ出す</summary>
    internal static void Flash(ClientLook look, Vector2 at, float seconds, byte viewer = ClientDraw.Everyone)
    {
        float end = Time.fixedTime + seconds;
        Show(() => Time.fixedTime < end ? (look, at) : null, viewer);
    }

    // ===== 波動砲 =====
    /// <summary>役の持ち主に付いて動く絵。持ち主が死ぬか、役が変わるか、look が空になったら消える</summary>
    internal static void Follow(RoleBase role, Func<ClientLook> look)
        => Show(() =>
        {
            var player = role.Player;
            if (player == null || !player.IsAlive() || player.GetRoleClass() != role) return null;
            return (look() with { Follow = player.PlayerId }, Vector2.zero);
        });

    /// <summary>溜めている間の光の玉</summary>
    internal static ClientLook Charge(PlayerControl player, float width, uint color, float seconds)
        => new(ClientArt.Charge, width * OrbShare, player.cosmetics.FlipX ? 180f : 0f, color, Mathf.RoundToInt(seconds * 10f));

    /// <summary>ビーム。width は当たる幅の全部 (片側の2倍)</summary>
    internal static ClientLook Beam(bool left, float width, uint color)
        => new(ClientArt.Beam, width, left ? 180f : 0f, color, (int)BeamLength);

    /// <summary>波動砲を絵で出している間か。その間は、名前の所に文字のビームを出さない (参加者の画面でも使う)</summary>
    internal static bool Covers(PlayerControl player)
        => player != null && (ClientMode.Active || ClientDraw.Covers(player.PlayerId));
}
