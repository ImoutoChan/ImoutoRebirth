using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Net.NetworkInformation;
using System.ServiceProcess;
using System.Text;
using System.Text.RegularExpressions;
using ImoutoRebirth.Common;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Win32;

namespace ImoutoRebirth.Tori.Services;

public interface IDependencyManager
{
    IReadOnlyCollection<InstalledPostgresInfo> GetPostgresWindowsServices();

    bool IsPostgresPortInUse();

    bool IsPostgresInstalled();

    Task<bool> IsDotnetAspNetRuntimeInstalled(string version);

    Task<bool> IsDotnetDesktopRuntimeInstalled(string version);

    Task<IReadOnlyCollection<string>> GetDotnetRuntimes();

    Task<bool> InstallPostgres(int port, string pass);

    Task<bool> InstallDotnetAspNetRuntime(string version);

    Task<bool> InstallDotnetDesktopRuntime(string version);
}

public record InstalledPostgresInfo(string? ServiceName, Version? Version);

public class DependencyManagerOptions
{
    public Action<string>? ProcessConsoleOutput { get; set; }

    public bool IsDryRun { get; init; }
}

[SuppressMessage("Interoperability", "CA1416:Validate platform compatibility")]
public partial class DependencyManager : IDependencyManager
{
    private const int DefaultPostgresPort = 5432;
    private const string DefaultPostgresPassword = "postgres";

    private readonly bool _isDryRun;

    private readonly ILogger<DependencyManager> _logger;
    private readonly IOptions<DependencyManagerOptions> _options;
    private readonly Lazy<Task<ExecuteCommandResult>> _dotnetRuntimesOutput;

    public DependencyManager(ILogger<DependencyManager> logger, IOptions<DependencyManagerOptions> options)
    {
        _logger = logger;
        _options = options;
        _dotnetRuntimesOutput = new(() => ExecuteDotnetCommand("--list-runtimes"), LazyThreadSafetyMode.ExecutionAndPublication);

        _isDryRun = options.Value.IsDryRun;
    }

    public IReadOnlyCollection<InstalledPostgresInfo> GetPostgresWindowsServices()
    {
        try
        {
            var windowsServices = ServiceController.GetServices();
            return windowsServices
                .Where(x => x.ServiceName.StartsWithIgnoreCase("postgresql"))
                .Select(x => new InstalledPostgresInfo(x.ServiceName, ExtractPostgresVersion(x.ServiceName)))
                .ToList();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to get postgres windows services");
            return [];
        }
    }

    public bool IsPostgresPortInUse()
    {
        try
        {
            var ipGlobalProperties = IPGlobalProperties.GetIPGlobalProperties();
            var tcpConnections = ipGlobalProperties.GetActiveTcpListeners();

            return tcpConnections.Any(x => x.Port == DefaultPostgresPort);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to check if postgres port is in use");
            return false;
        }
    }

    public bool IsPostgresInstalled()
    {
        var postgresServices = GetPostgresWindowsServices();
        if (postgresServices.Any())
            return true;

        return IsPostgresPortInUse();
    }

    public Task<bool> IsDotnetAspNetRuntimeInstalled(string version)
        => IsDotnetRuntimeInstalled(DotnetRuntime.AspNet.Framework, version);

    public Task<bool> IsDotnetDesktopRuntimeInstalled(string version)
        => IsDotnetRuntimeInstalled(DotnetRuntime.Desktop.Framework, version);

    private async Task<bool> IsDotnetRuntimeInstalled(string runtimeName, string requiredVersion)
    {
        var outputResult = await _dotnetRuntimesOutput.Value;

        if (!Version.TryParse(requiredVersion, out var required))
            return false;

        var pattern = $@"{Regex.Escape(runtimeName)}\s+(?<version>\d+\.\d+\.\d+)\s";

        return Regex.Matches(outputResult.Output, pattern)
            .Select(match => Version.TryParse(match.Groups["version"].Value, out var v) ? v : null)
            .Any(v => v is not null && v.Major == required.Major && v.Minor == required.Minor && v >= required);
    }

    public async Task<IReadOnlyCollection<string>> GetDotnetRuntimes()
    {
        var outputResult = await _dotnetRuntimesOutput.Value;
        return outputResult.Output.Split("\n");
    }

