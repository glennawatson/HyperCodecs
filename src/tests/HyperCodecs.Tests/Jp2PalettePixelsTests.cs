// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks palette tile packing with components that no channel uses and with signed indices.</summary>
public sealed class Jp2PalettePixelsTests
{
    /// <summary>The number of entries in the test palette.</summary>
    private const int Entries = 1 << Jpeg2000SamplePrecision.ByteBits;

    /// <summary>The pixels in the test tile.</summary>
    private const int Pixels = 2;

    /// <summary>Leaves the unmapped second component out of the packed colour.</summary>
    /// <param name="token">Cancels packing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Pack_UnmappedComponent_IsIgnored(CancellationToken token)
    {
        var precisions = new Jpeg2000SamplePrecision[] { new(Jpeg2000SamplePrecision.ByteBits, false), new(Jpeg2000SamplePrecision.ByteBits, false) };

        await Assert.That(PackAlpha([-0x80, -0x7F, 0, 0], precisions, token)).IsEqualTo(byte.MaxValue);
    }

    /// <summary>Maps a signed index component through the palette when a second component follows.</summary>
    /// <param name="token">Cancels packing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Pack_SignedIndexWithUnmappedComponent_UsesTheNonNegativeIndices(CancellationToken token)
    {
        var precisions = new Jpeg2000SamplePrecision[] { new(Jpeg2000SamplePrecision.ByteBits, true), new(Jpeg2000SamplePrecision.ByteBits, false) };

        await Assert.That(PackAlpha([-1, 1, 0, 0], precisions, token)).IsEqualTo(byte.MaxValue);
    }

    /// <summary>Maps a signed index component through the palette.</summary>
    /// <param name="token">Cancels packing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Pack_SignedIndexComponent_UsesTheNonNegativeIndices(CancellationToken token)
    {
        var precisions = new Jpeg2000SamplePrecision[] { new(Jpeg2000SamplePrecision.ByteBits, true) };

        await Assert.That(PackAlpha([-1, 1], precisions, token)).IsEqualTo(byte.MaxValue);
    }

    /// <summary>Packs a two-pixel tile through a compiled palette and returns the alpha of the first pixel.</summary>
    /// <param name="planes">The reconstructed component planes.</param>
    /// <param name="precisions">The component precisions.</param>
    /// <param name="token">Cancels packing.</param>
    /// <returns>The first pixel's opacity.</returns>
    private static byte PackAlpha(int[] planes, Jpeg2000SamplePrecision[] precisions, CancellationToken token)
    {
        var boxes = Jp2PaletteBoxes.Create(Jp2PaletteInput.BuildBytePalette(Entries), Jp2PaletteInput.IndexedRedGreenBlue);
        var channels = Jp2Channels.Opaque(Jpeg2000Header.ColorComponents) with { Components = 1 };
        var routes = new Jp2PaletteRoute[precisions.Length];
        var entries = new uint[precisions.Length * Entries];
        var palette = Jp2Palette.Compile(boxes, channels, precisions, routes, entries, token);
        var destination = new byte[Pixels * ImageSize.PixelBytes];

        Jp2PalettePixels.Pack(planes, new(Pixels, 1), false, palette, destination, Pixels, token);

        return destination[ImageSize.PixelBytes - 1];
    }
}
