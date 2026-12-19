using System.Diagnostics;
using System.Text;

namespace CanDoItAll.CodeAnalytics.Tests.Support;

public static class FixtureSolutionHost {
    private static readonly Lock SyncLock = new();
    private static bool _isPrepared;

    public static void EnsurePrepared() {
        lock (SyncLock) {
            if (_isPrepared) {
                return;
            }

            var solutionPath = FixturePaths.GetFixtureSolutionPath();
            var startInfo = new ProcessStartInfo {
                FileName = "dotnet",
                ArgumentList = { "restore", solutionPath },
                RedirectStandardError = true,
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };

            Restore(startInfo);
            _isPrepared = true;
        }
    }

    internal static void Restore(ProcessStartInfo startInfo) {
        using var process = new Process { StartInfo = startInfo };
        var output = new StringBuilder();
        var errors = new StringBuilder();
        process.OutputDataReceived += (_, args) => output.AppendLine(args.Data);
        process.ErrorDataReceived += (_, args) => errors.AppendLine(args.Data);
        if (!process.Start()) {
            throw new InvalidOperationException("Could not start dotnet restore for the fixture solution.");
        }

        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        process.WaitForExit();
        if (process.ExitCode != 0) {
            throw new InvalidOperationException(
                $"Fixture restore exited with code {process.ExitCode}.{Environment.NewLine}{output}{errors}");
        }
    }
}
