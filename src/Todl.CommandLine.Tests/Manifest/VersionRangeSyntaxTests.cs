using FluentAssertions;
using Todl.CommandLine.Manifest;
using Xunit;

namespace Todl.CommandLine.Tests.Manifest;

public sealed class VersionRangeSyntaxTests
{
    [Theory]
    [InlineData("1")]
    [InlineData("1.0")]
    [InlineData("13.0.3")]
    [InlineData("1.0.0.0")]
    [InlineData("1.0.0-beta.1")]
    [InlineData("1.0.0-beta.1+build.5")]
    [InlineData("1.0.0+meta")]
    [InlineData("1.*")]
    [InlineData("1.0.*")]
    [InlineData("*")]
    [InlineData("1.0.0-*")]
    [InlineData("1.0.0-beta*")]
    [InlineData("[1.0]")]
    [InlineData("[1.0,2.0)")]
    [InlineData("(1.0,)")]
    [InlineData("(,2.0]")]
    [InlineData("[1.0, 2.0]")]
    [InlineData("[1.*,2.0)")]
    [InlineData(" 1.0 ")]
    public void VersionSyntaxIsRecognized(string value)
        => VersionRangeSyntax.IsVersionRange(value).Should().BeTrue();

    [Theory]
    [InlineData("")]
    [InlineData("../MyLib")]
    [InlineData("./2.0")]
    [InlineData("MyLib")]
    [InlineData("2024Lib")]
    [InlineData("v1.0")]
    [InlineData("1.0.csproj")]
    [InlineData("C:\\libs\\1.0")]
    [InlineData("../1.0")]
    [InlineData("1.0.0-")]
    [InlineData("1..0")]
    [InlineData("1.0.0-beta.01")]
    [InlineData("1.2.3.4.5")]
    [InlineData("1.0,2.0")]
    [InlineData("[1.0")]
    [InlineData("(1.0)")]
    [InlineData("[]")]
    [InlineData("(,)")]
    [InlineData("[1.0,2.0,3.0]")]
    public void PathsAndMalformedVersionsAreNotRecognized(string value)
        => VersionRangeSyntax.IsVersionRange(value).Should().BeFalse();
}
