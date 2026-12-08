using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace systembuilderGUI.Models;

public class WrapperBuilder
{
    private ConfigFile configFile;
    private List<Instance> instanceList = new List<Instance>();
    private List<Wire> wireList = new List<Wire>();
    private Module? wrapperDefinition;
    private bool withOpenEye;
    
    /*
     * This class contains the methods to prepare the input of the input of the VerilogGenerator.
     * It must only be run after generating the SoC because the instance of the main SoC is generated
     * by reading the module definition of the generated Verilog module.
     */

    public WrapperBuilder(ConfigFile configFile)
    {
        this.configFile = configFile;
    }
    
    public void GenerateWrapper(string outputPath)
    {
        //NOTE: Methods must be called in this order to work properly! 
        MakeInstances();
        MakeWrapperDefinition();
        MakeWiring();
        VerilogGenerator generator = new VerilogGenerator(instanceList, wrapperDefinition, wireList);
        generator.GenerateVerilog(outputPath, withOpenEye);
    }

    private void MakeWrapperDefinition()
    {
        /* This is used to create the top module definition for the wrapper.
         * It needs a name and port definitions but no parameters or logic.
         */
        
        //Start by giving it a name
        string wrapperName = configFile.GetSOCName() + "_system_wrapper"; //using SOC Design name + suffix for now
        
        //For now, only some connections to the outside can be inferred
        //and connected to the main SoC module
        List<Port> wrapperPorts =
        [
            new Port
            {
                Direction = PortDirections.input,
                Type = PortTypes.none,
                Width = "1",
                Name = "clk",
                Signed = false
            },

            new Port
            {
                Direction = PortDirections.input,
                Type = PortTypes.none,
                Width = "1",
                Name = "rst",
                Signed = false
            }
        ];
        
        //Adding "virtual" wires for the wrapper ports
        wireList.Add(new Wire ("clk", 1, true, true));
        wireList.Add(new Wire ("rst", 1, true, true));
        
        //now check for non-submodule ports
        foreach (ConfigItem item in configFile.Interfaces)
        {
            //TODO: Find a way to do this more elegantly, ideally with the info stored in a separate file
            if (item is { Name: "no_uart", Value: "False" })
            {
                //Debug:
                //Console.WriteLine("Found uart!");
                
                //This means the main SoC has a uart and we should make ports for that
                wrapperPorts.Add(new Port
                {
                    Direction = PortDirections.input,
                    Type = PortTypes.none,
                    Width = "1",
                    Name = "uart_rx",
                    Signed = false
                });
                wrapperPorts.Add(new Port
                {
                    Direction = PortDirections.output,
                    Type = PortTypes.none,
                    Width = "1",
                    Name = "uart_tx",
                    Signed = false
                });
                wireList.Add(new Wire ("uart_rx", 1, true, true));
                wireList.Add(new Wire ("uart_tx", 1, true, false));
            }
            
            //simple peripherals
            if ((item is { Name: "soft_i2c", Value: "True" } or { Name: "hard_i2c", Value: "True" }))
            {
                wrapperPorts.Add(new Port
                {
                    Direction = PortDirections.inout,
                    Type = PortTypes.none,
                    Width = "1",
                    Name = item.Name +"_i2cmaster_sda",
                    Signed = false
                });
                wireList.Add(new Wire (item.Name+"_i2cmaster_sda", 1, true, false));
                
                wrapperPorts.Add(new Port
                {
                    Direction = PortDirections.inout,
                    Type = PortTypes.none,
                    Width = "1",
                    Name = item.Name + "_i2cmaster_scl",
                    Signed = false
                });
                wireList.Add(new Wire (item.Name + "_i2cmaster_scl", 1, true, false));
            }
            
            if (item is { Name: "soft_spi", Value: "True" } or { Name: "hard_spi", Value: "True" })
            {
                wrapperPorts.Add(new Port
                {
                    Direction = PortDirections.output,
                    Type = PortTypes.none,
                    Width = "1",
                    Name = item.Name + "_master_clk",
                    Signed = false
                });
                wireList.Add(new Wire (item.Name + "_master_clk", 1, true, false));
                
                wrapperPorts.Add(new Port
                {
                    Direction = PortDirections.output,
                    Type = PortTypes.none,
                    Width = "1",
                    Name = item.Name + "_master_cs_n",
                    Signed = false
                });
                wireList.Add(new Wire (item.Name + "_master_cs_n", 1, true, false));
                
                wrapperPorts.Add(new Port
                {
                    Direction = PortDirections.input,
                    Type = PortTypes.none,
                    Width = "1",
                    Name = item.Name + "_master_miso",
                    Signed = false
                });
                wireList.Add(new Wire (item.Name + "_master_miso", 1, true, false));
                
                wrapperPorts.Add(new Port
                {
                    Direction = PortDirections.output,
                    Type = PortTypes.none,
                    Width = "1",
                    Name = item.Name + "_master_mosi",
                    Signed = false
                });
                wireList.Add(new Wire (item.Name + "_master_mosi", 1, true, false));
            }
            if (item is { Name: "SDcard", Value: "True" })
            {
                wrapperPorts.Add(new Port
                {
                    Direction = PortDirections.input,
                    Type = PortTypes.none,
                    Width = "1",
                    Name = "sdcard_cd",
                    Signed = false
                });
                wireList.Add(new Wire ("sdcard_cd", 1, true, true));
                
                wrapperPorts.Add(new Port
                {
                    Direction = PortDirections.output,
                    Type = PortTypes.none,
                    Width = "1",
                    Name = "sdcard_clk",
                    Signed = false
                });
                wireList.Add(new Wire ("sdcard_clk", 1, true, false));
                
                wrapperPorts.Add(new Port
                {
                    Direction = PortDirections.inout,
                    Type = PortTypes.none,
                    Width = "1",
                    Name = "sdcard_cmd",
                    Signed = false
                });
                wireList.Add(new Wire ("sdcard_cmd", 1, true, false));
                
                wrapperPorts.Add(new Port
                {
                    Direction = PortDirections.inout,
                    Type = PortTypes.none,
                    Width = "[3:0]",
                    Name = "sdcard_data",
                    Signed = false
                });
                wireList.Add(new Wire ("sdcard_data", 4, true, false));
            }
            /*bus interfaces can be automatically connected to top level with this
             but unfortunately I realized a little too late that's not very useful
            if (item is { Name: "external_bus_master_interface", Value: "True" })
            {
                //first, check for bus specification
                //string busStandard = "wishbone"; !!! currently only wishbone is supported !!!       
                int busDataWidth = 32;      //initialize with default value
                int busAddressWidth = 32;
                int selectWidth = 8;
                foreach (ConfigItem key in configFile.items)
                {
                    switch (key.Name)
                    {
                        //if  (key.Name == "bus_standard"){}    dummy for bus_standard
                        case "bus_data_width":
                            busDataWidth = int.Parse(key.Value);
                            break;
                        case "bus_address_width":
                            busAddressWidth = int.Parse(key.Value);
                            break;
                    }
                }

                selectWidth = (busDataWidth / 8)-1; 
                //Note: LiteX uses Python's floor division (sel_width = data_width // 8)
                //With positive numbers, integer division works the same
                
                //create string for verilog size info in the shape "[width-1 : 0]"
                busDataWidth -= 1;  
                busAddressWidth -= 1;
                string dataWidth = "[" + busDataWidth.ToString() + ":0]";
                string addressWidth = "[" + busAddressWidth.ToString() + ":0]";
                string selWidth = "[" + selectWidth.ToString() + ":0]";
                //restore proper integer values for wire declaration later
                selectWidth += 1;
                busDataWidth += 1;
                busAddressWidth += 1;
                
                wrapperPorts.Add(new Port
                {
                    Direction = PortDirections.input,
                    Type = PortTypes.none,
                    Width = "1",
                    Name = "mmap_bus_m_ack",
                    Signed = false
                });
                wrapperPorts.Add(new Port
                {
                    Direction = PortDirections.output,
                    Type = PortTypes.none,
                    Width = addressWidth,
                    Name = "mmap_bus_m_adr",
                    Signed = false
                });
                wrapperPorts.Add(new Port
                {
                    Direction = PortDirections.output,
                    Type = PortTypes.none,
                    Width = "[1:0]",    //width of bte is fixed at 2
                    Name = "mmap_bus_m_bte",
                    Signed = false
                });
                wrapperPorts.Add(new Port
                {
                    Direction = PortDirections.output,
                    Type = PortTypes.none,
                    Width = "[2:0]",    //width of cti is fixed at 3
                    Name = "mmap_bus_m_cti",
                    Signed = false
                });
                wrapperPorts.Add(new Port
                {
                    Direction = PortDirections.output,
                    Type = PortTypes.none,
                    Width = "1",    
                    Name = "mmap_bus_m_cyc",
                    Signed = false
                });
                wrapperPorts.Add(new Port
                {
                    Direction = PortDirections.input,
                    Type = PortTypes.none,
                    Width = dataWidth,    
                    Name = "mmap_bus_m_dat_r",
                    Signed = false
                });
                wrapperPorts.Add(new Port
                {
                    Direction = PortDirections.output,
                    Type = PortTypes.none,
                    Width = dataWidth,    
                    Name = "mmap_bus_m_dat_w",
                    Signed = false
                });
                wrapperPorts.Add(new Port
                {
                    Direction = PortDirections.input,
                    Type = PortTypes.none,
                    Width = "1",    
                    Name = "mmap_bus_m_err",
                    Signed = false
                });
                wrapperPorts.Add(new Port
                {
                    Direction = PortDirections.output,
                    Type = PortTypes.none,
                    Width = selWidth,    
                    Name = "mmap_bus_m_sel",
                    Signed = false
                });
                wrapperPorts.Add(new Port
                {
                    Direction = PortDirections.output,
                    Type = PortTypes.none,
                    Width = "1",    
                    Name = "mmap_bus_m_stb",
                    Signed = false
                });
                
                wrapperPorts.Add(new Port
                {
                    Direction = PortDirections.output,
                    Type = PortTypes.none,
                    Width = "1",    
                    Name = "mmap_bus_m_we",
                    Signed = false
                });
                
                wireList.Add(new Wire ("mmap_bus_m_ack", 1, true, true));
                wireList.Add(new Wire ("mmap_bus_m_adr", busAddressWidth , true, false));
                wireList.Add(new Wire ("mmap_bus_m_bte", 2 , true, false));
                wireList.Add(new Wire ("mmap_bus_m_cti", 3 , true, false));
                wireList.Add(new Wire ("mmap_bus_m_cyc", 1 , true, false));
                wireList.Add(new Wire ("mmap_bus_m_dat_r", busDataWidth, true, true));
                wireList.Add(new Wire ("mmap_bus_m_dat_w", busDataWidth, true, false));
                wireList.Add(new Wire ("mmap_bus_m_err", 1, true, true));
                wireList.Add(new Wire ("mmap_bus_m_sel", selectWidth, true, false));
                wireList.Add(new Wire ("mmap_bus_m_stb", 1 , true, false));
                wireList.Add(new Wire ("mmap_bus_m_we", 1 , true, false));
            }
            
            if (item is { Name: "external_bus_slave_interface", Value: "True" })
            {
                //analogous to "external_master_interface"
                //but probably both are useless in most cases because this is only for the wrapper ports and
                //usually this bus doesn't go outside the FPGA...
            }
            */
        }
        //Ethernet: the PHY pins depend on the selected PHY type, so instead of listing them here
        //they are taken from the generated SoC module (all ports named eth_* / eth_clocks_*).
        AddEthernetPorts(wrapperPorts);

        //Check the listed instances for connections to Wrapper
        foreach (Instance instance in instanceList)
        {
            if (instance.InstanceName() == "main_soc")
            {
                //skip the main_soc for now
                //maybe useful later
            }
            else
            {
                foreach (InstPort port in instance.GetPorts())
                {
                    if (port.ConnectToWrapper)
                    {
                        string width;
                        if (port.PortSize == 1) width = "1";
                        else width = "[" + (port.PortSize-1) + ":0]";
                    
                        string name = instance.InstanceName() + "_" + port.PortName;
                        wrapperPorts.Add(new Port
                        {
                            Direction = port.PortDirection,
                            Type = PortTypes.none,
                            Width = width,
                            Name = name,
                            Signed = false
                        });
                        bool hasDriver = (port.PortDirection == PortDirections.output);
                        Wire tempWire = new Wire(name, port.PortSize, true, hasDriver);
                        wireList.Add(tempWire);
                        instance.SetConnection(port.PortName, tempWire);
                    }
                }
            }
            
        }
        wrapperDefinition = new Module
        {
            Name = wrapperName,
            Ports = wrapperPorts
        };
    }

