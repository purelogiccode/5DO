using System;
using System.Globalization;
using System.Text;

namespace FiveDo.Host.Debugging;

/// <summary>
/// Small helpers for the GDB Remote Serial Protocol packet framing and hexadecimal fields.
/// </summary>
internal static class GdbProtocol
{
    /// <summary>Formats a payload as a GDB RSP packet with escaping and checksum.</summary>
    /// <param name="payload">Unescaped packet payload.</param>
    /// <returns>The complete wire packet, including <c>$</c>, <c>#</c>, and checksum.</returns>
    internal static string EncodePacket(string payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        var builder = new StringBuilder(payload.Length + 4);
        builder.Append('$');
        byte checksum = 0;
        foreach (char character in payload)
        {
            byte value = (byte)character;
            if (value is (byte)'$' or (byte)'#' or (byte)'}' or (byte)'*')
            {
                builder.Append('}');
                checksum = unchecked((byte)(checksum + (byte)'}'));
                value ^= 0x20;
            }

            checksum = unchecked((byte)(checksum + value));
            builder.Append((char)value);
        }

        builder.Append('#');
        builder.Append(checksum.ToString("x2", CultureInfo.InvariantCulture));
        return builder.ToString();
    }

    /// <summary>Gets the checksum of raw escaped packet bytes between <c>$</c> and <c>#</c>.</summary>
    /// <param name="raw">Raw bytes as transmitted, including escape prefixes.</param>
    /// <returns>The modulo-256 checksum.</returns>
    internal static byte ComputeChecksum(ReadOnlySpan<byte> raw)
    {
        byte checksum = 0;
        foreach (byte value in raw)
        {
            checksum = unchecked((byte)(checksum + value));
        }

        return checksum;
    }

    /// <summary>Parses a hexadecimal number with no prefix.</summary>
    /// <param name="text">Hexadecimal text.</param>
    /// <param name="value">Parsed value.</param>
    /// <returns><see langword="true"/> when the text is a valid 32-bit hexadecimal number.</returns>
    internal static bool TryParseUInt32(string? text, out uint value)
    {
        if (string.IsNullOrEmpty(text))
        {
            value = 0;
            return false;
        }

        return uint.TryParse(
            text,
            NumberStyles.AllowHexSpecifier,
            CultureInfo.InvariantCulture,
            out value);
    }

    /// <summary>Formats a register or 32-bit field as eight lowercase hexadecimal digits.</summary>
    /// <param name="value">Value to format.</param>
    /// <returns>The big-endian byte sequence in hexadecimal.</returns>
    internal static string FormatUInt32(uint value)
    {
        return value.ToString("x8", CultureInfo.InvariantCulture);
    }

    /// <summary>Formats a byte as two lowercase hexadecimal digits.</summary>
    /// <param name="value">Byte to format.</param>
    /// <returns>The two-digit hexadecimal string.</returns>
    internal static string FormatByte(byte value)
    {
        return value.ToString("x2", CultureInfo.InvariantCulture);
    }

    /// <summary>Parses a hexadecimal byte pair.</summary>
    /// <param name="first">High nibble character.</param>
    /// <param name="second">Low nibble character.</param>
    /// <param name="value">Parsed byte.</param>
    /// <returns><see langword="true"/> when both characters are hexadecimal digits.</returns>
    internal static bool TryParseHexByte(char first, char second, out byte value)
    {
        if (TryParseNibble(first, out int high) && TryParseNibble(second, out int low))
        {
            value = (byte)((high << 4) | low);
            return true;
        }

        value = 0;
        return false;
    }

    /// <summary>Decodes hexadecimal text into bytes.</summary>
    /// <param name="text">Hexadecimal text with an even number of digits.</param>
    /// <param name="bytes">Decoded bytes.</param>
    /// <returns><see langword="true"/> when the text was valid.</returns>
    internal static bool TryDecodeHex(string text, out byte[] bytes)
    {
        if (text.Length % 2 != 0)
        {
            bytes = [];
            return false;
        }

        bytes = new byte[text.Length / 2];
        for (var i = 0; i < bytes.Length; i++)
        {
            if (!TryParseHexByte(text[i * 2], text[(i * 2) + 1], out bytes[i]))
            {
                bytes = [];
                return false;
            }
        }

        return true;
    }

    private static bool TryParseNibble(char character, out int value)
    {
        if (character is >= '0' and <= '9')
        {
            value = character - '0';
            return true;
        }

        if (character is >= 'a' and <= 'f')
        {
            value = character - 'a' + 10;
            return true;
        }

        if (character is >= 'A' and <= 'F')
        {
            value = character - 'A' + 10;
            return true;
        }

        value = 0;
        return false;
    }
}
