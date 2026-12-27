using System.Diagnostics;

namespace DnsSwitcher.Services;

public sealed class StartupService
{
    public const string TaskName = "DnsSwitcher_AutoStart";

    public async Task<bool> IsAutoStartEnabledAsync(CancellationToken cancellationToken = default)
    {
        (int exitCode, _, _) = await RunSchtasksAsync($"/Query /TN \"{TaskName}\"", cancellationToken).ConfigureAwait(false);
        return exitCode == 0;
    }

    public async Task<bool> EnableAutoStartAsync(CancellationToken cancellationToken = default)
    {
        string? exePath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(exePath))
        {
            exePath = Process.GetCurrentProcess().MainModule?.FileName;
        }

        if (string.IsNullOrWhiteSpace(exePath))
        {
            return false;
        }

        string taskCommand = $"\\\"{exePath}\\\" --minimized";
        string args = $"/Create /TN \"{TaskName}\" /TR \"{taskCommand}\" /SC ONLOGON /RL HIGHEST /F";
        (int exitCode, _, _) = await RunSchtasksAsync(args, cancellationToken).ConfigureAwait(false);
        return exitCode == 0;
    }

    public async Task<bool> DisableAutoStartAsync(CancellationToken cancellationToken = default)
    {
        if (!await IsAutoStartEnabledAsync(cancellationToken).ConfigureAwait(false))
        {
            return true;
        }

        (int exitCode, _, _) = await RunSchtasksAsync($"/Delete /TN \"{TaskName}\" /F", cancellationToken).ConfigureAwait(false);
        return exitCode == 0;
    }

    public Task<bool> SetAutoStartAsync(bool enabled, CancellationToken cancellationToken = default) =>
        enabled ? EnableAutoStartAsync(cancellationToken) : DisableAutoStartAsync(cancellationToken);

    private static async Task<(int ExitCode, string StdOut, string StdErr)> RunSchtasksAsync(
        string arguments,
        CancellationToken cancellationToken)
    {
        ProcessStartInfo psi = new()
        {
            FileName = "schtasks.exe",
            Arguments = arguments,
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };

        using Process process = Process.Start(psi)
            ?? throw new InvalidOperationException("Unable to start schtasks.exe");

        Task<string> outTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
        Task<string> errTask = process.StandardError.ReadToEndAsync(cancellationToken);
        await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);

        return (process.ExitCode, await outTask.ConfigureAwait(false), await errTask.ConfigureAwait(false));
    }
}
