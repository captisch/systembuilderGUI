using System.Text;
using OneWare.Essentials.Enums;
using OneWare.Essentials.Services;
using OneWare.Essentials.ToolEngine;

namespace systembuilderGUI.Models;

/// <summary>
/// Runs the SystemBuilder backend (the container image of SystemBuilder-Backend) through OneWare's tool engine,
/// so that the ContainerExtension (FEntwumS.ContainerExtension) handles the container: engine detection, image,
/// mounts, output, the Container Dashboard and cleanup.
///
/// The backend is registered as the tool "systembuilder". Its container settings can be changed in OneWare under
/// Settings > Binary Management > Execution Strategy ("Container Image for SystemBuilder backend").
///
/// Without the ContainerExtension (its strategy "docker" is not available for the tool), the callers fall back to
/// their own "docker run" (<see cref="SystemBuilder"/>, <see cref="OpenEyeConfig"/>), as before.
///
/// Differences to the direct "docker run", caused by how the extension runs a tool:
/// - Only the working directory (the project folder) is mounted, at /workspace, and the tool starts there.
///   Paths in the arguments are mapped into /workspace, other absolute paths are rejected, so the backend is
///   started as a Python module (PYTHONPATH=/systembuilder) with paths relative to the project folder.
/// - On Linux the container runs as the host user, who cannot write to /systembuilder in the image; all output
///   therefore goes to the project folder (the OpenEye setup uses openeye_setup.py of the backend for this).
/// - The output of the container goes to the handlers below: OneWare's output window and the container log
///   file of the GUI (container_log_raw.txt), which the direct run filled with "tee".
/// </summary>
public static class BackendContainer
{
    /// <summary>Key and name of the tool in OneWare's tool engine.</summary>
    public const string ToolKey = "systembuilder";

    /// <summary>
    /// Strategy key of the ContainerExtension (DockerExecutionStrategy.GetStrategyKey, checked with release 1.2.5).
    /// The "docker." prefix of the strategy configuration keys below is a different, independent convention.
    /// </summary>
    public const string DockerStrategyKey = "DockerExecutionStrategy";

    /// <summary>Default image of the tool, the same one the direct "docker run" uses.</summary>
    public const string DefaultImage = "liteximg:latest";

    /// <summary>Folder of the backend scripts in the image.</summary>
    private const string BackendDir = "/systembuilder";

    /// <summary>
    /// Tool description for OneWare. The strategy configuration is read by the ContainerExtension:
    /// docker.image is the image (overridable per tool in the settings), docker.workspace=rw gives the
    /// tool write access to its working directory (the extension only allows this for tools it knows).
    /// </summary>
    public static ToolContext ToolContext { get; } = new(
        name: "SystemBuilder backend",
        description: "LiteX SoC generator and OpenEye setup of the SystemBuilder (container image of SystemBuilder-Backend)",
        key: ToolKey,
        toolNames: ["python3"],
        preferredStrategyKeys: [DockerStrategyKey],
        strategyConfiguration: new Dictionary<string, string>
        {
            ["docker.image"] = DefaultImage,
            ["docker.workspace"] = "rw",
        });

    /// <summary>Registers the tool; called once at plugin initialization.</summary>
    public static void Register(IToolService toolService) => toolService.Register(ToolContext);

    /// <summary>True if the ContainerExtension is installed and offers its strategy for the tool.</summary>
    public static bool IsAvailable => FindDockerStrategyKey() is not null;

    /// <summary>
    /// Key of the ContainerExtension's strategy for the tool: <see cref="DockerStrategyKey"/>, or else any strategy
    /// available for the tool whose key contains "docker" (in case a later release renames the key).
    /// Null without the extension.
    /// </summary>
    private static string? FindDockerStrategyKey()
    {
        try
        {
            var keys = ContainerLocator.Current.Resolve<IToolService>().GetStrategyKeys(ToolKey);
            if (keys.Contains(DockerStrategyKey)) return DockerStrategyKey;
            return keys.FirstOrDefault(k => k.Contains("docker", StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>Runs the LiteX SoC generator for a config file in the project folder.</summary>
    public static Task GenerateSocAsync(string projectDir, string configFile, string socName, string? logFilePath) =>
        RunModuleAsync(projectDir, "Running SystemBuilder (LiteX) in the container...", logFilePath,
            "litex_generator",
            RelativeTo(projectDir, configFile),
            // The direct run writes to /systembuilder/build/<name>, which is the project folder; LiteX's default
            // output directory build/<name> would end up in <project>/build/<name> here.
            "--set", $"output_dir={socName}");

    /// <summary>Runs the OpenEye setup; the generated HDL ends up in &lt;project&gt;/OpenEye/hdl.</summary>
    public static Task SetupOpenEyeAsync(string projectDir, string parameterFile, string? logFilePath = null) =>
        RunModuleAsync(projectDir, "Running OpenEye setup in the container...", logFilePath,
            "openeye_setup",
            RelativeTo(projectDir, parameterFile));

    private static async Task RunModuleAsync(string projectDir, string status, string? logFilePath,
        string module, params string[] arguments)
    {
        var strategyKey = FindDockerStrategyKey()
                          ?? throw new InvalidOperationException("The ContainerExtension is not available for the SystemBuilder backend.");
        var dispatcher = ContainerLocator.Current.Resolve<IToolExecutionDispatcherService>();
        var output = ContainerLocator.Current.Resolve<IOutputService>();

        var log = new StringBuilder();
        bool OnLine(string line)
        {
            lock (log) log.AppendLine(line);
            output.WriteLine(line);
            return true;    // false (or no handler) would fail the run on every line on stderr, e.g. warnings
        }

        var command = dispatcher.CreateToolCommandBuilder(ToolKey)
            .WithExecutable("python3")          // the venv's python3, first on PATH in the image
            .WithWorkingDirectory(projectDir)
            .WithStatus(status, AppState.Loading)
            .WithTimer(true)
            .WithOutputHandler(OnLine)
            .WithErrorHandler(OnLine)
            .WithEnvironmentVariable("PYTHONPATH", BackendDir)
            .WithEnvironmentVariable("PYTHONSAFEPATH", "1")   // no modules from the project folder (cwd)
            .WithEnvironmentVariable("PYTHONUNBUFFERED", "1") // output in order and without delay
            .Add("-m", module)
            .AddRange(arguments)
            // Natively the backend cannot run (no LiteX on the host), so the container is used even if the
            // user selected another strategy for the tool.
            .ForceStrategy(strategyKey)
            .Build();

        var (success, _) = await dispatcher.ExecuteAsync(command);

        if (logFilePath is not null)
        {
            string text;
            lock (log) text = log.ToString();
            await File.WriteAllTextAsync(logFilePath, text);
        }

        if (!success)
            throw new InvalidOperationException(
                "The SystemBuilder container failed (ContainerExtension). See the output window" +
                (logFilePath is null ? "." : $" or the container log: {logFilePath}"));
    }

    /// <summary>Path relative to the working directory, which the extension maps into /workspace.</summary>
    private static string RelativeTo(string projectDir, string path) =>
        Path.GetRelativePath(projectDir, Path.GetFullPath(path, projectDir)).Replace('\\', '/');
}
