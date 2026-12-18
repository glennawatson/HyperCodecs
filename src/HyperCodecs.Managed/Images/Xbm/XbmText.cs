// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.Buffers.Text;
using System.Text;

namespace HyperCodecs.Images.Xbm;

/// <summary>Writes the X11 bitmap declaration and hexadecimal initializer.</summary>
internal static class XbmText
{
    /// <summary>The largest number of byte literals in an initializer line.</summary>
    internal const int LiteralsPerLine = 12;

    /// <summary>The largest symbol stem kept on the stack.</summary>
    private const int StackNameBytes = 128;

    /// <summary>The ASCII characters allowed after the first character of the symbol.</summary>
    private static readonly SearchValues<char> IdentifierCharacters =
        SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz_0123456789");

    /// <summary>Checks that a caller-provided name produces exactly one C identifier.</summary>
    /// <param name="name">The identifier stem.</param>
    /// <exception cref="ArgumentNullException">The name is null.</exception>
    /// <exception cref="ArgumentException">The name is empty or is not an ASCII C identifier.</exception>
    internal static void ValidateName(string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        if ((!char.IsAsciiLetter(name[0]) && name[0] != '_') || name.AsSpan().ContainsAnyExcept(IdentifierCharacters))
        {
            throw new ArgumentException("The XBM name must be an ASCII C identifier.", nameof(name));
        }
    }

    /// <summary>Writes dimensions, any hotspot coordinates, and the array declaration.</summary>
    /// <param name="destination">Receives the ASCII declarations.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="options">The validated declaration options.</param>
    internal static void WriteHeader(IBufferWriter<byte> destination, ImageSize size, XbmEncodeOptions options)
    {
        var length = options.Name.Length;
        byte[]? rented = null;
        Span<byte> name = length <= StackNameBytes ? stackalloc byte[StackNameBytes] : (rented = ArrayPool<byte>.Shared.Rent(length));
        try
        {
            _ = Ascii.FromUtf16(options.Name, name, out var written);
            WriteHeader(destination, size, name[..written], options.HotspotX, options.HotspotY);
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<byte>.Shared.Return(rented);
            }
        }
    }

    /// <summary>Writes the header from a validated ASCII symbol.</summary>
    /// <param name="destination">Receives the ASCII declarations.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="name">The encoded C identifier.</param>
    /// <param name="hotspotX">The horizontal cursor hotspot, or -1 to omit it.</param>
    /// <param name="hotspotY">The vertical cursor hotspot, or -1 to omit it.</param>
    internal static void WriteHeader(IBufferWriter<byte> destination, ImageSize size, ReadOnlySpan<byte> name, int hotspotX, int hotspotY)
    {
        WriteDefine(destination, name, "_width "u8, size.Width);
        WriteDefine(destination, name, "_height "u8, size.Height);
        if (hotspotX >= 0)
        {
            WriteDefine(destination, name, "_x_hot "u8, hotspotX);
        }

        if (hotspotY >= 0)
        {
            WriteDefine(destination, name, "_y_hot "u8, hotspotY);
        }

        var prefix = "static unsigned char "u8;
        var suffix = "_bits[] = {\n"u8;
        var length = prefix.Length + name.Length + suffix.Length;
        var declaration = destination.GetSpan(length);
        prefix.CopyTo(declaration);
        name.CopyTo(declaration[prefix.Length..]);
        suffix.CopyTo(declaration[(prefix.Length + name.Length)..]);
        destination.Advance(length);
    }

    /// <summary>Writes one initializer line, masking any non-pixel bits in its final byte.</summary>
    /// <param name="destination">Receives the ASCII literals.</param>
    /// <param name="bytes">The packed pixels for the line.</param>
    /// <param name="lastMask">The mask applied to the final byte.</param>
    internal static void WriteLine(IBufferWriter<byte> destination, ReadOnlySpan<byte> bytes, byte lastMask)
    {
        const int Indent = 2;
        const int LiteralLength = 6;
        var count = Indent + (bytes.Length * LiteralLength);
        var line = destination.GetSpan(count)[..count];
        "  "u8.CopyTo(line);
        var literals = line[Indent..];
        foreach (var value in bytes[..^1])
        {
            WriteLiteral(literals, value);
            literals = literals[LiteralLength..];
        }

        WriteLiteral(literals, (byte)(bytes[^1] & lastMask));
        line[^1] = (byte)'\n';
        destination.Advance(count);
    }

    /// <summary>Closes the bitmap array.</summary>
    /// <param name="destination">Receives the closing punctuation.</param>
    /// <param name="cancellationToken">Cancels before closing the array.</param>
    internal static void WriteEnd(IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        destination.Write("};\n"u8);
    }

    /// <summary>Writes one <c>0xnn, </c> initializer.</summary>
    /// <param name="output">Space for the literal and separator.</param>
    /// <param name="value">The encoded pixel byte.</param>
    private static void WriteLiteral(Span<byte> output, byte value)
    {
        const int NibbleBits = 4;
        const int HighDigitShift = 16;
        const int LowDigitShift = 24;
        const uint HexadecimalPrefix = (uint)'0' | ((uint)'x' << XbmPack.ByteBits);
        var digits = "0123456789abcdef"u8;
        var high = (uint)digits[value >> NibbleBits];
        var low = (uint)digits[value & 0x0F];
        BinaryPrimitives.WriteUInt32LittleEndian(output, HexadecimalPrefix | (high << HighDigitShift) | (low << LowDigitShift));
        ", "u8.CopyTo(output[sizeof(uint)..]);
    }

    /// <summary>Writes a numeric bitmap declaration.</summary>
    /// <param name="destination">Receives the ASCII directive.</param>
    /// <param name="name">The validated symbol stem.</param>
    /// <param name="suffix">The field suffix and a separating space.</param>
    /// <param name="value">The non-negative field value.</param>
    private static void WriteDefine(IBufferWriter<byte> destination, ReadOnlySpan<byte> name, ReadOnlySpan<byte> suffix, int value)
    {
        const int Int32Digits = 10;
        var prefix = "#define "u8;
        var suffixOffset = prefix.Length + name.Length;
        var valueOffset = suffixOffset + suffix.Length;
        var line = destination.GetSpan(valueOffset + Int32Digits + 1);
        prefix.CopyTo(line);
        name.CopyTo(line[prefix.Length..]);
        suffix.CopyTo(line[suffixOffset..]);
        var text = line[valueOffset..];
        _ = Utf8Formatter.TryFormat(value, text, out var length);
        text[length] = (byte)'\n';
        destination.Advance(valueOffset + length + 1);
    }
}
