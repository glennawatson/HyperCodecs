// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;
using HyperCodecs.Images.JpegXr;

namespace HyperCodecs.Tests;

/// <summary>Checks the JPEG XR tile index, profile data and tile start code.</summary>
public sealed class JpegXrAveragePacketTests
{
    /// <summary>The flag that signals a tile index.</summary>
    private const uint IndexFlag = 0x0400;

    /// <summary>The flag that signals a flexbit trim field.</summary>
    private const uint TrimFlag = 0x0010;

    /// <summary>The flag that selects frequency packets.</summary>
    private const uint FrequencyFlag = 0x4000;

    /// <summary>The width of a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The width of the tile start code.</summary>
    private const int StartBits = 24;

    /// <summary>The width of the index marker.</summary>
    private const int IndexBits = 16;

    /// <summary>The width of the trim field.</summary>
    private const int TrimBits = 4;

    /// <summary>The prefix of a 32-bit length.</summary>
    private const uint WideEscape = 0xFB;

    /// <summary>The prefix of a 64-bit length.</summary>
    private const uint LongEscape = 0xFC;

    /// <summary>A prefix that stands for an empty length.</summary>
    private const uint EmptyEscape = 0xFD;

    /// <summary>The width of a wide length.</summary>
    private const int WideBits = 32;

    /// <summary>The width of a long length.</summary>
    private const int LongBits = 64;

    /// <summary>A profile length that is too small to hold one entry.</summary>
    private const uint TooShortProfile = 2;

    /// <summary>A profile length that is larger than the data.</summary>
    private const uint TooLongProfile = 255;

    /// <summary>A profile length that holds one entry.</summary>
    private const uint OneEntryProfile = 4;

    /// <summary>An index marker that is not the tile index marker.</summary>
    private const uint WrongMarker = 2;

    /// <summary>A start code that is not the tile start code.</summary>
    private const uint WrongStart = 2;

    /// <summary>The quantizer index the tests store.</summary>
    private const uint QuantizerIndex = 8;

    /// <summary>The factor the stored quantizer index maps to.</summary>
    private const int QuantizerFactor = 2;

    /// <summary>The plane that supplies its own quantizers.</summary>
    private static readonly JpegXrAveragePlane UniformPlane = new(true, false, true, new JpegXrCoefficients(1, 1, 1));

    /// <summary>Reads past an empty profile and the start code.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Open_EmptyProfile_ReturnsThePlaneQuantizers()
    {
        var quantizers = Open(Start(), 0, UniformPlane);
        await Assert.That(quantizers).IsEqualTo(UniformPlane.Quantizers);
    }

    /// <summary>Accepts each length escape that stands for an empty length.</summary>
    /// <param name="prefix">The prefix of the length field.</param>
    /// <param name="width">The width of the value after the prefix.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments(WideEscape, WideBits)]
    [Arguments(LongEscape, LongBits)]
    [Arguments(EmptyEscape, 0)]
    public async Task Open_EscapedEmptyProfile_ReturnsThePlaneQuantizers(uint prefix, int width)
    {
        var bits = new MostSignificantBitSequence().Write(prefix, ByteBits).Write(0, width).Write(1, StartBits).Write(0, ByteBits);
        await Assert.That(Open(bits, 0, UniformPlane)).IsEqualTo(UniformPlane.Quantizers);
    }

    /// <summary>Skips a profile that fits in the stream.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Open_ProfileData_IsSkipped()
    {
        var bits = new MostSignificantBitSequence().Write(WideEscape, ByteBits).Write(OneEntryProfile, WideBits)
            .Write(0, WideBits).Write(1, StartBits).Write(0, ByteBits);
        await Assert.That(Open(bits, 0, UniformPlane)).IsEqualTo(UniformPlane.Quantizers);
    }

