using Fixture.TestImpact.Product;
using Xunit;

namespace Fixture.TestImpact.Tests.Integration;

public sealed class CalculatorIntegrationTests {
    [Fact]
    public void Add_composes_through_the_public_contract() {
        _ = Calculator.Add(4, 6);
    }
}
