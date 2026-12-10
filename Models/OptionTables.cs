using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Avalonia.Platform;
using YamlDotNet.Serialization;

namespace systembuilderGUI.Models;

/*
 * Option tables: lists of options that depend on the value of another config item, e.g. the CPU variants
 * of each CPU type. They are kept in YAML files in Assets/options, apart from the item definitions,
 * and referenced from them as "<file>#<table>", relative to Assets, e.g. "options/cpu.yaml#cpu_variants".
 *
 * File format: tables at the top level, each one maps a value of the source item to a list of options.
 * The key "*" is used for all values that are not listed.
 *
 *   cpu_variants:
 *     vexriscv: [standard, minimal, lite]
 *     "*":      [standard]
 */
public static class OptionTables
{
    private const string AssetRoot = "avares://systembuilderGUI/Assets/";
    private const string AnyKey = "*";

    //file -> table -> key -> options. Files are read once.
    private static readonly Dictionary<string, Dictionary<string, Dictionary<string, List<string>>>> Files = new();

    //Options for the given value of the source item; empty if the table has neither the value nor "*"
    public static IReadOnlyList<string> Lookup(string reference, string? key)
    {
        var table = GetTable(reference);
        if (key is not null && table.TryGetValue(key, out var options)) return options;
        return table.TryGetValue(AnyKey, out var anyOptions) ? anyOptions : [];
    }

    //True if the table lists the value explicitly ("*" does not count)
    public static bool HasKey(string reference, string? key) =>
        key is not null && key != AnyKey && GetTable(reference).ContainsKey(key);

    public static IReadOnlyDictionary<string, List<string>> GetTable(string reference)
    {
        var parts = reference.Split('#');
        if (parts.Length != 2 || parts[0].Length == 0 || parts[1].Length == 0)
            throw new InvalidDataException($"Invalid option table reference '{reference}', expected '<file>#<table>'.");
        var (file, tableName) = (parts[0], parts[1]);

        if (!Files.TryGetValue(file, out var tables))
        {
            tables = Load(file);
            Files[file] = tables;
        }
        return tables.TryGetValue(tableName, out var table)
            ? table
            : throw new InvalidDataException($"Option table '{tableName}' not found in {file}.");
    }

    private static Dictionary<string, Dictionary<string, List<string>>> Load(string file)
    {
        using var stream = AssetLoader.Open(new Uri(AssetRoot + file));
        using var reader = new StreamReader(stream);
        var tables = new DeserializerBuilder().Build()
            .Deserialize<Dictionary<string, Dictionary<string, List<string>?>?>>(reader);

        //Empty tables/lists ("eth_phys:" or "Generic: []") are allowed
        return (tables ?? new()).ToDictionary(
            t => t.Key,
            t => (t.Value ?? new()).ToDictionary(e => e.Key, e => e.Value ?? new List<string>()));
    }
}
