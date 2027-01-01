using System;
using System.Globalization;
using System.Text;

namespace FiveDo.Core;

/// <summary>
/// Formats Serilog-style named message templates for <see cref="IAppLogger"/> calls that
/// carry structured arguments, so UI and library code does not need a Serilog logger type.
/// </summary>
internal static class AppLogTemplate
{
    internal static string Format(string template, object?[] args)
    {
        if (args.Length == 0 || template.Length == 0)
        {
            return template;
        }

        var builder = new StringBuilder(template.Length + 16);
        var argIndex = 0;
        for (var index = 0; index < template.Length; index++)
        {
            char character = template[index];
            if (character == '{')
            {
                if (index + 1 < template.Length && template[index + 1] == '{')
                {
                    builder.Append('{');
                    index++;
                    continue;
                }

                int close = template.IndexOf('}', index + 1);
                if (close > index)
                {
                    string token = template[(index + 1)..close];
                    if (token.Length > 0 && token[0] is '@' or '$')
                    {
                        token = token[1..];
                    }

                    string? format = null;
                    int colon = token.IndexOf(':');
                    if (colon >= 0)
                    {
                        format = token[(colon + 1)..];
                        token = token[..colon];
                    }

                    if (token.Length > 0 && argIndex < args.Length)
                    {
                        builder.Append(FormatValue(args[argIndex++], format));
                        index = close;
                        continue;
                    }
                }
            }
            else if (character == '}' && index + 1 < template.Length && template[index + 1] == '}')
            {
                builder.Append('}');
                index++;
                continue;
            }

            builder.Append(character);
        }

        return builder.ToString();
    }

    private static string FormatValue(object? value, string? format)
    {
        if (value is null)
        {
            return string.Empty;
        }

        if (value is IFormattable formattable)
        {
            return formattable.ToString(format, CultureInfo.InvariantCulture);
        }

        return value.ToString() ?? string.Empty;
    }
}
