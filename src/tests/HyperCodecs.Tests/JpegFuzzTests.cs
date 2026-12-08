// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Tests;

/// <summary>Fuzzes the JPEG decoders with damaged and truncated streams in every coding process.</summary>
public sealed class JpegFuzzTests
{
    /// <summary>The width of the seed images.</summary>
    private const int Width = 19;

    /// <summary>The height of the seed images.</summary>
    private const int Height = 18;

    /// <summary>The number of generated streams for each seed.</summary>
    private const int Cases = 150;

    /// <summary>The fixed CsCheck seed that makes coverage deterministic.</summary>
    private const string Seed = "0000007mYRGG";

    /// <summary>The JPEG quality of the seeds.</summary>
    private const int Quality = 70;

    /// <summary>The restart interval of the restart seeds.</summary>
    private const int Interval = 2;

    /// <summary>The multiplier that spreads sample values over the byte range.</summary>
    private const int Spread = 31;

    /// <summary>The offset between the colour channels.</summary>
    private const int ChannelOffset = 60;

    /// <summary>The byte offset of green in a pixel.</summary>
    private const int GreenOffset = 1;

    /// <summary>The byte offset of blue in a pixel.</summary>
    private const int BlueOffset = 2;

    /// <summary>The byte offset of alpha in a pixel.</summary>
    private const int AlphaOffset = 3;

    /// <summary>The arithmetic scan data of one image.</summary>
    private const string ArithmeticData = "CF988911A6F04E39FD2959E095454C67";

    /// <summary>Checks that damaged streams are decoded or rejected with a data error.</summary>
    /// <param name="cancellationToken">Cancels generation and decoding.</param>
    [Test]
    public void Decode_DamagedStreams_RejectsSafely(CancellationToken cancellationToken)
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
                source => MutatedStreams.Accepts(() => ImageDecoders.Decode(source, new byte[MutatedStreams.SmallBuffer], cancellationToken)),
                seed: Seed,
                iter: Cases,
                threads: 1);
        }
    }

    /// <summary>Checks that every prefix of a stream is decoded or rejected with a data error.</summary>
    /// <param name="cancellationToken">Cancels generation and decoding.</param>
    [Test]
    public void Decode_Prefixes_RejectsSafely(CancellationToken cancellationToken)
    {
        foreach (var seed in Seeds(cancellationToken))
        {
            MutatedStreams.Prefixes(seed).Sample(source => Decodes(source, cancellationToken), seed: Seed, iter: Cases, threads: 1);
        }
    }

    /// <summary>Encodes the seed image in every process the product encoder supports, plus an arithmetic stream.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>The valid seed streams.</returns>
    private static List<byte[]> Seeds(CancellationToken cancellationToken)
    {
        var pixels = Pixels();
        var size = new ImageSize(Width, Height);
        var seeds = new List<byte[]>();
        foreach (var subsampling in Enum.GetValues<JpegChromaSubsampling>())
        {
            foreach (var options in new[]
            {
                new JpegEncodingOptions(Quality, 0),
                new JpegEncodingOptions(Quality, Interval),
                new JpegEncodingOptions(Quality, 0) { Progressive = true },
                new JpegEncodingOptions(Quality, 0) { OptimizeHuffman = true },
            })
            {
                var writer = new ArrayBufferWriter<byte>();
                JpegEncoder.Encode(pixels, size, options, subsampling, writer, cancellationToken);
                seeds.Add(writer.WrittenSpan.ToArray());
            }
        }

        var gray = new ArrayBufferWriter<byte>();
        JpegEncoder.EncodeGray(Gray(pixels), size, Quality, gray, cancellationToken);
        seeds.Add(gray.WrittenSpan.ToArray());
        var ink = new ArrayBufferWriter<byte>();
        JpegEncoder.EncodeCyanMagentaYellowBlack32(pixels, size, Quality, ink, cancellationToken);
        seeds.Add(ink.WrittenSpan.ToArray());
        var lossless = new ArrayBufferWriter<byte>();
        JpegLosslessEncoder.Encode(pixels, size, lossless, cancellationToken);
        seeds.Add(lossless.WrittenSpan.ToArray());
        seeds.Add(JpegTestStream.Join(
            JpegTestStream.Start(),
            JpegTestStream.Quantisation(JpegTestStream.FirstTable, JpegTestStream.FlatStep),
            JpegTestStream.GrayFrame(JpegMarker.StartOfFrame9, Width, Height),
            JpegTestStream.SequentialScan(JpegTestStream.Selector(JpegTestStream.FirstComponent, 0)),
            Convert.FromHexString(ArithmeticData),
            JpegTestStream.End()));
        return seeds;
    }

    /// <summary>Builds a colour gradient image.</summary>
    /// <returns>The opaque RGBA8 pixels.</returns>
    private static byte[] Pixels()
    {
        var pixels = new byte[Width * Height * ImageSize.PixelBytes];
        for (var index = 0; index < Width * Height; index++)
        {
            var value = ((index % Width * Spread) + (index / Width * Spread)) % (byte.MaxValue + 1);
            var offset = index * ImageSize.PixelBytes;
            pixels[offset] = (byte)value;
            pixels[offset + GreenOffset] = (byte)((value + ChannelOffset) % (byte.MaxValue + 1));
            pixels[offset + BlueOffset] = (byte)(byte.MaxValue - value);
            pixels[offset + AlphaOffset] = byte.MaxValue;
        }

        return pixels;
    }

    /// <summary>Takes the red channel as a gray image.</summary>
    /// <param name="pixels">The RGBA pixels.</param>
    /// <returns>One byte per pixel.</returns>
    private static byte[] Gray(byte[] pixels)
    {
        var gray = new byte[Width * Height];
        for (var index = 0; index < gray.Length; index++)
        {
            gray[index] = pixels[index * ImageSize.PixelBytes];
        }

        return gray;
    }

    /// <summary>Decodes a damaged stream through every public entry point.</summary>
    /// <param name="source">The damaged stream.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>Whether every outcome was acceptable.</returns>
    private static bool Decodes(byte[] source, CancellationToken cancellationToken) =>
        MutatedStreams.Accepts(() =>
        {
            var size = ImageDecoders.GetSize(source, cancellationToken);
            if (!MutatedStreams.IsAllocatable(size.RedGreenBlueAlphaByteCount))
            {
                return;
            }

            _ = ImageDecoders.Decode(source, new byte[size.RedGreenBlueAlphaByteCount], cancellationToken);
        })
        && DecodesPdf(source, cancellationToken);

    /// <summary>Decodes a damaged stream through the PDF entry points.</summary>
    /// <param name="source">The damaged stream.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>Whether every outcome was acceptable.</returns>
    private static bool DecodesPdf(byte[] source, CancellationToken cancellationToken)
    {
        foreach (var mode in Enum.GetValues<JpegPdfReadMode>())
        {
            var accepted = MutatedStreams.Accepts(() =>
            {
                var information = JpegPdfImages.GetInformation(source, mode, cancellationToken);
                if (!MutatedStreams.IsAllocatable(information.ByteCount))
                {
                    return;
                }

                _ = JpegPdfImages.Decode(source, new byte[information.ByteCount], JpegPdfColorTransform.Automatic, mode, cancellationToken);
            });
            if (!accepted)
            {
                return false;
            }
        }

        return true;
    }
}
