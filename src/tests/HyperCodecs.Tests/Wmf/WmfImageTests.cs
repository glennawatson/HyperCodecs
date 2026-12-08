// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.Images.Wmf;

namespace HyperCodecs.Tests.Wmf;

/// <summary>Checks the WMF headers, raster operations and bounded malformed input paths.</summary>
public sealed class WmfImageTests
{
    /// <summary>The width of the logical sample.</summary>
    private const int Width = 8;

    /// <summary>The height of the logical sample.</summary>
    private const int Height = 6;

    /// <summary>The byte offset of the final record's function word.</summary>
    private const int LastFunctionOffset = 102;

    /// <summary>The unsupported TextOut function low byte.</summary>
    private const byte TextOut = 0x21;

    /// <summary>The limit on the number of mutation cases.</summary>
    private const int MutationCount = 256;

    /// <summary>The seed used for reproducible mutation cases.</summary>
    private const int MutationSeed = 1729;

    /// <summary>The number of candidate bits in a byte mutation.</summary>
    private const int MutatedByteBits = 8;

    /// <summary>The first clipped row in the saved-context fixture.</summary>
    private const int ClipStart = 2;

    /// <summary>The row of the line in the clipped-line fixture.</summary>
    private const int LineRow = 3;

    /// <summary>The excluded endpoint of the line in the clipped-line fixture.</summary>
    private const int LineEnd = 5;

    /// <summary>A canary value used for bytes adjacent to the output region.</summary>
    private const byte Canary = 0xEB;

    /// <summary>An MS-WMF standard file with a solid brush, null pen and inset rectangle.</summary>
    private static readonly byte[] Standard = Convert.FromHexString(
        "010009000003340000000200080000000000"
        + "050000000B0200000000"
        + "050000000C0206000800"
        + "07000000FC0200002060A0000000"
        + "040000002D010000"
        + "08000000FA0205000000000000000000"
        + "040000002D010100"
        + "070000001B040500070001000100"
        + "030000000000");

    /// <summary>A physical 8 × 6 frame at 96 units per inch.</summary>
    private static readonly byte[] PlaceableFrame = Convert.FromHexString("D7CDC69A000000000000080006006000000000007F57");

    /// <summary>The same artwork prefixed by a physical frame.</summary>
    private static readonly byte[] Placeable = [.. PlaceableFrame, .. Standard];

    /// <summary>One color pixel at logical point (-4, 3), without a declared viewport.</summary>
    private static readonly byte[] PixelOnly = Convert.FromHexString(
        "010009000003130000000000070000000000"
        + "070000001F042060A0000300FCFF"
        + "030000000000");

    /// <summary>A clipped rectangle followed by a pixel drawn after restoring the unclipped context.</summary>
    private static readonly byte[] Clipped = Convert.FromHexString(
        "010009000003310000000000070000000000"
        + "050000000C0206000800"
        + "040000002D010880"
        + "030000001E00"
        + "0700000016040400060002000200"
        + "070000001B040600080000000000"
        + "040000002701FFFF"
        + "070000001F042060A00000000000"
        + "030000000000");

    /// <summary>A right triangle with an unpainted stroke.</summary>
    private static readonly byte[] Triangle = Convert.FromHexString(
        "0100090000031F00000000000A0000000000"
        + "050000000C0206000800"
        + "040000002D010880"
        + "0A00000024030300010001000600010001000500"
        + "030000000000");

    /// <summary>A line from (-8, 3) to (5, 3) in an 8 × 6 viewport.</summary>
    private static readonly byte[] ClippedLine = Convert.FromHexString(
        "0100090000031B0000000000050000000000"
        + "050000000C0206000800"
        + "0500000014020300F8FF"
        + "05000000130203000500"
        + "030000000000");

    /// <summary>The brush color in straight RGBA channel order.</summary>
    private static readonly byte[] BrushColor = [0x20, 0x60, 0xA0, 0xFF];

