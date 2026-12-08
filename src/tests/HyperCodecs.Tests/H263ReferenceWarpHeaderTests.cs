// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;
using HyperCodecs.Video.H263;

namespace HyperCodecs.Tests;

/// <summary>Tests how the reference warp parameters of an H.263 picture are written, read and checked.</summary>
public sealed class H263ReferenceWarpHeaderTests
{
    /// <summary>The bytes of the buffer that a header is written to.</summary>
    private const int BufferBytes = 64;

    /// <summary>The largest displacement the header allows.</summary>
    private const int Largest = 4_095;

    /// <summary>A displacement the header does not allow.</summary>
    private const int TooLarge = Largest + 1;

    /// <summary>An ordinary displacement.</summary>
    private const int Small = 7;

    /// <summary>The luma of the fill color.</summary>
    private const byte Luma = 0x80;

    /// <summary>The blue difference of the fill color.</summary>
    private const byte Blue = 0x70;

    /// <summary>The red difference of the fill color.</summary>
    private const byte Red = 0x90;

    /// <summary>The accuracy code that no accuracy has.</summary>
    private const uint ReservedAccuracy = 0b01;

    /// <summary>The bits of the accuracy field.</summary>
    private const int FieldBits = 2;

    /// <summary>The bits of a fill sample.</summary>
    private const int SampleBits = 8;

    /// <summary>The fill code that says the fill is a color.</summary>
    private const uint ColorFillCode = 0b00;

    /// <summary>A value that is none of the precisions.</summary>
    private const int UnknownValue = 9;

    /// <summary>Checks that a warp survives being written and read, for both accuracies and for a color fill.</summary>
    /// <param name="precision">The accuracy.</param>
    /// <param name="fill">The fill.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(H263WarpPrecision.HalfPixel, H263WarpFill.Color)]
    [Arguments(H263WarpPrecision.SixteenthPixel, H263WarpFill.Gray)]
    public async Task Read_WrittenWarp_GivesTheSameWarp(H263WarpPrecision precision, H263WarpFill fill)
    {
        var warp = new H263ReferenceWarp(new(Small, -Small), new(Largest, 0), new(0, -Largest), new(1, 1), precision, fill, new(Luma, Blue, Red));
        var expected = fill == H263WarpFill.Color ? warp : warp with { FillColor = default };
        await Assert.That(ReadBack(warp)).IsEqualTo(expected);
    }

    /// <summary>Checks that a warp with an accuracy that does not exist is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_ReservedAccuracy_ThrowsInvalidData() => await Assert.That(static () => Read(Header(ReservedAccuracy))).Throws<InvalidDataException>();

    /// <summary>Checks that a displacement larger than the header allows is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_DisplacementTooLarge_ThrowsInvalidData() => await Assert.That(static () => Read(Header(0b11, TooLarge))).Throws<InvalidDataException>();

    /// <summary>Checks that a fill color whose marker bits are missing is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_ColorWithoutMarkers_ThrowsInvalidData() => await Assert.That(static () => Read(ColorWithoutMarkers())).Throws<InvalidDataException>();

    /// <summary>Checks that every field of a warp is checked against its range.</summary>
    /// <param name="field">The field to damage.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(FieldBits + 1)]
    [Arguments(FieldBits + FieldBits)]
    [Arguments(FieldBits + FieldBits + 1)]
    [Arguments(FieldBits + FieldBits + FieldBits)]
    [Arguments(FieldBits + FieldBits + FieldBits + 1)]
    [Arguments(FieldBits + FieldBits + FieldBits + FieldBits)]
    public async Task Validate_FieldOutOfRange_ThrowsArgumentOutOfRange(int field) =>
        await Assert.That(() => H263ReferenceWarpHeader.Validate(Damaged(field))).Throws<ArgumentOutOfRangeException>();

