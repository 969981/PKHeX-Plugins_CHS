using Xunit;

namespace AutoModTests;

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class GlobalStateTestCollection
{
    public const string Name = "ALM global state";
}
