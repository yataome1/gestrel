using System.Text;
using System.Text.RegularExpressions;

namespace Gestrel.Core.Rules;

/// <summary>
/// FR-21 / FR-23: exact or wildcard substring matching for window titles, classes, and process names.
/// Supported wildcards when fuzzy is enabled:
///   *       matches zero or more characters
///   ?       matches any single character
///   [abc]   matches any character in the set (supports ranges like [a-z] and negation [!abc] / [^abc])
/// Fuzzy matching matches anywhere in the target string (equivalent to *pattern*), case-insensitively.
/// </summary>
public static class WildcardMatcher
{
    private static readonly TimeSpan MatchTimeout = TimeSpan.FromMilliseconds(20);

    public static Func<string?, bool> Compile(string pattern, bool fuzzy, bool stripExe = false)
    {
        var trimmed = pattern.Trim();
        if (!fuzzy)
        {
            var expected = stripExe ? StripExe(trimmed) : trimmed;
            return value =>
            {
                if (value is null) return false;
                var candidate = stripExe ? StripExe(value) : value;
                return string.Equals(candidate, expected, StringComparison.OrdinalIgnoreCase);
            };
        }

        var regex = CompileWildcardRegex(trimmed);
        return value =>
        {
            if (value is null) return false;
            try
            {
                if (regex.IsMatch(value)) return true;
                return stripExe && regex.IsMatch(StripExe(value));
            }
            catch (RegexMatchTimeoutException)
            {
                return false;
            }
        };
    }

    public static bool IsMatch(string? value, string pattern, bool fuzzy, bool stripExe = false) =>
        Compile(pattern, fuzzy, stripExe)(value);

    public static string StripExe(string name)
    {
        var n = name.Trim();
        return n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? n[..^4] : n;
    }

    /// <summary>Translates a glob pattern (*, ?, [chars]) into a substring regex.</summary>
    internal static Regex CompileWildcardRegex(string pattern)
    {
        var sb = new StringBuilder(pattern.Length * 2);
        for (var i = 0; i < pattern.Length; i++)
        {
            var c = pattern[i];
            switch (c)
            {
                case '*':
                    sb.Append(".*");
                    break;
                case '?':
                    sb.Append('.');
                    break;
                case '[':
                    var close = FindClosingBracket(pattern, i);
                    if (close > i + 1)
                    {
                        AppendCharClass(sb, pattern.AsSpan(i + 1, close - i - 1));
                        i = close;
                    }
                    else
                    {
                        sb.Append(@"\[");
                    }

                    break;
                default:
                    sb.Append(Regex.Escape(c.ToString()));
                    break;
            }
        }

        return new Regex(sb.ToString(), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Singleline, MatchTimeout);
    }

    private static int FindClosingBracket(string pattern, int openIndex)
    {
        var start = openIndex + 1;
        if (start < pattern.Length && pattern[start] is '!' or '^') start++;
        if (start < pattern.Length && pattern[start] == ']') start++; // literal ] right after [ or [!
        for (var i = start; i < pattern.Length; i++)
        {
            if (pattern[i] == ']') return i;
        }

        return -1;
    }

    private static void AppendCharClass(StringBuilder sb, ReadOnlySpan<char> body)
    {
        sb.Append('[');
        var i = 0;
        if (body.Length > 0 && body[0] is '!' or '^')
        {
            sb.Append('^');
            i = 1;
        }

        for (; i < body.Length; i++)
        {
            var ch = body[i];
            if (ch is '\\' or '[')
                sb.Append('\\');
            sb.Append(ch);
        }

        sb.Append(']');
    }
}
