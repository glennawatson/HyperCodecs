// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Jbig2;

namespace HyperCodecs.Tests;

/// <summary>Fuzzes the JBIG2 decoder with damaged and truncated pages and shared dictionaries.</summary>
public sealed class Jbig2FuzzTests
{
    /// <summary>The width of the seed pages.</summary>
    private const int Width = 64;

    /// <summary>The height of the seed pages.</summary>
    private const int Height = 40;

    /// <summary>The number of generated streams for each seed.</summary>
    private const int Cases = 1000;

    /// <summary>The width of the halftone seed page.</summary>
    private const int HalftoneWidth = 31;

    /// <summary>The height of the halftone seed page.</summary>
    private const int HalftoneHeight = 15;

    /// <summary>The width of one halftone pattern.</summary>
    private const int HalftonePatternWidth = 7;

    /// <summary>The height of one halftone pattern.</summary>
    private const int HalftonePatternHeight = 5;

    /// <summary>The number of halftone grid columns.</summary>
    private const int HalftoneColumns = 9;

    /// <summary>The number of halftone grid rows.</summary>
    private const int HalftoneRows = 6;

    /// <summary>The fixed CsCheck seed that makes coverage deterministic.</summary>
    private const string Seed = "0000007mYRGG";

    /// <summary>The largest pixel difference allowed between a glyph and its reference.</summary>
    private const int Difference = 6;

    /// <summary>The segment number of the end-of-page marker in a standalone file.</summary>
    private const uint EndOfPageNumber = 90;

    /// <summary>The segment number of the end-of-file marker in a standalone file.</summary>
    private const uint EndOfFileNumber = 91;

    /// <summary>The file flags of a sequential file with no declared page count.</summary>
    private const byte SequentialUnknownPages = 0x03;

