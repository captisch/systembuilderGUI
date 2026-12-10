using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace systembuilderGUI.Models;

public partial class ConfigItem : ObservableObject
{
    [ObservableProperty] private string? name;
    
    private string? _value;
    
    public string? Value
    {
        get => _value;
        set
        {
            Debug.WriteLine($"entry:\"{value}\"");
            var trimmedValue = value?.Trim();
            Debug.WriteLine($"after trim:\"{value}\"");
            var validtedValue = ValidateEntry(trimmedValue);
            Debug.WriteLine($"after validation:\"{validtedValue}\"");

            if (validtedValue != _value)
            {
                _value = validtedValue;
                Debug.WriteLine($"assigned after validation: private:\"{_value}\" public:\"{Value}\"");
                OnPropertyChanged();
            }
            else if (value != _value)
            {
                Debug.WriteLine($"Forcing UI update");
                OnPropertyChanged();
            }
        }
    }

    [ObservableProperty] private string? defaultValue;

    [ObservableProperty] private string? type;

    [ObservableProperty] private string? description;

    //Optional supplemental information, shown as a tooltip on the item (YAML key "tooltip"),
    //so that the description itself can stay short
    [ObservableProperty] private string? tooltip;

    [ObservableProperty] private bool? access;
    
    //If true, the item is reset to its default value whenever it becomes inaccessible (see EnableWhenAll),
    //so that no value of a disabled option ends up in the generated configuration.
    [ObservableProperty] private bool resetWhenDisabled;

    //Dependencies on other items, declared in the YAML definitions and applied by ConfigRules
    public List<ItemCondition>? EnabledWhen { get; set; }
    public OptionsRule? OptionsFrom { get; set; }

    public ObservableCollection<string?> Options { get; set; } = new ();
    
    private string ValidateEntry(string? entry)
     {
         switch (Type)
         {
             case "OpenString":
                 if (string.IsNullOrWhiteSpace(entry) && !string.IsNullOrWhiteSpace(DefaultValue)) entry = DefaultValue;
                 return entry;
             case "OptionList":
                 return entry;
             case "Integer":
                 if (int.TryParse(entry, NumberStyles.AllowExponent, CultureInfo.InvariantCulture, out int intValue))
                 {
                     Debug.WriteLine($"Parsed {entry} to {intValue}");
                     return entry;
                 }
                 else if (!string.IsNullOrWhiteSpace(DefaultValue))
                 {
                     return DefaultValue;
                 }
                 else return string.Empty;
             case "Boolean":
                 return entry;
             case "FilePath":
                 return entry;
             case "Enum":
                 return entry;
         }
         return string.Empty;
     }
   
    partial void OnDefaultValueChanged(string? oldValue, string? newValue)
    {
        if (string.IsNullOrWhiteSpace(Value) && !string.IsNullOrWhiteSpace(newValue))
        {
            Value = newValue;
        }
    }
    
    /*
     * The item is accessible only if all conditions are met. While a condition fails, the item takes the
     * ElseValue of that condition (the first failing one), or its default value if ResetWhenDisabled is set.
     */
    public void EnableWhenAll(params (ConfigItem Source, Func<string?, bool> Condition, string? ElseValue)[] conditions)
    {
        void Update()
        {
            var failed = conditions.Where(c => !c.Condition(c.Source.Value)).ToList();
            Access = failed.Count == 0;
            if (failed.Count == 0) return;
            if (failed[0].ElseValue is not null)
                Value = failed[0].ElseValue;
            else if (ResetWhenDisabled)
                Value = DefaultValue;
        }

        Update();

        foreach (var source in conditions.Select(c => c.Source).Distinct())
        {
            source.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(Value))
                    Update();
            };
        }
    }

    /*
     * The options are taken from optionsProvider whenever the value of source changes.
     * fallback chooses the new value if the current one is missing or not among the new options
     * (gets the new options; default: no value).
     */
    public void BindOptions(ConfigItem source,
        Func<string?, IEnumerable<string>> optionsProvider,
        Func<List<string>, string?>? fallback = null)
    {
        void Update()
        {
            var newOptions = optionsProvider(source.Value).ToList();

            Options.Clear();
            foreach (var o in newOptions)
                Options.Add(o);

            // If old value is no longer valid (or missing, when a fallback is given), reset
            if (fallback is not null && (Value is null || !newOptions.Contains(Value)))
                Value = fallback(newOptions);
            else if (Value is not null && !newOptions.Contains(Value))
                Value = null;
        }

        Update(); // Initial assignment

        source.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(Value))
                Update();
        };
    }
}