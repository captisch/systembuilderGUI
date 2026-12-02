using CommunityToolkit.Mvvm.ComponentModel;

namespace systembuilderGUI.Models;

/// <summary>
/// A <see cref="ConfigItem"/> of an IP core generator (e.g. LiteEth). Adds what is needed to only show the
/// items that are relevant for the current combination of values and to map items to the YAML keys of the
/// generator script. The existing data templates for <see cref="ConfigItem"/> are used to display it.
/// </summary>
public partial class LiteEthConfigItem : ConfigItem
{
    /// <summary>Sub-tab the item is shown in.</summary>
    [ObservableProperty] private string? group;

    /// <summary>YAML key of the generator script. Defaults to <see cref="ConfigItem.Name"/>.</summary>
    [ObservableProperty] private string? key;

    /// <summary>Tool tip text.</summary>
    [ObservableProperty] private string? help;

    /// <summary>The key is left out of the generated YAML when the value is empty.</summary>
    [ObservableProperty] private bool optional;

    /// <summary>Whether the item is relevant for the current configuration.</summary>
    [ObservableProperty] private bool isVisible = true;

    public string YamlKey => string.IsNullOrWhiteSpace(Key) ? Name ?? string.Empty : Key;

    public bool IsTrue => bool.TryParse(Value, out var b) && b;

    public bool IsEmpty => string.IsNullOrWhiteSpace(Value);

    public static LiteEthConfigItem Create(string name, string description, string type, string? defaultValue,
        string? help = null, bool optional = false, IEnumerable<string>? options = null)
    {
        // Type first: the default value is validated against the type.
        var item = new LiteEthConfigItem
        {
            Name = name,
            Description = description,
            Type = type,
            Help = help,
            Optional = optional,
            Access = true,
        };
        if (options is not null)
            foreach (var option in options)
                item.Options.Add(option);
        item.DefaultValue = defaultValue;
        if (string.IsNullOrWhiteSpace(item.Value) && !string.IsNullOrWhiteSpace(defaultValue))
            item.Value = defaultValue;
        return item;
    }
}
