using System.Collections.Generic;
using FluentAssertions;
using Todl.Compiler.CodeAnalysis.Text;
using Xunit;

namespace Todl.Compiler.Tests.ExecutionTests;

public sealed class NullableValueTypeTests
{
    private const string Imports
        = "import { NullableTestHelper, NullableTestHolder } from Todl::Compiler::Tests;\nimport { DateTime } from System;\n";

    public static IEnumerable<object[]> Cases()
    {
        // nullable values from CLR calls and default array elements
        yield return new object[] { "bool Run() { const int?[] xs = new int?[2]; return xs[0].HasValue; }", false };
        yield return new object[] { Imports + "int Run() { const int? m = NullableTestHelper.Make(true, 8); return m.Value; }", 8 };
        yield return new object[] { Imports + "bool Run() { const int? m = NullableTestHelper.Make(false, 8); return m.HasValue; }", false };
        yield return new object[] { Imports + "int Run() { return NullableTestHelper.Make(true, 5).GetValueOrDefault(9); }", 5 };
        yield return new object[] { Imports + "int Run() { return NullableTestHelper.Make(false, 5).GetValueOrDefault(9); }", 9 };
        yield return new object[] { Imports + "bool Run() { return NullableTestHelper.Make(true, 3).HasValue; }", true };
        yield return new object[] { Imports + "string Run() { return NullableTestHelper.Describe(NullableTestHelper.Make(true, 4)); }", "value:4" };
        yield return new object[] { Imports + "string Run() { return NullableTestHelper.Describe(NullableTestHelper.Make(false, 4)); }", "empty" };
        yield return new object[] { Imports + "int Run() { return NullableTestHelper.Echo(NullableTestHelper.Make(true, 7)).Value; }", 7 };
        yield return new object[] { Imports + "int? Id(int? v) { return v; } int Run() { return Id(NullableTestHelper.Make(true, 6)).Value; }", 6 };
        yield return new object[] { Imports + "int Run() { let int?[] xs = new int?[1]; xs[0] = NullableTestHelper.Make(true, 4); return xs[0].Value; }", 4 };
        yield return new object[] { "bool Run() { let int?[] xs = new int?[2]; return xs[1].HasValue; }", false };
        yield return new object[] { "int Run() { const x = new int?(5); return x.Value; }", 5 };
        yield return new object[] { "int Run() { const x = new int?(value: 7); return x.GetValueOrDefault(); }", 7 };
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void NullableValueTypesShouldProduceExpectedResult(string source, object expected)
    {
        var (assemblyDefinition, diagnostics) = TestUtils.Compile(SourceText.FromString($"{source}\nvoid Main() {{}}"));
        diagnostics.Should().BeEmpty();
        assemblyDefinition.Should().NotBeNull();

        object result = null;
        TestUtils.RunAssembly(assemblyDefinition, assembly =>
        {
            result = assembly.EntryPoint.DeclaringType.GetMethod("Run").Invoke(null, null);
        });

        result.Should().Be(expected);
    }

    [Fact]
    public void NullableParametersAndReturnsHaveNullableClrSignatures()
    {
        var (assemblyDefinition, _) = TestUtils.Compile(SourceText.FromString(
            "int? Echo(int? a) { return a; }\nint?[] Many(long? a) { return new int?[1]; }\nvoid Main() {}"));

        TestUtils.RunAssembly(assemblyDefinition, assembly =>
        {
            var type = assembly.EntryPoint.DeclaringType;
            var echo = type.GetMethod("Echo");

            echo.ReturnType.Should().Be(typeof(int?));
            echo.GetParameters()[0].ParameterType.Should().Be(typeof(int?));
            echo.Invoke(null, [null]).Should().BeNull();
            echo.Invoke(null, [3]).Should().Be(3);

            type.GetMethod("Many").ReturnType.Should().Be(typeof(int?[]));
            type.GetMethod("Many").GetParameters()[0].ParameterType.Should().Be(typeof(long?));
        });
    }
}
