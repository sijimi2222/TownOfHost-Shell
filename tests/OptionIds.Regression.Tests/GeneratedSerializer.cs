using System;using System.Linq;using System.Collections.Generic;using System.Text;using TownOfHost.Modules;namespace TownOfHost{public static class OptionSerializer {
public static string GenerateModOptionsString()
    {
        var builder = new StringBuilder(1024);
        var options = OptionItem.AllOptions.Where(option => option is not PresetOptionItem).OrderBy(option => option.Id);
        var lastId = 0;
        foreach (var option in options)
        {
            var value = option.GetValue();
            // 初期値が0番でない項目は、0番でも書く。書いていない項目は、読み込む時に初期値になる
            if (!OptionDefaults.MustWrite(option, value))
            {
                continue;
            }
            var idDelta = option.Id - lastId;
            builder.Append(idDelta == 1 ? "" : Base62.ToBase62(idDelta)).Append(',').Append(value == 1 ? "" : Base62.ToBase62(value)).Append('!');
            lastId = option.Id;
        }
        builder.Append(Base62.ToBase62(OptionDefaults.MarkerId - lastId)).Append(',').Append('!');
        return builder.ToString();
    }
public static void LoadModOptionsString(string source)
    {
        var modOptions = source.Split('!', StringSplitOptions.RemoveEmptyEntries);
        var parsedModOptions = new Dictionary<int, int>(modOptions.Length);
        var lastId = 0;
        foreach (var modOption in modOptions)
        {
            var split = modOption.Split(',');
            var idDelta = split[0] == "" ? 1 : Base62.ToInt(split[0]);
            lastId += idDelta;
            var value = split[1] == "" ? 1 : Base62.ToInt(split[1]);
            parsedModOptions[lastId] = value;
        }
        var marked = parsedModOptions.ContainsKey(OptionDefaults.MarkerId);
        var written = OptionDefaults.RolesIn(parsedModOptions);
        foreach (var option in OptionItem.AllOptions)
        {
            if (option is PresetOptionItem)
            {
                continue;
            }
            var optionvalue = parsedModOptions.TryGetValue(option.Id, out var value) ? value
                : OptionDefaults.MissingValue(option, marked, written);
            if (option.GetValue() == optionvalue) continue;
            option.SetValue(optionvalue, false);
        }
        Options.ResetEmptyGameModes();
        OptionItem.SyncAllOptions();
    }
}}