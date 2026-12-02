using CanDoItAll.CodeAnalytics.Domain.Snapshot;
using CanDoItAll.CodeAnalytics.Workspace.Inventory;
using CanDoItAll.CodeAnalytics.Workspace.Loading;
using CanDoItAll.CodeAnalytics.Workspace.Normalization;

var loader = new MsBuildWorkspaceLoader(new AnalysisRequestNormalizer(), new ProjectFileInventoryReader());
var request = new AnalysisRequest(args.Single(), [], [], false, false, false, false, false);
using var workspace = await loader.LoadAsync(request);
foreach (var diagnostic in workspace.Diagnostics) {
    Console.Error.WriteLine(diagnostic);
}

Console.WriteLine($"Loaded {workspace.Projects.Count} project(s) and {workspace.Documents.Count} document(s).");
return workspace.Projects.Count == 1 && workspace.Documents.Count > 0 && workspace.Diagnostics.Count == 0 ? 0 : 1;
