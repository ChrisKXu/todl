using System.Text.RegularExpressions;

namespace Todl.CommandLine.Manifest;

/// <summary>
/// Recognizes the surface syntax of a NuGet version requirement ("1.0", "1.*",
/// "1.0.0-beta.1", "[1.0,2.0)", ...). It only answers "does this look like a
/// version?" so the manifest loader can tell a NuGet reference from a relative
/// project path; it does not validate semantics (ordering of bounds, etc.) —
/// NuGet does that at restore time. This deliberately avoids a dependency on
/// NuGet.Versioning, whose assembly would otherwise have to stay in lockstep
/// with the NuGet copy inside whichever .NET SDK builds local project references.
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

    // [1.0] (exact), [1.0,2.0), (1.0,), (,2.0] — at least one bound; a single
    // bound with no comma is only valid as the inclusive "[1.0]" form.
    private const string Bracketed =
        $@"\[\s*{Bound}\s*\]|[\[(]\s*(?:{Bound}\s*,\s*(?:{Bound})?|,\s*{Bound})\s*[\])]";

    [GeneratedRegex($@"^\s*(?:{Bound}|{Bracketed})\s*$", RegexOptions.CultureInvariant)]
    private static partial Regex Pattern();

    public static bool IsVersionRange(string value) => Pattern().IsMatch(value);
}
