// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Gif;

namespace HyperCodecs.Tests;

/// <summary>Checks GIF89a table-based image composition on a hand-authored logical screen.</summary>
public sealed class GifAnimationTests
{
    /// <summary>The width and height of the test canvas.</summary>
    private const int Side = 3;

    /// <summary>The number of images in the animation.</summary>
    private const int FrameCount = 5;

    /// <summary>The index of the image restored to previous.</summary>
    private const int RestorePreviousFrame = 1;

    /// <summary>The index of the image restored to background.</summary>
    private const int RestoreBackgroundFrame = 2;

    /// <summary>The index of the image kept after display.</summary>
    private const int KeepFrame = 3;

    /// <summary>The index of the interlaced image.</summary>
    private const int InterlacedFrame = 4;

    /// <summary>The number of bytes in the unchanged logical screen header.</summary>
    private const int HeaderBytes = 13;

    /// <summary>The number of generated cases per fuzz property.</summary>
    private const int Samples = 96;

    /// <summary>The repeatable CsCheck seed.</summary>
    private const string Seed = "0N0XIzNsQ0O2";

    /// <summary>The marker outside the writable output buffer.</summary>
    private const byte Guard = 0xBD;

    /// <summary>Gets the original in-memory animation with a nonblack screen background.</summary>
    private static ReadOnlySpan<byte> Animation =>
    [

        // Logical screen and its four-colour palette: background, red, green, blue.
        0x47, 0x49, 0x46, 0x38, 0x39, 0x61, 0x03, 0, 0x03, 0, 0x81, 0, 0,
        0x10, 0x18, 0x20, 0xFF, 0, 0, 0, 0xFF, 0, 0, 0, 0xFF,

        // Image 0 fills the screen with red. The repeated clear codes keep the LZW width at three.
        0x2C, 0, 0, 0, 0, 0x03, 0, 0x03, 0, 0,
        0x02, 0x08, 0x0C, 0xC3, 0x30, 0x0C, 0xC3, 0x30, 0x4C, 1, 0,

        // Image 1 sets the centre pixel green using its local table and then restores it.
        0x21, 0xF9, 0x04, 0x0C, 0x34, 0x12, 0, 0,
        0x2C, 1, 0, 1, 0, 1, 0, 1, 0, 0x80,
        0, 0, 0, 0, 0xFF, 0, 0x02, 0x02, 0x4C, 1, 0,

        // Image 2 draws green and a transparent index; disposal clears both pixels to background.
        0x21, 0xF9, 0x04, 0x09, 0x07, 0, 0, 0,
        0x2C, 0, 0, 1, 0, 0x02, 0, 1, 0, 0,
        0x02, 0x02, 0x14, 0x51, 0,

        // Image 3 adds blue at the right of the middle row and keeps it after display.
        0x21, 0xF9, 0x04, 0x04, 0, 0, 0, 0,
        0x21, 0xFE, 1, 0x5A, 0,
        0x2C, 0x02, 0, 1, 0, 1, 0, 1, 0, 0,
        0x02, 0x02, 0x5C, 1, 0,

        // Image 4 is one interlaced column. Its storage rows are 0, 2 and 1.
        0x21, 0xF9, 0x04, 1, 0x20, 0, 0, 0,
        0x2C, 1, 0, 0, 0, 1, 0, 0x03, 0, 0x40,
        0x02, 0x03, 0x04, 0xC5, 0x15, 0, 0x3B,
    ];

    /// <summary>Compares every composited logical screen pixel, including the smaller image rectangles.</summary>
    /// <param name="frameIndex">The image to compose.</param>
    /// <param name="pixels">The expected row-major pixel names.</param>
    /// <param name="cancellationToken">Cancels GIF parsing and composition.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0, "RRRRRRRRR")]
    [Arguments(RestorePreviousFrame, "RRRRGRRRR")]
    [Arguments(RestoreBackgroundFrame, "RRRGRRRRR")]
    [Arguments(KeepFrame, "RRRKKBRRR")]
    [Arguments(InterlacedFrame, "RRRKBBRGR")]
    public async Task DecodeFrame_DisposalAndTransparency_CompositesLogicalScreen(int frameIndex, string pixels, CancellationToken cancellationToken)
    {
        var size = new ImageSize(Side, Side);
        var output = new byte[size.RedGreenBlueAlphaByteCount + 1];
        output.AsSpan().Fill(Guard);
        var decoded = ImageFrames.Decode(Animation.ToArray(), frameIndex, output, cancellationToken);

        await Assert.That(decoded).IsEqualTo(size);
        await Assert.That(MatchesPixels(output.AsSpan(0, size.RedGreenBlueAlphaByteCount), pixels)).IsTrue();
        await Assert.That(output[^1]).IsEqualTo(Guard);
    }

