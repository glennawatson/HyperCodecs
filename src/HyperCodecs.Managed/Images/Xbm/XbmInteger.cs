// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Xbm;

/// <summary>Parses decimal, octal and hexadecimal integer tokens used by XBM.</summary>
internal static class XbmInteger
{
    /// <summary>The base for octal integers.</summary>
    private const uint Octal = 8;

    /// <summary>The base for decimal integers.</summary>
    private const uint Decimal = 10;

    /// <summary>The base for hexadecimal integers.</summary>
    private const uint Hexadecimal = 16;

    /// <summary>The bit that distinguishes lowercase ASCII letters from uppercase.</summary>
    private const byte Lowercase = 0x20;

    /// <summary>Converts an unsigned literal token and its separately parsed sign.</summary>
    /// <param name="token">The literal without a sign.</param>
    /// <param name="negative">Whether the token has a minus sign.</param>
    /// <returns>The signed value of the token.</returns>
    /// <exception cref="InvalidDataException">The literal is invalid or outside the signed 32-bit range.</exception>
    internal static int Parse(ReadOnlySpan<byte> token, bool negative)
    {
        var radix = GetRadix(ref token);
        if (token.IsEmpty)
        {
            throw new InvalidDataException("Expected an XBM integer literal.");
        }

        var limit = negative ? (uint)int.MaxValue + 1 : int.MaxValue;
        uint value = 0;
        foreach (var character in token)
        {
            var digit = GetDigit(character);
            if (digit >= radix || value > (limit - digit) / radix)
            {
                throw new InvalidDataException("Invalid or out-of-range XBM integer literal.");
            }

            value = (value * radix) + digit;
        }

        return negative ? unchecked(-(int)value) : (int)value;
    }

    /// <summary>Determines the literal's base and removes a hexadecimal prefix.</summary>
    /// <param name="token">The literal.</param>
    /// <returns>The numeric base.</returns>
    private static uint GetRadix(ref ReadOnlySpan<byte> token)
    {
        const int HexadecimalPrefixLength = 2;
        if (token.Length < HexadecimalPrefixLength || token[0] != (byte)'0')
        {
            return Decimal;
        }

        if ((token[1] | Lowercase) != (byte)'x')
        {
            return Octal;
        }

        token = token[HexadecimalPrefixLength..];
        return Hexadecimal;
    }

    /// <summary>Maps an ASCII digit to its numeric value.</summary>
    /// <param name="value">The input byte.</param>
    /// <returns>The digit, or an out-of-range sentinel.</returns>
    private static uint GetDigit(byte value)
    {
        var decimalDigit = (uint)(value - (byte)'0');
        if (decimalDigit < Decimal)
        {
            return decimalDigit;
        }

        var hexadecimalDigit = (uint)((value | Lowercase) - (byte)'a');
        return hexadecimalDigit < Hexadecimal - Decimal ? hexadecimalDigit + Decimal : uint.MaxValue;
    }
}
