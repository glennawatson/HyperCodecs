// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;
using HyperCodecs.Video.H263;

namespace HyperCodecs.Tests;

/// <summary>Tests how the end of an H.263 picture is checked.</summary>
public sealed class H263PictureHeaderTests
{
    /// <summary>The bits of an end of sequence code.</summary>
    private const int EndCodeBits = 22;

    /// <summary>The end of sequence code.</summary>
    private const uint EndCode = 0x3F;

    /// <summary>The bits of a stuffing code in a picture that has only independent macroblocks.</summary>
    private const int IndependentStuffingBits = 9;

    /// <summary>The bits that a reader takes to overrun a one byte buffer.</summary>
    private const int OverrunBits = 24;

    /// <summary>The bits that a reader has read when the ending starts in the middle of a byte.</summary>
    private const int ConsumedBits = 3;

    /// <summary>A byte whose first three bits are read and whose fill has a one in it.</summary>
    private const uint FillWithOneByte = 0b0001_0000;

    /// <summary>A code that is not the end of sequence code.</summary>
    private const uint NotAnEndCode = 0x155;

    /// <summary>The bits of a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The bytes of a buffer that a test writes to.</summary>
    private const int BufferBytes = 16;

    /// <summary>Checks that the endings that a picture may have are accepted.</summary>
    /// <param name="shape">The shape of the ending.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(Ending.Nothing)]
    [Arguments(Ending.ZeroFill)]
    [Arguments(Ending.Stuffing)]
    [Arguments(Ending.EndCode)]
    [Arguments(Ending.FillThenEndCode)]
    public async Task VerifyEnd_ValidEnding_IsAccepted(Ending shape)
    {
        var data = Write(shape);
        var reader = new MostSignificantBitReader(data);
        _ = reader.Read(Consumed(shape));
        H263PictureHeader.VerifyEnd(ref reader, predictive: shape == Ending.Stuffing, CancellationToken.None);
        await Assert.That(reader.IsOverrun).IsFalse();
    }

    /// <summary>Checks that endings that are not valid are refused.</summary>
    /// <param name="shape">The shape of the ending.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(Ending.FillWithOne)]
    [Arguments(Ending.CodeAfterPicture)]
    [Arguments(Ending.Overrun)]
    public async Task VerifyEnd_InvalidEnding_ThrowsInvalidData(Ending shape) =>
        await Assert.That(() => VerifyInvalid(shape)).Throws<InvalidDataException>();

    /// <summary>Checks the end of a picture that has the ending of a shape.</summary>
    /// <param name="shape">The shape of the ending.</param>
    private static void VerifyInvalid(Ending shape)
    {
        var data = Write(shape);
        var reader = new MostSignificantBitReader(data);
        _ = reader.Read(shape == Ending.Overrun ? OverrunBits : Consumed(shape));

        H263PictureHeader.VerifyEnd(ref reader, predictive: false, CancellationToken.None);
    }

    /// <summary>Gets the bits that a reader has read before the ending.</summary>
    /// <param name="shape">The shape of the ending.</param>
    /// <returns>The bits.</returns>
    private static int Consumed(Ending shape) => shape is Ending.ZeroFill or Ending.FillThenEndCode or Ending.FillWithOne ? ConsumedBits : 0;

    /// <summary>Writes the bits that follow the last macroblock of a picture.</summary>
    /// <param name="shape">The shape of the ending.</param>
    /// <returns>The bytes.</returns>
    private static byte[] Write(Ending shape)
    {
        Span<byte> storage = stackalloc byte[BufferBytes];
        var writer = new MostSignificantBitWriter(storage);
        if (shape == Ending.Stuffing)
        {
            writer.Write(1, IndependentStuffingBits + 1);
        }

        if (shape is Ending.EndCode or Ending.FillThenEndCode)
        {
            writer.Write(0, shape == Ending.EndCode ? 0 : ByteBits);
            writer.Write(EndCode, EndCodeBits);
        }

        if (shape == Ending.FillWithOne)
        {
            writer.Write(FillWithOneByte, ByteBits);
        }

        if (shape == Ending.CodeAfterPicture)
        {
            writer.Write(NotAnEndCode, EndCodeBits);
        }

        if (shape == Ending.ZeroFill)
        {
            writer.Write(0, ByteBits);
        }

        return storage[..writer.Complete()].ToArray();
    }
}
