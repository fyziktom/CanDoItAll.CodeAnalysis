using Fixture.TestImpact.Product;
using Xunit;

namespace Fixture.TestImpact.Tests.Hazard;

public sealed class DynamicHazardTests {
    [Fact]
    public void Add_returns_sum() {
        _ = Calculator.Add(2, 3);
    }

    private static object InvokeUnknown(dynamic value) {
        return value.Calculate();
    }
}
