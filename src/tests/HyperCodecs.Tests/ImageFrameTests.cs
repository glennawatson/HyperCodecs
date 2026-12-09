// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.Intrinsics;
using HyperCodecs.Images;
using HyperCodecs.Imaging;

namespace HyperCodecs.Tests;

/// <summary>Checks the premultiplied frame and its conversions to and from straight alpha.</summary>
public sealed class ImageFrameTests
{
    /// <summary>The values a channel can hold.</summary>
    private const int ChannelValues = 256;

    /// <summary>The largest channel value.</summary>
    private const int ChannelMax = byte.MaxValue;

    /// <summary>The bytes in a pixel.</summary>
    private const int PixelBytes = 4;

    /// <summary>The index of the alpha byte.</summary>
    private const int AlphaIndex = 3;

    /// <summary>The side of a small test image.</summary>
    private const int SmallSide = 2;

    /// <summary>A width whose rows end in pixels the vector loop leaves to the scalar tail.</summary>
    private const int TailWidth = 7;

    /// <summary>Half of 255 rounded down. A product of two channels is never exactly halfway, so adding it before dividing rounds to nearest.</summary>
    private const int HalfChannelMax = ChannelMax / 2;

    /// <summary>Checks every colour and alpha pair premultiplies to the product rounded to nearest.</summary>
    /// <param name="cancellationToken">Cancels the conversion.</param>
    /// <returns>A task that completes when every pixel is verified.</returns>
    [Test]
    public async Task FromStraight_EveryColourAndAlpha_RoundsTheProductToNearest(CancellationToken cancellationToken)
    {
        using var frame = ImageFrame.FromStraight(EveryPair(), new(ChannelValues, ChannelValues), cancellationToken);
        await Assert.That(FirstPremultiplyMismatch(frame.Pixels)).IsEqualTo(-1);
    }

    /// <summary>Checks every colour and alpha pair unpremultiplies to the rounded quotient, stopping at 255.</summary>
    /// <param name="cancellationToken">Cancels the conversion.</param>
    /// <returns>A task that completes when every pixel is verified.</returns>
    [Test]
    public async Task CopyStraightTo_EveryColourAndAlpha_RoundsTheQuotientToNearest(CancellationToken cancellationToken)
    {
        var pairs = EveryPair();
        using var frame = ImageFrame.Create(new(ChannelValues, ChannelValues));
        pairs.CopyTo(frame.Pixels);
        var straight = new byte[pairs.Length];
        frame.CopyStraightTo(straight, cancellationToken);
        await Assert.That(FirstUnpremultiplyMismatch(pairs, straight)).IsEqualTo(-1);
    }

    /// <summary>Checks the 256-bit, 128-bit and scalar paths give the exact rounded results for every colour and alpha pair.</summary>
    /// <param name="wide">Whether 256-bit vectors are allowed.</param>
    /// <param name="narrow">Whether 128-bit vectors are allowed.</param>
    /// <returns>A task that completes when every pixel is verified.</returns>
    [Test]
    [Arguments(true, true)]
    [Arguments(false, true)]
    [Arguments(false, false)]
    public async Task Conversions_EachVectorWidth_GiveTheExactRoundedResults(bool wide, bool narrow)
    {
        var pairs = EveryPair();
        var premultiplied = new byte[pairs.Length];
        var straight = new byte[pairs.Length];
        PremultipliedAlpha.Premultiply(pairs, premultiplied, wide && Vector256.IsHardwareAccelerated, narrow && Vector128.IsHardwareAccelerated);
        PremultipliedAlpha.Unpremultiply(pairs, straight, wide && Vector256.IsHardwareAccelerated, narrow && Vector128.IsHardwareAccelerated);
        using (Assert.Multiple())
        {
            await Assert.That(FirstPremultiplyMismatch(premultiplied, pairs)).IsEqualTo(-1);
            await Assert.That(FirstUnpremultiplyMismatch(pairs, straight)).IsEqualTo(-1);
        }
    }

    /// <summary>Checks the scalar tail of a short row converts the same way as the vector loop.</summary>
    /// <param name="cancellationToken">Cancels the conversions.</param>
    /// <returns>A task that completes when the row is verified.</returns>
    [Test]
    public async Task FromStraight_RowShorterThanAVector_UsesTheSameRounding(CancellationToken cancellationToken)
    {
        var straight = Convert.FromHexString("FF8001808040C00133221100FFFFFFFF0A0B0C7F00000000FEFDFC02");
        using var frame = ImageFrame.FromStraight(straight, new(TailWidth, 1), cancellationToken);
        var back = new byte[straight.Length];
        frame.CopyStraightTo(back, cancellationToken);
        using (Assert.Multiple())
        {
            await Assert.That(FirstPremultiplyMismatch(frame.Pixels.ToArray(), straight)).IsEqualTo(-1);
            await Assert.That(FirstUnpremultiplyMismatch(frame.Pixels.ToArray(), back)).IsEqualTo(-1);
        }
    }

    /// <summary>Checks an opaque image survives the trip through a frame unchanged.</summary>
    /// <param name="cancellationToken">Cancels the conversions.</param>
    /// <returns>A task that completes when the image is verified.</returns>
    [Test]
    public async Task ToStraight_OpaqueImage_ComesBackUnchanged(CancellationToken cancellationToken)
    {
        var pixels = Convert.FromHexString("102030FF405060FF708090FFA0B0C0FF");
        var image = RedGreenBlueAlphaImage.CopyFrom(new(SmallSide, SmallSide), pixels, cancellationToken);
        using var frame = ImageFrame.FromStraight(image, cancellationToken);
        var back = frame.ToStraight(cancellationToken);
        await Assert.That(Convert.ToHexString(back.Pixels.Span)).IsEqualTo(Convert.ToHexString(pixels));
    }

