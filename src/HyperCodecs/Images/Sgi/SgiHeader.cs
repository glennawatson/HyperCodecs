// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.Sgi;

/// <summary>Describes an SGI image with normal channel data.</summary>
/// <param name="Size">The pixel dimensions.</param>
/// <param name="Channels">The number of channel planes.</param>
/// <param name="SampleBytes">The size of a channel sample.</param>
/// <param name="RunLengthEncoded">Whether the channel rows use run-length encoding.</param>
internal readonly record struct SgiHeader(ImageSize Size, int Channels, int SampleBytes, bool RunLengthEncoded)
{
    /// <summary>The file offset immediately after the header.</summary>
    internal const int Length = 512;

    /// <summary>The number of planes in an RGB image.</summary>
    internal const int RedGreenBlueChannels = 3;

    /// <summary>The SGI image signature.</summary>
    private const ushort Magic = 474;

    /// <summary>The header offset of the storage type.</summary>
    private const int StorageOffset = 2;

    /// <summary>The header offset of bytes per sample.</summary>
    private const int SampleBytesOffset = 3;

    /// <summary>The header offset of the dimension count.</summary>
    private const int DimensionOffset = 4;

    /// <summary>The header offset of image width.</summary>
    private const int WidthOffset = 6;

    /// <summary>The header offset of image height.</summary>
    private const int HeightOffset = 8;

    /// <summary>The header offset of the channel count.</summary>
    private const int ChannelsOffset = 10;

    /// <summary>The header offset of the maximum sample value.</summary>
    private const int MaximumSampleOffset = 16;

    /// <summary>The header offset of the colormap mode.</summary>
    private const int ColorMapOffset = 104;

    /// <summary>The dimension count for single-channel images with multiple rows.</summary>
    private const int PlanarDimensions = 2;

    /// <summary>The dimension count for images with multiple planes.</summary>
    private const int VolumeDimensions = 3;

    /// <summary>The greatest defined colormap mode.</summary>
    private const int MaximumColorMap = 3;

    /// <summary>Checks for the SGI signature.</summary>
    /// <param name="source">The encoded image.</param>
    /// <returns>Whether the signature matches.</returns>
    internal static bool Matches(ReadOnlySpan<byte> source) =>
        source.Length >= sizeof(ushort) && BinaryPrimitives.ReadUInt16BigEndian(source) == Magic;

    /// <summary>Writes the header for verbatim RGBA8 with a normal colormap.</summary>
    /// <param name="destination">The exact header span.</param>
    /// <param name="size">The dimensions, validated to fit the header fields.</param>
    internal static void WriteRedGreenBlueAlpha8(Span<byte> destination, ImageSize size)
    {
        // SGI Image File Format 1.00, The Header: zero selects verbatim storage and a normal colormap.
        destination.Clear();
        BinaryPrimitives.WriteUInt16BigEndian(destination, Magic);
        destination[SampleBytesOffset] = 1;
        BinaryPrimitives.WriteUInt16BigEndian(destination[DimensionOffset..], VolumeDimensions);
        BinaryPrimitives.WriteUInt16BigEndian(destination[WidthOffset..], (ushort)size.Width);
        BinaryPrimitives.WriteUInt16BigEndian(destination[HeightOffset..], (ushort)size.Height);
        BinaryPrimitives.WriteUInt16BigEndian(destination[ChannelsOffset..], ImageSize.PixelBytes);
        BinaryPrimitives.WriteUInt32BigEndian(destination[MaximumSampleOffset..], byte.MaxValue);
    }

    /// <summary>Reads the dimensions, sample depth and storage mode.</summary>
    /// <param name="source">The encoded SGI image.</param>
    /// <param name="cancellationToken">Cancels header parsing.</param>
    /// <returns>A validated channel layout.</returns>
    /// <exception cref="InvalidDataException">The header is missing, truncated or malformed.</exception>
    internal static SgiHeader Read(ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (source.Length < Length || !Matches(source))
        {
            throw new InvalidDataException("The SGI image header is missing or truncated.");
        }

        var storage = source[StorageOffset];
        var sampleBytes = source[SampleBytesOffset];
        if (storage > 1 || sampleBytes is not (1 or sizeof(ushort)))
        {
            throw new InvalidDataException("The SGI storage mode or sample depth is invalid.");
        }

        var size = new ImageSize(BinaryPrimitives.ReadUInt16BigEndian(source[WidthOffset..]), BinaryPrimitives.ReadUInt16BigEndian(source[HeightOffset..]));
        var dimension = BinaryPrimitives.ReadUInt16BigEndian(source[DimensionOffset..]);
        var channels = BinaryPrimitives.ReadUInt16BigEndian(source[ChannelsOffset..]);
        ValidateDimensions(size, dimension, channels);
        ValidateColorMap(BinaryPrimitives.ReadUInt32BigEndian(source[ColorMapOffset..]));
        return new(size, channels, sampleBytes, storage != 0);
    }

    /// <summary>Checks that the channel planes and dimensions agree.</summary>
    /// <param name="size">The image dimensions.</param>
    /// <param name="dimension">The number of dimensions defined by the header.</param>
    /// <param name="channels">The declared channel count.</param>
    /// <exception cref="InvalidDataException">The dimensions and channel count disagree.</exception>
    /// <exception cref="NotSupportedException">The channel planes lack a supported colour layout.</exception>
    private static void ValidateDimensions(ImageSize size, int dimension, int channels)
    {
        _ = size.RedGreenBlueAlphaByteCount;
        var valid = dimension switch
        {
            1 => channels == 1 && size.Height == 1,
            PlanarDimensions => channels == 1,
            VolumeDimensions => channels > 0,
            _ => false,
        };

        if (!valid)
        {
            throw new InvalidDataException("The SGI dimension count does not match its size and channel count.");
        }

        if (channels is not (1 or RedGreenBlueChannels or ImageSize.PixelBytes))
        {
            throw new NotSupportedException("SGI images must contain grayscale, RGB or RGBA channels.");
        }
    }

    /// <summary>Checks that the planes represent direct channel values.</summary>
    /// <param name="colorMap">The declared colormap mode.</param>
    /// <exception cref="InvalidDataException">The colormap mode is unknown.</exception>
    /// <exception cref="NotSupportedException">The channels do not contain direct samples.</exception>
    private static void ValidateColorMap(uint colorMap)
    {
        if (colorMap > MaximumColorMap)
        {
            throw new InvalidDataException("The SGI colormap mode is invalid.");
        }

        if (colorMap != 0)
        {
            throw new NotSupportedException("Only direct-channel SGI images are supported.");
        }
    }
}
