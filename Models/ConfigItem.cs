using System;
using System.Collections.ObjectModel;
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
    
    [ObservableProperty] private string? dependsOn;

    //If true, the item is reset to its default value whenever it becomes inaccessible (see EnableWhen),
    //so that no value of a disabled option ends up in the generated configuration.
    [ObservableProperty] private bool resetWhenDisabled;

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
    
    //Method to control access depending on other config elements
    public void EnableWhen(ConfigItem source, Func<string?, bool> condition)
    {
        void Update()
        {
            Access = condition(source.Value);
            if (Access == false && ResetWhenDisabled)
                Value = DefaultValue;
        }

        // Set the initial state manually
        Update();

        source.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(Value))
                Update();
        };
    }
    //Experimental method to set Values based on other items
    public void SetValueOnCondition(ConfigItem source, Func<string?, bool> condition, string? value)
    {
        Value = value ?? string.Empty;
        source.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(Value) && condition(source.Value))
                Value = value;
        };
    }
    
    //Same as EnableWhen, but the item is only accessible if all conditions are met
    public void EnableWhenAll(params (ConfigItem Source, Func<string?, bool> Condition)[] conditions)
    {
        void Update()
        {
            Access = conditions.All(c => c.Condition(c.Source.Value));
            if (Access == false && ResetWhenDisabled)
                Value = DefaultValue;
        }

        Update();

        foreach (var (source, _) in conditions)
        {
            source.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(Value))
                    Update();
            };
        }
    }

    /*
     * fallback: chooses the new value if the current one is not among the new options
     * (gets the new options; default: no value).
     */
    public void OptionsFrom(ConfigItem source,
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