    /// <summary>Rejects profile lengths that are too small or run past the stream.</summary>
    /// <param name="length">The declared profile length.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments(TooShortProfile)]
    [Arguments(TooLongProfile)]
    public async Task Open_InvalidProfileLength_ThrowsInvalidData(uint length)
    {
        var bits = new MostSignificantBitSequence().Write(0, ByteBits).Write(length, ByteBits).Write(1, StartBits).Write(0, ByteBits);
        await Assert.That(() => Open(bits, 0, UniformPlane)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a missing tile start code.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Open_WrongStartCode_ThrowsInvalidData()
    {
        var bits = new MostSignificantBitSequence().Write(0, IndexBits).Write(WrongStart, StartBits).Write(0, ByteBits);
        await Assert.That(() => Open(bits, 0, UniformPlane)).Throws<InvalidDataException>();
    }

    /// <summary>Accepts a tile index that points at the first packet.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Open_IndexToFirstPacket_ReadsTheTile()
    {
        var bits = new MostSignificantBitSequence().Write(1, IndexBits).Write(0, IndexBits).Write(0, IndexBits).Write(1, StartBits).Write(0, ByteBits);
        await Assert.That(Open(bits, IndexFlag, UniformPlane)).IsEqualTo(UniformPlane.Quantizers);
    }

    /// <summary>Rejects an index with the wrong marker or a nonzero offset.</summary>
    /// <param name="marker">The index marker.</param>
    /// <param name="offset">The packet offset.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments(WrongMarker, 0U)]
    [Arguments(1U, 1U)]
    public async Task Open_IndexNotAtFirstPacket_ThrowsInvalidData(uint marker, uint offset)
    {
        var bits = new MostSignificantBitSequence().Write(marker, IndexBits).Write(0, ByteBits).Write(offset, ByteBits)
            .Write(0, IndexBits).Write(1, StartBits).Write(0, ByteBits);
        await Assert.That(() => Open(bits, IndexFlag, UniformPlane)).Throws<InvalidDataException>();
    }

    /// <summary>Skips the flexbit trim field only for spatial packets.</summary>
    /// <param name="flags">The image header flags.</param>
    /// <param name="trimmed">Whether the trim field is present.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments(TrimFlag, true)]
    [Arguments(TrimFlag | FrequencyFlag | IndexFlag, false)]
    public async Task Open_TrimFlag_SkipsTheFieldForSpatialPackets(uint flags, bool trimmed)
    {
        var bits = new MostSignificantBitSequence();
        if ((flags & IndexFlag) != 0)
        {
            _ = bits.Write(1, IndexBits).Write(0, IndexBits);
        }

        _ = bits.Write(0, IndexBits).Write(1, StartBits).Write(0, ByteBits);
        if (trimmed)
        {
            _ = bits.Write(0, TrimBits);
        }

        await Assert.That(Open(bits, flags, UniformPlane)).IsEqualTo(UniformPlane.Quantizers);
    }

    /// <summary>Reads tile quantizers when the plane does not supply them.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Open_NonUniformPlane_ReadsTheTileQuantizers()
    {
        var plane = new JpegXrAveragePlane(false, false, false, default);
        var bits = Start().Write(QuantizerIndex, ByteBits);
        await Assert.That(Open(bits, 0, plane).Y).IsEqualTo(QuantizerFactor);
    }

    /// <summary>Rejects a tile that ends inside its quantizers.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Open_TruncatedTile_ThrowsInvalidData()
    {
        var plane = new JpegXrAveragePlane(false, false, false, default);
        await Assert.That(() => Open(Start(), 0, plane)).Throws<InvalidDataException>();
    }

    /// <summary>Writes an empty profile, the start code and the byte after it.</summary>
    /// <returns>The bits so far.</returns>
    private static MostSignificantBitSequence Start() =>
        new MostSignificantBitSequence().Write(0, IndexBits).Write(1, StartBits).Write(0, ByteBits);

    /// <summary>Opens the packet area.</summary>
    /// <param name="bits">The packet bits.</param>
    /// <param name="flags">The image header flags.</param>
    /// <param name="plane">The plane.</param>
    /// <returns>The quantizers of the tile.</returns>
    private static JpegXrCoefficients Open(MostSignificantBitSequence bits, uint flags, JpegXrAveragePlane plane)
    {
        var data = bits.ToArray();
        var reader = new MostSignificantBitReader(data);
        var header = new JpegXrImageHeader(new(1, 1), JpegXrOrientation.Identity, 0, 1, flags);
        return JpegXrAveragePacket.Open(ref reader, header, plane);
    }
}
