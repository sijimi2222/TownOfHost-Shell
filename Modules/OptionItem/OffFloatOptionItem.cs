namespace TownOfHost
{
    /// <summary>
    /// 「OFF / 0 / 刻み / … / 最大」の設定。0 と OFF を別に選べる。
    /// OFF は 0 の1つ手前(番号0)に置く。初期値は OFF
    /// </summary>
    public class OffFloatOptionItem : FloatOptionItem
    {
        public OffFloatOptionItem(int id, string name, TabGroup tab, float max, float step)
        : base(id, name, -step, tab, false, new FloatValueRule(-step, max, step)) { }

        public bool IsOff => CurrentValue == 0;

        public override string GetString() => IsOff ? Translator.GetString("ColoredOff") : base.GetString();
        public override string GetValueString(bool coloroff)
            => !IsOff ? base.GetValueString(coloroff) : coloroff ? Translator.GetString("ColoredOff") : "×";
    }
}