    /// <summary>Checks a new frame starts fully clear.</summary>
    /// <returns>A task that completes when the pixels are verified.</returns>
    [Test]
    public async Task Create_AnySize_StartsClear()
    {
        using var frame = ImageFrame.Create(new(TailWidth, TailWidth));
        await Assert.That(frame.Pixels.ContainsAnyExcept((byte)0)).IsFalse();
    }

    /// <summary>Checks a disposed frame refuses access to its pixels and can be disposed again.</summary>
    /// <returns>A task that completes when the frame is verified.</returns>
    [Test]
    public async Task Dispose_Twice_LeavesThePixelsUnavailable()
    {
        var frame = ImageFrame.Create(new(1, 1));
        frame.Dispose();
        frame.Dispose();
        await Assert.That(() => frame.Pixels.Length).Throws<ObjectDisposedException>();
    }

    /// <summary>Checks the conversions refuse buffers whose length differs from the frame's.</summary>
    /// <param name="cancellationToken">Cancels the conversions.</param>
    /// <returns>A task that completes when the checks are verified.</returns>
    [Test]
    public async Task Conversions_WrongLength_Throw(CancellationToken cancellationToken)
    {
        using var frame = ImageFrame.Create(new(SmallSide, 1));
        using (Assert.Multiple())
        {
            await Assert.That(() => ImageFrame.FromStraight(new byte[PixelBytes], new(SmallSide, 1), cancellationToken)).Throws<ArgumentOutOfRangeException>();
            await Assert.That(() => frame.CopyStraightTo(new byte[PixelBytes], cancellationToken)).Throws<ArgumentOutOfRangeException>();
            await Assert.That(static () => ImageFrame.Create(new(0, 1))).Throws<ArgumentOutOfRangeException>();
            await Assert.That(static () => ImageFrame.Create(new(int.MaxValue, SmallSide))).Throws<ArgumentOutOfRangeException>();
        }
    }

    /// <summary>Checks a cancelled conversion throws before creating a frame.</summary>
    /// <returns>A task that completes when the check is verified.</returns>
    [Test]
    public async Task FromStraight_Cancelled_Throws()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        await Assert.That(() => ImageFrame.FromStraight(new byte[PixelBytes], new(1, 1), cancelled.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Builds one pixel for every colour and alpha pair, colour in all three channels.</summary>
    /// <returns>The pixels, row by alpha and column by colour.</returns>
    private static byte[] EveryPair()
    {
        var pixels = new byte[ChannelValues * ChannelValues * PixelBytes];
        for (var alpha = 0; alpha < ChannelValues; alpha++)
        {
            for (var colour = 0; colour < ChannelValues; colour++)
            {
                var offset = ((alpha * ChannelValues) + colour) * PixelBytes;
                pixels.AsSpan(offset, AlphaIndex).Fill((byte)colour);
                pixels[offset + AlphaIndex] = (byte)alpha;
            }
        }

        return pixels;
    }

    /// <summary>Finds the first byte of a premultiplied <see cref="EveryPair"/> buffer that differs from the exact rounded product.</summary>
    /// <param name="premultiplied">The premultiplied pixels.</param>
    /// <returns>The byte index, or -1 when all match.</returns>
    private static int FirstPremultiplyMismatch(ReadOnlySpan<byte> premultiplied) => FirstPremultiplyMismatch(premultiplied, EveryPair());

    /// <summary>Finds the first premultiplied byte that differs from the exact rounded product of its straight source.</summary>
    /// <param name="premultiplied">The premultiplied pixels.</param>
    /// <param name="straight">The straight pixels they came from.</param>
    /// <returns>The byte index, or -1 when all match.</returns>
    private static int FirstPremultiplyMismatch(ReadOnlySpan<byte> premultiplied, ReadOnlySpan<byte> straight)
    {
        for (var index = 0; index < straight.Length; index++)
        {
            var alpha = straight[(index & ~AlphaIndex) + AlphaIndex];
            var expected = (index & AlphaIndex) == AlphaIndex ? alpha : ((straight[index] * alpha) + HalfChannelMax) / ChannelMax;
            if (premultiplied[index] != expected)
            {
                return index;
            }
        }

        return -1;
    }

    /// <summary>Finds the first straight byte that differs from the rounded quotient of its premultiplied source.</summary>
    /// <param name="premultiplied">The premultiplied pixels.</param>
    /// <param name="straight">The straight pixels made from them.</param>
    /// <returns>The byte index, or -1 when all match.</returns>
    private static int FirstUnpremultiplyMismatch(ReadOnlySpan<byte> premultiplied, ReadOnlySpan<byte> straight)
    {
        for (var index = 0; index < premultiplied.Length; index++)
        {
            int alpha = premultiplied[(index & ~AlphaIndex) + AlphaIndex];
            if (straight[index] != ExpectedStraight(premultiplied[index], alpha, (index & AlphaIndex) == AlphaIndex))
            {
                return index;
            }
        }

        return -1;
    }

    /// <summary>Computes the straight value of one premultiplied byte.</summary>
    /// <param name="value">The premultiplied byte.</param>
    /// <param name="alpha">Its pixel's alpha.</param>
    /// <param name="isAlpha">Whether the byte is the alpha itself.</param>
    /// <returns>The straight value.</returns>
    private static int ExpectedStraight(int value, int alpha, bool isAlpha)
    {
        if (isAlpha)
        {
            return alpha;
        }

        return alpha == 0 ? 0 : Math.Min(ChannelMax, ((value * ChannelMax) + (alpha >> 1)) / alpha);
    }
}
