// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Webp;

namespace HyperCodecs.Tests;

/// <summary>Checks that a mutated encoded VP8L stream cannot write past its declared image.</summary>
public sealed class WebpEncoderFuzzTests
{
    /// <summary>The fixed dimensions used for bounded container mutation.</summary>
    private const int Side = 11;

    /// <summary>The size of the RIFF form, chunk header, and fixed VP8L image header.</summary>
    private const int EntropyStart = 25;

    /// <summary>The number of byte bits eligible for mutation.</summary>
    private const int ByteBits = 8;

    /// <summary>The number of generated nearby malformed streams.</summary>
    private const int Cases = 96;

    /// <summary>The repeatable CsCheck seed.</summary>
    private const string Seed = "0N0XIzNsQ0O2";

    /// <summary>Changes one entropy bit per generated raster and accepts only valid images or format errors.</summary>
    /// <param name="cancellationToken">Cancels the generated cases.</param>
    [Test]
    public void Decode_FlippedEncoderEntropy_StaysWithinOutput(CancellationToken cancellationToken)
    {
        var size = new ImageSize(Side, Side);
        Gen.Select(Gen.Byte.Array[size.RedGreenBlueAlphaByteCount], Gen.UInt, static (pixels, mutation) => new Sample(pixels, mutation))
            .Sample(sample => CheckMutation(sample, size, cancellationToken), seed: Seed, iter: Cases, threads: 1);
    }

    /// <summary>Mutates the stream after its size fields and checks a sentinel outside the declared raster.</summary>
    /// <param name="sample">The pixels and mutation index.</param>
    /// <param name="size">The fixed image dimensions.</param>
    /// <param name="cancellationToken">Cancels encoding or decoding.</param>
    /// <returns>Whether the stream was safely decoded or rejected.</returns>
    private static bool CheckMutation(Sample sample, ImageSize size, CancellationToken cancellationToken)
    {
        var writer = new ArrayBufferWriter<byte>();
        WebpEncoder.Encode(sample.Pixels, size, writer, cancellationToken);
        var file = writer.WrittenSpan.ToArray();
        var bit = sample.Mutation % (uint)((file.Length - EntropyStart) * ByteBits);
        file[EntropyStart + (int)(bit / ByteBits)] ^= (byte)(1 << (int)(bit % ByteBits));
        var output = new byte[size.RedGreenBlueAlphaByteCount + 1];
        output[^1] = byte.MaxValue;
        try
        {
            if (ImageDecoders.Decode(file, output, cancellationToken) != size)
            {
                return false;
            }
        }
        catch (InvalidDataException)
        {
            // A damaged code tree is an expected result of an entropy mutation.
        }

        return output[^1] == byte.MaxValue;
    }

    /// <summary>One original image and the bit index to mutate after encoding.</summary>
    /// <param name="Pixels">The original, generated RGBA bytes.</param>
    /// <param name="Mutation">The bit selection value.</param>
    private sealed record Sample(byte[] Pixels, uint Mutation);
}
