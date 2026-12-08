// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;
using HyperCodecs.Video.Mpeg4;

namespace HyperCodecs.Tests;

/// <summary>Tests <see cref="Mpeg4PlaneReader"/>.</summary>
public sealed class Mpeg4PlaneReaderTests
{
    /// <summary>The time increment the tests code.</summary>
    private const int Increment = 7;

    /// <summary>The quantiser the tests code.</summary>
    private const int Quantiser = 11;

    /// <summary>The motion vector range code the tests code for forward vectors.</summary>
    private const int ForwardCode = 3;

    /// <summary>The motion vector range code the tests code for backward vectors.</summary>
    private const int BackwardCode = 5;

    /// <summary>The whole seconds the tests code.</summary>
    private const int Seconds = 2;

    /// <summary>The intra constant coefficient threshold code the tests code.</summary>
    private const int ThresholdCode = 4;

    /// <summary>The complexity estimate bits the tests give each kind of picture.</summary>
    private const int ComplexityBits = 16;

    /// <summary>The bits of a displacement length code that is not defined.</summary>
    private const int InvalidLengthCodeBits = 12;

    /// <summary>The warping points of the global motion layer.</summary>
    private const int WarpPoints = 3;

    /// <summary>The bits of the size 3 displacement the warp test codes.</summary>
    private const int DisplacementSize = 3;

    /// <summary>The displacement the warp test codes, in the folded form for its size.</summary>
    private const int FoldedDisplacement = 5;

    /// <summary>The displacement the folded form stands for.</summary>
    private const int Displacement = 5;

    /// <summary>The bits that fill an unterminated header.</summary>
    private const int Filler = 64;

    /// <summary>The coordinates of a warping point.</summary>
    private const int Coordinates = 2;

    /// <summary>Gets the code lengths of the displacement sizes.</summary>
    private static ReadOnlySpan<byte> Lengths => [0x02, 0x03, 0x03, 0x03];

    /// <summary>Gets the code words of the displacement sizes.</summary>
    private static ReadOnlySpan<uint> Codes => [0x0, 0x2, 0x3, 0x4];

    /// <summary>Checks that an intra plane reads its time, quantiser and threshold.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_IntraPlane_ReadsTheFields()
    {
        var plane = new Mpeg4TestPlane { ModuloTimeBase = Seconds, TimeIncrement = Increment, Quantiser = Quantiser, ThresholdCode = ThresholdCode };

        var header = ReadPlane(plane, new());

        await Assert.That(header.Type).IsEqualTo(Mpeg4PictureType.Intra);
        await Assert.That(header.ModuloTimeBase).IsEqualTo(Seconds);
        await Assert.That(header.TimeIncrement).IsEqualTo(Increment);
        await Assert.That(header.IsCoded).IsTrue();
        await Assert.That(header.Quantiser).IsEqualTo(Quantiser);
        await Assert.That(header.ConstantCoefficientThreshold).IsEqualTo(Mpeg4QuantiserTables.ConstantCoefficientThresholds[ThresholdCode]);
        await Assert.That(header.ForwardCode).IsEqualTo(1);
    }

    /// <summary>Checks that predicted and bidirectional planes read their range codes and the rounding control.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_PredictedAndBidirectionalPlanes_ReadTheRangeCodes()
    {
        var predicted = ReadPlane(new() { Type = Mpeg4TestPlane.Predicted, NoRounding = true, ForwardCode = ForwardCode }, new());
        var bidirectional = ReadPlane(new() { Type = Mpeg4TestPlane.Bidirectional, ForwardCode = ForwardCode, BackwardCode = BackwardCode }, new());

        await Assert.That(predicted.Type).IsEqualTo(Mpeg4PictureType.Predictive);
        await Assert.That(predicted.NoRounding).IsTrue();
        await Assert.That(predicted.ForwardCode).IsEqualTo(ForwardCode);
        await Assert.That(bidirectional.Type).IsEqualTo(Mpeg4PictureType.Bidirectional);
        await Assert.That(bidirectional.NoRounding).IsFalse();
        await Assert.That(bidirectional.BackwardCode).IsEqualTo(BackwardCode);
    }

    /// <summary>Checks that a plane with no data stops after its coded flag.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_PlaneWithNoData_StopsAfterTheCodedFlag()
    {
        var header = ReadPlane(new() { Type = Mpeg4TestPlane.Predicted, Coded = false, TimeIncrement = Increment }, new());

        await Assert.That(header.IsCoded).IsFalse();
        await Assert.That(header.TimeIncrement).IsEqualTo(Increment);
    }

    /// <summary>Checks that interlaced layers code the field order and scan of each plane.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_InterlacedPlane_ReadsTheFieldFlags()
    {
        var header = ReadPlane(new() { TopFieldFirst = true, AlternateScan = true }, new() { Interlaced = true });

        await Assert.That(header.TopFieldFirst).IsTrue();
        await Assert.That(header.AlternateVerticalScan).IsTrue();
    }

