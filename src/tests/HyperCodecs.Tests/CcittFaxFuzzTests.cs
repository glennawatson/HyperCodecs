// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Fuzzes the CCITT fax decoders with damaged and truncated streams.</summary>
public sealed class CcittFaxFuzzTests
{
    /// <summary>The width of the seed rasters.</summary>
    private const int Width = 21;

    /// <summary>The height of the seed rasters.</summary>
    private const int Height = 9;

    /// <summary>The number of generated streams for each seed.</summary>
    private const int Cases = 600;

    /// <summary>The fixed CsCheck seed that makes coverage deterministic.</summary>
    private const string Seed = "0000007mYRGG";

    /// <summary>The PDF scheme number of Group 4.</summary>
    private const int Group4Scheme = -1;

    /// <summary>The PDF scheme number of one-dimensional Group 3.</summary>
    private const int Group3Scheme = 0;

    /// <summary>The PDF scheme number of mixed Group 3.</summary>
    private const int MixedScheme = 1;

    /// <summary>The number of rows between blank rows in the seed raster.</summary>
    private const int BlankRowPeriod = 3;

    /// <summary>The multiplier that spreads the generated raster bytes.</summary>
    private const int Spread = 53;

    /// <summary>Checks that damaged blocks are decoded or rejected with a data error.</summary>
    /// <param name="cancellationToken">Cancels generation and decoding.</param>
    [Test]
    public void Decode_DamagedBlocks_RejectsSafely(CancellationToken cancellationToken)
    {
        foreach (var seed in Seeds(cancellationToken))
        {
            MutatedStreams.Of(seed).Sample(source => DecodesAll(source, cancellationToken), seed: Seed, iter: Cases, threads: 1);
        }
    }

    /// <summary>Checks that every prefix of a block is decoded or rejected with a data error.</summary>
    /// <param name="cancellationToken">Cancels generation and decoding.</param>
    [Test]
    public void Decode_Prefixes_RejectsSafely(CancellationToken cancellationToken)
    {
        foreach (var seed in Seeds(cancellationToken))
        {
            MutatedStreams.Prefixes(seed).Sample(source => DecodesAll(source, cancellationToken), seed: Seed, iter: Cases, threads: 1);
        }
    }

    /// <summary>Encodes the seed raster with every supported coding.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>The valid seed blocks.</returns>
    private static List<byte[]> Seeds(CancellationToken cancellationToken)
    {
        var pixels = Raster();
        var size = new ImageSize(Width, Height);
        var seeds = new List<byte[]>();
        var group4 = new ArrayBufferWriter<byte>();
        CcittFax.EncodeGroup4(pixels, size, group4, cancellationToken);
        seeds.Add(group4.WrittenSpan.ToArray());
        var group3 = new ArrayBufferWriter<byte>();
        CcittFax.EncodeGroup3(pixels, size, group3, cancellationToken);
        seeds.Add(group3.WrittenSpan.ToArray());
        foreach (var scheme in new[] { Group4Scheme, Group3Scheme, MixedScheme })
        {
            foreach (var align in new[] { false, true })
            {
                var pdf = new ArrayBufferWriter<byte>();
                CcittFax.EncodePdf(pixels, new(size, scheme, EndOfLine: scheme != Group4Scheme, EncodedByteAlign: align, EndOfBlock: true, BlackIsOne: false), pdf, cancellationToken);
                seeds.Add(pdf.WrittenSpan.ToArray());
            }
        }

        return seeds;
    }

    /// <summary>Builds a raster with long runs and short runs.</summary>
    /// <returns>The packed rows.</returns>
    private static byte[] Raster()
    {
        var options = new CcittFaxOptions(new(Width, Height), CcittFaxCompression.Group4, false);
        var pixels = new byte[options.PackedByteCount];
        for (var index = 0; index < pixels.Length; index++)
        {
            var row = index / options.RowBytes;
            pixels[index] = row % BlankRowPeriod == 0 ? (byte)0 : (byte)((index * Spread) ^ (row * Spread));
        }

        return pixels;
    }

    /// <summary>Decodes a damaged block with every decoder entry point.</summary>
    /// <param name="source">The damaged block.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>Whether every outcome was acceptable.</returns>
    private static bool DecodesAll(byte[] source, CancellationToken cancellationToken)
    {
        var accepted = true;
        foreach (var compression in Enum.GetValues<CcittFaxCompression>())
        {
            foreach (var reversed in new[] { false, true })
            {
                var options = new CcittFaxOptions(new(Width, Height), compression, reversed);
                accepted &= MutatedStreams.Accepts(() => CcittFax.Decode(source, new byte[options.PackedByteCount], options, cancellationToken));
            }
        }

        foreach (var scheme in new[] { Group4Scheme, Group3Scheme, MixedScheme })
        {
            foreach (var mode in Enum.GetValues<CcittPdfFaxReadMode>())
            {
                var options = new CcittPdfFaxOptions(new(Width, Height), scheme, EndOfLine: scheme != Group4Scheme, EncodedByteAlign: false, EndOfBlock: true, BlackIsOne: false);
                accepted &= MutatedStreams.Accepts(() => _ = CcittFax.DecodePdf(source, new byte[options.PackedByteCount], options, mode, cancellationToken));
            }
        }

        return accepted;
    }
}
