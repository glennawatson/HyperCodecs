// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Images;
using HyperCodecs.Images.Sgi;

namespace HyperCodecs.Tests;

/// <summary>Checks the SGI header rules for dimension counts and the plane layout of single-channel images.</summary>
public sealed class SgiHeaderTests
{
    /// <summary>The number of bytes before the image data.</summary>
    private const int HeaderLength = 512;

    /// <summary>The offset of the dimension count.</summary>
    private const int DimensionOffset = 4;

    /// <summary>The offset of the width.</summary>
    private const int WidthOffset = 6;

    /// <summary>The offset of the height.</summary>
    private const int HeightOffset = 8;

    /// <summary>The offset of the channel count.</summary>
    private const int ChannelsOffset = 10;

    /// <summary>The offset of the largest sample value.</summary>
    private const int MaximumSampleOffset = 16;

    /// <summary>The height of the two-row image.</summary>
    private const int TwoRows = 2;

    /// <summary>The width of the synthetic images.</summary>
    private const int Width = 4;

    /// <summary>Reads a one-dimensional image as a single row.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_OneDimensionalImage_ReadsOneRow(CancellationToken cancellationToken)
    {
        var source = CreateVerbatim(dimension: 1, height: 1, channels: 1, payload: [0x10, 0x20, 0x30, 0x40]);
        var pixels = new byte[new ImageSize(Width, 1).RedGreenBlueAlphaByteCount];
        await Assert.That(ImageDecoders.Decode(source, pixels, cancellationToken)).IsEqualTo(new(Width, 1));
        byte[] expected = [0x10, 0x10, 0x10, 0xFF, 0x20, 0x20, 0x20, 0xFF, 0x30, 0x30, 0x30, 0xFF, 0x40, 0x40, 0x40, 0xFF];
        await Assert.That(pixels.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Rejects dimension counts that disagree with the height or the channel count.</summary>
    /// <param name="dimension">The dimension count in the header.</param>
    /// <param name="height">The declared height.</param>
    /// <param name="channels">The declared channel count.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(1, 2, 1)]
    [Arguments(1, 1, 3)]
    [Arguments(2, 1, 3)]
    [Arguments(3, 1, 0)]
    [Arguments(0, 1, 1)]
    [Arguments(4, 1, 1)]
    public async Task Decode_DimensionDisagreesWithShape_Throws(int dimension, int height, int channels, CancellationToken cancellationToken)
    {
        var source = CreateVerbatim(dimension, height, channels, new byte[Width * height * Math.Max(channels, 1)]);
        var pixels = new byte[new ImageSize(Width, height).RedGreenBlueAlphaByteCount];
        await Assert.That(() => ImageDecoders.Decode(source, pixels, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects data that is shorter than the header or lacks the signature.</summary>
    /// <param name="length">The length of the data.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0x20)]
    [Arguments(HeaderLength)]
    public async Task Read_ShortOrUnsignedData_Throws(int length, CancellationToken cancellationToken)
    {
        var source = new byte[length];
        await Assert.That(() => SgiHeader.Read(source, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Repeats the one plane of an uncompressed eight-bit grayscale image for each colour.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_VerbatimEightBitGray_RepeatsThePlane(CancellationToken cancellationToken)
    {
        var source = CreateVerbatim(dimension: TwoRows, height: TwoRows, channels: 1, payload: [0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08]);
        var pixels = new byte[new ImageSize(Width, TwoRows).RedGreenBlueAlphaByteCount];
        _ = ImageDecoders.Decode(source, pixels, cancellationToken);
        byte[] expected =
        [
            5, 5, 5, 0xFF, 6, 6, 6, 0xFF, 7, 7, 7, 0xFF, 8, 8, 8, 0xFF,
            1, 1, 1, 0xFF, 2, 2, 2, 0xFF, 3, 3, 3, 0xFF, 4, 4, 4, 0xFF,
        ];
        await Assert.That(pixels.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Builds an uncompressed eight-bit SGI image.</summary>
    /// <param name="dimension">The dimension count.</param>
    /// <param name="height">The height.</param>
    /// <param name="channels">The channel count.</param>
    /// <param name="payload">The channel planes.</param>
    /// <returns>The encoded image.</returns>
    private static byte[] CreateVerbatim(int dimension, int height, int channels, ReadOnlySpan<byte> payload)
    {
        var source = new byte[HeaderLength + payload.Length];
        source[0] = 0x01;
        source[1] = 0xDA;
        source[3] = 1;
        BinaryPrimitives.WriteUInt16BigEndian(source.AsSpan(DimensionOffset), (ushort)dimension);
        BinaryPrimitives.WriteUInt16BigEndian(source.AsSpan(WidthOffset), Width);
        BinaryPrimitives.WriteUInt16BigEndian(source.AsSpan(HeightOffset), (ushort)height);
        BinaryPrimitives.WriteUInt16BigEndian(source.AsSpan(ChannelsOffset), (ushort)channels);
        BinaryPrimitives.WriteUInt32BigEndian(source.AsSpan(MaximumSampleOffset), byte.MaxValue);
        payload.CopyTo(source.AsSpan(HeaderLength));
        return source;
    }
}