    /// <summary>Verifies identical raster placement for the standard and physical headers.</summary>
    /// <param name="placeable">Whether to add the physical header.</param>
    /// <param name="cancellationToken">Cancels image playback and assertions.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task RenderRedGreenBlueAlpha32_InsetRectangle_MatchesExpectedPixels(bool placeable, CancellationToken cancellationToken)
    {
        var file = placeable ? Placeable : Standard;
        var size = new ImageSize(Width, Height);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        WmfImage.RenderRedGreenBlueAlpha32(file, Width, Height, pixels, cancellationToken);

        var expected = new byte[pixels.Length];
        for (var y = 1; y < Height - 1; y++)
        {
            for (var x = 1; x < Width - 1; x++)
            {
                BrushColor.CopyTo(expected.AsSpan(((y * Width) + x) * ImageSize.PixelBytes));
            }
        }

        await Assert.That(WmfImage.IsMatch(file)).IsTrue();
        await Assert.That(WmfImage.ReadSize(file, cancellationToken)).IsEqualTo(size);
        await Assert.That(pixels.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Verifies that inferred geometry retains pixels at negative logical coordinates.</summary>
    /// <param name="cancellationToken">Cancels image playback and assertions.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadSize_NoWindow_UsesDrawingBounds(CancellationToken cancellationToken)
    {
        var size = WmfImage.ReadSize(PixelOnly, cancellationToken);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        WmfImage.RenderRedGreenBlueAlpha32(PixelOnly, size.Width, size.Height, pixels, cancellationToken);

        await Assert.That(size).IsEqualTo(new(1, 1));
        await Assert.That(pixels.AsSpan().SequenceEqual(BrushColor)).IsTrue();
    }

    /// <summary>Verifies that restoring a saved context also restores its clipping rectangle.</summary>
    /// <param name="cancellationToken">Cancels image playback and assertions.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task RenderRedGreenBlueAlpha32_RestoreContext_RemovesNestedClip(CancellationToken cancellationToken)
    {
        var pixels = new byte[new ImageSize(Width, Height).RedGreenBlueAlphaByteCount];
        WmfImage.RenderRedGreenBlueAlpha32(Clipped, Width, Height, pixels, cancellationToken);

        await Assert.That(pixels.AsSpan(0, ImageSize.PixelBytes).SequenceEqual(BrushColor)).IsTrue();
        await Assert.That(pixels[ImageSize.PixelBytes]).IsEqualTo((byte)0);
        await Assert.That(pixels[((ClipStart * Width) + ClipStart) * ImageSize.PixelBytes]).IsEqualTo(byte.MaxValue);
    }

    /// <summary>Verifies that polygon fill paints the interior but not the enclosing rectangle.</summary>
    /// <param name="cancellationToken">Cancels image playback and assertions.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task RenderRedGreenBlueAlpha32_Triangle_FillsOnlyInterior(CancellationToken cancellationToken)
    {
        var pixels = new byte[new ImageSize(Width, Height).RedGreenBlueAlphaByteCount];
        WmfImage.RenderRedGreenBlueAlpha32(Triangle, Width, Height, pixels, cancellationToken);

        await Assert.That(pixels[(Width + 1) * ImageSize.PixelBytes]).IsEqualTo(byte.MaxValue);
        await Assert.That(pixels[(Width * ImageSize.PixelBytes) - 1]).IsEqualTo((byte)0);
    }

    /// <summary>Verifies that clipping a stroke preserves its visible start and excluded endpoint.</summary>
    /// <param name="cancellationToken">Cancels image playback and assertions.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task RenderRedGreenBlueAlpha32_ClippedLine_ExcludesOriginalEnd(CancellationToken cancellationToken)
    {
        var pixels = new byte[new ImageSize(Width, Height).RedGreenBlueAlphaByteCount];
        WmfImage.RenderRedGreenBlueAlpha32(ClippedLine, Width, Height, pixels, cancellationToken);

        const int Row = LineRow * Width * ImageSize.PixelBytes;
        await Assert.That(pixels[Row + ImageSize.PixelBytes - 1]).IsEqualTo(byte.MaxValue);
        await Assert.That(pixels[Row + (LineEnd * ImageSize.PixelBytes) - 1]).IsEqualTo(byte.MaxValue);
        await Assert.That(pixels[Row + ((LineEnd + 1) * ImageSize.PixelBytes) - 1]).IsEqualTo((byte)0);
    }

    /// <summary>Verifies that unsupported drawing commands do not silently render as an empty preview.</summary>
    /// <param name="cancellationToken">Cancels image playback and assertions.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task RenderRedGreenBlueAlpha32_UnsupportedRecord_ReportsFailure(CancellationToken cancellationToken)
    {
        byte[] file = [.. Standard];
        file[LastFunctionOffset] = TextOut;
        var pixels = new byte[new ImageSize(Width, Height).RedGreenBlueAlphaByteCount];

        await Assert.That(() => WmfImage.RenderRedGreenBlueAlpha32(file, Width, Height, pixels, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Verifies that a header with a bad placeable checksum is not accepted.</summary>
    /// <param name="cancellationToken">Cancels image parsing and assertions.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadSize_InvalidPlaceableChecksum_RejectsHeader(CancellationToken cancellationToken)
    {
        byte[] file = [.. Placeable];
        file[PlaceableFrame.Length - 1] ^= 1;

        await Assert.That(() => WmfImage.ReadSize(file, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Checks every truncated prefix and a bounded set of seeded byte mutations.</summary>
    /// <param name="cancellationToken">Cancels the mutation loop and image playback.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task RenderRedGreenBlueAlpha32_MutatedStream_RejectsOrStaysWithinViewport(CancellationToken cancellationToken)
    {
        var size = new ImageSize(Width, Height);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount + sizeof(ushort)];
        var random = new SeededRandom(MutationSeed);
        for (var length = 0; length < Standard.Length; length++)
        {
            var prefixLength = length;
            await Assert.That(() => WmfImage.RenderRedGreenBlueAlpha32(Standard.AsSpan(0, prefixLength), Width, Height, pixels.AsSpan(1, size.RedGreenBlueAlphaByteCount), cancellationToken))
                .Throws<InvalidDataException>();
        }

        var sample = new byte[Standard.Length];
        for (var mutation = 0; mutation < MutationCount; mutation++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Standard.CopyTo(sample, 0);
            sample[random.Next(sample.Length)] ^= (byte)(1 << random.Next(MutatedByteBits));
            pixels[0] = Canary;
            pixels[^1] = Canary;
            TryRenderMutation(sample, pixels, cancellationToken);

            await Assert.That(pixels[0]).IsEqualTo(Canary);
            await Assert.That(pixels[^1]).IsEqualTo(Canary);
        }
    }

    /// <summary>Accepts only the documented input failure types during mutations.</summary>
    /// <param name="sample">The mutated file.</param>
    /// <param name="pixels">The output with a guard at either end.</param>
    /// <param name="cancellationToken">Cancels image playback.</param>
    private static void TryRenderMutation(ReadOnlySpan<byte> sample, Span<byte> pixels, CancellationToken cancellationToken)
    {
        try
        {
            WmfImage.RenderRedGreenBlueAlpha32(sample, Width, Height, pixels[1..^1], cancellationToken);
        }
        catch (Exception exception) when (exception is InvalidDataException or NotSupportedException)
        {
            // Either failure is a valid result for a changed record, provided it never escapes the viewport.
        }
    }
}
