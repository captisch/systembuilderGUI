using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace systembuilderGUI.Models;

/*
 * Dependencies between config items, declared in the item definitions (YAML) instead of code:
 *
 *   enabledWhen : list of conditions on other items; the item is accessible only if all of them hold.
 *                 Each condition names an item and one or more tests of its value:
 *                   in      : [values]     the value is one of these
 *                   notIn   : [values]     the value is none of these
 *                   inTable : "<table>"    the value is listed in this option table (see OptionTables)
 *                 else : value the item takes while this condition fails (optional; without it, the item keeps
 *                        its value, or takes its default value if resetWhenDisabled is set).
 *
 *     enabledWhen : [{item: cpu_type, notIn: ["None"], else: "False"}]
 *
 *   optionsFrom : the options of an OptionList item come from an option table, looked up with the value of
 *                 another item. When the current value is not among the new options, fallback decides the new one:
 *                   default (or omitted) : the default value if it is an option, else the first option
 *                   first                : the first option
 *                   none                 : no value
 *                   any other text       : this value if it is an option, else as "default"
 *
 *     optionsFrom : {item: cpu_type, table: "options/cpu.yaml#cpu_variants"}
 *
 * Items may refer to items of any definition file (e.g. a DRAM option that depends on "device").
 */
public class ItemCondition
{
    public string? Item { get; set; }
    public List<string>? In { get; set; }
    public List<string>? NotIn { get; set; }
    public string? InTable { get; set; }
    public string? Else { get; set; }

    //An item without a value never meets a condition
    public bool IsMet(string? value) =>
        value is not null &&
        (In is null || In.Contains(value)) &&
        (NotIn is null || !NotIn.Contains(value)) &&
        (InTable is null || OptionTables.HasKey(InTable, value));
}

public class OptionsRule
{
    public string? Item { get; set; }
    public string? Table { get; set; }
    public string? Fallback { get; set; }
}

public static class ConfigRules
{
    public static void Apply(IReadOnlyList<ConfigItem> items)
    {
        ConfigItem Find(ConfigItem owner, string? name) =>
            items.FirstOrDefault(i => i.Name == name)
            ?? throw new InvalidDataException($"Config item '{owner.Name}' refers to unknown item '{name}'.");

        foreach (var item in items)
        {
            if (item.OptionsFrom is { } rule)
            {
                if (rule.Table is null)
                    throw new InvalidDataException($"Config item '{item.Name}': optionsFrom needs a table.");
                OptionTables.GetTable(rule.Table);    //fail early on a wrong reference
                item.BindOptions(Find(item, rule.Item), v => OptionTables.Lookup(rule.Table, v),
                    MakeFallback(item, rule.Fallback));
            }

            if (item.EnabledWhen is { Count: > 0 } conditions)
            {
                foreach (var c in conditions.Where(c => c.InTable is not null))
                    OptionTables.GetTable(c.InTable!);
                item.EnableWhenAll(conditions
                    .Select(c => (Find(item, c.Item), (Func<string?, bool>)c.IsMet, c.Else))
                    .ToArray());
            }
        }
    }

    private static Func<List<string>, string?> MakeFallback(ConfigItem item, string? fallback)
    {
        string? DefaultOrFirst(List<string> options) =>
            item.DefaultValue is not null && options.Contains(item.DefaultValue) ? item.DefaultValue : options.FirstOrDefault();

        return fallback switch
        {
            null or "default" => DefaultOrFirst,
            "first" => options => options.FirstOrDefault(),
            "none" => _ => null,
            _ => options => options.Contains(fallback) ? fallback : DefaultOrFirst(options),
        };
    }
}