    private void AddEthernetPorts(List<Port> wrapperPorts)
    {
        var ethMode = configFile.FindItemByName("eth_mode")?.Value;
        if (ethMode is null or "None") return;

        var mainSoc = instanceList.FirstOrDefault(i => i.InstanceName() == "main_soc");
        if (mainSoc is null) return;

        foreach (InstPort port in mainSoc.GetPorts())
        {
            if (!port.PortName.StartsWith("eth_")) continue;

            string width = port.PortSize == 1 ? "1" : "[" + (port.PortSize - 1) + ":0]";
            wrapperPorts.Add(new Port
            {
                Direction = port.PortDirection,
                Type = PortTypes.none,
                Width = width,
                Name = port.PortName,
                Signed = false
            });
            //Same name as the SoC port, so MakeWiring connects it to main_soc
            wireList.Add(new Wire(port.PortName, port.PortSize, true, port.PortDirection == PortDirections.input));
        }
    }

    private void MakeInstances()
    {
        //Create the list of Instances from the listed Submodules in the config
        foreach (SubModule subMod in configFile.subModules)
        {
            //internal submodules aren't relevant here
            if (subMod.IsExternalModule)
            {
                instanceList.Add(new Instance(subMod));   
            }
        }
        
        //Check for OpenEye and instantiate accordingly
        //VerilogParser parser = new VerilogParser();
        List<Module> modulesTemp = new List<Module>();
        
        string? value = configFile.FindItemByName("oe_dma_width")?.Value;
        if (value is "32" or "64")
        {
            //do OpenEye stuff
            var openEyePath = Path.Combine(configFile.OutputDirPath,"OpenEye","hdl", "OpenEye_FPGA.v" );
            withOpenEye = true;
            
            Debug.WriteLine(openEyePath);
            
            //modulesTemp = parser.ReadVerilog(openEyePath);
            modulesTemp = VerilogParser.ParseVerilogModules(openEyePath);
            
            foreach (Module module in modulesTemp)
            {
                if (module.Name == "OpenEye_FPGA")
                {
                    foreach (Port port in module.Ports)
                    {
                        if (port.Name is "data_dma_i" or "data_dma_o")
                        {
                            switch (value)  //value contains the width information from configFile!
                            {
                                case "32": 
                                    port.Width = "[31:0]";
                                    break;
                                case "64":
                                    port.Width = "[63:0]";
                                    break;
                            }
                        }
                    }
                    SubModule tempSubMod = new SubModule()
                    {
                        Module = module,
                        Source = null, //not used here, maybe in the future?
                        Filename = null, //I hope this doesn't cause problems...
                        Instance = "openEye",
                    };

                    Instance openEye = new Instance(tempSubMod);
                    instanceList.Add(openEye); 
                }
            }
        }
        else if (value != null)
        {
            //don't do openEye stuff and...
            //TODO: Add meaningful user notification if this is reached somehow!
            Debug.WriteLine("Something's gone very wrong trying to consider OpenEye in the Wrapper!");   
        }
        
        //Then add the SoC module created by LiteX
        var socName = configFile.GetSOCName();   //Find SoC Name in config
        
        var socFilePath = Path.Combine(configFile.OutputDirPath, socName, "gateware", socName + ".v" );
        
        //modulesTemp = parser.ReadVerilog(socFilePath);
        modulesTemp = VerilogParser.ParseVerilogModules(socFilePath);
         
        foreach (Module module in modulesTemp)
        {
            if (module.Name == socName)
            {
                SubModule tempSubMod = new SubModule()
                {
                    Module = module,
                    Source = null, //not used here, maybe in the future?
                    Filename = Path.GetFileName(socFilePath),
                    Instance = "main_soc",
                }; 
                Instance soc = new Instance(tempSubMod);
                instanceList.Add(soc);
            }
        }
    }

