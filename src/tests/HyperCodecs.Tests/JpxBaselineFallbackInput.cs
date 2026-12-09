// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Builds a JPX with a complete first-layer fallback and a separate auxiliary layer.</summary>
internal static class JpxBaselineFallbackInput
{
    /// <summary>The base JPX box header, before the payload starts.</summary>
    private const int HeaderBytes = sizeof(uint) * 2;

    /// <summary>Writes two separately registered codestreams and optional composition instructions.</summary>
    /// <param name="first">The grayscale Part 1 preview.</param>
    /// <param name="second">The unrelated grayscale codestream.</param>
    /// <param name="size">The common codestream dimensions.</param>
    /// <param name="scattered">Whether the preview is in an ordered local fragment list.</param>
    /// <param name="composed">Whether to include a composition rendering only the first layer.</param>
    /// <returns>The JPX wrapper with the Baseline compatibility declaration.</returns>
    internal static byte[] Wrap(ReadOnlySpan<byte> first, ReadOnlySpan<byte> second, ImageSize size, bool scattered, bool composed)
    {
        const byte PartOne = 5;
        const byte LocalOrderedFragments = 13;
        const byte FragmentFeature = 2;
        const byte PartOneAndFragmentFeatures = 1 | FragmentFeature;
        const byte TwoFeatures = 2;
        var output = new ArrayBufferWriter<byte>();
        output.Write(Jpeg2000Image.Jp2Signature);
        Jp2OpacityInput.WriteBox(output, "ftyp"u8, [.. "jpx "u8, 0, 0, 0, 1, .. "jpx "u8, .. "jpxb"u8]);
        Jp2OpacityInput.WriteBox(output, "rreq"u8, scattered
            ? [1, PartOneAndFragmentFeatures, PartOneAndFragmentFeatures, 0, TwoFeatures, 0, PartOne, 1, 0, LocalOrderedFragments, FragmentFeature, 0, 0]
            : [1, 1, 1, 0, 1, 0, PartOne, 1, 0, 0]);
        WriteDefaultHeader(output, size);
        WriteLayerHeader(output, 0);
        WriteLayerHeader(output, 1);
        if (composed)
        {
            WriteComposition(output, size);
        }

        WriteFirstCodestream(output, first, scattered);
        Jp2OpacityInput.WriteBox(output, "jp2c"u8, second);
        return output.WrittenSpan.ToArray();
    }

    /// <summary>Declares the common image size and grayscale colour space in JP2H.</summary>
    /// <param name="output">The JPX writer.</param>
    /// <param name="size">The common codestream dimensions.</param>
    private static void WriteDefaultHeader(ArrayBufferWriter<byte> output, ImageSize size)
    {
        const byte UnsignedEightBit = 7;
        const byte Jpeg2000Compression = 7;
        const byte Grayscale = 17;
        var header = new ArrayBufferWriter<byte>();
        Span<byte> image = [0, 0, 0, 0, 0, 0, 0, 0, 0, 1, UnsignedEightBit, Jpeg2000Compression, 0, 0];
        BinaryPrimitives.WriteUInt32BigEndian(image, (uint)size.Height);
        BinaryPrimitives.WriteUInt32BigEndian(image[sizeof(uint)..], (uint)size.Width);
        Jp2OpacityInput.WriteBox(header, "ihdr"u8, image);
        Jp2OpacityInput.WriteBox(header, "colr"u8, [1, 0, 1, 0, 0, 0, Grayscale]);
        Jp2OpacityInput.WriteBox(output, "jp2h"u8, header.WrittenSpan);
    }

    /// <summary>Identifies the codestream at its original scale.</summary>
    /// <param name="output">The JPX writer.</param>
    /// <param name="index">The index of the codestream on this layer.</param>
    private static void WriteLayerHeader(ArrayBufferWriter<byte> output, byte index)
    {
        var layer = new ArrayBufferWriter<byte>();
        Jp2OpacityInput.WriteBox(layer, "creg"u8, [0, 1, 0, 1, 0, index, 1, 1, 0, 0]);
        Jp2OpacityInput.WriteBox(output, "jplh"u8, layer.WrittenSpan);
    }

    /// <summary>Positions the first layer at the composition origin and leaves out the auxiliary layer.</summary>
    /// <param name="output">The JPX writer.</param>
    /// <param name="size">The composition canvas.</param>
    private static void WriteComposition(ArrayBufferWriter<byte> output, ImageSize size)
    {
        var composition = new ArrayBufferWriter<byte>();
        Span<byte> dimensions = stackalloc byte[HeaderBytes + 1];
        BinaryPrimitives.WriteUInt32BigEndian(dimensions, (uint)size.Height);
        BinaryPrimitives.WriteUInt32BigEndian(dimensions[sizeof(uint)..], (uint)size.Width);
        dimensions[^1] = 0;
        Jp2OpacityInput.WriteBox(composition, "copt"u8, dimensions);
        Jp2OpacityInput.WriteBox(composition, "inst"u8, [0, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]);
        Jp2OpacityInput.WriteBox(output, "comp"u8, composition.WrittenSpan);
    }

    /// <summary>Writes one contiguous codestream or two fragments separated by media box headers.</summary>
    /// <param name="output">The JPX writer.</param>
    /// <param name="first">The preview codestream.</param>
    /// <param name="scattered">Whether to split at the first byte of SIZ length.</param>
    private static void WriteFirstCodestream(ArrayBufferWriter<byte> output, ReadOnlySpan<byte> first, bool scattered)
    {
        if (!scattered)
        {
            Jp2OpacityInput.WriteBox(output, "jp2c"u8, first);
            return;
        }

        const int Split = (sizeof(ushort) * 2) + 1;
        const int FragmentBytes = sizeof(ulong) + sizeof(uint) + sizeof(ushort);
        const int FragmentCount = 2;
        var firstOffset = output.WrittenCount + HeaderBytes;
        Jp2OpacityInput.WriteBox(output, "mdat"u8, first[..Split]);
        var secondOffset = output.WrittenCount + HeaderBytes;
        Jp2OpacityInput.WriteBox(output, "mdat"u8, first[Split..]);
        Span<byte> list = stackalloc byte[sizeof(ushort) + (FragmentCount * FragmentBytes)];
        BinaryPrimitives.WriteUInt16BigEndian(list, FragmentCount);
        WriteRange(list[sizeof(ushort)..], firstOffset, Split);
        WriteRange(list[(sizeof(ushort) + FragmentBytes)..], secondOffset, first.Length - Split);
        var table = new ArrayBufferWriter<byte>();
        Jp2OpacityInput.WriteBox(table, "flst"u8, list);
        Jp2OpacityInput.WriteBox(output, "ftbl"u8, table.WrittenSpan);
    }

    /// <summary>Writes one local fragment range after the fragment count.</summary>
    /// <param name="entry">The destination entry.</param>
    /// <param name="offset">The payload offset in the JPX file.</param>
    /// <param name="length">The payload length.</param>
    private static void WriteRange(Span<byte> entry, int offset, int length)
    {
        BinaryPrimitives.WriteUInt64BigEndian(entry, (ulong)offset);
        BinaryPrimitives.WriteUInt32BigEndian(entry[sizeof(ulong)..], (uint)length);
        BinaryPrimitives.WriteUInt16BigEndian(entry[(sizeof(ulong) + sizeof(uint))..], 0);
    }
}
