using CanDoItAll.CodeAnalytics.Abstractions;
using CanDoItAll.CodeAnalytics.Abstractions.Queries;
using CanDoItAll.CodeAnalytics.Abstractions.Responses;
using CanDoItAll.CodeAnalytics.Domain.TestImpact;
using CanDoItAll.CodeAnalytics.Web.State;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Logging;

namespace CanDoItAll.CodeAnalytics.Web.Components.Pages;

public partial class TestImpactLab : IDisposable {
    [Parameter]
    [SupplyParameterFromQuery(Name = "repositoryRoot")]
    public string? RepositoryRoot { get; set; }

    [Parameter]
    [SupplyParameterFromQuery(Name = "primaryWorkspace")]
    public string? PrimaryWorkspace { get; set; }

    [Parameter]
    [SupplyParameterFromQuery(Name = "testWorkspaces")]
    public string? TestWorkspaces { get; set; }

    [Parameter]
    [SupplyParameterFromQuery(Name = "changedPaths")]
    public string? ChangedPaths { get; set; }

    [Parameter]
    [SupplyParameterFromQuery(Name = "intent")]
    public string? Intent { get; set; }

    [Inject]
    protected CodeAnalyticsWebSettings WebSettings { get; set; } = null!;

    [Inject]
    protected ITestImpactAnalysisService TestImpactAnalysisService { get; set; } = null!;

    [Inject]
    protected ILogger<TestImpactLab> Logger { get; set; } = null!;

    private TestImpactResponse? _response;
    private TestImpactQuery? _pendingQuery;
    private string? _errorMessage;
    private int _requestVersion;
    private int _pendingRequestVersion;
    private bool _analysisInFlight;
    private bool _isAnalyzing;
    private CancellationTokenSource? _requestCancellation;

    protected TestImpactResponse? AnalysisResponse => _response;

    protected bool IsAnalyzing => _isAnalyzing;

    protected override void OnParametersSet() {
        CancelCurrentAnalysis();
        _requestVersion++;
        _response = null;
        _pendingQuery = null;
        _errorMessage = null;
        _isAnalyzing = false;

        if (!HasRequest()) {
            return;
        }

        if (!TryCreateQuery(out var query, out var validationError)) {
            _errorMessage = validationError;
            return;
        }

        _pendingQuery = query;
        _pendingRequestVersion = _requestVersion;
        _requestCancellation = new CancellationTokenSource();
        _isAnalyzing = true;
    }

    protected override async Task OnAfterRenderAsync(bool firstRender) {
        if (!firstRender && !_isAnalyzing) {
            return;
        }

        if (!await AnalyzePendingRequestAsync()) {
            return;
        }

        await InvokeAsync(StateHasChanged);
    }

