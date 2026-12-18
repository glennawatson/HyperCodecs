// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Xbm;

/// <summary>The XBM header and initializer layout.</summary>
/// <param name="Information">The dimensions and optional hotspot coordinates.</param>
/// <param name="UnitBits">The number of bits per initializer unit.</param>
internal readonly record struct XbmHeader(XbmImageInformation Information, int UnitBits)
{
    /// <summary>The number of bits stored in an X11 initializer.</summary>
    private const int X11UnitBits = 8;

    /// <summary>The number of bits stored in an X10 initializer.</summary>
    private const int X10UnitBits = 16;

    /// <summary>Tests the first metadata directive for the distinct XBM spelling.</summary>
    /// <param name="source">The candidate source.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>Whether the source starts with an XBM metadata directive.</returns>
    internal static bool Matches(ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        var reader = new XbmReader(source, cancellationToken);
        try
        {
            return reader.TryConsume((byte)'#') && reader.ReadWord().SequenceEqual("define"u8)
                && GetSuffixLength(reader.ReadWord()) != 0;
        }
        catch (InvalidDataException)
        {
            return false;
        }
    }

    /// <summary>Reads the metadata and consumes the opening brace of the pixel initializer.</summary>
    /// <param name="reader">The token reader.</param>
    /// <returns>The validated header and data layout.</returns>
    /// <exception cref="InvalidDataException">The XBM declarations are invalid.</exception>
    internal static XbmHeader Read(ref XbmReader reader)
    {
        ReadOnlySpan<byte> stem = default;
        XbmMetadata fields = default;
        while (reader.TryConsume((byte)'#'))
        {
            RequireWord(ref reader, "define"u8);
            var name = reader.ReadWord();
            var suffixLength = GetSuffixLength(name);
            if (suffixLength == 0 || !IsIdentifierStart(name[0]))
            {
                throw new InvalidDataException("Invalid XBM metadata declaration.");
            }

            stem = MatchStem(stem, name[..^suffixLength]);
            fields.Set(name[^suffixLength..], reader.ReadInteger());
        }

        var information = fields.GetInformation();
        var unitBits = ReadDeclaration(ref reader, stem);
        return new(information, unitBits);
    }

    /// <summary>Returns the length of an XBM field suffix.</summary>
    /// <param name="name">The metadata identifier.</param>
    /// <returns>The suffix length, or zero for an unknown field or missing stem.</returns>
    private static int GetSuffixLength(ReadOnlySpan<byte> name)
    {
        var width = "_width"u8;
        var height = "_height"u8;
        var hotspot = "_x_hot"u8;
        if (name.Length > width.Length && name.EndsWith(width))
        {
            return width.Length;
        }

        if (name.Length > height.Length && name.EndsWith(height))
        {
            return height.Length;
        }

        return name.Length > hotspot.Length && (name.EndsWith(hotspot) || name.EndsWith("_y_hot"u8))
            ? hotspot.Length
            : 0;
    }

    /// <summary>Checks all bitmap declarations use the same identifier stem.</summary>
    /// <param name="expected">The initial stem, if available.</param>
    /// <param name="current">The current stem.</param>
    /// <returns>The bitmap stem.</returns>
    /// <exception cref="InvalidDataException">The declarations name different bitmaps.</exception>
    private static ReadOnlySpan<byte> MatchStem(ReadOnlySpan<byte> expected, ReadOnlySpan<byte> current)
    {
        if (!expected.IsEmpty && !expected.SequenceEqual(current))
        {
            throw new InvalidDataException("The XBM declarations do not use the same name.");
        }

        return current;
    }

    /// <summary>Reads the bitmap variable and opens its initializer.</summary>
    /// <param name="reader">The token reader.</param>
    /// <param name="stem">The bitmap identifier stem.</param>
    /// <returns>The number of bits per data value.</returns>
    /// <exception cref="InvalidDataException">The pixel array declaration is invalid.</exception>
    private static int ReadDeclaration(ref XbmReader reader, ReadOnlySpan<byte> stem)
    {
        RequireWord(ref reader, "static"u8);
        var unitBits = ReadUnitBits(ref reader);
        var name = reader.ReadWord();
        var suffix = "_bits"u8;
        if (!name.EndsWith(suffix) || !name[..^suffix.Length].SequenceEqual(stem))
        {
            throw new InvalidDataException("The XBM pixel array does not match the metadata name.");
        }

        reader.Require((byte)'[');
        reader.Require((byte)']');
        reader.Require((byte)'=');
        reader.Require((byte)'{');
        return unitBits;
    }

    /// <summary>Reads the initializer's storage type.</summary>
    /// <param name="reader">The token reader.</param>
    /// <returns>The number of bits per data value.</returns>
    /// <exception cref="InvalidDataException">The storage type is not a byte or word.</exception>
    private static int ReadUnitBits(ref XbmReader reader)
    {
        var type = reader.ReadWord();
        if (type.SequenceEqual("const"u8))
        {
            type = reader.ReadWord();
        }

        if (type.SequenceEqual("unsigned"u8) || type.SequenceEqual("signed"u8))
        {
            type = reader.ReadWord();
        }

        if (type.SequenceEqual("char"u8))
        {
            return X11UnitBits;
        }

        return type.SequenceEqual("short"u8)
            ? X10UnitBits
            : throw new InvalidDataException("Unsupported XBM pixel array type.");
    }

    /// <summary>Checks whether a byte can start an ASCII C identifier.</summary>
    /// <param name="value">The leading byte.</param>
    /// <returns>Whether the byte is a letter or underscore.</returns>
    private static bool IsIdentifierStart(byte value) => char.IsAsciiLetter((char)value) || value == (byte)'_';

    /// <summary>Consumes a required declaration keyword.</summary>
    /// <param name="reader">The token reader.</param>
    /// <param name="expected">The required keyword.</param>
    /// <exception cref="InvalidDataException">The next token is not the required keyword.</exception>
    private static void RequireWord(ref XbmReader reader, ReadOnlySpan<byte> expected)
    {
        if (!reader.ReadWord().SequenceEqual(expected))
        {
            throw new InvalidDataException("Unexpected keyword in the XBM declarations.");
        }
    }
}
