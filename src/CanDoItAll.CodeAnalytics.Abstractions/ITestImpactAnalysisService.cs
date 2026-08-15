using CanDoItAll.CodeAnalytics.Abstractions.Queries;
using CanDoItAll.CodeAnalytics.Abstractions.Responses;

namespace CanDoItAll.CodeAnalytics.Abstractions;

public interface ITestImpactAnalysisService {
    Task<TestImpactResponse> AnalyzeAsync(
        TestImpactQuery query,
        CancellationToken cancellationToken = default);
}
