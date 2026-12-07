// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.Eps;

/// <summary>The sections of a text or DOS binary EPS file.</summary>
/// <param name="PostScript">The required PostScript section.</param>
/// <param name="Tiff">The optional TIFF preview.</param>
/// <param name="Metafile">The optional Windows Metafile preview.</param>
internal readonly record struct EpsContainer(EpsRange PostScript, EpsRange Tiff, EpsRange Metafile)
{
    /// <summary>The binary EPS identifier, interpreted as a big-endian word.</summary>
    private const uint Signature = 0xC5D0D3C6;

    /// <summary>The binary header length before its two-byte checksum.</summary>
    private const int ChecksumOffset = 28;

    /// <summary>The binary header length.</summary>
    private const int HeaderLength = ChecksumOffset + sizeof(ushort);

    /// <summary>The byte offset of the PostScript range in the binary header.</summary>
    private const int PostScriptOffset = 4;

    /// <summary>The byte offset of the Metafile range in the binary header.</summary>
    private const int MetafileOffset = 12;

    /// <summary>The byte offset of the TIFF range in the binary header.</summary>
    private const int TiffOffset = 20;

    /// <summary>Recognizes text EPS and DOS binary EPS file signatures.</summary>
    /// <param name="source">The image bytes.</param>
    /// <returns>Whether the file has an EPS signature.</returns>
    internal static bool Matches(ReadOnlySpan<byte> source) =>
        HasBinaryHeader(source) || (source.StartsWith("%!PS-Adobe-"u8) && EpsText.HasHeader(EpsText.ReadLine(ref source)));

    /// <summary>Reads and checks all sections before any section is decoded.</summary>
    /// <param name="source">The image bytes.</param>
    /// <returns>The validated section ranges.</returns>
    /// <exception cref="InvalidDataException">The DOS EPS header is truncated or has conflicting ranges.</exception>
    internal static EpsContainer Read(ReadOnlySpan<byte> source)
    {
        if (!HasBinaryHeader(source))
        {
            return new(new(0, source.Length), default, default);
        }

        if (source.Length < HeaderLength)
        {
            throw new InvalidDataException("Truncated binary EPS header.");
        }

        ValidateChecksum(source);
        var postScript = ReadRange(source, PostScriptOffset);
        var metafile = ReadRange(source, MetafileOffset);
        var tiff = ReadRange(source, TiffOffset);
        if (postScript.Length == 0 || (metafile.Length != 0 && tiff.Length != 0)
            || Overlaps(postScript, metafile) || Overlaps(postScript, tiff))
        {
            throw new InvalidDataException("The binary EPS sections conflict or omit the PostScript stream.");
        }

        return new(postScript, tiff, metafile);
    }

    /// <summary>Checks the binary magic bytes.</summary>
    /// <param name="source">The image bytes.</param>
    /// <returns>Whether the signature matches.</returns>
    private static bool HasBinaryHeader(ReadOnlySpan<byte> source) =>
        source.Length >= sizeof(uint) && BinaryPrimitives.ReadUInt32BigEndian(source) == Signature;

    /// <summary>Checks the optional checksum formed by XOR of the header words.</summary>
    /// <param name="source">The complete binary header.</param>
    /// <exception cref="InvalidDataException">The header checksum does not match.</exception>
    private static void ValidateChecksum(ReadOnlySpan<byte> source)
    {
        var expected = BinaryPrimitives.ReadUInt16LittleEndian(source[ChecksumOffset..]);
        if (expected == ushort.MaxValue)
        {
            return;
        }

        ushort actual = 0;
        for (var offset = 0; offset < ChecksumOffset; offset += sizeof(ushort))
        {
            actual ^= BinaryPrimitives.ReadUInt16LittleEndian(source[offset..]);
        }

        if (expected != actual)
        {
            throw new InvalidDataException("The binary EPS header checksum does not match.");
        }
    }

    /// <summary>Reads a little-endian offset and length and bounds them to the input.</summary>
    /// <param name="source">The binary EPS file.</param>
    /// <param name="position">The beginning of the range entry.</param>
    /// <returns>The validated range.</returns>
    /// <exception cref="InvalidDataException">The range falls outside the file.</exception>
    private static EpsRange ReadRange(ReadOnlySpan<byte> source, int position)
    {
        var offset = BinaryPrimitives.ReadUInt32LittleEndian(source[position..]);
        var length = BinaryPrimitives.ReadUInt32LittleEndian(source[(position + sizeof(uint))..]);
        if (offset == 0 && length == 0)
        {
            return default;
        }

        if (offset < HeaderLength || offset > source.Length || length == 0 || length > source.Length - offset)
        {
            throw new InvalidDataException("An EPS section falls outside the file.");
        }

        return new((int)offset, (int)length);
    }

    /// <summary>Checks whether a present preview intersects the PostScript section.</summary>
    /// <param name="postScript">The PostScript section.</param>
    /// <param name="preview">The optional preview section.</param>
    /// <returns>Whether both sections use the same bytes.</returns>
    private static bool Overlaps(EpsRange postScript, EpsRange preview) =>
        preview.Length != 0 && postScript.Offset < preview.End && preview.Offset < postScript.End;
}
