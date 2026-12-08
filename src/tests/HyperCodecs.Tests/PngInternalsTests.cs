// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using HyperCodecs.Images;
using HyperCodecs.Images.Png;

namespace HyperCodecs.Tests;

/// <summary>Checks PNG helpers on inputs that the decoders reject before reaching them.</summary>
public sealed class PngInternalsTests
{
    /// <summary>A filter tag that PNG does not define.</summary>
    private const byte UndefinedFilter = 9;

    /// <summary>The side of an image whose RGBA8 raster exceeds a single buffer.</summary>
    private const int HugeSide = 40_000;

    /// <summary>The offset of the depth byte in IHDR.</summary>
    private const int DepthOffset = 8;

    /// <summary>The IHDR colour type for truecolour with alpha.</summary>
    private const byte TrueColourAlpha = 6;

    /// <summary>The number of bytes in an IHDR payload.</summary>
    private const int HeaderLength = 13;

    /// <summary>The largest numerator or denominator a frame delay can store.</summary>
    private const int FieldMaximum = ushort.MaxValue;

    /// <summary>Gets the PNG signature.</summary>
    private static ReadOnlySpan<byte> Signature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>Rejects an undefined filter tag in the vectorised follow-up pass.</summary>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task UndoFollowing_UndefinedFilter_Throws() =>
        await Assert.That(static () => PngFilters.UndoFollowing(UndefinedFilter, new byte[8], new byte[8], 1, 0)).Throws<InvalidDataException>();

    /// <summary>Approximates a one-tick delay that cannot be stored exactly.</summary>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task FromTicks_OneTick_FitsTheFields()
    {
        var delay = PngFrameDelay.FromTicks(1);
        await Assert.That(delay.Denominator).IsLessThanOrEqualTo((ushort)FieldMaximum);
        await Assert.That(delay.Numerator).IsGreaterThanOrEqualTo((ushort)1);
    }

    /// <summary>Approximates delays whose numerator or denominator would overflow a field.</summary>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task FromTicks_LongDelay_FitsTheFields()
    {
        var delay = PngFrameDelay.FromTicks(PngFrameDelay.MaximumTicks - 1);
        await Assert.That(delay.Numerator).IsGreaterThan((ushort)0);
        await Assert.That(delay.Denominator).IsGreaterThan((ushort)0);
    }

    /// <summary>Gathers every word pixel width from strided passes.</summary>
    /// <param name="pixelBytes">The bytes in one pixel.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(0x02)]
    [Arguments(0x04)]
    [Arguments(0x06)]
    [Arguments(0x08)]
    public async Task CopyWords_StridedPass_GathersEveryOtherPixel(int pixelBytes)
    {
        var source = new byte[pixelBytes * 0x04];
        for (var index = 0; index < source.Length; index++)
        {
            source[index] = (byte)index;
        }

        var destination = new byte[pixelBytes * 0x02];
        PngPassPixels.CopyWords(source, destination, 0x02, pixelBytes);
        await Assert.That(destination[1]).IsEqualTo(source[0]);
        await Assert.That(destination[pixelBytes + 1]).IsEqualTo(source[pixelBytes * 0x02]);
    }

    /// <summary>Gathers three-byte pixels from a strided pass.</summary>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task CopyWords_ThreeByteStridedPass_GathersTriplets()
    {
        var source = new byte[0x0C];
        for (var index = 0; index < source.Length; index++)
        {
            source[index] = (byte)index;
        }

        var destination = new byte[0x06];
        PngPassPixels.CopyWords(source, destination, 0x02, 0x03);
        await Assert.That(destination[1]).IsEqualTo(source[0]);
    }

    /// <summary>Accepts exactly the colour and depth combinations PNG defines.</summary>
    /// <param name="color">The colour type.</param>
    /// <param name="depth">The bit depth.</param>
    /// <param name="valid">Whether the combination is defined.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(0, 1, true)]
    [Arguments(0, 16, true)]
    [Arguments(0, 3, false)]
    [Arguments(0, 32, false)]
    [Arguments(2, 8, true)]
    [Arguments(2, 16, true)]
    [Arguments(2, 4, false)]
    [Arguments(3, 4, true)]
    [Arguments(3, 16, false)]
    [Arguments(4, 8, true)]
    [Arguments(4, 2, false)]
    [Arguments(6, 16, true)]
    [Arguments(6, 1, false)]
    [Arguments(5, 8, false)]
    [Arguments(7, 8, false)]
    public async Task Read_ColourAndDepth_ValidatesTheCombination(int color, int depth, bool valid)
    {
        var data = new byte[HeaderLength];
        data[3] = 1;
        data[7] = 1;
        data[DepthOffset] = (byte)depth;
        data[DepthOffset + 1] = (byte)color;
        await Assert.That(Accepts(data)).IsEqualTo(valid);
    }

    /// <summary>Rejects a PNG whose first chunk is not IHDR.</summary>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Decode_FirstChunkNotHeader_Throws(CancellationToken token)
    {
        var writer = new ArrayBufferWriter<byte>();
        writer.Write(Signature);
        PngEncodedChunk.Write(writer, PngChunk.End, [], token);
        await Assert.That(() => ImageDecoders.Decode(writer.WrittenMemory, new byte[ImageSize.PixelBytes], token)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a packed raster that cannot fit in one buffer.</summary>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task OpenPacked_RasterTooLarge_Throws(CancellationToken token)
    {
        var header = new byte[HeaderLength];
        BinaryPrimitives.WriteInt32BigEndian(header, HugeSide);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(sizeof(int)), HugeSide);
        header[DepthOffset] = DepthOffset;
        header[DepthOffset + 1] = TrueColourAlpha;
        var writer = new ArrayBufferWriter<byte>();
        writer.Write(Signature);
        PngEncodedChunk.Write(writer, PngChunk.Header, header, token);
        PngEncodedChunk.Write(writer, PngChunk.ImageData, new byte[HeaderLength], token);
        PngEncodedChunk.Write(writer, PngChunk.End, [], token);
        var memory = writer.WrittenMemory;
        await Assert.That(() => PngDecoder.OpenPacked(memory, token).RasterByteCount).Throws<InvalidDataException>();
    }

    /// <summary>Checks whether the header reader accepts the payload.</summary>
    /// <param name="data">The IHDR payload.</param>
    /// <returns>Whether the header was accepted.</returns>
    private static bool Accepts(byte[] data)
    {
        try
        {
            _ = PngHeader.Read(data);
            return true;
        }
        catch (InvalidDataException)
        {
            return false;
        }
    }
}
