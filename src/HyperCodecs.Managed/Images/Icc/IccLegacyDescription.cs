// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.Icc;

/// <summary>Identifies unused ScriptCode storage in ICC v2 text descriptions.</summary>
internal static class IccLegacyDescription
{
    /// <summary>The offset of the ASCII description count.</summary>
    private const int AsciiCountOffset = 8;

    /// <summary>The first byte of the ASCII description.</summary>
    private const int AsciiOffset = AsciiCountOffset + sizeof(uint);

    /// <summary>The Unicode language code and character count.</summary>
    private const int UnicodeHeaderBytes = sizeof(uint) + sizeof(uint);

    /// <summary>The ScriptCode code and byte count.</summary>
    private const int ScriptCodeHeaderBytes = sizeof(ushort) + sizeof(byte);

    /// <summary>The fixed ScriptCode storage after the count.</summary>
    private const int ScriptCodeBytes = 67;

    /// <summary>The element length excluding ASCII and Unicode string data.</summary>
    private const int FixedBytes = AsciiOffset + UnicodeHeaderBytes + ScriptCodeHeaderBytes + ScriptCodeBytes;

    /// <summary>Checks whether the next element starts in the unused ScriptCode storage of a v2 description.</summary>
    /// <param name="data">The bounded contents of the first element.</param>
    /// <param name="nextOffset">The next element's offset relative to the first element.</param>
    /// <returns>True if the two elements only overlap within inactive ScriptCode bytes.</returns>
    internal static bool CanShareUnusedScriptCode(ReadOnlySpan<byte> data, uint nextOffset)
    {
        if (data.Length < FixedBytes
            || nextOffset < data.Length - ScriptCodeBytes
            || !data[..sizeof(uint)].SequenceEqual("desc"u8)
            || BinaryPrimitives.ReadUInt32BigEndian(data[sizeof(uint)..]) != 0)
        {
            return false;
        }

        var asciiCount = BinaryPrimitives.ReadUInt32BigEndian(data[AsciiCountOffset..]);
        if (asciiCount == 0 || asciiCount > data.Length - FixedBytes)
        {
            return false;
        }

        var asciiEnd = AsciiOffset + (int)asciiCount;
        return data[asciiEnd - 1] == 0
            && (ulong)BinaryPrimitives.ReadUInt32BigEndian(data[(asciiEnd + sizeof(uint))..]) * sizeof(ushort) == (ulong)(data.Length - FixedBytes - asciiCount)
            && data.Slice(data.Length - ScriptCodeBytes - ScriptCodeHeaderBytes, ScriptCodeHeaderBytes).IndexOfAnyExcept((byte)0) < 0;
    }
}