    protected async Task<bool> AnalyzePendingRequestAsync() {
        if (_analysisInFlight || _pendingQuery is null) {
            return false;
        }

        var query = _pendingQuery;
        var requestVersion = _pendingRequestVersion;
        var cancellationToken = _requestCancellation?.Token ?? CancellationToken.None;
        _pendingQuery = null;
        _analysisInFlight = true;

        try {
            var response = await TestImpactAnalysisService.AnalyzeAsync(query, cancellationToken);
            if (requestVersion == _requestVersion) {
                _response = response;
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) {
        }
        catch (Exception exception) {
            Logger.LogError(
                exception,
                "Test-impact analysis failed for {WorkspaceCount} workspace(s) and {ChangeCount} changed source path(s).",
                query.TestWorkspaces.Count,
                query.Changes.Count);
            if (requestVersion == _requestVersion) {
                _errorMessage = $"Test-impact analysis failed: {exception.Message}";
            }
        }
        finally {
            _analysisInFlight = false;
            if (requestVersion == _requestVersion) {
                _requestCancellation?.Dispose();
                _requestCancellation = null;
                _isAnalyzing = false;
            }
        }

        return true;
    }

    public void Dispose() {
        CancelCurrentAnalysis();
    }

    private void CancelCurrentAnalysis() {
        var cancellation = _requestCancellation;
        _requestCancellation = null;
        if (cancellation is null) {
            return;
        }

        cancellation.Cancel();
        cancellation.Dispose();
    }

    private bool HasRequest() {
        return !string.IsNullOrWhiteSpace(ChangedPaths);
    }

    private bool TryCreateQuery(out TestImpactQuery query, out string? validationError) {
        query = null!;
        validationError = null;

        var workspacePaths = SplitLines(TestWorkspaces);
        if (workspacePaths.Count == 0) {
            workspacePaths = [GetPrimaryWorkspace()];
        }

        if (!TryParseChanges(GetIntent(), out var changes, out validationError)) {
            return false;
        }

        var workspaces = workspacePaths
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(path => new TestWorkspaceInput(path, Path.GetFileNameWithoutExtension(path)))
            .ToArray();
        query = new TestImpactQuery(GetRepositoryRoot(), workspaces, changes);
        return true;
    }

    private bool TryParseChanges(
        ChangeBehaviorIntent behaviorIntent,
        out IReadOnlyList<ChangedCodeInput> changes,
        out string? validationError) {
        var parsedChanges = new List<ChangedCodeInput>();
        foreach (var line in SplitLines(ChangedPaths)) {
            var separatorIndex = line.LastIndexOf('|');
            var path = separatorIndex < 0 ? line : line[..separatorIndex].Trim();
            if (string.IsNullOrWhiteSpace(path)) {
                changes = [];
                validationError = $"A changed-path entry has no path: {line}";
                return false;
            }

            IReadOnlyList<ChangedLineRange> lineRanges = [];
            if (separatorIndex >= 0) {
                var rangeText = line[(separatorIndex + 1)..].Trim();
                if (!TryParseRanges(rangeText, out lineRanges)) {
                    changes = [];
                    validationError = $"Use one-based ranges such as 42, 42-67, or 42-67,91-94 after the path separator: {line}";
                    return false;
                }
            }

            parsedChanges.Add(new ChangedCodeInput(path, lineRanges, behaviorIntent));
        }

        if (parsedChanges.Count == 0) {
            changes = [];
            validationError = "Provide at least one actual changed source path.";
            return false;
        }

        changes = parsedChanges;
        validationError = null;
        return true;
    }

    private static bool TryParseRanges(string value, out IReadOnlyList<ChangedLineRange> ranges) {
        var parsedRanges = new List<ChangedLineRange>();
        foreach (var token in value.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)) {
            var bounds = token.Split('-', 2, StringSplitOptions.TrimEntries);
            if (!int.TryParse(bounds[0], out var startLine) || startLine < 1) {
                ranges = [];
                return false;
            }

            var endLine = startLine;
            if (bounds.Length == 2 && (!int.TryParse(bounds[1], out endLine) || endLine < startLine)) {
                ranges = [];
                return false;
            }

            parsedRanges.Add(new ChangedLineRange(startLine, endLine));
        }

        ranges = parsedRanges.Distinct().ToArray();
        return ranges.Count > 0;
    }

    private static IReadOnlyList<string> SplitLines(string? value) {
        return string.IsNullOrWhiteSpace(value)
            ? []
            : value.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    private string GetPrimaryWorkspace() {
        return string.IsNullOrWhiteSpace(PrimaryWorkspace)
            ? WebSettings.DefaultSolutionPath
            : PrimaryWorkspace.Trim();
    }

    private string GetRepositoryRoot() {
        if (!string.IsNullOrWhiteSpace(RepositoryRoot)) {
            return RepositoryRoot.Trim();
        }

        return Path.GetDirectoryName(GetPrimaryWorkspace()) ?? string.Empty;
    }

    private ChangeBehaviorIntent GetIntent() {
        return Enum.TryParse<ChangeBehaviorIntent>(Intent, ignoreCase: true, out var intent)
            ? intent
            : ChangeBehaviorIntent.Unknown;
    }
}
