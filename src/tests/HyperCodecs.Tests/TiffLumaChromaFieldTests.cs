// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using static HyperCodecs.Tests.TiffTestPage;

namespace HyperCodecs.Tests;

/// <summary>Checks the fields of luma and chroma pages in the in-memory and the stream readers, with and without prediction.</summary>
public sealed class TiffLumaChromaFieldTests
{
    /// <summary>The LumaChromaSubsampling tag.</summary>
    private const ushort Subsampling = 530;

    /// <summary>The PhotometricInterpretation value of luma and chroma.</summary>
    private const uint LumaChroma = 6;

    /// <summary>The number of samples of a luma and chroma page.</summary>
    private const int ThreeSamples = 3;

    /// <summary>The Predictor value of horizontal differencing.</summary>
    private const uint Differencing = 2;

    /// <summary>The SampleFormat value of signed integers.</summary>
    private const uint Signed = 2;

    /// <summary>The SampleFormat value of unsigned integers.</summary>
    private const uint Unsigned = 1;

    /// <summary>The bit depth of a wide sample.</summary>
    private const uint SixteenBits = 16;

    /// <summary>Checks that the stream reader refuses luma and chroma fields it cannot use.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodeAsync_UnusableFields_Throws(CancellationToken cancellationToken)
    {
        byte[][] notSupported =
        [
            Page(Short(SampleFormat, Signed, Signed, Signed)),
            Page(Short(BitsPerSample, EightBits, EightBits, SixteenBits)),
            Make(true, static entries =>
            {
                entries[Photometric] = Short(Photometric, LumaChroma);
                entries[SamplesPerPixel] = Short(SamplesPerPixel, ThreeSamples);
                _ = entries.Remove(BitsPerSample);
            }),
        ];
        byte[][] invalid =
        [
            Page(TiffTestEntry.Long(Subsampling, 1)),
            Page(Short(Subsampling, 1, 1, 1)),
        ];
        foreach (var file in notSupported)
        {
            await Assert.That(async () => await Decode(file, cancellationToken)).Throws<NotSupportedException>();
        }

        foreach (var file in invalid)
        {
            await Assert.That(async () => await Decode(file, cancellationToken)).Throws<InvalidDataException>();
        }
    }

    /// <summary>Checks that luma and chroma pages with unsampled chroma decode, with and without prediction, in both readers.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_UnsampledPages_Decode(CancellationToken cancellationToken)
    {
        byte[][] files =
        [
            Page(Short(Subsampling, 1, 1), Short(SampleFormat, Unsigned, Unsigned, Unsigned)),
            Page(Short(Subsampling, 1, 1), Short(Predictor, Differencing)),
            Page([Short(Subsampling, 1, 1), Short(Predictor, Differencing), .. PlaneEntries()]),
        ];
        foreach (var file in files)
        {
            await Assert.That(TiffImages.Decode(file, 0, new byte[OutputBytes], cancellationToken)).IsEqualTo(new(Width, 1));
            await Assert.That((await Decode(file, cancellationToken)).Length).IsEqualTo(OutputBytes);
        }
    }

    /// <summary>Decodes a page through the stream reader.</summary>
    /// <param name="file">The TIFF file.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The decoded pixels.</returns>
    private static async Task<byte[]> Decode(byte[] file, CancellationToken cancellationToken)
    {
        await using var stream = new MemoryStream(file);
        var output = new byte[OutputBytes];
        _ = await TiffStreams.DecodeAsync(stream, output, cancellationToken);
        return output;
    }

    /// <summary>Makes a luma and chroma page of uncompressed samples with the given extra entries.</summary>
    /// <param name="others">The entries to set.</param>
    /// <returns>The file.</returns>
    private static byte[] Page(params TiffTestEntry[] others) =>
        With([Short(Photometric, LumaChroma), Short(SamplesPerPixel, ThreeSamples), Short(BitsPerSample, EightBits, EightBits, EightBits), .. others]);

    /// <summary>Makes a directory entry holding shorts.</summary>
    /// <param name="tag">The tag number.</param>
    /// <param name="values">The values.</param>
    /// <returns>The entry.</returns>
    private static TiffTestEntry Short(ushort tag, params ulong[] values) => TiffTestEntry.Short(tag, values);
}
