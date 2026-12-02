using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Avalonia.Platform;
using CommunityToolkit.Mvvm.ComponentModel;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace systembuilderGUI.Models;

/// <summary>
/// Configuration of the LiteEth standalone core generator (liteeth/gen.py).
/// Holds all options of the generator, makes sure only valid combinations can be selected, validates the
/// free-form values and reads / writes the YAML configuration file of the generator.
/// </summary>
public partial class LiteEthConfig : ObservableObject
{
    public const string DefinitionUri = "avares://systembuilderGUI/Assets/liteeth_definition.yaml";

    // PHYs of the generator ----------------------------------------------------------------------------------
    private static readonly string[] GenericPhys =
    [
        "LiteEthPHYMII", "LiteEthPHYRMII", "LiteEthPHY10BASET", "LiteEthPHYGMII", "LiteEthPHYGMIIMII", "LiteEthPHYXGMII"
    ];
    private static readonly string[] XilinxRgmiiPhys = ["LiteEthS6PHYRGMII", "LiteEthS7PHYRGMII", "LiteEthUSPHYRGMII"];
    private static readonly string[] LatticeRgmiiPhys = ["LiteEthECP5PHYRGMII"];
    private static readonly string[] A7BasexPhys = ["A7_1000BASEX", "A7_2500BASEX"];
    private static readonly string[] OtherBasexPhys =
    [
        "K7_1000BASEX", "K7_2500BASEX", "V7_1000BASEX", "V7_2500BASEX", "KU_1000BASEX", "KU_2500BASEX"
    ];
    private static readonly string[] UspBasexPhys =
    [
        "USP_GTH_1000BASEX", "USP_GTH_2500BASEX", "USP_GTY_1000BASEX", "USP_GTY_2500BASEX"
    ];
    private static readonly string[] BaserPhys =
    [
        "K7_GTX_5G_BASER", "K7_GTX_10G_BASER", "USP_GTH_5G_BASER", "USP_GTH_10G_BASER",
        "USP_GTY_5G_BASER", "USP_GTY_10G_BASER", "USP_GTY_25G_BASER"
    ];

    /// <summary>Line rate of each PHY in bit/s (used to warn about a too slow core clock).</summary>
    private static readonly Dictionary<string, double> PhyLineRates = new()
    {
        ["LiteEthPHYMII"] = 100e6, ["LiteEthPHYRMII"] = 100e6, ["LiteEthPHY10BASET"] = 10e6,
        ["LiteEthPHYGMII"] = 1e9, ["LiteEthPHYGMIIMII"] = 1e9, ["LiteEthPHYXGMII"] = 10e9,
        ["LiteEthS6PHYRGMII"] = 1e9, ["LiteEthS7PHYRGMII"] = 1e9, ["LiteEthUSPHYRGMII"] = 1e9,
        ["LiteEthECP5PHYRGMII"] = 1e9,
        ["A7_1000BASEX"] = 1e9, ["A7_2500BASEX"] = 2.5e9, ["K7_1000BASEX"] = 1e9, ["K7_2500BASEX"] = 2.5e9,
        ["V7_1000BASEX"] = 1e9, ["V7_2500BASEX"] = 2.5e9, ["KU_1000BASEX"] = 1e9, ["KU_2500BASEX"] = 2.5e9,
        ["USP_GTH_1000BASEX"] = 1e9, ["USP_GTH_2500BASEX"] = 2.5e9, ["USP_GTY_1000BASEX"] = 1e9,
        ["USP_GTY_2500BASEX"] = 2.5e9,
        ["K7_GTX_5G_BASER"] = 5e9, ["K7_GTX_10G_BASER"] = 10e9, ["USP_GTH_5G_BASER"] = 5e9,
        ["USP_GTH_10G_BASER"] = 10e9, ["USP_GTY_5G_BASER"] = 5e9, ["USP_GTY_10G_BASER"] = 10e9,
        ["USP_GTY_25G_BASER"] = 25e9,
    };

