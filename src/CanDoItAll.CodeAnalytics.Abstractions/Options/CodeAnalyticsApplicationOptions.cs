using System.Reflection;

namespace CanDoItAll.CodeAnalytics.Abstractions.Options;

public sealed record CodeAnalyticsApplicationOptions(
    string OutputRootPath,
    string GeneratorVersion,
    int MaxRecentSnapshots = 20,
    int MaxDiagramNodes = 80) {
    public static string DefaultGeneratorVersion { get; } = typeof(CodeAnalyticsApplicationOptions).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
        ?? throw new InvalidOperationException("The CodeAnalytics assembly is missing its build version.");
}
