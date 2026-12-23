using System.Text;

namespace Bennewitz.Ninja.Testing;

/// <summary>Reads C# source as text, for guards that scan it. Linked by each project that needs it.</summary>
internal static class CSharpSource
{
    /// <summary>
    /// The source with every <c>//</c> and <c>/* */</c> comment removed and every string and char
    /// literal kept, so a commented-out Claude path does not count and a Claude path in a string
    /// does. Newlines inside block comments are kept so lines stay lines.
    /// </summary>
    public static string StripComments(string source)
    {
        StringBuilder output = new(source.Length);
        int i = 0;
        while (i < source.Length)
        {
            char c = source[i];
            char next = i + 1 < source.Length ? source[i + 1] : '\0';
            if (c == '/' && next == '/')
            {
                while (i < source.Length && source[i] != '\n')
                {
                    i++;
                }

                continue;
            }

            if (c == '/' && next == '*')
            {
                i += 2;
                while (i < source.Length && !(source[i] == '*' && i + 1 < source.Length && source[i + 1] == '/'))
                {
                    if (source[i] == '\n')
                    {
                        output.Append('\n');
                    }

                    i++;
                }

                i += 2;
                continue;
            }

            if (c == '"')
            {
                i = CopyString(source, i, output);
                continue;
            }

            if (c == '\'')
            {
                output.Append(c);
                i++;
                while (i < source.Length && source[i] != '\'' && source[i] != '\n')
                {
                    if (source[i] == '\\' && i + 1 < source.Length)
                    {
                        output.Append(source[i]);
                        i++;
                    }

                    output.Append(source[i]);
                    i++;
                }

                if (i < source.Length && source[i] == '\'')
                {
                    output.Append('\'');
                    i++;
                }

                continue;
            }

            output.Append(c);
            i++;
        }

        return output.ToString();
    }

    /// <summary>Copies one string literal starting at its opening quote; returns the index after it.</summary>
    private static int CopyString(string source, int start, StringBuilder output)
    {
        int quotes = 0;
        while (start + quotes < source.Length && source[start + quotes] == '"')
        {
            quotes++;
        }

        // A raw string literal: three or more quotes open it, the same run closes it.
        if (quotes >= 3)
        {
            string fence = new('"', quotes);
            int end = source.IndexOf(fence, start + quotes, StringComparison.Ordinal);
            end = end < 0 ? source.Length : end + quotes;
            output.Append(source, start, end - start);
            return end;
        }

        bool verbatim = false;
        for (int back = start - 1; back >= 0 && (source[back] == '@' || source[back] == '$'); back--)
        {
            verbatim |= source[back] == '@';
        }

        int i = start + 1;
        output.Append('"');
        while (i < source.Length)
        {
            char c = source[i];
            if (verbatim && c == '"' && i + 1 < source.Length && source[i + 1] == '"')
            {
                output.Append("\"\"");
                i += 2;
                continue;
            }

            if (!verbatim && c == '\\' && i + 1 < source.Length)
            {
                output.Append(c).Append(source[i + 1]);
                i += 2;
                continue;
            }

            output.Append(c);
            i++;
            if (c == '"' || (!verbatim && c == '\n'))
            {
                break;
            }
        }

        return i;
    }
}
