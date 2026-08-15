namespace Fixture.TestImpact.Product;

public class BaseConsumer {
    public BaseConsumer(int seed) {
        Seed = seed;
    }

    public int Seed { get; }
}

public sealed class Dependency {
    private bool _created;

    public Dependency() {
        _created = true;
    }

    public int this[int index] => _created ? index + 1 : 0;
}

public sealed class OperationConsumer : BaseConsumer {
    private readonly Dependency _dependency = new();

    public OperationConsumer()
        : base(42) {
    }

    public int Read() {
        return _dependency[Seed];
    }
}

public class InheritedInitializerBase {
    protected Dependency Dependency { get; } = new();
}

public sealed class ImplicitDerivedConsumer : InheritedInitializerBase {
}

public static class StaticInitializerHelper {
    public static int Create() {
        return 7;
    }
}

public static class StaticInitializedConsumer {
    public static int Value { get; } = StaticInitializerHelper.Create();

    public static int Touch() {
        return 42;
    }
}

public interface IProcessor {
    int Process(int value);
}

public class BaseProcessor {
    public virtual int Transform(int value) {
        return value + 1;
    }
}

public sealed class Processor : BaseProcessor, IProcessor {
    public int Process(int value) {
        return Transform(value);
    }

    public override int Transform(int value) {
        return base.Transform(value);
    }
}

public static class PolymorphicConsumer {
    public static int ThroughInterface(IProcessor processor) {
        return processor.Process(1);
    }

    public static int ThroughBase(BaseProcessor processor) {
        return processor.Transform(1);
    }
}
