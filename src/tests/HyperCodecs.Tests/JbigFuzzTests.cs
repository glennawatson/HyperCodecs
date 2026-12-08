// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Fuzzes the JBIG1 decoder with damaged and truncated streams.</summary>
public sealed class JbigFuzzTests
{
    /// <summary>The width of the seed images.</summary>
    private const int Width = 13;

    /// <summary>The height of the seed images.</summary>
    private const int Height = 9;

    /// <summary>The number of generated streams for each seed.</summary>
    private const int Cases = 600;

    /// <summary>The fixed CsCheck seed that makes coverage deterministic.</summary>
    private const string Seed = "0000007mYRGG";

    /// <summary>The modulus that makes the seed pattern include runs and isolated pixels.</summary>
    private const int Pattern = 5;

    /// <summary>The number of stripe rows of the first seed.</summary>
    private const int ShortStripe = 3;

    /// <summary>The number of stripe rows of the second seed.</summary>
    private const int LongStripe = 4;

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

    /// <summary>Checks that enormous declared dimensions are rejected without a huge allocation or decode loop.</summary>
    /// <param name="cancellationToken">Cancels generation and decoding.</param>
    [Test]
    public void Decode_HugeDeclaredFields_RejectsSafely(CancellationToken cancellationToken)
    {
        foreach (var seed in Seeds(cancellationToken))
        {
            MutatedStreams.HugeFields(seed).Sample(
                source => MutatedStreams.Accepts(() => JbigImages.Decode(source, new byte[MutatedStreams.SmallBuffer], cancellationToken)),
                seed: Seed,
                iter: Cases,
                threads: 1);
        }
    }

    /// <summary>Encodes the seed image with several coding options.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>The valid seed streams.</returns>
    private static List<byte[]> Seeds(CancellationToken cancellationToken)
    {
        var samples = new byte[Width * Height];
        for (var index = 0; index < samples.Length; index++)
        {
            samples[index] = (byte)((index % Pattern == 0 || index / Width % ShortStripe == 0) ? 1 : 0);
        }

        var size = new ImageSize(Width, Height);
        return
        [
            JbigTestStream.Encode(samples, size, new(ShortStripe, false, true, 0, 0, []), cancellationToken),
            JbigTestStream.Encode(samples, size, new(LongStripe, true, false, 0, 0, []), cancellationToken),
            JbigTestStream.Encode(samples, size, new(Height, true, true, 0, 0, []), cancellationToken),
        ];
    }

    /// <summary>Decodes a damaged stream.</summary>
    /// <param name="source">The damaged stream.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>Whether the outcome was acceptable.</returns>
    private static bool Decodes(byte[] source, CancellationToken cancellationToken) => MutatedStreams.Accepts(() =>
    {
        var size = JbigImages.GetSize(source, cancellationToken);
        if (!MutatedStreams.IsAllocatable(size.RedGreenBlueAlphaByteCount))
        {
            return;
        }

        _ = JbigImages.Decode(source, new byte[size.RedGreenBlueAlphaByteCount], cancellationToken);
    });
}