    private void MakeWiring()
    {
        //This creates the wiring between the module instances
        //MakeTopModule and MakeInstances must be run before this.

        //ConnectBusInterface();    deactivated until the function is fixed!     
        
        foreach (Instance instance in instanceList)
        {
            if (instance.InstanceName() == "openEye")
            {
                //make wires for ALL ports
                foreach (InstPort port in instance.GetPorts())
                {
                    string wireName = instance.InstanceName() + "_" + port.PortName;
                    Wire tempWire = new Wire(wireName, port.PortSize, false, false);
                    wireList.Add(tempWire);
                    instance.SetConnection(port.PortName, tempWire);
                } 
                continue;   //skip rest of the loop content
            }
            if (instance.InstanceName() != "main_soc")
            {
                //Routine for every instance but the main SoC
                foreach (InstPort port in instance.GetPorts())
                {
                    if (!port.ConnectToSoC) continue;
                    string wireName = instance.InstanceName() + "_" + port.PortName;
                    Wire tempWire = new Wire(wireName, port.PortSize, false, false);
                    wireList.Add(tempWire);
                    instance.SetConnection(port.PortName, tempWire);
                }    
            }
            else
            {
                //Routine for main_soc
                //WARNING! This assumes main_soc IS ALWAYS LAST in instanceList (see "MakeInstances" method)
                //Reason: Wires are created per instance, except for main_soc, where only existing wires are connected
                foreach (InstPort port in instance.GetPorts())
                {
                    //Special handling for clk and reset ports of OpenEye
                    if (port.PortName == "openEye_rst_n")
                    {
                        string wireName = "openEye_rst_n";
                        Wire tempWire = new Wire(wireName, port.PortSize, false, false);
                        wireList.Add(tempWire);
                        instance.SetConnection(port.PortName, tempWire);
                        continue;
                    }
                    if (port.PortName == "openEye_clk")
                    {
                        foreach (Wire wire in wireList)
                        {
                            if (wire.Name == "openEye_clk_i")
                            {
                                instance.SetConnection(port.PortName, wire);
                            }
                        }
                        continue;
                    }
                    //default case
                    foreach (Wire wire in wireList)
                    {
                        if (wire.Name == port.PortName)
                        {
                            instance.SetConnection(port.PortName, wire);
                        }
                    }
                    
                }
            }
        }
    }
    
