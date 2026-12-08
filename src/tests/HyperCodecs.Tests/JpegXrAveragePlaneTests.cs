// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;
using HyperCodecs.Images.JpegXr;

namespace HyperCodecs.Tests;

/// <summary>Checks the JPEG XR image plane header and the stored quantizer mapping.</summary>
public sealed class JpegXrAveragePlaneTests
{
    /// <summary>The output format code for opaque RGB.</summary>
    private const uint RedGreenBlue = 7;

    /// <summary>The internal format code for one luma channel.</summary>
    private const uint LumaOnly = 0;

    /// <summary>The internal format code for full-resolution chroma.</summary>
    private const uint Yuv444 = 3;

    /// <summary>The band code for a plane with only average coefficients.</summary>
    private const uint AverageOnly = 3;

    /// <summary>The width of the internal format field.</summary>
    private const int ColourBits = 3;

    /// <summary>The width of the band field.</summary>
    private const int BandBits = 4;

    /// <summary>The width of the component sharing mode.</summary>
    private const int ModeBits = 2;

    /// <summary>The width of one stored quantizer.</summary>
    private const int ByteBits = 8;

    /// <summary>The mode where all components share one quantizer.</summary>
    private const uint SharedMode = 0;

    /// <summary>The mode where both chroma components share a quantizer.</summary>
    private const uint SeparateMode = 1;

    /// <summary>The mode where every component has a quantizer.</summary>
    private const uint IndependentMode = 2;

    /// <summary>The reserved component mode.</summary>
    private const uint ReservedMode = 3;

    /// <summary>A stored index in the linear range of the unscaled mapping.</summary>
    private const uint LinearIndex = 8;

    /// <summary>A stored index in the middle range of the unscaled mapping.</summary>
    private const uint MiddleIndex = 40;

    /// <summary>A stored index in the exponential range of the unscaled mapping.</summary>
    private const uint ExponentialIndex = 100;

    /// <summary>The factor of the linear index for luma.</summary>
    private const int LinearUnscaled = 2;

    /// <summary>The factor of the middle index.</summary>
    private const int MiddleUnscaled = 12;

    /// <summary>The factor of the exponential index.</summary>
    private const int ExponentialUnscaled = 160;

    /// <summary>The scaled factor of the linear index for luma.</summary>
    private const int LinearScaledLuma = 16;

    /// <summary>The scaled factor of the linear index for chroma.</summary>
    private const int LinearScaledChroma = 8;

    /// <summary>The scaled factor of the exponential index for chroma.</summary>
    private const int ExponentialScaledChroma = 640;

    /// <summary>The scaled factor of the exponential index for luma.</summary>
    private const int ExponentialScaledLuma = 1280;

    /// <summary>A band code beyond the defined range.</summary>
    private const uint ReservedBands = 4;

    /// <summary>A band code for a plane that carries frequency bands.</summary>
    private const uint FrequencyBands = 0;

    /// <summary>An internal format that is neither gray nor 4:4:4.</summary>
    private const uint Yuv422 = 1;

    /// <summary>Maps independent unscaled quantizers.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Read_UnscaledIndependentQuantizers_MapsEachRange()
    {
        var bits = Header(Yuv444, false, AverageOnly).Write(1, 1).Write(IndependentMode, ModeBits)
            .Write(LinearIndex, ByteBits).Write(MiddleIndex, ByteBits).Write(ExponentialIndex, ByteBits);
        var plane = ReadPlane(bits, RedGreenBlue);
        await Assert.That(plane.Quantizers).IsEqualTo(new(LinearUnscaled, MiddleUnscaled, ExponentialUnscaled));
        await Assert.That(plane.Color).IsTrue();
        await Assert.That(plane.Uniform).IsTrue();
        await Assert.That(plane.Scaled).IsFalse();
    }

    /// <summary>Maps independent scaled quantizers.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Read_ScaledIndependentQuantizers_MapsEachRange()
    {
        var bits = Header(Yuv444, true, AverageOnly).Write(1, 1).Write(IndependentMode, ModeBits)
            .Write(LinearIndex, ByteBits).Write(LinearIndex, ByteBits).Write(ExponentialIndex, ByteBits);
        var plane = ReadPlane(bits, RedGreenBlue);
        await Assert.That(plane.Quantizers).IsEqualTo(new(LinearScaledLuma, LinearScaledChroma, ExponentialScaledChroma));
        var wide = Header(Yuv444, true, AverageOnly).Write(1, 1).Write(SharedMode, ModeBits).Write(ExponentialIndex, ByteBits);
        await Assert.That(ReadPlane(wide, RedGreenBlue).Quantizers.Y).IsEqualTo(ExponentialScaledLuma);
    }

