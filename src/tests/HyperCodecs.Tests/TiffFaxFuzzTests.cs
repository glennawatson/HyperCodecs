// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Fuzzes the TIFF-FX decoder with damaged and truncated files.</summary>
public sealed class TiffFaxFuzzTests
{
    /// <summary>The width of the seed pages.</summary>
    private const int Width = 1728;

    /// <summary>The height of the seed pages.</summary>
    private const int Height = 7;

    /// <summary>The number of generated files for each seed.</summary>
    private const int Cases = 400;

    /// <summary>The fixed CsCheck seed that makes coverage deterministic.</summary>
    private const string Seed = "0000007mYRGG";

    /// <summary>The largest number of pages decoded from one damaged file.</summary>
    private const int PageLimit = 2;

    /// <summary>The resolution of the seed pages.</summary>
    private const uint Resolution = 200;

    /// <summary>The vertical resolution of the seed pages.</summary>
    private const uint LowResolution = 100;

    /// <summary>The number of rows between blank rows in the seed raster.</summary>
    private const int BlankRowPeriod = 3;

    /// <summary>The multiplier that spreads the generated raster bytes.</summary>
    private const int Spread = 47;

    /// <summary>Checks that damaged files are decoded or rejected with a data error.</summary>
    /// <param name="cancellationToken">Cancels generation and decoding.</param>
    [Test]
    public void Decode_DamagedFiles_RejectsSafely(CancellationToken cancellationToken)
    {
        foreach (var seed in Seeds(cancellationToken))
        {
            MutatedStreams.Of(seed).Sample(source => Decodes(source, cancellationToken), seed: Seed, iter: Cases, threads: 1);
        }
    }

    /// <summary>Checks that enormous declared dimensions are rejected without a huge allocation or decode loop.</summary>
    /// <param name="cancellationToken">Cancels generation and decoding.</param>
    [Test]
    public void Decode_HugeDeclaredFields_RejectsSafely(CancellationToken cancellationToken)
    {
        foreach (var seed in Seeds(cancellationToken))
        {
            MutatedStreams.HugeFields(seed).Sample(
                source => MutatedStreams.Accepts(() => TiffFaxImages.Decode(source, 0, new byte[MutatedStreams.SmallBuffer], cancellationToken)),
                seed: Seed,
                iter: Cases,
                threads: 1);
        }
    }

    /// <summary>Checks that every prefix of a file is decoded or rejected with a data error.</summary>
    /// <param name="cancellationToken">Cancels generation and decoding.</param>
    [Test]
    public void Decode_Prefixes_RejectsSafely(CancellationToken cancellationToken)
    {
        foreach (var seed in Seeds(cancellationToken))
        {
            MutatedStreams.Prefixes(seed).Sample(source => Decodes(source, cancellationToken), seed: Seed, iter: Cases, threads: 1);
        }
    }

    /// <summary>Encodes two pages in every profile.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>The valid seed files.</returns>
    private static List<byte[]> Seeds(CancellationToken cancellationToken)
    {
        var options = new CcittFaxOptions(new(Width, Height), CcittFaxCompression.Group4, false);
        var raster = new byte[options.PackedByteCount];
        for (var index = 0; index < raster.Length; index++)
        {
            var row = index / options.RowBytes;
            raster[index] = row % BlankRowPeriod == 0 ? (byte)0 : (byte)((index * Spread) ^ (row * Spread));
        }

        TiffFaxPageSource[] pages = [new(raster, options.Size, Resolution, LowResolution), new(raster, options.Size, Resolution, LowResolution)];
        var seeds = new List<byte[]>();
        foreach (var profile in new[] { TiffFaxProfile.Minimal, TiffFaxProfile.Extended })
        {
            var writer = new ArrayBufferWriter<byte>();
            TiffFaxImages.Encode(pages, profile, writer, cancellationToken);
            seeds.Add(writer.WrittenSpan.ToArray());
        }

        return seeds;
    }

    /// <summary>Decodes a damaged file.</summary>
    /// <param name="source">The damaged file.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>Whether the outcome was acceptable.</returns>
    private static bool Decodes(byte[] source, CancellationToken cancellationToken) => MutatedStreams.Accepts(() =>
    {
        var pages = TiffFaxImages.GetPageCount(source, cancellationToken);
        for (var page = 0; page < Math.Min(pages, PageLimit); page++)
        {
            var size = TiffFaxImages.GetSize(source, page, cancellationToken);
            if (!MutatedStreams.IsAllocatable(size.RedGreenBlueAlphaByteCount))
            {
                continue;
            }

            _ = TiffFaxImages.Decode(source, page, new byte[size.RedGreenBlueAlphaByteCount], cancellationToken);
        }
    });
}
