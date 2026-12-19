using System.Diagnostics;

namespace CanDoItAll.CodeAnalytics.Tests.Support;

public static class FixtureSolutionHost {
    private static readonly Lazy<Task> Preparation = new(() => RestoreAsync(new ProcessStartInfo {
        FileName = "dotnet",
        ArgumentList = { "restore", FixturePaths.GetFixtureSolutionPath() },
        RedirectStandardError = true,
        RedirectStandardOutput = true,
        UseShellExecute = false,
        CreateNoWindow = true,
    }));

    public static Task EnsurePreparedAsync() => Preparation.Value;

    internal static async Task RestoreAsync(ProcessStartInfo startInfo) {
        startInfo.ArgumentList.Add("--disable-build-servers");
        using var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException("Could not start dotnet restore for the fixture solution.");
        var output = process.StandardOutput.ReadToEndAsync();
        var errors = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync().ConfigureAwait(false);
        var logs = await Task.WhenAll(output, errors).ConfigureAwait(false);
        if (process.ExitCode != 0) {
            throw new InvalidOperationException(
                $"Fixture restore exited with code {process.ExitCode}.{Environment.NewLine}{string.Join(Environment.NewLine, logs)}");
        }
    }
}
