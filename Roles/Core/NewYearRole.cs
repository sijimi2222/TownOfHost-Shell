using System;
using System.Collections.Generic;
using System.Linq;
using Hazel;
using UnityEngine;
using TownOfHost.Modules;

namespace TownOfHost.Roles.Core;

// お正月の役 (2027-01) の共通部分。画面の下に少しの間だけ出すお知らせと、MODを入れた参加者への状態の送り方
public abstract class NewYearRole : RoleBase
{
    protected const byte Everyone = byte.MaxValue;
    const byte NoticeOp = 0, StateOp = 1;
    private protected readonly RoleAbilityContext context;
    static readonly Dictionary<byte, (string Text, string Color, float Until)> notices = new();

    protected NewYearRole(SimpleRoleInfo info, PlayerControl player, Func<HasTask> hasTasks = null) : base(info, player, hasTasks)
        => context = new RoleAbilityContext(this);

    [Attributes.GameModuleInitializer]
    public static void ResetNotices() => notices.Clear();

    public override void Add() => CustomRoleManager.LowerOthers.Add(NoticeText);

    static string NoticeText(PlayerControl seer, PlayerControl seen, bool isForMeeting, bool isForHud)
    {
        if (isForMeeting || seer == null || (seen != null && seen != seer)) return "";
        var lines = new[] { seer.PlayerId, Everyone }.Where(id => notices.TryGetValue(id, out var notice) && Time.time < notice.Until)
            .Select(id => $"<color={notices[id].Color}>{notices[id].Text}</color>").ToArray();
        if (lines.Length == 0) return "";
        var text = string.Join("\n", lines);
        return isForHud ? text : $"<size=60%>{text}</size>";
    }

    /// <summary>試合中の画面の下に、少しの間だけ出す (ホスト)。id が Everyone なら全員</summary>
    internal void Notify(byte id, string text, string color, float seconds)
    {
        if (!AmongUsClient.Instance.AmHost) return;
        notices[id] = (text, color, Time.time + seconds);
        // 役が変わった後は、相手の画面では別の役が受け取ってしまうので送らない
        if (context.IsCurrent)
        {
            using var sender = CreateSender();
            sender.Writer.Write(NoticeOp);
            sender.Writer.Write(id);
            sender.Writer.Write(text);
            sender.Writer.Write(color);
            sender.Writer.Write(seconds);
        }
        Refresh();
        _ = new LateTask(Refresh, seconds + 0.1f, "NewYearNotice", true);
        void Refresh()
        {
            if (id == Everyone) UtilsNotifyRoles.NotifyRoles(OnlyMeName: true);
            else if (PlayerCatch.GetPlayerById(id) is { } to) UtilsNotifyRoles.NotifyRoles(OnlyMeName: true, SpecifySeer: to);
        }
    }

    /// <summary>自分の状態を、MODを入れた参加者に知らせる (ホスト)</summary>
    protected void SyncState()
    {
        if (!context.IsCurrent) return;
        using (var sender = CreateSender())
        {
            sender.Writer.Write(StateOp);
            WriteState(sender.Writer);
        }
        if (!GameStates.IsMeeting) UtilsNotifyRoles.NotifyRoles(SpecifySeer: Player);
    }
    protected abstract void WriteState(MessageWriter writer);
    protected abstract void ReadState(MessageReader reader);
    public sealed override void ReceiveRPC(MessageReader reader)
    {
        if (reader.ReadByte() == StateOp) { ReadState(reader); return; }
        var id = reader.ReadByte();
        notices[id] = (reader.ReadString(), reader.ReadString(), Time.time + reader.ReadSingle());
    }

    /// <summary>会議の話が終わっておらず、試合も続いているか</summary>
    internal static bool Talking => GameStates.InGame && GameStates.IsMeeting && !GameStates.ExiledAnimate && !GameStates.IsEnded
        && CustomWinnerHolder.WinnerTeam == CustomWinner.Default;

    /// <summary>番号・色・名前から人を探す</summary>
    internal static PlayerControl Find(string word)
    {
        if (NewYearRules.TryNumber(word, out var id)) return PlayerCatch.AllPlayerControls.FirstOrDefault(pc => pc.PlayerId == id && Present(pc));
        var found = PlayerCatch.AllPlayerControls.Where(pc => Present(pc) && (Same(Palette.GetColorName(pc.Data.DefaultOutfit.ColorId)) || Same(pc.Data.GetLogPlayerName().RemoveHtmlTags()))).ToArray();
        return found.Length == 1 ? found[0] : null;
        bool Same(string name) => string.Equals(name?.Trim(), word, StringComparison.OrdinalIgnoreCase);
    }
    internal static bool Present(PlayerControl pc) => pc != null && pc.Data != null && !pc.Data.Disconnected;
}
