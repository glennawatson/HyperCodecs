// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using HyperCodecs.Images.Icc;

namespace HyperCodecs.Tests;

/// <summary>Constructs original profiles with a coloured media white for rendering tests.</summary>
internal static class IccRenderingTestProfile
{
    /// <summary>The borrowed tag header common to all ICC tag types.</summary>
    private const int ElementHeader = IccProfileTagWriter.ElementHeaderBytes;

    /// <summary>The chosen media white's fixed-point X.</summary>
    private const int EncodedX = 0xE000;

    /// <summary>The chosen media white's fixed-point Y.</summary>
    private const int EncodedY = 0xC000;

    /// <summary>The chosen media white's fixed-point Z.</summary>
    private const int EncodedZ = 0xA000;

    /// <summary>The tag signature and three signed fixed-point media white values.</summary>
    private const int WhiteSize = ElementHeader + IccProfileWriteElements.XyzBytes;

    /// <summary>The divisor for signed 15.16 values.</summary>
    private const double FixedOne = 65_536.0;

    /// <summary>Gets the XYZ tristimulus values of the chosen media white.</summary>
    internal static IccXyz MediaWhite => new(EncodedX / FixedOne, EncodedY / FixedOne, EncodedZ / FixedOne);

    /// <summary>Creates a cyan-magenta-yellow-black profile with a white tag and one supported device transform.</summary>
    /// <param name="staged">Whether to use the v4 multi-stage transform instead of a legacy lookup table.</param>
    /// <param name="lab">Whether to encode the lookup table's profile connection space as Lab.</param>
    /// <param name="relative">Whether to place the transform in A2B1 instead of A2B0.</param>
    /// <returns>The original ICC profile.</returns>
    internal static byte[] CreateLookup(bool staged, bool lab, bool relative)
    {
        const int BasicTags = 2;
        var source = staged ? IccAToBTestInput.Create(wide: true, matrix: false, lab) : IccLookupTestInput.Create(wide: true, lab);
        var length = BinaryPrimitives.ReadInt32BigEndian(source.AsSpan(IccLookupTestInput.TagOffset - sizeof(uint)));
        var payload = source.AsSpan(IccLookupTestInput.TagOffset, length);
        var count = relative ? BasicTags + 1 : BasicTags;
        var size = WhiteSize + IccProfileTagWriter.Align(length) + (relative ? ElementHeader : 0);
        var output = CreateBuffer(source, count, (int)size);
        var writer = new IccProfileTagWriter(output, count);
        if (relative)
        {
            // A2B0 is deliberately unusable when A2B1 is the selected intent.
            _ = writer.Append("A2B0"u8, "data"u8, 0);
        }

        payload[ElementHeader..].CopyTo(writer.Append(relative ? "A2B1"u8 : "A2B0"u8, payload[..sizeof(uint)], length - ElementHeader));
        WriteWhite(writer.Append("wtpt"u8, "XYZ "u8, IccProfileWriteElements.XyzBytes));
        return output;
    }

    /// <summary>Encodes a red-green-blue matrix profile with a coloured white point and identity curves.</summary>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>The original ICC profile.</returns>
    internal static byte[] CreateMatrix(CancellationToken token)
    {
        IccRedGreenBlueDisplayProfile profile = new(
            "Rendering test",
            string.Empty,
            DateTimeOffset.UnixEpoch,
            MediaWhite,
            new(new(IccLookupProfileConnectionSpace.WhiteX, 0, 0), ReadOnlyMemory<ushort>.Empty),
            new(new(0, 1, 0), ReadOnlyMemory<ushort>.Empty),
            new(new(0, 0, IccLookupProfileConnectionSpace.WhiteZ), ReadOnlyMemory<ushort>.Empty));
        var writer = new ArrayBufferWriter<byte>();
        IccProfileEncoder.Encode(profile, writer, token);
        return writer.WrittenSpan.ToArray();
    }

    /// <summary>Builds a gray tone response profile in the requested connection space.</summary>
    /// <param name="lab">Whether the gray response represents L* rather than Y.</param>
    /// <returns>The original profile with its media white tag.</returns>
    internal static byte[] CreateGray(bool lab)
    {
        const int Tags = 2;
        var header = IccLookupTestInput.CreateProfile(0, "GRAY"u8, lab);
        var output = CreateBuffer(header, Tags, WhiteSize + ElementHeader + sizeof(uint));
        var writer = new IccProfileTagWriter(output, Tags);
        _ = writer.Append("kTRC"u8, "curv"u8, sizeof(uint));
        WriteWhite(writer.Append("wtpt"u8, "XYZ "u8, IccProfileWriteElements.XyzBytes));
        return output;
    }

    /// <summary>Resizes the source header to allow extra tag entries.</summary>
    /// <param name="source">Any complete source ICC header.</param>
    /// <param name="count">The new entry count.</param>
    /// <param name="bytes">The combined padded lengths of the elements.</param>
    /// <returns>A profile buffer with no tag entries yet written.</returns>
    private static byte[] CreateBuffer(ReadOnlySpan<byte> source, int count, int bytes)
    {
        var output = new byte[IccTagTable.EntriesOffset + (count * IccTagTable.EntryBytes) + bytes];
        source[..IccTagTable.CountOffset].CopyTo(output);
        BinaryPrimitives.WriteInt32BigEndian(output, output.Length);
        return output;
    }

    /// <summary>Stores the white point as exact signed 15.16 XYZ values.</summary>
    /// <param name="payload">The tag payload after its type header.</param>
    private static void WriteWhite(Span<byte> payload)
    {
        BinaryPrimitives.WriteInt32BigEndian(payload, EncodedX);
        BinaryPrimitives.WriteInt32BigEndian(payload[sizeof(int)..], EncodedY);
        BinaryPrimitives.WriteInt32BigEndian(payload[sizeof(long)..], EncodedZ);
    }
}
