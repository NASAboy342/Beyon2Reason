using System.Text.RegularExpressions;

namespace Beyon2Reason.Helper;

/// <summary>How a user-typed name becomes a file id. Shared by saved worlds and designed creatures, so neither can ever form a path.</summary>
public static partial class CreatureNameHelper
{
    /// <summary>Lower-case letters, digits, "-" and "_"; everything else becomes one "-". Never contains a path separator or a dot.</summary>
    public static string IdFromName(string name) => NotAllowed().Replace(name.Trim().ToLowerInvariant(), "-").Trim('-');

    public static bool IsValidId(string? id) => ValidId().IsMatch(id ?? "");

    [GeneratedRegex("[^a-z0-9_]+")]
    private static partial Regex NotAllowed();

    [GeneratedRegex("^[a-z0-9_][a-z0-9_-]{0,59}$")]
    private static partial Regex ValidId();
}
