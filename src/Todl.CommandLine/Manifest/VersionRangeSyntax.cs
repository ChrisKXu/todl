using System.Text.RegularExpressions;

namespace Todl.CommandLine.Manifest;

/// <summary>
/// Syntax-only check that a string looks like a NuGet version requirement, so the
/// manifest loader can tell it from a relative project path. NuGet validates the
/// semantics at restore time. Replaces NuGet.Versioning, which would otherwise have
/// to match the copy inside the SDK that builds local project references.
/// </summary>
internal static partial class VersionRangeSyntax
{
    private const string PrereleaseIdentifier = @"(?:0|[1-9][0-9]*|[0-9]*[A-Za-z\-][0-9A-Za-z\-]*)";
    private const string Prerelease = $@"-{PrereleaseIdentifier}(\.{PrereleaseIdentifier})*";
    private const string Metadata = @"\+[0-9A-Za-z\-]+(\.[0-9A-Za-z\-]+)*";
    private const string Numeric = @"[0-9]+(\.[0-9]+){0,3}";

    // 1, 1.0, 1.0.0.0, 1.0.0-beta.1, 1.0.0+build
    private const string Version = $"{Numeric}({Prerelease})?({Metadata})?";

    // *, 1*, 1.*, 1.2.3.*, 1.0*, 1.0.0-*, 1.0.0-beta*
    private const string Floating = $@"\*|[0-9]+(\.[0-9]+){{0,3}}\.?\*|[0-9]+(\.[0-9]+){{0,2}}-[0-9A-Za-z\-.]*\*";

    private const string Bound = $"(?:{Version}|{Floating})";

    // [1.0], [1.0,2.0), (1.0,), (,2.0]; a lone bound is only valid as "[1.0]".
    private const string Bracketed =
        $@"\[\s*{Bound}\s*\]|[\[(]\s*(?:{Bound}\s*,\s*(?:{Bound})?|,\s*{Bound})\s*[\])]";

    [GeneratedRegex($@"^\s*(?:{Bound}|{Bracketed})\s*$", RegexOptions.CultureInvariant)]
    private static partial Regex Pattern();

    public static bool IsVersionRange(string value) => Pattern().IsMatch(value);
}
