// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Exercises JPEG 2000 header mutations that leave SIZ and the canvas bounds unchanged.</summary>
internal static class Jpeg2000HeaderMutations
{
    /// <summary>Checks the supplied mutation positions against a guarded destination.</summary>
    /// <param name="data">The valid codestream.</param>
    /// <param name="positions">Generates byte offsets after SIZ.</param>
    /// <param name="trials">The number of generated cases.</param>
    /// <param name="token">Cancels the tests.</param>
    internal static void Check(byte[] data, Gen<int> positions, int trials, CancellationToken token)
    {
        const string Seed = "0N0XIzNsQ0O2";
        var size = ImageDecoders.GetSize(data, token);
        var encoded = new byte[data.Length];
        var output = new byte[size.RedGreenBlueAlphaByteCount + 1];
        Gen.Select(positions, Gen.Byte[1, byte.MaxValue], static (offset, mask) => new Mutation(offset, mask))
            .Sample(mutation => CheckOne(data, encoded, output, size, mutation, token), seed: Seed, iter: trials, threads: 1);
    }

    /// <summary>Applies one mutation and attempts to decode without writing past the canvas.</summary>
    /// <param name="source">The valid codestream.</param>
    /// <param name="encoded">The reusable mutation buffer.</param>
    /// <param name="output">The reusable output and guard.</param>
    /// <param name="size">The unchanged image dimensions.</param>
    /// <param name="mutation">The modified byte and mask.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>Whether the decode was bounded, including when it rejected the input.</returns>
    private static bool CheckOne(byte[] source, byte[] encoded, byte[] output, ImageSize size, Mutation mutation, CancellationToken token)
    {
        const byte Guard = 0xCD;
        source.CopyTo(encoded, 0);
        encoded[mutation.Offset] ^= mutation.Mask;
        output[^1] = Guard;
        try
        {
            return ImageDecoders.Decode(encoded, output, token) == size && output[^1] == Guard;
        }
        catch (Exception error) when (error is InvalidDataException or NotSupportedException)
        {
            return output[^1] == Guard;
        }
    }

    /// <summary>A single XOR mutation of a header byte.</summary>
    /// <param name="Offset">The mutated byte position.</param>
    /// <param name="Mask">The bits to flip.</param>
    private readonly record struct Mutation(int Offset, byte Mask);
}