    /// <summary>Shares the luma quantizer with chroma when the mode says so.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Read_SharedQuantizerMode_UsesTheLumaIndexForChroma()
    {
        var bits = Header(Yuv444, false, AverageOnly).Write(1, 1).Write(SharedMode, ModeBits).Write(LinearIndex, ByteBits);
        var plane = ReadPlane(bits, RedGreenBlue);
        await Assert.That(plane.Quantizers).IsEqualTo(new(LinearUnscaled, LinearUnscaled, LinearUnscaled));
    }

    /// <summary>Gives both chroma components the second quantizer.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Read_SeparateQuantizerMode_SharesTheChromaIndex()
    {
        var bits = Header(Yuv444, false, AverageOnly).Write(1, 1).Write(SeparateMode, ModeBits)
            .Write(LinearIndex, ByteBits).Write(MiddleIndex, ByteBits);
        var plane = ReadPlane(bits, RedGreenBlue);
        await Assert.That(plane.Quantizers).IsEqualTo(new(LinearUnscaled, MiddleUnscaled, MiddleUnscaled));
    }

    /// <summary>Reads a grayscale quantizer without a mode field.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Read_GrayQuantizer_HasNoComponentMode()
    {
        var bits = Header(LumaOnly, false, AverageOnly).Write(1, 1).Write(LinearIndex, ByteBits);
        var plane = ReadPlane(bits, 0);
        await Assert.That(plane.Color).IsFalse();
        await Assert.That(plane.Quantizers.Y).IsEqualTo(LinearUnscaled);
    }

    /// <summary>Leaves the quantizers to the tile when the plane does not set them.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Read_NonUniformPlane_ReadsQuantizersFromTheTile()
    {
        var plane = ReadPlane(Header(Yuv444, false, AverageOnly).Write(0, 1), RedGreenBlue);
        await Assert.That(plane.Uniform).IsFalse();
        await Assert.That(plane.Quantizers).IsEqualTo(default(JpegXrCoefficients));
        var tile = new MostSignificantBitSequence().Write(SharedMode, ModeBits).Write(LinearIndex, ByteBits).ToArray();
        await Assert.That(ReadTileQuantizers(plane, tile)).IsEqualTo(new(LinearUnscaled, LinearUnscaled, LinearUnscaled));
    }

    /// <summary>Rejects the reserved component mode.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Read_ReservedQuantizerMode_ThrowsInvalidData()
    {
        var bits = Header(Yuv444, false, AverageOnly).Write(1, 1).Write(ReservedMode, ModeBits).Write(LinearIndex, ByteBits);
        await Assert.That(() => ReadPlane(bits, RedGreenBlue)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a reserved band code and a truncated header.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Read_ReservedBandsOrTruncation_ThrowsInvalidData()
    {
        await Assert.That(static () => ReadPlane(Header(Yuv444, false, ReservedBands), RedGreenBlue)).Throws<InvalidDataException>();
        await Assert.That(static () => ReadPlane(new(), RedGreenBlue)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects planes that need frequency bands or other colour formats.</summary>
    /// <param name="color">The internal format.</param>
    /// <param name="bands">The band code.</param>
    /// <param name="outputColor">The output format.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments(Yuv444, FrequencyBands, RedGreenBlue)]
    [Arguments(Yuv422, AverageOnly, RedGreenBlue)]
    [Arguments(Yuv444, AverageOnly, LumaOnly)]
    public async Task Read_UnsupportedReconstruction_ThrowsNotSupported(uint color, uint bands, uint outputColor) =>
        await Assert.That(() => ReadPlane(Header(color, false, bands).Write(0, 1), outputColor)).Throws<NotSupportedException>();

    /// <summary>Starts a plane header.</summary>
    /// <param name="color">The internal format.</param>
    /// <param name="scaled">Whether the plane is scaled.</param>
    /// <param name="bands">The band code.</param>
    /// <returns>The bits so far.</returns>
    private static MostSignificantBitSequence Header(uint color, bool scaled, uint bands)
    {
        var bits = new MostSignificantBitSequence().Write(color, ColourBits).Write(scaled ? 1U : 0U, 1).Write(bands, BandBits);
        return color == Yuv444 ? bits.Write(0, ByteBits) : bits;
    }

    /// <summary>Reads the plane header from the bits.</summary>
    /// <param name="bits">The header bits.</param>
    /// <param name="outputColor">The output format.</param>
    /// <returns>The plane.</returns>
    private static JpegXrAveragePlane ReadPlane(MostSignificantBitSequence bits, uint outputColor)
    {
        var data = bits.ToArray();
        var reader = new MostSignificantBitReader(data);
        return JpegXrAveragePlane.Read(ref reader, outputColor);
    }

    /// <summary>Reads tile-level quantizers.</summary>
    /// <param name="plane">The plane.</param>
    /// <param name="tile">The tile bytes.</param>
    /// <returns>The quantizers.</returns>
    private static JpegXrCoefficients ReadTileQuantizers(JpegXrAveragePlane plane, byte[] tile)
    {
        var reader = new MostSignificantBitReader(tile);
        return plane.GetQuantizers(ref reader);
    }
}
