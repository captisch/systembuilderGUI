using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OneWare.Essentials.Services;
using systembuilderGUI.Models;
using systembuilderGUI.Services;

namespace systembuilderGUI.ViewModels;

/// <summary>
/// View model of the LiteEth tab: configuration of the LiteEth standalone core generator (liteeth/gen.py).
/// </summary>
public partial class LiteEthViewModel : ViewModelBase
{
    private const string OutputFolder = "liteeth";

    private readonly Func<string?> _projectPath;
    private readonly Func<IStorageProvider?> _storageProvider;
    private readonly Func<ConfigFile> _socConfig;
    private readonly LiteEthGenerator _generator = new();

    public LiteEthConfig Config { get; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(GenerateCoreCommand))]
    private bool isBusy;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddCoreToSocCommand))]
    private string? generatedVerilogPath;

    /// <param name="projectPath">Root folder of the active project.</param>
    /// <param name="storageProvider">Storage provider for file dialogs.</param>
    /// <param name="socConfig">SystemBuilder configuration the generated core can be added to as submodule.</param>
    public LiteEthViewModel(Func<string?> projectPath, Func<IStorageProvider?> storageProvider, Func<ConfigFile> socConfig)
    {
        _projectPath = projectPath;
        _storageProvider = storageProvider;
        _socConfig = socConfig;
        Config = new LiteEthConfig();
        Config.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(LiteEthConfig.IsValid))
                GenerateCoreCommand.NotifyCanExecuteChanged();
        };
    }

    private string OutputDir(string projectPath) => Path.Combine(projectPath, OutputFolder, Config.CoreName);

    private string RequireProjectPath() =>
        _projectPath() ?? throw new InvalidOperationException("No active project. Open or create a project first.");

    [RelayCommand]
    private void AddUdpPort() => Config.AddUdpPort();

    [RelayCommand]
    private void RemoveUdpPort(LiteEthUdpPort port) => Config.RemoveUdpPort(port);

    [RelayCommand]
    private void ResetDefaults()
    {
        Config.ResetToDefaults();
        StatusReporter.Info("LiteEth configuration reset to default values.");
    }

    [RelayCommand]
    private async Task SaveConfigAsync()
    {
        var storage = _storageProvider();
        if (storage is null) return;

        IStorageFolder? location = null;
        var projectPath = _projectPath();
        if (projectPath is not null)
            location = await storage.TryGetFolderFromPathAsync(new Uri(projectPath));

        var file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Save LiteEth configuration",
            SuggestedStartLocation = location,
            FileTypeChoices = [new FilePickerFileType("YAML") { Patterns = ["*.yml", "*.yaml"] }],
            DefaultExtension = ".yml",
            SuggestedFileName = Config.CoreName,
            ShowOverwritePrompt = true
        });
        if (file is null) return;

        var path = file.TryGetLocalPath() ?? file.Path.LocalPath;
        await StatusReporter.RunAsync("Saving LiteEth configuration...",
            () => File.WriteAllTextAsync(path, Config.ToYaml()),
            $"LiteEth configuration saved to {Path.GetFileName(path)}.", "Could not save the LiteEth configuration.");
    }

    [RelayCommand]
    private async Task LoadConfigAsync()
    {
        var storage = _storageProvider();
        if (storage is null) return;

        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Load LiteEth configuration",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("YAML") { Patterns = ["*.yml", "*.yaml"] }]
        });
        var file = files.FirstOrDefault();
        if (file is null) return;

        var path = file.TryGetLocalPath() ?? file.Path.LocalPath;
        try
        {
            var messages = Config.LoadFromYaml(await File.ReadAllTextAsync(path));
            foreach (var message in messages)
                StatusReporter.Warning(message);
            StatusReporter.Success($"LiteEth configuration loaded from {Path.GetFileName(path)}.");
        }
        catch (Exception e)
        {
            StatusReporter.Error("Could not load the LiteEth configuration.", e);
        }
    }

    private bool CanGenerateCore() => !IsBusy && Config.IsValid;

    [RelayCommand(CanExecute = nameof(CanGenerateCore))]
    private async Task GenerateCoreAsync()
    {
        IsBusy = true;
        using var process = StatusReporter.BeginProcess("Preparing LiteEth core generation...");
        try
        {
            var projectPath = RequireProjectPath();
            var coreName = Config.CoreName;
            var outputDir = OutputDir(projectPath);
            Directory.CreateDirectory(outputDir);

            var configFileName = $"{coreName}.yml";
            await File.WriteAllTextAsync(Path.Combine(outputDir, configFileName), Config.ToYaml());

            process.Update("Running the LiteEth generator in Docker (this can take a while)...");
            GeneratedVerilogPath = await _generator.RunAsync(outputDir, configFileName, coreName);

            await ReloadProjectAsync();
            StatusReporter.Success($"LiteEth core '{coreName}' generated: {GeneratedVerilogPath}");
        }
        catch (Exception e)
        {
            process.FinishMessage = "Failed";
            StatusReporter.Error("LiteEth core generation failed.", e);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private bool CanAddCoreToSoc() => GeneratedVerilogPath is not null;

    /// <summary>Adds the generated core as submodule of the SystemBuilder SoC (Submodules tab).</summary>
    [RelayCommand(CanExecute = nameof(CanAddCoreToSoc))]
    private async Task AddCoreToSocAsync()
    {
        var path = GeneratedVerilogPath;
        if (path is null) return;
        try
        {
            if (!File.Exists(path))
                throw new FileNotFoundException("The generated core does not exist anymore. Generate it again.", path);
            var added = await _socConfig().AddSubModuleFromFileAsync(path);
            if (added is null || added.Count == 0)
                StatusReporter.Warning($"No Verilog module found in {Path.GetFileName(path)}.");
            else
                StatusReporter.Success($"LiteEth core added to the submodules of the SoC ({string.Join(", ", added.Select(m => m?.Instance))}).");
        }
        catch (Exception e)
        {
            StatusReporter.Error("Could not add the LiteEth core to the SoC.", e);
        }
    }

    private static async Task ReloadProjectAsync()
    {
        var explorer = ContainerLocator.Current.Resolve<IProjectExplorerService>();
        if (explorer.ActiveProject is { } project)
            await explorer.ReloadProjectAsync(project);
    }
}
