using System.Diagnostics;

namespace CanDoItAll.CodeAnalytics.Tests.Support;

public static class TestImpactFixtureHost {
    private static readonly Lazy<Task> Preparation = new(PrepareAsync);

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

    public static Task EnsurePreparedAsync() => Preparation.Value;

    private static async Task PrepareAsync() {
        await RestoreAsync(GetUnitSolutionPath()).ConfigureAwait(false);
        await RestoreAsync(GetIntegrationSolutionPath()).ConfigureAwait(false);
        await RestoreAsync(GetHazardSolutionPath()).ConfigureAwait(false);
    }

    private static Task RestoreAsync(string solutionPath) {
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

        return FixtureSolutionHost.RestoreAsync(startInfo);
    }
}
