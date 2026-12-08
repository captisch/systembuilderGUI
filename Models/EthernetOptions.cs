using System.Collections.Generic;

namespace systembuilderGUI.Models;

/*
 * Choices of the Ethernet options that depend on other settings.
 * These must match ETH_PHYS / ETH_MODES in litex_generator.py (SystemBuilder-Backend),
 * which also checks every combination again.
 */
public static class EthernetOptions
{
    public const string ModeNone = "None";
    public const string ModeEtherbone = "Etherbone";
    public const string ModeHybrid = "Etherbone+MAC";   //Etherbone and a software MAC for the CPU

    //Hybrid mode gives the CPU a software MAC, so it is only offered when a CPU is selected
    public static IEnumerable<string> ModesForCpu(string? cpuType) =>
        cpuType is null or "None"
            ? [ModeNone, ModeEtherbone]
            : [ModeNone, ModeEtherbone, ModeHybrid];

    //PHYs that work on every real device (only SDR logic on FPGA I/Os)
    private static readonly string[] CommonPhys = ["MII", "RMII", "10BASE-T"];

    //1000BASE-X PHYs, one per transceiver type of the device family
    private static readonly Dictionary<string, string[]> TransceiverPhys = new()
    {
        ["XilinxS7"]  = ["1000BASE-X (Artix-7 GTP)", "1000BASE-X (Kintex-7 GTX)"],
        ["XilinxUS"]  = ["1000BASE-X (UltraScale GTH)"],
        ["XilinxUSP"] = ["1000BASE-X (UltraScale+ GTH)", "1000BASE-X (UltraScale+ GTY)"],
        ["Gatemate"]  = ["1000BASE-X (GateMate SerDes)"],
    };

    public static IEnumerable<string> PhysForDevice(string? device)
    {
        if (device is null or "Generic") return [];
        return TransceiverPhys.TryGetValue(device, out var transceiverPhys)
            ? [..CommonPhys, ..transceiverPhys]
            : CommonPhys;
    }

    //Reference clock frequencies the transceiver PHYs accept (first = default)
    private static readonly Dictionary<string, string[]> RefclkFreqs = new()
    {
        ["1000BASE-X (Artix-7 GTP)"]     = ["125e6", "156.25e6"],
        ["1000BASE-X (Kintex-7 GTX)"]    = ["200e6"],
        ["1000BASE-X (UltraScale GTH)"]  = ["200e6", "156.25e6"],
        ["1000BASE-X (UltraScale+ GTH)"] = ["200e6", "156.25e6"],
        ["1000BASE-X (UltraScale+ GTY)"] = ["200e6", "156.25e6"],
        ["1000BASE-X (GateMate SerDes)"] = ["100e6"],
    };

    public static IEnumerable<string> RefclkFreqsForPhy(string? phy) =>
        phy is not null && RefclkFreqs.TryGetValue(phy, out var freqs) ? freqs : [];

    public static bool NeedsRefclk(string? phy) => phy is not null && RefclkFreqs.ContainsKey(phy);
}
