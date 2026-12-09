// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.JpegLs;

namespace HyperCodecs.Tests;

/// <summary>Fuzzes the JPEG-LS decoder with damaged and truncated streams.</summary>
public sealed class JpegLsFuzzTests
{
    /// <summary>The width of the seed images.</summary>
    private const int Width = 7;

    /// <summary>The height of the seed images.</summary>
    private const int Height = 5;

    /// <summary>The number of generated streams for each seed.</summary>
    private const int Cases = 600;

    /// <summary>The fixed CsCheck seed that makes coverage deterministic.</summary>
    private const string Seed = "0000007mYRGG";

    /// <summary>The multiplier that spreads sample values over the byte range.</summary>
    private const int Spread = 37;

    /// <summary>The multiplier that varies samples between rows.</summary>
    private const int RowSpread = 11;

    /// <summary>The offset between the colour channels of the colour seed.</summary>
    private const int ChannelOffset = 90;

    /// <summary>The number of samples that the replacement pattern in a lossy seed changes.</summary>
    private const int ChannelCount = 3;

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

    /// <summary>Checks that every prefix of a stream is rejected or decoded without another exception.</summary>
    /// <param name="cancellationToken">Cancels generation and decoding.</param>
    [Test]
    public void Decode_Prefixes_RejectsSafely(CancellationToken cancellationToken)
    {
        foreach (var seed in Seeds(cancellationToken))
        {
            MutatedStreams.Prefixes(seed).Sample(source => Decodes(source, cancellationToken), seed: Seed, iter: Cases, threads: 1);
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
                source => MutatedStreams.Accepts(() => JpegLsImage.Decode(source, new byte[MutatedStreams.SmallBuffer], cancellationToken)),
                seed: Seed,
                iter: Cases,
                threads: 1);
        }
    }

    /// <summary>Encodes gray and colour images in every scan layout.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>The valid seed streams.</returns>
    private static List<byte[]> Seeds(CancellationToken cancellationToken)
    {
        var seeds = new List<byte[]>();
        foreach (var interleave in new[] { JpegLsInterleave.None, JpegLsInterleave.Line, JpegLsInterleave.Sample })
        {
            foreach (var color in new[] { false, true })
            {
                var writer = new ArrayBufferWriter<byte>();
                JpegLsEncoder.Encode(Pixels(color), new(Width, Height), writer, interleave, cancellationToken);
                seeds.Add(writer.WrittenSpan.ToArray());
            }
        }

        return seeds;
    }

    /// <summary>Builds a deterministic gradient image.</summary>
    /// <param name="color">Whether the channels differ.</param>
    /// <returns>The opaque RGBA8 pixels.</returns>
    private static byte[] Pixels(bool color)
    {
        var pixels = new byte[Width * Height * ImageSize.PixelBytes];
        for (var index = 0; index < Width * Height; index++)
        {
            var value = ((index % Width * Spread) + (index / Width * RowSpread)) % (byte.MaxValue + 1);
            var offset = index * ImageSize.PixelBytes;
            pixels[offset] = (byte)value;
            pixels[offset + 1] = (byte)(color ? (value + ChannelOffset) % (byte.MaxValue + 1) : value);
            pixels[offset + ChannelCount - 1] = (byte)(color ? (value * ChannelCount) % (byte.MaxValue + 1) : value);
            pixels[offset + ChannelCount] = byte.MaxValue;
        }

        return pixels;
    }

    /// <summary>Decodes a damaged stream.</summary>
    /// <param name="source">The damaged stream.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>Whether the outcome was acceptable.</returns>
    private static bool Decodes(byte[] source, CancellationToken cancellationToken) => MutatedStreams.Accepts(() =>
    {
        var size = JpegLsImage.GetSize(source, cancellationToken);
        if (!MutatedStreams.IsAllocatable(size.RedGreenBlueAlphaByteCount))
        {
            return;
        }

        _ = JpegLsImage.Decode(source, new byte[size.RedGreenBlueAlphaByteCount], cancellationToken);
    });
}
