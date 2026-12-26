using System.Collections.Generic;

namespace TownOfHost.Modules;

/// <summary>1フレームの間に決まった絵の変更をためる列。同じ絵の変更は最後の1つだけ残し、まとめて送れるようにする</summary>
internal sealed class ClientDrawQueue
{
    internal enum Op : byte { Show, Move, Remove }
    internal readonly record struct Command(Op Op, ushort Id, ClientLook Look, float X, float Y);

    private readonly List<Command> commands = new();
    internal int Count => commands.Count;

    internal void Show(ushort id, ClientLook look, float x, float y) => Replace(new(Op.Show, id, look, x, y));

    internal void Move(ushort id, float x, float y)
    {
        int at = commands.FindIndex(c => c.Id == id);
        if (at < 0) commands.Add(new(Op.Move, id, default, x, y));
        else if (commands[at].Op != Op.Remove) commands[at] = commands[at] with { X = x, Y = y };
    }

    internal void Remove(ushort id) => Replace(new(Op.Remove, id, default, 0f, 0f));

    private void Replace(Command command)
    {
        commands.RemoveAll(c => c.Id == command.Id);
        commands.Add(command);
    }

    /// <summary>先頭から最大 max 個を取り出す</summary>
    internal Command[] Take(int max)
    {
        var taken = commands.GetRange(0, System.Math.Min(max, commands.Count)).ToArray();
        commands.RemoveRange(0, taken.Length);
        return taken;
    }

    internal void Clear() => commands.Clear();
}