    public async Task<bool> InstallPostgres(int port = DefaultPostgresPort, string pass = DefaultPostgresPassword)
    {
        _logger.LogInformation("Installing PostgreSQL {Version}...", PostgresInstaller.Release);

        if (_isDryRun)
            return true;

        try
        {
            if (GetPostgresWindowsServices().Any(x => x.Version?.Major == PostgresInstaller.MajorVersion))
            {
                _logger.LogWarning("PostgreSQL is already installed. Use the existing instance");
                return false;
            }

            await PostgresInstaller.Install(port, pass);

            _logger.LogInformation("PostgreSQL installed");
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "PostgreSQL installation failed");
            return false;
        }
    }

    public Task<bool> InstallDotnetAspNetRuntime(string version)
        => InstallRuntime(DotnetRuntime.AspNet, version);

    public Task<bool> InstallDotnetDesktopRuntime(string version)
        => InstallRuntime(DotnetRuntime.Desktop, version);

    private async Task<bool> InstallRuntime(DotnetRuntime runtime, string version)
    {
        if (_isDryRun)
            return true;

        try
        {
            if (await IsDotnetRuntimeInstalled(runtime.Framework, version))
            {
                _logger.LogInformation("{Framework} is already installed", runtime.Framework);
                return true;
            }

            _logger.LogInformation("Downloading {Framework} from Microsoft", runtime.Framework);
            var installer = await runtime.Resolve(Version.Parse(version));

            _logger.LogInformation("Installing {Installer}", installer.Url.Segments.Last());
            var code = await installer.Run(["/install", "/quiet", "/norestart"]);

            if (code == 3010)
            {
                _logger.LogWarning("Windows needs a restart to finish installing {Framework}", runtime.Framework);
            }
            else if (code != 0)
            {
                throw new InvalidOperationException($"Runtime installer exited with code {code}");
            }

            return true;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to install {Framework}", runtime.Framework);
            return false;
        }
    }

    private async Task<ExecuteCommandResult> ExecuteDotnetCommand(string arguments)
    {
        try
        {
            var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            const string registryKey = @"HKEY_LOCAL_MACHINE\SOFTWARE\dotnet\Setup\InstalledVersions\x64";
            var location = Registry.GetValue(registryKey, "InstallLocation", null) as string
                ?? Path.Combine(programFiles, "dotnet");

            var dotnet = Path.Combine(location, "dotnet.exe");
            if (!File.Exists(dotnet))
                return new ExecuteCommandResult(-1, "", "The x64 .NET host was not found");

            var startInfo = new ProcessStartInfo
            {
                FileName = dotnet,
                Arguments = arguments,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                Environment = { ["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1" }
            };

            LogProcessStartInfo(startInfo);

            using var process = Process.Start(startInfo);

            if (process == null)
                return new ExecuteCommandResult(-1, string.Empty, "Failed to start process");

            return await TraceProcessOutputAndWaitForExitWithResult(process);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to execute dotnet command: {Arguments}", arguments);
            return new ExecuteCommandResult(-1, "", ex.ToString());
        }
    }

    private void LogProcessStartInfo(ProcessStartInfo startInfo)
        => _logger.LogInformation("!! {Command} {Arguments}", startInfo.FileName, startInfo.Arguments);

    private async Task<ExecuteCommandResult> TraceProcessOutputAndWaitForExitWithResult(Process process)
    {
        var processConsoleOutput = _options.Value.ProcessConsoleOutput;

        var outputBuilder = new StringBuilder();
        var errorBuilder = new StringBuilder();

        if (processConsoleOutput != null)
        {
            process.OutputDataReceived += (_, e) =>
            {
                if (e.Data == null)
                    return;

                outputBuilder.AppendLine(e.Data);
                processConsoleOutput.Invoke(e.Data);
            };
            process.ErrorDataReceived += (_, e) =>
            {
                if (e.Data == null)
                    return;

                errorBuilder.AppendLine(e.Data);
                processConsoleOutput.Invoke(e.Data);
            };

            process.BeginOutputReadLine();
            process.BeginErrorReadLine();

            await process.WaitForExitAsync();

            return new ExecuteCommandResult(process.ExitCode, outputBuilder.ToString(), errorBuilder.ToString());
        }
        else
        {
            string output = await process.StandardOutput.ReadToEndAsync();
            string error = await process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();

            return new ExecuteCommandResult(process.ExitCode, output, error);
        }
    }

    private static Version? ExtractPostgresVersion(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return null;

        var serviceNameMatch = PostgresServiceVersionRegex().Match(text);
        if (serviceNameMatch.Success)
        {
            var major = int.Parse(serviceNameMatch.Groups[1].Value);
            return new Version(major, 0, 0);
        }

        // Generic version pattern
        var match = PostgresVersionRegex().Match(text);
        if (!match.Success)
            return null;

        var vMajor = int.Parse(match.Groups[1].Value);
        var vMinor = match.Groups[2].Success ? int.Parse(match.Groups[2].Value) : 0;
        var vBuild = match.Groups[3].Success ? int.Parse(match.Groups[3].Value) : 0;

        return new Version(vMajor, vMinor, vBuild);
    }

    [GeneratedRegex(@"(\d+)(?:\.(\d+))?(?:\.(\d+))?")]
    private static partial Regex PostgresVersionRegex();

    [GeneratedRegex(@"postgresql-x64-(\d+)")]
    private static partial Regex PostgresServiceVersionRegex();
}

public record ExecuteCommandResult(int ExitCode, string Output, string Error);