     void ConnectBusInterface()
        {
            foreach (ConfigItem item in configFile.Interfaces)
            {
                //TODO: Adapt method to either work only with Wishbone or support AXI, too.
                /*
             * If the base SoC has a bus interface, make wires to connect to it.
             * I am currently unsure how to handle the connection to of other instances
             * to the bus. The easiest solution would be to just assume that every bus
             * interface is meant to connect to the SoC Bus, but I don't really like it.
             * Probably because it's bad.
             *
             * Currently, what this does is just create wires and connect them on the SoC
             * side. 
             */
                //first, check for bus specification
                //string busStandard = "wishbone"; !!! currently only wishbone is supported !!!       
                int busDataWidth = 32;      //initialize with default value
                int busAddressWidth = 32;
                int selectWidth = 8;
                foreach (ConfigItem key in configFile.Interfaces)
                {
                    switch (key.Name)
                    {
                        //if  (key.Name == "bus_standard"){}    dummy for bus_standard
                        case "bus_data_width":
                            busDataWidth = int.Parse(key.Value);
                            break;
                        case "bus_address_width":
                            busAddressWidth = int.Parse(key.Value);
                            break;
                    }
                }

                selectWidth = (busDataWidth / 8); 
                //Note: LiteX uses Python's floor division (sel_width = data_width // 8)
                //With positive numbers, integer division works the same
            
                if (item is { Name: "external_bus_master_interface", Value: "True" })
                {
                    wireList.Add(new Wire ("mmap_bus_m_ack", 1, false, true));
                    wireList.Add(new Wire ("mmap_bus_m_adr", busAddressWidth , false, false));
                    wireList.Add(new Wire ("mmap_bus_m_bte", 2 , false, false));
                    wireList.Add(new Wire ("mmap_bus_m_cti", 3 , false, false));
                    wireList.Add(new Wire ("mmap_bus_m_cyc", 1 , false, false));
                    wireList.Add(new Wire ("mmap_bus_m_dat_r", busDataWidth, false, true));
                    wireList.Add(new Wire ("mmap_bus_m_dat_w", busDataWidth, false, false));
                    wireList.Add(new Wire ("mmap_bus_m_err", 1, false, true));
                    wireList.Add(new Wire ("mmap_bus_m_sel", selectWidth, false, false));
                    wireList.Add(new Wire ("mmap_bus_m_stb", 1 , false, false));
                    wireList.Add(new Wire ("mmap_bus_m_we", 1 , false, false));
                }

                if (item is { Name: "external_bus_slave_interface", Value: "True" })
                {
                    wireList.Add(new Wire ("mmap_bus_s_ack", 1, false, false));
                    wireList.Add(new Wire ("mmap_bus_s_adr", busAddressWidth , false, true));
                    wireList.Add(new Wire ("mmap_bus_s_bte", 2 , false, true));
                    wireList.Add(new Wire ("mmap_bus_s_cti", 3 , false, true));
                    wireList.Add(new Wire ("mmap_bus_s_cyc", 1 , false, true));
                    wireList.Add(new Wire ("mmap_bus_s_dat_r", busDataWidth, false, false));
                    wireList.Add(new Wire ("mmap_bus_s_dat_w", busDataWidth, false, true));
                    wireList.Add(new Wire ("mmap_bus_s_err", 1, false, false));
                    wireList.Add(new Wire ("mmap_bus_s_sel", selectWidth, false, true));
                    wireList.Add(new Wire ("mmap_bus_s_stb", 1 , false, true));
                    wireList.Add(new Wire ("mmap_bus_s_we", 1 , false, true));
                } 
            }
        }
}