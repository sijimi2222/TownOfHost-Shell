using System;
using System.Collections.Generic;
using Hazel;
using TownOfHost.Modules;

namespace TownOfHost.Roles.Core;

/// <summary>福袋を配る役の共通部分。残りの数と、配った相手の印</summary>
public abstract class LuckyBagRole : NewYearRole
{
    protected int bagCount;
    readonly HashSet<byte> given = new();

    protected LuckyBagRole(SimpleRoleInfo info, PlayerControl player, Func<HasTask> hasTasks = null) : base(info, player, hasTasks) { }

    internal abstract LuckyBagResult Draw();
    internal virtual void BagKilled() { }

    /// <summary>福袋を渡す (ホスト)。渡せなかったら false</summary>
    protected bool GiveTo(PlayerControl target)
    {
        if (bagCount <= 0 || target == null || !target.IsAlive()) return false;
        if (LuckyBag.Has(target.PlayerId))
        {
            Notify(Player.PlayerId, GetString("LuckyBagHasOne"), LuckyBag.Color, 4f);
            return false;
        }
        bagCount--;
        given.Add(target.PlayerId);
        LuckyBag.Give(this, target.PlayerId);
        UtilsGameLog.AddGameLog("LuckyBag", string.Format(GetString("LuckyBagLog"), UtilsName.GetPlayerColor(Player, true), UtilsName.GetPlayerColor(target, true)));
        SyncState();
        return true;
    }
    internal void BagsEnded()
    {
        if (given.Count == 0) return;
        given.Clear();
        SyncState();
    }

    protected override void WriteState(MessageWriter writer)
    {
        writer.WritePacked(bagCount);
        writer.WritePacked(given.Count);
        foreach (var id in given) writer.Write(id);
    }
    protected override void ReadState(MessageReader reader)
    {
        bagCount = reader.ReadPackedInt32();
        given.Clear();
        for (int left = reader.ReadPackedInt32(); left > 0; left--) given.Add(reader.ReadByte());
    }

    public override string GetMark(PlayerControl seer, PlayerControl seen = null, bool isForMeeting = false)
    {
        seen ??= seer;
        return Is(seer) && given.Contains(seen.PlayerId) ? $"<color={LuckyBag.Color}>福</color>" : "";
    }
    public override string GetProgressText(bool comms = false, bool GameLog = false)
        => $"<color={(bagCount > 0 ? LuckyBag.Color : "#888888")}>({bagCount})</color>";
}
