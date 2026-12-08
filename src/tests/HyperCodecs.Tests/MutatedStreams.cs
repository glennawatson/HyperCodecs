// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;

namespace HyperCodecs.Tests;

/// <summary>Generates damaged copies of an encoded stream for decoder fuzz tests.</summary>
internal static class MutatedStreams
{
    /// <summary>The size of the fixed output buffer that header-field cases decode into, however large the stream declares the image.</summary>
    internal const int SmallBuffer = 1 << 16;

    /// <summary>The most bytes one generated stream changes.</summary>
    private const int MaximumEdits = 4;

    /// <summary>The largest output buffer, in bytes, a fuzz case allocates.</summary>
    private const int MaximumOutput = 1 << 20;

    /// <summary>The number of leading bytes in which header size fields are searched.</summary>
    private const int HeaderBytes = 96;

    /// <summary>The field values that declare an enormous size in big-endian and little-endian layouts.</summary>
    private static readonly byte[][] HugeValues =
    [
        [0xFF, 0xFF],
        [0x7F, 0xFF, 0xFF, 0xFF],
        [0xFF, 0xFF, 0xFF, 0x7F],
        [0x00, 0xFF, 0xFF, 0xFF],
    ];

    /// <summary>Generates copies of a stream with a few bytes replaced and optionally cut short.</summary>
    /// <param name="seed">A valid encoded stream.</param>
    /// <returns>The generator of damaged streams.</returns>
    internal static Gen<byte[]> Of(byte[] seed) => Gen.Select(
        Gen.Int[0, seed.Length - 1].Array[1, MaximumEdits],
        Gen.Byte.Array[MaximumEdits],
        Gen.Int[0, seed.Length],
        Gen.Bool,
        (positions, values, cut, truncate) => Damage(seed, positions, values, truncate ? cut : seed.Length));

    /// <summary>Generates copies of a stream whose header fields declare enormous values.</summary>
    /// <param name="seed">A valid encoded stream.</param>
    /// <returns>The generator of streams with one very large field.</returns>
    internal static Gen<byte[]> HugeFields(byte[] seed) => Gen.Select(
        Gen.Int[0, Math.Min(seed.Length, HeaderBytes) - 1],
        Gen.Int[0, HugeValues.Length - 1],
        (position, choice) =>
        {
            var copy = seed.ToArray();
            var value = HugeValues[choice];
            for (var index = 0; index < value.Length && position + index < copy.Length; index++)
            {
                copy[position + index] = value[index];
            }

            return copy;
        });

    /// <summary>Generates every prefix of a stream.</summary>
    /// <param name="seed">A valid encoded stream.</param>
    /// <returns>The generator of prefixes.</returns>
    internal static Gen<byte[]> Prefixes(byte[] seed) =>
        Gen.Int[0, seed.Length].Select(length => seed.AsSpan(0, length).ToArray());

    /// <summary>Checks that a decode call either succeeds or fails with a documented data error.</summary>
    /// <param name="decode">The decode call.</param>
    /// <returns>Whether the outcome was acceptable.</returns>
    internal static bool Accepts(Action decode)
    {
        try
        {
            decode();
            return true;
        }
        catch (InvalidDataException)
        {
            return true;
        }
        catch (NotSupportedException)
        {
            return true;
        }
        catch (ArgumentException exception) when (exception.ParamName is "pageNumber" or "destination")
        {
            return true;
        }
    }

    /// <summary>Checks whether a declared output size is small enough to allocate in a fuzz case.</summary>
    /// <param name="byteCount">The declared output length.</param>
    /// <returns>Whether the case should decode.</returns>
    internal static bool IsAllocatable(long byteCount) => byteCount is > 0 and <= MaximumOutput;

    /// <summary>Copies a stream, replaces the chosen bytes and cuts it.</summary>
    /// <param name="seed">The original stream.</param>
    /// <param name="positions">The positions to replace.</param>
    /// <param name="values">The replacement bytes.</param>
    /// <param name="length">The length to keep.</param>
    /// <returns>The damaged stream.</returns>
    private static byte[] Damage(byte[] seed, int[] positions, byte[] values, int length)
    {
        var copy = seed.AsSpan(0, length).ToArray();
        for (var index = 0; index < positions.Length; index++)
        {
            var position = positions[index];
            if (position < copy.Length)
            {
                copy[position] = values[index];
            }
        }

        return copy;
    }
}