    /// <summary>Checks that a warp inside every range is accepted.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Validate_WarpInsideTheRanges_IsAccepted()
    {
        H263ReferenceWarpHeader.Validate(new(new(Largest, -Largest), new(-Largest, Largest), default, default, H263WarpPrecision.HalfPixel, H263WarpFill.Color, default));
        await Assert.That(ReadBack(default)).IsEqualTo(default(H263ReferenceWarp) with { Fill = H263WarpFill.Clip });
    }

    /// <summary>Writes a warp and reads it back.</summary>
    /// <param name="warp">The warp.</param>
    /// <returns>The warp that was read.</returns>
    private static H263ReferenceWarp ReadBack(in H263ReferenceWarp warp)
    {
        Span<byte> storage = stackalloc byte[BufferBytes];
        var writer = new MostSignificantBitWriter(storage);
        H263ReferenceWarpHeader.Write(ref writer, warp);
        var length = writer.Complete();
        var reader = new MostSignificantBitReader(storage[..length]);
        return H263ReferenceWarpHeader.Read(ref reader);
    }

    /// <summary>Reads a warp from bytes.</summary>
    /// <param name="data">The bytes.</param>
    /// <returns>The warp.</returns>
    private static H263ReferenceWarp Read(byte[] data)
    {
        var reader = new MostSignificantBitReader(data);
        return H263ReferenceWarpHeader.Read(ref reader);
    }

    /// <summary>Writes an accuracy field and one displacement, then zero displacements.</summary>
    /// <param name="accuracy">The accuracy code.</param>
    /// <param name="first">The horizontal term of the first displacement.</param>
    /// <returns>The bytes.</returns>
    private static byte[] Header(uint accuracy, int first = 0)
    {
        Span<byte> storage = stackalloc byte[BufferBytes];
        var writer = new MostSignificantBitWriter(storage);
        writer.Write(accuracy, FieldBits);
        H263ExtendedMotionCodes.Write(ref writer, new(first, 0), default);
        for (var term = 0; term < FieldBits + FieldBits + FieldBits; term++)
        {
            H263ExtendedMotionCodes.Write(ref writer, default, default);
        }

        return storage[..writer.Complete()].ToArray();
    }

    /// <summary>Writes a warp with a color fill whose marker bits are zero.</summary>
    /// <returns>The bytes.</returns>
    private static byte[] ColorWithoutMarkers()
    {
        Span<byte> storage = stackalloc byte[BufferBytes];
        var writer = new MostSignificantBitWriter(storage);
        writer.Write(0b11, FieldBits);
        for (var term = 0; term < FieldBits + FieldBits; term++)
        {
            H263ExtendedMotionCodes.Write(ref writer, default, default);
        }

        writer.Write(ColorFillCode, FieldBits);
        writer.Write(Luma, SampleBits);
        writer.Write(0, 1);
        writer.Write(Blue, SampleBits);
        writer.Write(0, 1);
        writer.Write(Red, SampleBits);
        return storage[..writer.Complete()].ToArray();
    }

    /// <summary>Makes a warp with one field outside its range.</summary>
    /// <param name="field">The number of the field: the precision, the fill, then the horizontal and vertical terms of each displacement.</param>
    /// <returns>The warp.</returns>
    private static H263ReferenceWarp Damaged(int field)
    {
        var ok = new H263ReferenceWarp(default, default, default, default, H263WarpPrecision.HalfPixel, H263WarpFill.Gray, default);
        return field switch
        {
            0 => ok with { Precision = (H263WarpPrecision)UnknownValue },
            1 => ok with { Fill = (H263WarpFill)UnknownValue },
            FieldBits => ok with { Translation = new(TooLarge, 0) },
            FieldBits + 1 => ok with { Translation = new(0, -TooLarge) },
            FieldBits + FieldBits => ok with { Across = new(-TooLarge, 0) },
            FieldBits + FieldBits + 1 => ok with { Across = new(0, TooLarge) },
            FieldBits + FieldBits + FieldBits => ok with { Down = new(TooLarge, 0) },
            FieldBits + FieldBits + FieldBits + 1 => ok with { Down = new(0, TooLarge) },
            _ => ok with { CrossTerm = new(TooLarge, TooLarge) },
        };
    }
}
