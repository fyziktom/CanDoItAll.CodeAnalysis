using Fixture.TestImpact.Product;
using Xunit;

namespace Fixture.TestImpact.Tests.Unit;

public sealed class CalculatorUnitTests {
    [Fact]
    public void Add_returns_sum() {
        _ = Calculator.Add(2, 3);
    }

    [Fact]
    public void Target_typed_initializer_runs_on_construction() {
        _ = new OperationConsumer();
    }

    [Fact]
    public void Inherited_initializer_runs_on_implicit_derived_construction() {
        _ = new ImplicitDerivedConsumer();
    }

    [Fact]
    public void Indexer_access_is_bound() {
        _ = new OperationConsumer().Read();
    }

    [Fact]
    public void Static_initializer_runs_before_static_member() {
        _ = StaticInitializedConsumer.Touch();
    }

    [Fact]
    public void Interface_dispatch_is_bound() {
        _ = PolymorphicConsumer.ThroughInterface(new Processor());
    }

    [Fact]
    public void Override_dispatch_is_bound() {
        _ = PolymorphicConsumer.ThroughBase(new Processor());
    }
}