    /// <summary>Checks that the complexity estimate bits of a layer are skipped for each kind of plane.</summary>
    /// <param name="type">The coding type of the plane.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(Mpeg4TestPlane.Intra)]
    [Arguments(Mpeg4TestPlane.Predicted)]
    [Arguments(Mpeg4TestPlane.Bidirectional)]
    public async Task Read_PlaneWithComplexityEstimates_SkipsThem(int type)
    {
        var skipped = ComplexityBits * (type + 1);

        var header = ReadPlane(new() { Type = type, ComplexityFieldBits = skipped, Quantiser = Quantiser }, new(), new(ComplexityBits, ComplexityBits, ComplexityBits));

        await Assert.That(header.Quantiser).IsEqualTo(Quantiser);
    }

    /// <summary>Checks that headers that are cut short or hold a zero quantiser or range code are refused.</summary>
    /// <param name="quantiser">The quantiser.</param>
    /// <param name="forwardCode">The forward range code.</param>
    /// <param name="cut">Whether the header is cut short.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0, 1, false)]
    [Arguments(Quantiser, 0, false)]
    [Arguments(Quantiser, 1, true)]
    public async Task Read_InvalidHeader_ThrowsInvalidData(int quantiser, int forwardCode, bool cut)
    {
        var source = new Mpeg4TestLayer();
        var bytes = Mpeg4TestStreams.Finish(new Mpeg4TestPlane { Type = Mpeg4TestPlane.Predicted, Quantiser = quantiser, ForwardCode = forwardCode }.Begin(source));
        var length = cut ? Mpeg4StartCodes.Length + 1 : bytes.Length;

        await Assert.That(() => ReadHeader(bytes.AsSpan(0, length), Layer(source, default))).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a time base that never ends is refused as truncated.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_EndlessTimeBase_ThrowsInvalidData()
    {
        var bytes = new byte[Mpeg4StartCodes.Length + 1];
        bytes.AsSpan().Fill(byte.MaxValue);

        await Assert.That(() => ReadHeader(bytes, Layer(new(), default))).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a sprite plane reads the displacement of every warping point.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadWarpPoints_ThreePoints_ReadsEveryDisplacement()
    {
        var bits = new Mpeg4TestBits();
        for (var index = 0; index < WarpPoints * Coordinates; index++)
        {
            bits.Code(Lengths, Codes, DisplacementSize);
            bits.Write(FoldedDisplacement, DisplacementSize);
            bits.Marker();
        }

        var points = ReadWarpPoints(Mpeg4TestStreams.Finish(bits), new(true, WarpPoints, 0, false));

        await Assert.That(points).IsEqualTo(new(Displacement, Displacement, Displacement, Displacement, Displacement, Displacement));
    }

    /// <summary>Checks that a sprite with a brightness change is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadWarpPoints_BrightnessChange_ThrowsNotSupported() =>
        await Assert.That(static () => ReadWarpPoints([], new(true, 1, 0, true))).Throws<NotSupportedException>();

    /// <summary>Checks that a displacement with an undefined length code is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadWarpPoints_InvalidLengthCode_ThrowsInvalidData()
    {
        var bits = new Mpeg4TestBits();
        bits.Write((1L << InvalidLengthCodeBits) - 1, InvalidLengthCodeBits);

        await Assert.That(() => ReadWarpPoints(Mpeg4TestStreams.Finish(bits), new(true, 1, 0, false))).Throws<InvalidDataException>();
    }

    /// <summary>Reads the layer a test layer describes.</summary>
    /// <param name="source">The test layer.</param>
    /// <param name="complexity">The complexity estimate bits to give the layer, or the default for those it codes.</param>
    /// <returns>The layer.</returns>
    private static Mpeg4VideoObjectLayer Layer(Mpeg4TestLayer source, Mpeg4ComplexityBits complexity) =>
        complexity == default ? Required.Value(Mpeg4LayerFinder.Find(source.ToBytes())) : Required.Value(Mpeg4LayerFinder.Find(source.ToBytes())) with { Complexity = complexity };

    /// <summary>Writes and reads a plane header.</summary>
    /// <param name="plane">The plane.</param>
    /// <param name="source">The layer the plane belongs to.</param>
    /// <param name="complexity">The complexity estimate bits to give the layer, or the default for none.</param>
    /// <returns>The header.</returns>
    private static Mpeg4PlaneHeader ReadPlane(Mpeg4TestPlane plane, Mpeg4TestLayer source, Mpeg4ComplexityBits complexity = default) =>
        ReadHeader(Mpeg4TestStreams.Finish(plane.Begin(source)), Layer(source, complexity));

    /// <summary>Reads a plane header from the bytes of a plane, including its start code.</summary>
    /// <param name="data">The bytes.</param>
    /// <param name="layer">The layer.</param>
    /// <returns>The header.</returns>
    private static Mpeg4PlaneHeader ReadHeader(ReadOnlySpan<byte> data, Mpeg4VideoObjectLayer layer)
    {
        var bits = new MostSignificantBitReader(data[Mpeg4StartCodes.Length..]);
        return Mpeg4PlaneReader.Read(ref bits, layer);
    }

    /// <summary>Reads the warping point displacements of a sprite plane.</summary>
    /// <param name="data">The bytes.</param>
    /// <param name="sprite">The sprite settings.</param>
    /// <returns>The displacements.</returns>
    private static Mpeg4WarpPoints ReadWarpPoints(byte[] data, Mpeg4SpriteSettings sprite)
    {
        var bits = new MostSignificantBitReader(data);
        return Mpeg4PlaneReader.ReadWarpPoints(ref bits, sprite);
    }
}
