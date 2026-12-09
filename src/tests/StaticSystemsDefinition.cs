#nullable enable

using Xunit;

namespace StarBreaker.Tests;

/// <summary>
/// Defines the non-parallel xUnit test collection for tests sharing static system state.
/// </summary>
[CollectionDefinition("StaticSystems", DisableParallelization = true)]
public sealed class StaticSystemsDefinition
{
}