    /// <summary>Gets the signature that begins a standalone file.</summary>
    private static ReadOnlySpan<byte> Signature => [0x97, 0x4A, 0x42, 0x32, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>Checks that damaged page streams are decoded or rejected with a data error.</summary>
    /// <param name="cancellationToken">Cancels generation and decoding.</param>
    [Test]
    public void Decode_DamagedPages_RejectsSafely(CancellationToken cancellationToken)
    {
        foreach (var (page, globals) in Seeds(cancellationToken))
        {
            MutatedStreams.Of(page).Sample(source => Decodes(source, globals, cancellationToken), seed: Seed, iter: Cases, threads: 1);
        }
    }

    /// <summary>Checks that damaged shared dictionaries are decoded or rejected with a data error.</summary>
    /// <param name="cancellationToken">Cancels generation and decoding.</param>
    [Test]
    public void Decode_DamagedGlobals_RejectsSafely(CancellationToken cancellationToken)
    {
        foreach (var (page, globals) in Seeds(cancellationToken))
        {
            if (globals.Length == 0)
            {
                continue;
            }

            MutatedStreams.Of(globals).Sample(damaged => Decodes(page, damaged, cancellationToken), seed: Seed, iter: Cases, threads: 1);
        }
    }

    /// <summary>Checks that enormous declared sizes are rejected without a huge allocation or decode loop.</summary>
    /// <param name="cancellationToken">Cancels generation and decoding.</param>
    [Test]
    public void Decode_HugeDeclaredFields_RejectsSafely(CancellationToken cancellationToken)
    {
        foreach (var (page, globals) in Seeds(cancellationToken))
        {
            MutatedStreams.HugeFields(page).Sample(
                source => MutatedStreams.Accepts(() => Jbig2Images.DecodeEmbeddedBilevel(source, globals, Jbig2TestStream.FirstPage, new byte[MutatedStreams.SmallBuffer], cancellationToken)),
                seed: Seed,
                iter: Cases,
                threads: 1);
        }
    }

    /// <summary>Checks that every prefix of a page is decoded or rejected with a data error.</summary>
    /// <param name="cancellationToken">Cancels generation and decoding.</param>
    [Test]
    public void Decode_Prefixes_RejectsSafely(CancellationToken cancellationToken)
    {
        foreach (var (page, globals) in Seeds(cancellationToken))
        {
            MutatedStreams.Prefixes(page).Sample(source => Decodes(source, globals, cancellationToken), seed: Seed, iter: Cases, threads: 1);
        }
    }

    /// <summary>Encodes pages with every product encoder, so that the seeds use each region type.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>The page streams and their shared dictionaries.</returns>
    private static List<(byte[] Page, byte[] Globals)> Seeds(CancellationToken cancellationToken)
    {
        var size = new ImageSize(Width, Height);
        var marks = Jbig2SizeSelectionInput.RepeatedMarks(size, 0);
        var seeds = new List<(byte[] Page, byte[] Globals)>();
        var mmr = new ArrayBufferWriter<byte>();
        Jbig2Images.EncodeEmbeddedBilevel(marks, size, mmr, cancellationToken);
        seeds.Add((mmr.WrittenSpan.ToArray(), []));
        var arithmetic = new ArrayBufferWriter<byte>();
        Jbig2Images.EncodeArithmeticEmbeddedBilevel(marks, size, arithmetic, cancellationToken);
        seeds.Add((arithmetic.WrittenSpan.ToArray(), []));
        var shiftedMarks = Jbig2SizeSelectionInput.RepeatedMarks(size, 1);
        for (var mode = 0; mode < Enum.GetValues<Jbig2EncoderMode>().Length; mode++)
        {
            var writers = new[] { new ArrayBufferWriter<byte>(), new ArrayBufferWriter<byte>() };
            Jbig2BilevelPage[] pages = [new(marks, size, writers[0]), new(shiftedMarks, size, writers[1])];
            var globals = new ArrayBufferWriter<byte>();
            Encode((Jbig2EncoderMode)mode, pages, globals, cancellationToken);
            seeds.Add((writers[0].WrittenSpan.ToArray(), globals.WrittenSpan.ToArray()));
            seeds.Add((writers[1].WrittenSpan.ToArray(), globals.WrittenSpan.ToArray()));
        }

        AddHalftones(seeds, cancellationToken);
        return seeds;
    }

    /// <summary>Adds pattern dictionary and halftone region seeds in arithmetic and fax coding.</summary>
    /// <param name="seeds">The seed list.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    private static void AddHalftones(List<(byte[] Page, byte[] Globals)> seeds, CancellationToken cancellationToken)
    {
        const int PatternCount = 5;
        const int FirstX = -4 * Jbig2HalftoneInput.Scale;
        const int FirstY = -2 * Jbig2HalftoneInput.Scale;
        const int StepX = 3 * Jbig2HalftoneInput.Scale;
        const int StepY = Jbig2HalftoneInput.Scale + (Jbig2HalftoneInput.Scale / 2);
        var grid = new Jbig2HalftoneInputGrid(new(HalftoneColumns, HalftoneRows), FirstX, FirstY, StepX, StepY);
        var rotated = new Jbig2HalftoneInputOptions(
            new(HalftoneWidth, HalftoneHeight),
            new(HalftonePatternWidth, HalftonePatternHeight),
            grid,
            PatternCount,
            0,
            false,
            0,
            false,
            true,
            false);
        foreach (var options in new[] { rotated, rotated with { Arithmetic = true, Skip = true, Globals = true } })
        {
            var fixture = Jbig2HalftoneInput.Build(options, cancellationToken);
            seeds.Add((fixture.Page, fixture.Globals));
        }
    }

    /// <summary>Runs one of the shared-dictionary encoders.</summary>
    /// <param name="mode">The encoder.</param>
    /// <param name="pages">The pages.</param>
    /// <param name="globals">The shared stream.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    private static void Encode(Jbig2EncoderMode mode, ReadOnlySpan<Jbig2BilevelPage> pages, ArrayBufferWriter<byte> globals, CancellationToken cancellationToken)
    {
        switch (mode)
        {
            case Jbig2EncoderMode.Shared:
            {
                Jbig2Images.EncodeSharedEmbeddedBilevel(pages, globals, cancellationToken);
                break;
            }

            case Jbig2EncoderMode.Smallest:
            {
                _ = Jbig2Images.EncodeSmallestEmbeddedBilevel(pages, globals, cancellationToken);
                break;
            }

            case Jbig2EncoderMode.Approximate:
            {
                _ = Jbig2Images.EncodeApproximateEmbeddedBilevel(pages, globals, Difference, cancellationToken);
                break;
            }

            case Jbig2EncoderMode.Refined:
            {
                _ = Jbig2Images.EncodeRefinedEmbeddedBilevel(pages, globals, Difference, cancellationToken);
                break;
            }

            default:
            {
                _ = Jbig2Images.EncodeDictionaryRefinedEmbeddedBilevel(pages, globals, Difference, cancellationToken);
                break;
            }
        }
    }

    /// <summary>Wraps embedded segments in a sequential standalone file.</summary>
    /// <param name="page">The embedded segments of page one.</param>
    /// <returns>The standalone file.</returns>
    private static byte[] AsFile(byte[] page) =>
        [.. Signature, SequentialUnknownPages, .. page, .. Jbig2TestStream.EndOfPage(EndOfPageNumber), .. Jbig2TestStream.Segment(EndOfFileNumber, SegmentPayloads.EndOfFile, 0, [])];

    /// <summary>Decodes a damaged page through every entry point.</summary>
    /// <param name="page">The page segments.</param>
    /// <param name="globals">The shared segments.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>Whether every outcome was acceptable.</returns>
    private static bool Decodes(byte[] page, byte[] globals, CancellationToken cancellationToken) =>
        MutatedStreams.Accepts(() =>
        {
            var size = Jbig2Images.GetEmbeddedSize(page, Jbig2TestStream.FirstPage, cancellationToken);
            var packed = ImageSize.BilevelRowBytes(size.Width) * (long)size.Height;
            if (!MutatedStreams.IsAllocatable(packed))
            {
                return;
            }

            _ = Jbig2Images.DecodeEmbeddedBilevel(page, globals, Jbig2TestStream.FirstPage, new byte[packed], cancellationToken);
        })
        && MutatedStreams.Accepts(() =>
        {
            var size = Jbig2Images.GetEmbeddedSize(page, Jbig2TestStream.FirstPage, cancellationToken);
            if (!MutatedStreams.IsAllocatable(size.RedGreenBlueAlphaByteCount))
            {
                return;
            }

            _ = Jbig2Images.DecodeEmbedded(page, Jbig2TestStream.FirstPage, new byte[size.RedGreenBlueAlphaByteCount], cancellationToken);
        })
        && MutatedStreams.Accepts(() =>
        {
            var file = AsFile(page);
            var size = Jbig2Images.GetSize(file, Jbig2TestStream.FirstPage, cancellationToken);
            if (!MutatedStreams.IsAllocatable(size.RedGreenBlueAlphaByteCount))
            {
                return;
            }

            _ = Jbig2Images.Decode(file, Jbig2TestStream.FirstPage, new byte[size.RedGreenBlueAlphaByteCount], cancellationToken);
        });
}