    /// <summary>Checks delay parsing, control reset and frame index bounds.</summary>
    /// <param name="cancellationToken">Cancels metadata scanning.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetFrameDelayCentiseconds_ControlScope_IsPerImage(CancellationToken cancellationToken)
    {
        ushort[] expected = [0, 0x1234, 0x07, 0, 0x20];
        const int MillisecondsPerCentisecond = 10;
        var count = ImageFrames.GetCount(Animation, cancellationToken);
        await Assert.That(count).IsEqualTo(FrameCount);
        for (var index = 0; index < expected.Length; index++)
        {
            var delay = TimeSpan.FromMilliseconds(expected[index] * MillisecondsPerCentisecond);
            await Assert.That(ImageFrames.GetDelay(Animation, index, cancellationToken)).IsEqualTo(delay);
        }

        var output = new byte[new ImageSize(Side, Side).RedGreenBlueAlphaByteCount];
        await Assert.That(() => GifAnimation.DecodeFrame(Animation, count, output, cancellationToken)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Checks bounded body mutations without allocating from untrusted metadata.</summary>
    /// <param name="cancellationToken">Cancels generated cases.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task MutatedAnimation_RespectsCanvasAndFrameBounds(CancellationToken cancellationToken)
    {
        var maximum = Animation.Length - 1;
        var cases = Gen.Select(
            Gen.Int[HeaderBytes, maximum],
            Gen.Byte[1, byte.MaxValue],
            Gen.Int[HeaderBytes, maximum],
            Gen.Bool,
            (offset, mask, length, truncate) => new Mutation(offset, mask, truncate ? length : maximum + 1));
        cases.Sample(mutation => CheckMutation(mutation, cancellationToken), seed: Seed, iter: Samples, threads: 1);
        await Assert.That(GifAnimation.GetFrameCount(Animation, cancellationToken)).IsEqualTo(FrameCount);
    }

    /// <summary>Applies one bounded mutation and probes the final image if framing still succeeds.</summary>
    /// <param name="mutation">The byte and length to modify.</param>
    /// <param name="cancellationToken">Cancels scanning and decoding.</param>
    /// <returns>Whether successful reads agree with the screen and leave its guard intact.</returns>
    private static bool CheckMutation(Mutation mutation, CancellationToken cancellationToken)
    {
        var size = new ImageSize(Side, Side);
        Span<byte> source = Animation.ToArray();
        source[mutation.Offset] ^= mutation.Mask;
        source = source[..mutation.Length];
        var output = new byte[size.RedGreenBlueAlphaByteCount + 1];
        output[^1] = Guard;
        try
        {
            var count = GifAnimation.GetFrameCount(source, cancellationToken);
            if (count > 0)
            {
                _ = GifAnimation.GetFrameDelayCentiseconds(source, count - 1, cancellationToken);
                if (GifAnimation.DecodeFrame(source, count - 1, output, cancellationToken) != size)
                {
                    return false;
                }
            }
        }
        catch (InvalidDataException)
        {
            // Malformed image data may survive the frame count scan but must not escape the canvas.
        }

        return output[^1] == Guard;
    }

    /// <summary>Compares packed RGBA pixels with a row-major sequence of names from the test palette.</summary>
    /// <param name="output">The decoded logical screen.</param>
    /// <param name="names">The expected colour name for each pixel.</param>
    /// <returns>Whether each pixel matches exactly.</returns>
    private static bool MatchesPixels(ReadOnlySpan<byte> output, string names)
    {
        for (var index = 0; index < names.Length; index++)
        {
            ReadOnlySpan<byte> pixel = names[index] switch
            {
                'R' => [0xFF, 0, 0, 0xFF],
                'G' => [0, 0xFF, 0, 0xFF],
                'B' => [0, 0, 0xFF, 0xFF],
                _ => [0x10, 0x18, 0x20, 0xFF],
            };
            if (!output.Slice(index * ImageSize.PixelBytes, ImageSize.PixelBytes).SequenceEqual(pixel))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>A single-byte mutation with optional truncation.</summary>
    /// <param name="Offset">The byte to mutate.</param>
    /// <param name="Mask">The bits to flip.</param>
    /// <param name="Length">The number of bytes to retain.</param>
    private readonly record struct Mutation(int Offset, byte Mask, int Length);
}
