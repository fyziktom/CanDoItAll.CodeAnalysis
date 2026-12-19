using CanDoItAll.CodeAnalytics.Abstractions.Commands;
using CanDoItAll.CodeAnalytics.Tests.Support;

namespace CanDoItAll.CodeAnalytics.Tests.Integration;

[Collection(nameof(FixtureSolutionHost))]
public sealed class PersistenceFacts {
    [Fact]
    public async Task Persistence_snapshot_contains_er_ready_facts() {
        await FixtureSolutionHost.EnsurePreparedAsync();
        using var output = new TemporaryDirectoryScope();
        var service = ApplicationServiceFactory.Create(output.Path);

        var response = await service.BuildSnapshotAsync(new BuildArchitectureSnapshotCommand(FixturePaths.GetFixtureSolutionPath(), ForceRefresh: true));

        Assert.Contains(response.Snapshot.Facts.Entities, entity => entity.DisplayName == "Order" && entity.TableName == "Orders");
        Assert.Contains(response.Snapshot.Facts.Entities, entity => entity.RelationshipTargets.Count > 0);
        Assert.Contains(
            response.Snapshot.Facts.EntityRelationships,
            relationship => relationship.Kind == CanDoItAll.CodeAnalytics.Domain.Facts.EntityRelationshipKind.OneToMany ||
                relationship.Kind == CanDoItAll.CodeAnalytics.Domain.Facts.EntityRelationshipKind.Reference);
        Assert.Contains(response.Snapshot.Facts.DbContexts, dbContext => dbContext.DisplayName == "ReportingDbContext");
        Assert.Contains(
            response.Snapshot.Facts.Entities,
            entity => entity.DisplayName == "ReportingSnapshot" &&
                entity.TableName == "ReportingSnapshots" &&
                entity.Schema == "reporting");
    }
}