    /// <summary>Names of pins of the generated core. UDP ports must not use them as name.</summary>
    private static readonly HashSet<string> ReservedPortNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "sys_clock", "sys_reset", "mac_address", "ip_address", "interrupt", "dhcp", "mii_clocks", "mii",
        "rmii_clocks", "rmii", "baset", "gmii_clocks", "gmii", "rgmii_clocks", "rgmii", "sgmii_qpll", "sgmii",
        "baser_refclk", "baser", "xgmii", "wishbone", "bus", "mmap"
    };

    /// <summary>Items that are no key of the generator YAML.</summary>
    private static readonly HashSet<string> SpecialItems = ["core_name", "ethmac_origin"];

    /// <summary>Values that are written as quoted strings.</summary>
    private static readonly HashSet<string> QuotedKeys = ["device", "ip_address", "gateway_ip", "netmask"];

    private static readonly Regex IdentifierRegex = new("^[A-Za-z_][A-Za-z0-9_]*$", RegexOptions.Compiled);

    private readonly Dictionary<string, Func<bool>> _visibleWhen = new();
    private readonly Dictionary<string, Func<IReadOnlyList<string>>> _optionsFrom = new();
    private readonly Dictionary<string, Func<string?>> _preferredValue = new();
    private bool _suspendUpdates;

    public ObservableCollection<LiteEthConfigItem> Items { get; }
    public ObservableCollection<LiteEthConfigItem> PlatformItems { get; } = new();
    public ObservableCollection<LiteEthConfigItem> CoreItems { get; } = new();
    public ObservableCollection<LiteEthConfigItem> NetworkItems { get; } = new();
    public ObservableCollection<LiteEthUdpPort> UdpPorts { get; } = new();

    public ObservableCollection<string> Errors { get; } = new();
    public ObservableCollection<string> Warnings { get; } = new();

    [ObservableProperty] private string yamlPreview = string.Empty;
    [ObservableProperty] private bool isValid;
    [ObservableProperty] private bool isUdpCore;
    [ObservableProperty] private bool isMacCore;

    /// <summary>Raised after any value of the configuration changed (rules and validation are already updated).</summary>
    public event EventHandler? Changed;

    public LiteEthConfig() : this(null)
    {
    }

    /// <param name="definitionYaml">Item definitions. When null, the definitions are loaded from the assets.</param>
    public LiteEthConfig(string? definitionYaml)
    {
        Items = LoadDefinitions(definitionYaml ?? ReadAsset(DefinitionUri));

        foreach (var item in Items)
        {
            switch (item.Group)
            {
                case "Platform": PlatformItems.Add(item); break;
                case "Network": NetworkItems.Add(item); break;
                default: CoreItems.Add(item); break;
            }
            item.PropertyChanged += OnItemPropertyChanged;
        }

        UdpPorts.CollectionChanged += OnUdpPortsChanged;

        DefineRules();
        Update();
    }

    public LiteEthConfigItem this[string name] =>
        Items.FirstOrDefault(i => i.Name == name) ?? throw new KeyNotFoundException($"Unknown LiteEth option '{name}'.");

    public string CoreName => this["core_name"].Value ?? "liteeth_core";

    private string? V(string name) => this[name].Value;
    private bool B(string name) => this[name].IsTrue;
    private string Phy => V("phy") ?? string.Empty;

    // ---------------------------------------------------------------------------------------------------------
    // Item definitions
    // ---------------------------------------------------------------------------------------------------------

    private static string ReadAsset(string uri)
    {
        using var stream = AssetLoader.Open(new Uri(uri));
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static ObservableCollection<LiteEthConfigItem> LoadDefinitions(string yaml)
    {
        var deserializer = new DeserializerBuilder()
            .WithNamingConvention(CamelCaseNamingConvention.Instance)
            .Build();
        var items = deserializer.Deserialize<ObservableCollection<LiteEthConfigItem>>(yaml);
        foreach (var item in items.Where(i => string.IsNullOrWhiteSpace(i.Value) && !string.IsNullOrWhiteSpace(i.DefaultValue)))
            item.Value = item.DefaultValue;
        return items;
    }

    // ---------------------------------------------------------------------------------------------------------
    // Rules: which items are relevant and which values are allowed
    // ---------------------------------------------------------------------------------------------------------

    private bool IsRgmii => XilinxRgmiiPhys.Contains(Phy) || LatticeRgmiiPhys.Contains(Phy);
    private bool IsA7Basex => A7BasexPhys.Contains(Phy);
    private bool IsOtherBasex => OtherBasexPhys.Contains(Phy) || UspBasexPhys.Contains(Phy);
    private bool IsBaser => BaserPhys.Contains(Phy);
    private bool IsTransceiver => IsA7Basex || IsOtherBasex || IsBaser;
    private bool Is64BitPhy => IsBaser || Phy == "LiteEthPHYXGMII";
    private bool Udp => V("core") == "udp";
    private bool Mac => V("core") is "wishbone" or "axi-lite";

    private void DefineRules()
    {
        // Platform / PHY.
        _optionsFrom["phy"] = () => V("vendor") == "lattice"
            ? [.. GenericPhys, .. LatticeRgmiiPhys]
            : [.. GenericPhys, .. XilinxRgmiiPhys, .. A7BasexPhys, .. OtherBasexPhys, .. UspBasexPhys, .. BaserPhys];
        _preferredValue["phy"] = () => "LiteEthPHYMII";

        _optionsFrom["toolchain"] = () =>
        {
            if (V("vendor") == "lattice")
                return LatticeRgmiiPhys.Contains(Phy) ? ["diamond", "trellis"] : ["diamond", "trellis", "radiant"];
            if (Phy == "LiteEthS6PHYRGMII") return ["ise"];
            if (Phy == "LiteEthS7PHYRGMII") return ["vivado", "yosys+nextpnr", "openxc7"];
            if (GenericPhys.Contains(Phy)) return ["vivado", "ise", "yosys+nextpnr", "openxc7"];
            return ["vivado"]; // UltraScale(+) and transceiver based PHYs.
        };
        _preferredValue["toolchain"] = () => V("vendor") == "lattice" ? "diamond" : "vivado";

        foreach (var name in new[] { "phy_tx_delay", "phy_rx_delay", "phy_hw_init_reset" })
            _visibleWhen[name] = () => IsRgmii;
        _visibleWhen["phy_dynamic_link"] = () => Phy == "LiteEthECP5PHYRGMII";
        _visibleWhen["iodelay_clk_freq"] = () => Phy == "LiteEthUSPHYRGMII";
        _visibleWhen["usp"] = () => Phy == "LiteEthUSPHYRGMII";

        _visibleWhen["refclk_freq_a7"] = () => IsA7Basex;
        _visibleWhen["refclk_freq_sgmii"] = () => IsOtherBasex;
        _visibleWhen["refclk_freq_baser"] = () => IsBaser;
        foreach (var name in new[] { "qpll", "qpll_channel", "phy_tx_cm_type", "phy_tx_cm_buf_type", "phy_rx_cm_type", "phy_rx_cm_buf_type" })
            _visibleWhen[name] = () => IsA7Basex;
        _visibleWhen["refclk_from_fabric"] = () => UspBasexPhys.Contains(Phy);
        _visibleWhen["phy_tx_polarity"] = () => IsTransceiver;
        _visibleWhen["phy_rx_polarity"] = () => IsTransceiver;

        // Core.
        foreach (var name in new[] { "endianness", "nrxslots", "ntxslots", "full_memory_we", "ethmac_origin" })
            _visibleWhen[name] = () => Mac;
        _visibleWhen["data_width"] = () => Udp;
        _optionsFrom["data_width"] = () => Is64BitPhy
            ? LiteEthUdpPort.DataWidths.Where(w => int.Parse(w) >= 64).ToArray()
            : LiteEthUdpPort.DataWidths;
        _preferredValue["data_width"] = () => Phy == "USP_GTY_25G_BASER" ? "256" : Is64BitPhy ? "64" : "8";

        // Network (UDP core only).
        foreach (var item in NetworkItems)
            _visibleWhen[item.Name!] = () => Udp;
        _visibleWhen["ip_address"] = () => Udp && !B("dhcp");
        _visibleWhen["etherbone_port"] = () => Udp && B("etherbone");
        _visibleWhen["etherbone_buffer_depth"] = () => Udp && B("etherbone");
    }

    private void OnItemPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ConfigItem.Value) && !_suspendUpdates)
            Update();
    }

    private void OnUdpPortsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.OldItems is not null)
            foreach (LiteEthUdpPort port in e.OldItems)
                port.Changed -= OnUdpPortChanged;
        if (e.NewItems is not null)
            foreach (LiteEthUdpPort port in e.NewItems)
                port.Changed += OnUdpPortChanged;
        if (!_suspendUpdates)
            Update();
    }

    private void OnUdpPortChanged(object? sender, EventArgs e)
    {
        if (!_suspendUpdates)
            Update();
    }

    /// <summary>Applies the rules, validates the configuration and updates the YAML preview.</summary>
    public void Update()
    {
        var wasSuspended = _suspendUpdates;
        _suspendUpdates = true;
        try
        {
            // Options of an item depend on the values of other items: repeat until nothing changes.
            for (var pass = 0; pass < 5; pass++)
            {
                var changed = false;
                foreach (var item in Items)
                {
                    if (_optionsFrom.TryGetValue(item.Name!, out var options))
                        changed |= SetOptions(item, options(),
                            _preferredValue.TryGetValue(item.Name!, out var p) ? p() : item.DefaultValue);
                    else if (item.Type == "OptionList" && item.Options.Count > 0 && !item.Options.Contains(item.Value))
                    {
                        item.Value = item.DefaultValue;
                        changed = true;
                    }
                }
                if (!changed) break;
            }

            foreach (var item in Items)
                item.IsVisible = !_visibleWhen.TryGetValue(item.Name!, out var visible) || visible();

            IsUdpCore = Udp;
            IsMacCore = Mac;
        }
        finally
        {
            _suspendUpdates = wasSuspended;
        }

        if (_suspendUpdates) return;
        Validate();
        YamlPreview = ToYaml();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <returns>true if the value of the item changed.</returns>
    private static bool SetOptions(ConfigItem item, IReadOnlyList<string> options, string? preferred)
    {
        var oldValue = item.Value;
        if (!item.Options.SequenceEqual(options))
        {
            item.Options.Clear(); // A bound ComboBox may reset the value here, it is restored below.
            foreach (var option in options)
                item.Options.Add(option);
        }

        string? newValue = oldValue;
        if (oldValue is null || !options.Contains(oldValue))
            newValue = preferred is not null && options.Contains(preferred) ? preferred : options.FirstOrDefault();

        if (item.Value != newValue)
            item.Value = newValue;
        return oldValue != newValue;
    }

    // ---------------------------------------------------------------------------------------------------------
    // UDP ports
    // ---------------------------------------------------------------------------------------------------------

    public LiteEthUdpPort AddUdpPort()
    {
        var index = 0;
        while (UdpPorts.Any(p => p.Name == $"udp{index}")) index++;
        var port = new LiteEthUdpPort($"udp{index}");
        // Default to the datapath width of the core.
        port.DataWidth.Value = V("data_width");
        UdpPorts.Add(port);
        return port;
    }

    public void RemoveUdpPort(LiteEthUdpPort port) => UdpPorts.Remove(port);

    // ---------------------------------------------------------------------------------------------------------
    // Reset
    // ---------------------------------------------------------------------------------------------------------

    public void ResetToDefaults()
    {
        _suspendUpdates = true;
        try
        {
            foreach (var item in Items)
                item.Value = item.DefaultValue ?? string.Empty;
            UdpPorts.Clear();
        }
        finally
        {
            _suspendUpdates = false;
        }
        Update();
    }

    // ---------------------------------------------------------------------------------------------------------
    // Validation
    // ---------------------------------------------------------------------------------------------------------

    public void Validate()
    {
        var errors = new List<string>();
        var warnings = new List<string>();

        // Platform / PHY.
        if (!TryParseNumber(V("clk_freq"), out var clkFreq) || clkFreq <= 0)
            errors.Add("System clock frequency must be a positive number in Hz (e.g. 100e6).");
        else if (Phy == "LiteEthPHY10BASET" && (clkFreq < 60e6 || Math.Abs(clkFreq / 20e6 - Math.Round(clkFreq / 20e6)) > 1e-9))
            errors.Add("10BASE-T requires a system clock frequency that is a multiple of 20 MHz and at least 60 MHz.");

        foreach (var name in new[] { "phy_tx_delay", "phy_rx_delay" })
        {
            var item = this[name];
            if (!item.IsVisible) continue;
            if (!TryParseNumber(item.Value, out var delay) || delay < 0)
                errors.Add($"{item.Description} must be a number >= 0 in seconds (e.g. 2e-9).");
            else if (delay > 10e-9)
                warnings.Add($"{item.Description} is {delay:g3} s. The value is in seconds, typical values are 0 or 2e-9.");
        }

        foreach (var name in new[] { "iodelay_clk_freq", "refclk_freq_baser" })
        {
            var item = this[name];
            if (item.IsVisible && (!TryParseNumber(item.Value, out var f) || f <= 0))
                errors.Add($"{item.Description} must be a positive number in Hz.");
        }
        var sgmiiRefclk = this["refclk_freq_sgmii"];
        if (sgmiiRefclk.IsVisible && !sgmiiRefclk.IsEmpty && (!TryParseNumber(sgmiiRefclk.Value, out var rf) || rf <= 0))
            errors.Add("Transceiver reference clock must be empty or a positive number in Hz.");

        // Some toolchains parse the part number, and the GMII PHYs need the device specific DDR primitives.
        if (string.IsNullOrWhiteSpace(V("device")))
        {
            if (V("toolchain") is "trellis" or "radiant")
                errors.Add($"The {V("toolchain")} toolchain requires the FPGA device (e.g. LFE5U-25F-6BG256C).");
            else if (Phy is "LiteEthPHYGMII" or "LiteEthPHYGMIIMII")
                errors.Add("The GMII PHYs require the FPGA device (e.g. xc7a35ticsg324-1L) to select the DDR output primitives.");
        }

        // Core.
        if (!IdentifierRegex.IsMatch(V("core_name") ?? string.Empty))
            errors.Add("Core name must be a valid Verilog identifier (letters, digits and '_', not starting with a digit).");

        if (Mac)
        {
            foreach (var name in new[] { "nrxslots", "ntxslots" })
                RequireInteger(errors, this[name], 1, 1024);
            var origin = this["ethmac_origin"];
            if (!origin.IsEmpty && (!TryParseInteger(origin.Value, out var o) || o < 0 || o > 0xFFFFFFFFL))
                errors.Add("MAC base address must be empty or a 32 bit address (e.g. 0x50000000).");
        }

        foreach (var name in new[] { "tx_cdc_depth", "rx_cdc_depth" })
            RequireInteger(errors, this[name], 2, 1 << 20);
        var mtu = this["eth_mtu"];
        if (!mtu.IsEmpty)
            RequireInteger(errors, mtu, 64, 65535);

        // Network / UDP.
        if (Udp)
        {
            var mac = this["mac_address"];
            if (!mac.IsEmpty)
            {
                if (!TryParseMacAddress(mac.Value, out var macValue))
                    errors.Add("MAC address must be empty, a 48 bit number (e.g. 0x10e2d5000000) or of the form 10:e2:d5:00:00:00.");
                else if (((macValue >> 40) & 1) == 1)
                    warnings.Add("The MAC address is a multicast address (lowest bit of the first byte set).");
            }

            foreach (var name in new[] { "ip_address", "gateway_ip", "netmask" })
            {
                var item = this[name];
                if (item.IsVisible && !item.IsEmpty && !IsIpAddress(item.Value))
                    errors.Add($"{item.Description?.Replace(" (optional)", "")} must be an IPv4 address (e.g. 192.168.1.50).");
            }

            RequireInteger(errors, this["icmp_fifo_depth"], 1, 1 << 20);
            if (B("etherbone"))
            {
                RequireInteger(errors, this["etherbone_port"], 1, 65535);
                RequireInteger(errors, this["etherbone_buffer_depth"], 1, 1 << 16);
            }

            ValidateUdpPorts(errors);

            if (UdpPorts.Count == 0 && !B("etherbone"))
                warnings.Add("The UDP core has no UDP ports and no Etherbone: it only answers ARP and ping requests.");
        }
        else if (UdpPorts.Count > 0)
        {
            warnings.Add("UDP ports are only generated for the 'udp' core type and are ignored.");
        }

        // Throughput.
        if (clkFreq > 0 && PhyLineRates.TryGetValue(Phy, out var lineRate))
        {
            var width = Udp && TryParseInteger(V("data_width"), out var w) ? w : 32;
            if (clkFreq * width < lineRate)
                warnings.Add(string.Create(CultureInfo.InvariantCulture,
                    $"{clkFreq / 1e6:g4} MHz x {width} bit = {clkFreq * width / 1e9:g3} Gbit/s is below the " +
                    $"line rate of the PHY ({lineRate / 1e9:g3} Gbit/s). Increase the clock or the data width for full rate."));
        }

        Replace(Errors, errors);
        Replace(Warnings, warnings);
        IsValid = errors.Count == 0;
    }

    private void ValidateUdpPorts(List<string> errors)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var udpPorts = new Dictionary<long, string>();
        if (B("etherbone") && TryParseInteger(V("etherbone_port"), out var ebPort))
            udpPorts[ebPort] = "Etherbone";
        if (B("dhcp"))
            udpPorts[68] = "DHCP";

        foreach (var port in UdpPorts)
        {
            var name = port.Name;
            var label = string.IsNullOrWhiteSpace(name) ? "UDP port" : $"UDP port '{name}'";
            if (!IdentifierRegex.IsMatch(name))
                errors.Add($"{label}: the name must be a valid identifier.");
            else if (ReservedPortNames.Contains(name))
                errors.Add($"{label}: the name is already used by other pins of the core.");
            else if (!names.Add(name))
                errors.Add($"{label}: the name is used more than once.");

            if (!port.IsStreamer) continue;

            if (port.StaticParams.IsTrue)
            {
                if (!IsIpAddress(port.IpAddress.Value))
                    errors.Add($"{label}: the remote IP address must be an IPv4 address.");
                if (!TryParseInteger(port.UdpPort.Value, out var number) || number < 0 || number > 65535)
                    errors.Add($"{label}: the UDP port must be a number between 0 and 65535.");
                else if (udpPorts.TryGetValue(number, out var other))
                    errors.Add($"{label}: UDP port {number} is already used by {other}.");
                else
                    udpPorts[number] = label;
            }

            RequireInteger(errors, port.TxFifoDepth, 0, 1 << 20, label);
            RequireInteger(errors, port.RxFifoDepth, 0, 1 << 20, label);
            if (!port.TxMaxPacketLength.IsEmpty)
                RequireInteger(errors, port.TxMaxPacketLength, 1, 65535, label);
        }
    }

    private static void RequireInteger(List<string> errors, ConfigItem item, long min, long max, string? prefix = null)
    {
        if (!TryParseInteger(item.Value, out var value) || value < min || value > max)
            errors.Add($"{(prefix is null ? "" : prefix + ": ")}{item.Description} must be an integer between {min} and {max}.");
    }

    private static void Replace(ObservableCollection<string> target, List<string> source)
    {
        if (target.SequenceEqual(source)) return;
        target.Clear();
        foreach (var s in source) target.Add(s);
    }

    // ---------------------------------------------------------------------------------------------------------
    // Parsing helpers
    // ---------------------------------------------------------------------------------------------------------

    public static bool TryParseNumber(string? text, out double value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(text)) return false;
        text = text.Trim().Replace("_", "");
        if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            var ok = long.TryParse(text[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var hex);
            value = hex;
            return ok;
        }
        return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
               && !double.IsNaN(value) && !double.IsInfinity(value);
    }

    public static bool TryParseInteger(string? text, out long value)
    {
        value = 0;
        if (!TryParseNumber(text, out var d) || Math.Abs(d - Math.Round(d)) > 1e-9 || Math.Abs(d) > long.MaxValue / 2.0)
            return false;
        value = (long)Math.Round(d);
        return true;
    }

    public static bool TryParseMacAddress(string? text, out long value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(text)) return false;
        text = text.Trim();
        var parts = text.Split(':', '-');
        if (parts.Length == 6)
        {
            foreach (var part in parts)
            {
                if (part.Length is < 1 or > 2 ||
                    !byte.TryParse(part, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var b))
                    return false;
                value = (value << 8) | b;
            }
            return true;
        }
        return TryParseInteger(text, out value) && value >= 0 && value < (1L << 48);
    }

    public static bool IsIpAddress(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        var parts = text.Trim().Split('.');
        return parts.Length == 4 && parts.All(p =>
            p.Length is > 0 and <= 3 && p.All(char.IsAsciiDigit) && int.Parse(p, CultureInfo.InvariantCulture) <= 255);
    }

    // ---------------------------------------------------------------------------------------------------------
    // YAML output (input of liteeth/gen.py)
    // ---------------------------------------------------------------------------------------------------------

    public string ToYaml()
    {
        var sb = new StringBuilder();
        sb.AppendLine("# LiteEth standalone core configuration, generated by the SystemBuilder GUI.");
        sb.AppendLine($"# Generate the core with: python3 -m liteeth.gen <this file> --name {CoreName}");
        sb.AppendLine();

        void Section(string title, IEnumerable<LiteEthConfigItem> items)
        {
            var lines = items
                .Where(i => i.IsVisible && !SpecialItems.Contains(i.Name!) && !(i.Optional && i.IsEmpty))
                .Select(i => (Key: i.YamlKey, Value: FormatValue(i)))
                .ToList();
            if (lines.Count == 0) return;
            sb.AppendLine($"# {title} ".PadRight(100, '-'));
            var width = lines.Max(l => l.Key.Length);
            foreach (var (key, value) in lines)
                sb.AppendLine($"{key.PadRight(width)} : {value}");
            sb.AppendLine();
        }

        Section("PHY", PlatformItems);
        Section("Core", CoreItems);
        Section("Network", NetworkItems);

        if (Udp && UdpPorts.Count > 0)
        {
            sb.AppendLine("# UDP Ports ".PadRight(100, '-'));
            sb.AppendLine("udp_ports:");
            foreach (var port in UdpPorts)
            {
                sb.AppendLine($"  {Quote(port.Name)}:");
                sb.AppendLine($"    mode       : {port.Mode.Value}");
                sb.AppendLine($"    data_width : {port.DataWidth.Value}");
                if (!port.IsStreamer) continue;
                if (port.StaticParams.IsTrue)
                {
                    sb.AppendLine($"    ip_address : {Quote(port.IpAddress.Value)}");
                    sb.AppendLine($"    udp_port   : {FormatInteger(port.UdpPort.Value)}");
                }
                sb.AppendLine($"    tx_fifo_depth : {FormatInteger(port.TxFifoDepth.Value)}");
                sb.AppendLine($"    rx_fifo_depth : {FormatInteger(port.RxFifoDepth.Value)}");
                if (!port.TxMaxPacketLength.IsEmpty)
                    sb.AppendLine($"    tx_max_packet_length : {FormatInteger(port.TxMaxPacketLength.Value)}");
                sb.AppendLine($"    with_tkeep : {(port.WithTkeep.IsTrue ? "True" : "False")}");
            }
            sb.AppendLine();
        }

        var origin = this["ethmac_origin"];
        if (origin.IsVisible && !origin.IsEmpty && TryParseInteger(origin.Value, out var originValue))
        {
            sb.AppendLine("# SoC ".PadRight(100, '-'));
            sb.AppendLine("soc:");
            sb.AppendLine("  mem_map:");
            sb.AppendLine($"    ethmac: 0x{originValue:x8}");
        }

        return sb.ToString();
    }

    private static string FormatValue(LiteEthConfigItem item)
    {
        var value = item.Value?.Trim() ?? string.Empty;
        if (item.Type == "Boolean")
            return item.IsTrue ? "True" : "False";
        if (item.Type == "Integer")
            return FormatInteger(value);
        if (item.Name == "mac_address" && TryParseMacAddress(value, out var mac))
            return $"0x{mac:x12}";
        if (QuotedKeys.Contains(item.YamlKey))
            return Quote(value);
        return value;
    }

    private static string FormatInteger(string? value) =>
        TryParseInteger(value, out var i) ? i.ToString(CultureInfo.InvariantCulture) : value ?? string.Empty;

    private static string Quote(string? value) =>
        "\"" + (value ?? string.Empty).Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";

    // ---------------------------------------------------------------------------------------------------------
    // YAML input (existing gen.py configuration, e.g. one of the LiteEth examples)
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>Loads a configuration file of liteeth/gen.py.</summary>
    /// <returns>Messages about entries that could not be taken over.</returns>
    public List<string> LoadFromYaml(string yaml)
    {
        var messages = new List<string>();
        var deserializer = new DeserializerBuilder().Build();
        var config = deserializer.Deserialize<Dictionary<string, object?>>(yaml)
                     ?? throw new InvalidDataException("The file contains no configuration.");

        _suspendUpdates = true;
        try
        {
            foreach (var item in Items)
                item.Value = item.DefaultValue ?? string.Empty;
            UdpPorts.Clear();

            // Values that decide about the other options first.
            foreach (var key in new[] { "vendor", "phy", "toolchain", "core" })
            {
                if (config.TryGetValue(key, out var value))
                {
                    var text = Scalar(value);
                    var item = this[key];
                    if (key != "vendor") ApplyRulesOnly();
                    if (item.Options.Count > 0 && !item.Options.Contains(text))
                        messages.Add($"'{key}: {text}' is not supported for this configuration, using '{item.Value}'.");
                    else
                        item.Value = text;
                }
            }
            ApplyRulesOnly();

            foreach (var (key, value) in config)
            {
                switch (key)
                {
                    case "vendor" or "phy" or "toolchain" or "core":
                        continue;
                    case "udp_ports":
                        LoadUdpPorts(value, messages);
                        continue;
                    case "soc":
                        LoadSoc(value, messages);
                        continue;
                    case "phy_fec":
                        // The generator only accepts 'none' (the default), so the option is not shown.
                        if (Scalar(value) != "none")
                            messages.Add($"'phy_fec: {Scalar(value)}' is not supported by the generator, 'none' is used.");
                        continue;
                }

                var candidates = Items.Where(i => i.YamlKey == key && !SpecialItems.Contains(i.Name!)).ToList();
                var target = candidates.FirstOrDefault(i => i.IsVisible) ?? candidates.FirstOrDefault();
                if (target is null)
                {
                    messages.Add($"Unknown option '{key}' is ignored.");
                    continue;
                }
                if (!target.IsVisible)
                    messages.Add($"Option '{key}' is not used by this configuration and is ignored.");
                SetItemValue(target, Scalar(value));
                ApplyRulesOnly();
            }
        }
        finally
        {
            _suspendUpdates = false;
        }
        Update();
        return messages;
    }

    private void ApplyRulesOnly()
    {
        // Update() does not validate while updates are suspended.
        Update();
    }

    private static void SetItemValue(ConfigItem item, string? text)
    {
        if (item.Type == "Boolean")
        {
            item.Value = bool.TryParse(text, out var b) ? (b ? "True" : "False") : item.DefaultValue;
            return;
        }
        if (item.Type == "OptionList" && item.Options.Count > 0 && !item.Options.Contains(text))
        {
            // Accept numerically equal values (e.g. 156250000 for 156.25e6).
            if (TryParseNumber(text, out var number))
            {
                var match = item.Options.FirstOrDefault(o => TryParseNumber(o, out var n) && Math.Abs(n - number) < 1e-6 * Math.Max(1, Math.Abs(n)));
                if (match is not null) text = match;
            }
        }
        item.Value = text;
    }

    private void LoadUdpPorts(object? value, List<string> messages)
    {
        if (value is not Dictionary<object, object> ports)
        {
            messages.Add("'udp_ports' has an unexpected format and is ignored.");
            return;
        }
        foreach (var (nameObj, cfgObj) in ports)
        {
            var port = new LiteEthUdpPort(nameObj.ToString() ?? "udp");
            if (cfgObj is Dictionary<object, object> cfg)
            {
                foreach (var (kObj, v) in cfg)
                {
                    var k = kObj.ToString();
                    var text = Scalar(v);
                    switch (k)
                    {
                        case "mode": SetItemValue(port.Mode, text); break;
                        case "data_width": SetItemValue(port.DataWidth, text); break;
                        case "ip_address":
                            port.StaticParams.Value = "True";
                            port.IpAddress.Value = text;
                            break;
                        case "udp_port": port.UdpPort.Value = text; break;
                        case "tx_fifo_depth": port.TxFifoDepth.Value = text; break;
                        case "rx_fifo_depth": port.RxFifoDepth.Value = text; break;
                        case "tx_max_packet_length": port.TxMaxPacketLength.Value = text; break;
                        case "with_tkeep" or "tkeep": SetItemValue(port.WithTkeep, text); break;
                        default:
                            messages.Add($"Option '{k}' of UDP port '{port.Name}' is not used by the generator and is ignored.");
                            break;
                    }
                }
                if (port.StaticParams.IsTrue && !cfg.ContainsKey("udp_port"))
                    messages.Add($"UDP port '{port.Name}' has a fixed IP address but no 'udp_port'.");
            }
            UdpPorts.Add(port);
        }
    }

    private void LoadSoc(object? value, List<string> messages)
    {
        if (value is not Dictionary<object, object> soc)
        {
            messages.Add("'soc' has an unexpected format and is ignored.");
            return;
        }
        foreach (var (kObj, v) in soc)
        {
            if (kObj.ToString() == "mem_map" && v is Dictionary<object, object> memMap)
            {
                foreach (var (region, origin) in memMap)
                {
                    if (region.ToString() == "ethmac")
                        this["ethmac_origin"].Value = Scalar(origin);
                    else
                        messages.Add($"Memory region 'soc: mem_map: {region}' is not supported by the GUI and is ignored.");
                }
            }
            else
            {
                messages.Add($"SoC option 'soc: {kObj}' is not supported by the GUI and is ignored.");
            }
        }
    }

    private static string? Scalar(object? value) => value switch
    {
        null => null,
        string s => s,
        _ => value.ToString()
    };
}
