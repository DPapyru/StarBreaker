#nullable enable

using Xunit;

namespace StarBreaker.Tests;

/// <summary>
/// 为共享静态系统状态的测试定义禁止并行执行的 xUnit 测试集合。
/// </summary>
[CollectionDefinition("StaticSystems", DisableParallelization = true)]
public sealed class StaticSystemsDefinition
{
}
