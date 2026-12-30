using TownOfHost.Roles.Core;

namespace TownOfHost.Roles.Core
{
    public class SimpleRoleInfo { public Type ClassType; public CustomRoles RoleName; public TabGroup Tab; public int ConfigId; public OptionItem RoleOption; }
}
namespace TownOfHost.Roles.Core.Interfaces
{
    public interface IKiller { float CalculateKillCooldown() => RoleKillCooldownOption.Resolve(this, Options.DefaultKillCooldown); }
}
namespace TownOfHost
{
    public enum TabGroup { ImpostorRoles }
    public enum OptionFormat { None, Seconds }
    public static class Options { public static float DefaultKillCooldown = 25f; public static Dictionary<CustomRoles, OptionItem> CustomRoleSpawnChances = new(); }
    public static class Translator { public static string GetString(string key) => key; }
    public static class Logger { public static List<string> Warnings = new(); public static void Warn(string text, string tag) => Warnings.Add(text); }
    public class OptionItem
    {
        public static readonly List<OptionItem> AllOptions = new();
        public int Id, Value; public string Name; public OptionItem Parent; public CustomRoles ParentRole;
        public OptionItem(int id, string name, int value, TabGroup tab, bool single) { Id = id; Name = name; Value = value; AllOptions.Add(this); }
        public int CurrentValue => GetValue();
        public virtual int GetValue() => Value;
        public virtual void SetValue(int value, bool doSync = true) => Value = value;
        public virtual int GetInt() => Value;
        public virtual float GetFloat() => Value;
        public virtual string GetString() => "";
        public virtual string GetValueString(bool coloroff) => "";
        public string ApplyFormat(string value, bool coloroff = true) => value + "秒";
        public OptionItem SetParent(OptionItem parent) { Parent = parent; return this; }
        public OptionItem SetParentRole(CustomRoles role) { ParentRole = role; return this; }
        public OptionItem SetValueFormat(OptionFormat format) => this;
    }
}
