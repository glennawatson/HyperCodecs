// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;
using HyperCodecs.Video.H263;

namespace HyperCodecs.Tests;

/// <summary>Tests how the custom picture format and aspect ratio of an H.263 picture are chosen, written and read.</summary>
public sealed class H263CustomFormatTests
{
    /// <summary>The bytes of the buffer that a field is written to.</summary>
    private const int BufferBytes = 16;

    /// <summary>The bits of the aspect ratio code.</summary>
    private const int CodeBits = 4;

    /// <summary>The bits of a dimension.</summary>
    private const int DimensionBits = 9;

    /// <summary>The bits of an explicit aspect ratio term.</summary>
    private const int TermBits = 8;

    /// <summary>The aspect ratio code that says an explicit ratio follows.</summary>
    private const uint ExplicitCode = 15;

    /// <summary>The first aspect ratio code that no ratio has.</summary>
    private const uint ReservedCode = 7;

    /// <summary>A width of the custom picture, in units of four, less one.</summary>
    private const uint WidthUnits = 15;

    /// <summary>A height of the custom picture, in units of four.</summary>
    private const uint HeightUnits = 12;

    /// <summary>A visible width that is not a multiple of four.</summary>
    private const int BadWidth = 66;

    /// <summary>A visible width that is a multiple of four.</summary>
    private const int GoodWidth = 64;

    /// <summary>A visible height that is a multiple of four.</summary>
    private const int GoodHeight = 48;

    /// <summary>A ratio term that cannot be written in a byte once the ratio is reduced.</summary>
    private const int LargeTerm = 1_000;

    /// <summary>A ratio term that shares a factor with the other.</summary>
    private const int EvenTerm = 4;

    /// <summary>Checks that a size that is not valid is refused when choosing the format.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ForEncoding_SizeNotAMultipleOfFour_ThrowsArgumentOutOfRange() =>
        await Assert.That(static () => H263CustomFormat.ForEncoding(BadWidth, GoodHeight, default, H263MotionMode.ExtendedBounded)).Throws<ArgumentOutOfRangeException>();

    /// <summary>Checks that a ratio that cannot be written in two bytes is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ForEncoding_RatioTooLarge_ThrowsArgumentOutOfRange() =>
        await Assert.That(static () => H263CustomFormat.ForEncoding(GoodWidth, GoodHeight, new(LargeTerm, 1), H263MotionMode.ExtendedBounded)).Throws<ArgumentOutOfRangeException>();

    /// <summary>Checks that a custom size with the fixed header is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ForEncoding_CustomSizeWithTheFixedHeader_ThrowsArgumentOutOfRange() =>
        await Assert.That(static () => H263CustomFormat.ForEncoding(GoodWidth, GoodHeight, default, H263MotionMode.Bounded)).Throws<ArgumentOutOfRangeException>();

    /// <summary>Checks that a ratio with a common factor is reduced before it is written.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ForEncoding_RatioWithACommonFactor_IsReduced()
    {
        var format = H263CustomFormat.ForEncoding(GoodWidth, GoodHeight, new(EvenTerm, EvenTerm + EvenTerm), H263MotionMode.ExtendedBounded);
        await Assert.That(format.SampleAspectRatio).IsEqualTo(new(1, 1 + 1));
    }

    /// <summary>Checks that a size is read with its explicit ratio.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_ExplicitRatio_GivesTheSizeAndTheRatio()
    {
        var format = Read(Field(ExplicitCode, WidthUnits, marker: true, HeightUnits, 1, EvenTerm + 1));
        await Assert.That(format.Geometry.Width).IsEqualTo((int)(WidthUnits + 1) * H263Format.CustomUnit);
        await Assert.That(format.SampleAspectRatio).IsEqualTo(new(1, EvenTerm + 1));
    }

    /// <summary>Checks that a missing marker bit or a size that is not valid is refused.</summary>
    /// <param name="marker">The marker bit.</param>
    /// <param name="height">The height in units of four.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false, HeightUnits)]
    [Arguments(true, 0U)]
    public async Task Read_MissingMarkerOrEmptyHeight_ThrowsInvalidData(bool marker, uint height) =>
        await Assert.That(() => Read(Field(1, WidthUnits, marker, height))).Throws<InvalidDataException>();

    /// <summary>Checks that explicit ratio terms that are zero, or share a factor, are refused.</summary>
    /// <param name="width">The width term.</param>
    /// <param name="height">The height term.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0U, 1U)]
    [Arguments(1U, 0U)]
    [Arguments(4U, 6U)]
    public async Task Read_BadExplicitRatio_ThrowsInvalidData(uint width, uint height) =>
        await Assert.That(() => Read(Field(ExplicitCode, WidthUnits, marker: true, HeightUnits, width, height))).Throws<InvalidDataException>();

    /// <summary>Checks that a reserved ratio code is refused.</summary>
    /// <param name="code">The code.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0U)]
    [Arguments(ReservedCode)]
    public async Task Read_ReservedRatioCode_ThrowsInvalidData(uint code) =>
        await Assert.That(() => Read(Field(code, WidthUnits, marker: true, HeightUnits))).Throws<InvalidDataException>();

    /// <summary>Reads the custom format from bytes.</summary>
    /// <param name="data">The bytes.</param>
    /// <returns>The format.</returns>
    private static H263SourceFormat Read(byte[] data)
    {
        var reader = new MostSignificantBitReader(data);
        return H263CustomFormat.Read(ref reader);
    }

    /// <summary>Writes the fields of a custom format.</summary>
    /// <param name="code">The aspect ratio code.</param>
    /// <param name="width">The width in units of four, less one.</param>
    /// <param name="marker">The marker bit.</param>
    /// <param name="height">The height in units of four.</param>
    /// <param name="terms">The terms of an explicit ratio, if any.</param>
    /// <returns>The bytes.</returns>
    private static byte[] Field(uint code, uint width, bool marker, uint height, params uint[] terms)
    {
        Span<byte> storage = stackalloc byte[BufferBytes];
        var writer = new MostSignificantBitWriter(storage);
        writer.Write(code, CodeBits);
        writer.Write(width, DimensionBits);
        writer.Write(marker ? 1U : 0U, 1);
        writer.Write(height, DimensionBits);
        foreach (var term in terms)
        {
            writer.Write(term, TermBits);
        }

        return storage[..writer.Complete()].ToArray();
    }
}
