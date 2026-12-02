using System.Diagnostics;

namespace systembuilderGUI.Models;

/// <summary>
/// Runs the LiteEth standalone core generator (liteeth/gen.py) in the LiteX docker container.
/// The generator script itself is used unchanged.
/// </summary>
public class LiteEthGenerator
{
    public const string DockerImage = "liteximg:latest";
    public const string LogFileName = "liteeth_gen_log.txt";
    private const string ContainerDir = "/systembuilder/liteeth_build";

    /// <param name="outputDir">Host directory that contains <paramref name="configFileName"/> and receives the output.</param>
    /// <param name="configFileName">Name of the generator YAML inside <paramref name="outputDir"/>.</param>
    /// <param name="coreName">Name of the generated module (gen.py --name).</param>
    /// <returns>Path of the generated Verilog file.</returns>
    public async Task<string> RunAsync(string outputDir, string configFileName, string coreName)
    {
        var logPath = Path.Combine(outputDir, LogFileName);
        await File.WriteAllTextAsync(logPath, "Container has not run yet.");

        var psi = new ProcessStartInfo
        {
            FileName = "docker",
            Arguments = "run " +
                        "--rm " +
                        $"-v \"{outputDir}:{ContainerDir}\" " +                     // config in, core out
                        $"{DockerImage} " +
                        "sh -c " +
                        "\". .venv/bin/activate && " +                              // virtual environment of the image
                        $"python3 -m liteeth.gen {ContainerDir}/{configFileName} " + // unchanged LiteEth generator
                        $"--name {coreName} --output-dir {ContainerDir} " +
                        $"> {ContainerDir}/{LogFileName} 2>&1; " +
                        "rc=$?; " +
                        $"cat {ContainerDir}/{LogFileName}; " +
                        "exit $rc\"",
            UseShellExecute = true,
            CreateNoWindow = false
        };

        using var process = Process.Start(psi)
                            ?? throw new InvalidOperationException("The docker process could not be started.");
        await process.WaitForExitAsync();
        await Task.Delay(100);

        if (process.ExitCode != 0)
            throw new InvalidOperationException(
                $"The LiteEth generator exited with code {process.ExitCode}. See the log: {logPath}");

        var verilogPath = Path.Combine(outputDir, "gateware", $"{coreName}.v");
        if (!File.Exists(verilogPath))
            throw new FileNotFoundException(
                $"The LiteEth generator finished, but {verilogPath} was not created. See the log: {logPath}", verilogPath);
        return verilogPath;
    }
}
