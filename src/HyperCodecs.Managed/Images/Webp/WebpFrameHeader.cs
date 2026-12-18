// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.Webp;

/// <summary>Reads the dimensions stored in VP8L and VP8 frame headers.</summary>
internal static class WebpFrameHeader
{
    /// <summary>The size of the VP8L signature and image dimensions.</summary>
    internal const int LosslessBytes = 1 + sizeof(uint);

    /// <summary>The VP8L signature byte.</summary>
    private const byte LosslessSignature = 0x2F;

    /// <summary>The VP8 frame header and keyframe dimension bytes.</summary>
    private const int LossyBytes = 10;

    /// <summary>The shift to the VP8L version field.</summary>
    private const int VersionShift = 29;

    /// <summary>The number of bits allocated to each dimension.</summary>
    private const int DimensionBits = 14;

    /// <summary>The mask for a packed image dimension.</summary>
    private const int DimensionMask = (1 << DimensionBits) - 1;

    /// <summary>The byte offset of the VP8 keyframe synchronization code.</summary>
    private const int KeyframeCodeOffset = 3;

    /// <summary>The byte offset of the VP8 keyframe width.</summary>
    private const int KeyframeWidthOffset = 6;

    /// <summary>Gets the synchronization code for VP8 keyframes.</summary>
    private static ReadOnlySpan<byte> KeyframeCode => [0x9D, 0x01, 0x2A];

    /// <summary>Reads the frame dimensions and validates the signature.</summary>
    /// <param name="chunk">The compressed image chunk.</param>
    /// <param name="data">The enclosing file.</param>
    /// <returns>The frame dimensions.</returns>
    internal static ImageSize Read(WebpChunk chunk, ReadOnlySpan<byte> data)
    {
        var payload = chunk.Payload(data);
        return chunk.Type == WebpChunk.Lossless ? ReadLossless(payload) : ReadLossy(payload);
    }

    /// <summary>Reads the dimensions of a lossless frame.</summary>
    /// <param name="data">The VP8L payload.</param>
    /// <returns>The frame dimensions.</returns>
    /// <exception cref="InvalidDataException">The signature or version is invalid.</exception>
    private static ImageSize ReadLossless(ReadOnlySpan<byte> data)
    {
        if (data.Length < LosslessBytes || data[0] != LosslessSignature)
        {
            throw new InvalidDataException("Invalid WebP lossless frame header.");
        }

        var header = BinaryPrimitives.ReadUInt32LittleEndian(data[1..]);
        if ((header >> VersionShift) != 0)
        {
            throw new InvalidDataException("Invalid WebP lossless version.");
        }

        var width = (int)(header & DimensionMask) + 1;
        var height = (int)((header >> DimensionBits) & DimensionMask) + 1;
        return new(width, height);
    }

    /// <summary>Reads the dimensions of a lossy VP8 keyframe.</summary>
    /// <param name="data">The VP8 payload.</param>
    /// <returns>The frame dimensions.</returns>
    /// <exception cref="InvalidDataException">The keyframe header or dimensions are invalid.</exception>
    private static ImageSize ReadLossy(ReadOnlySpan<byte> data)
    {
        if (data.Length < LossyBytes || (data[0] & 1) != 0
            || !data[KeyframeCodeOffset..KeyframeWidthOffset].SequenceEqual(KeyframeCode))
        {
            throw new InvalidDataException("Invalid WebP VP8 keyframe header.");
        }

        var width = BinaryPrimitives.ReadUInt16LittleEndian(data[KeyframeWidthOffset..]) & DimensionMask;
        var height = BinaryPrimitives.ReadUInt16LittleEndian(data[(KeyframeWidthOffset + sizeof(ushort))..]) & DimensionMask;
        return width != 0 && height != 0 ? new(width, height) : throw new InvalidDataException("Invalid WebP VP8 dimensions.");
    }
}
