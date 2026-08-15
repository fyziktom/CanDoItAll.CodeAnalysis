using System.Diagnostics;

namespace CanDoItAll.CodeAnalytics.Tests.Support;

public static class TestImpactFixtureHost {
    private static readonly Lock SyncLock = new();
    private static bool _isPrepared;

    public static string GetFixtureRoot() {
        return Path.Combine(
            RepositoryRootLocator.FindRepositoryRoot(),
            "tests",
            "fixtures",
            "Fixture.TestImpact");
    }

    public static string GetUnitSolutionPath() {
        return Path.Combine(GetFixtureRoot(), "Fixture.TestImpact.Tests.Unit.slnx");
    }

    public static string GetIntegrationSolutionPath() {
        return Path.Combine(GetFixtureRoot(), "Fixture.TestImpact.Tests.Integration.slnx");
    }

    public static string GetHazardSolutionPath() {
        return Path.Combine(GetFixtureRoot(), "Fixture.TestImpact.Tests.Hazard.slnx");
    }

    public static string GetProductSourcePath() {
        return Path.Combine(
            GetFixtureRoot(),
            "src",
            "Fixture.TestImpact.Product",
            "Calculator.cs");
    }

    public static string GetSemanticRelationshipsSourcePath() {
        return Path.Combine(
            GetFixtureRoot(),
            "src",
            "Fixture.TestImpact.Product",
            "SemanticRelationships.cs");
    }

    public static void EnsurePrepared() {
        lock (SyncLock) {
            if (_isPrepared) {
                return;
            }

            Restore(GetUnitSolutionPath());
            Restore(GetIntegrationSolutionPath());
            Restore(GetHazardSolutionPath());
            _isPrepared = true;
        }
    }

    private static void Restore(string solutionPath) {
        var nugetConfigPath = Path.Combine(
            RepositoryRootLocator.FindRepositoryRoot(),
            "NuGet.config");
        var isolatedAppDataPath = Path.Combine(
            Path.GetTempPath(),
            "CanDoItAll.CodeAnalytics.Tests",
            "AppData");
        Directory.CreateDirectory(isolatedAppDataPath);
        var startInfo = new ProcessStartInfo {
            FileName = "dotnet",
            ArgumentList = {
                "restore",
                solutionPath,
                "--configfile",
                nugetConfigPath,
                "--nologo",
            },
            WorkingDirectory = GetFixtureRoot(),
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        startInfo.Environment["APPDATA"] = isolatedAppDataPath;

        using var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException("Could not start dotnet restore for the test-impact fixture.");
        var outputTask = process.StandardOutput.ReadToEndAsync();
        var errorTask = process.StandardError.ReadToEndAsync();
        process.WaitForExit();
        Task.WaitAll(outputTask, errorTask);

        if (process.ExitCode != 0) {
            throw new InvalidOperationException(
                $"Test-impact fixture restore failed.{Environment.NewLine}{outputTask.Result}{Environment.NewLine}{errorTask.Result}");
        }
    }
}
