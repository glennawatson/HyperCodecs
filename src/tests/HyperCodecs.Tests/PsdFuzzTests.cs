// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.Images.Psd;

namespace HyperCodecs.Tests;

/// <summary>Exercises Photoshop section boundaries and compression on deterministic malformed input.</summary>
public sealed class PsdFuzzTests
{
    /// <summary>The deterministic starting point for the mutation sequence.</summary>
    private const int Seed = 1602;

    /// <summary>The number of mutations per compression mode.</summary>
    private const int Mutations = 256;

    /// <summary>The depth of the grayscale fixtures.</summary>
    private const int SampleDepth = 8;

    /// <summary>The number of compression modes under test.</summary>
    private const int CompressionCount = 4;

    /// <summary>The fixed width of the fuzz seeds.</summary>
    private const int RasterWidth = 2;

    /// <summary>The version using PSB length fields.</summary>
    private const int PsbVersion = 2;

    /// <summary>The number of mutation kinds: truncate or corrupt one byte.</summary>
    private const int MutationKinds = 2;

    /// <summary>The unfiltered grayscale scanline used as the basis for the raw and zlib seeds.</summary>
    private static readonly byte[] GrayscaleRow = [0x40, 0x55];

    /// <summary>Mutates and truncates small PSD and PSB payloads while keeping the output bound fixed.</summary>
    /// <param name="cancellationToken">Cancels the bounded mutation run.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_MutatedComposites_ReturnsPixelsOrFormatError(CancellationToken cancellationToken)
    {
        var validZip = await PsdFixtureBytes.ZipAsync(GrayscaleRow, cancellationToken);
        byte[] packBits = [0, 0, 0, 0x03, 1, 0x40, 0x55];
        byte[][] data = [GrayscaleRow, packBits, validZip, validZip];
        var layout = new PsdFixtureLayout(PsbVersion, RasterWidth, 1, 1, SampleDepth, PsdColor.Gray);
        var size = new ImageSize(RasterWidth, 1);
        var output = new byte[size.RedGreenBlueAlphaByteCount];
        var random = new SeededRandom(Seed);
        var checkedFiles = 0;
        for (var mode = 0; mode < CompressionCount; mode++)
        {
            var template = PsdFixtureBytes.Make(layout, (PsdCompression)mode, data[mode], cancellationToken);
            for (var index = 0; index < Mutations; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var candidate = Mutate(template, random);
                if (TryDecode(candidate, output, cancellationToken) is { } decoded)
                {
                    await Assert.That(decoded).IsEqualTo(size);
                }

                checkedFiles++;
            }
        }

        await Assert.That(checkedFiles).IsEqualTo(Mutations * CompressionCount);
    }

    /// <summary>Mutates one field or shortens a file after the image dimensions.</summary>
    /// <param name="source">The valid seed file.</param>
    /// <param name="random">The fixed-seed source of mutations.</param>
    /// <returns>The mutated file.</returns>
    private static byte[] Mutate(byte[] source, SeededRandom random)
    {
        var offset = random.Next(PsdHeader.Length, source.Length);
        if (random.Next(MutationKinds) == 0)
        {
            return source.AsSpan(0, offset).ToArray();
        }

        var copy = (byte[])source.Clone();
        copy[offset] ^= (byte)random.Next(1, byte.MaxValue + 1);
        return copy;
    }

    /// <summary>Accepts only explicit file-format errors for malformed inputs.</summary>
    /// <param name="source">The mutated byte sequence.</param>
    /// <param name="output">The exact output buffer for the seed dimensions.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The decoded dimensions when the mutated input is valid.</returns>
    private static ImageSize? TryDecode(byte[] source, byte[] output, CancellationToken cancellationToken)
    {
        try
        {
            return ImageDecoders.Decode(source, output, cancellationToken);
        }
        catch (InvalidDataException)
        {
            return null;
        }
        catch (NotSupportedException)
        {
            return null;
        }
    }
}
