using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace systembuilderGUI.Models;

/// <summary>
/// One entry of the <c>udp_ports</c> section of the LiteEth generator configuration.
/// </summary>
public partial class LiteEthUdpPort : ObservableObject
{
    public static readonly string[] DataWidths = ["8", "16", "32", "64", "128", "256", "512"];

    public LiteEthConfigItem PortName { get; }
    public LiteEthConfigItem Mode { get; }
    public LiteEthConfigItem DataWidth { get; }
    public LiteEthConfigItem StaticParams { get; }
    public LiteEthConfigItem IpAddress { get; }
    public LiteEthConfigItem UdpPort { get; }
    public LiteEthConfigItem TxFifoDepth { get; }
    public LiteEthConfigItem RxFifoDepth { get; }
    public LiteEthConfigItem TxMaxPacketLength { get; }
    public LiteEthConfigItem WithTkeep { get; }

    public ObservableCollection<LiteEthConfigItem> Items { get; } = new();

    /// <summary>Raised when any value of the port changes.</summary>
    public event EventHandler? Changed;

    public LiteEthUdpPort(string name)
    {
        PortName = LiteEthConfigItem.Create("name", "Port name", "OpenString", name,
            "Name of the port. The pins of the port are prefixed with this name (e.g. udp0_sink_data).");
        Mode = LiteEthConfigItem.Create("mode", "Mode", "OptionList", "streamer",
            "streamer: FIFO buffered port for one UDP port / IP address. raw: direct access to the UDP crossbar " +
            "with the full UDP header, packets must be sent without stalls.",
            options: ["streamer", "raw"]);
        DataWidth = LiteEthConfigItem.Create("data_width", "Data width (bits)", "OptionList", "8",
            "Width of the sink/source data of the port.", options: DataWidths);
        StaticParams = LiteEthConfigItem.Create("static_params", "Fixed IP address / UDP port", "Boolean", "False",
            "Fix the remote IP address and the UDP port in the core. Otherwise they are inputs of the core " +
            "(<name>_ip_address, <name>_udp_port).");
        IpAddress = LiteEthConfigItem.Create("ip_address", "Remote IP address", "OpenString", null,
            "IP address packets are sent to, e.g. 192.168.1.100.");
        UdpPort = LiteEthConfigItem.Create("udp_port", "UDP port", "Integer", "2000",
            "UDP port the port listens on and sends to.");
        TxFifoDepth = LiteEthConfigItem.Create("tx_fifo_depth", "TX FIFO depth (words)", "Integer", "64",
            "Depth of the transmit FIFO in words.");
        RxFifoDepth = LiteEthConfigItem.Create("rx_fifo_depth", "RX FIFO depth (words)", "Integer", "64",
            "Depth of the receive FIFO in words.");
        TxMaxPacketLength = LiteEthConfigItem.Create("tx_max_packet_length", "TX max. packet length (bytes, optional)",
            "Integer", null,
            "Packets not closed by last are split at this length instead of the TX FIFO depth.", optional: true);
        WithTkeep = LiteEthConfigItem.Create("with_tkeep", "Byte enables (tkeep)", "Boolean", "True",
            "Expose sink_keep/source_keep (AXI-Stream tkeep) pins for byte granular packet lengths.");

        foreach (var item in new[]
                 {
                     PortName, Mode, DataWidth, StaticParams, IpAddress, UdpPort,
                     TxFifoDepth, RxFifoDepth, TxMaxPacketLength, WithTkeep
                 })
        {
            Items.Add(item);
            item.PropertyChanged += OnItemChanged;
        }

        UpdateVisibility();
    }

    public string Name => PortName.Value ?? string.Empty;

    public bool IsStreamer => Mode.Value != "raw";

    private void OnItemChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(ConfigItem.Value)) return;
        UpdateVisibility();
        if (sender == PortName) OnPropertyChanged(nameof(Name));
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void UpdateVisibility()
    {
        StaticParams.IsVisible = IsStreamer;
        IpAddress.IsVisible = IsStreamer && StaticParams.IsTrue;
        UdpPort.IsVisible = IsStreamer && StaticParams.IsTrue;
        TxFifoDepth.IsVisible = IsStreamer;
        RxFifoDepth.IsVisible = IsStreamer;
        TxMaxPacketLength.IsVisible = IsStreamer;
        WithTkeep.IsVisible = IsStreamer;
    }
}
