// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using HyperCodecs.Bits;

namespace HyperCodecs.Video.H263;

/// <summary>Reads and writes Annex D Table D.3 motion vector differences.</summary>
internal static class H263ExtendedMotionCodes
{
    /// <summary>A power of two above any difference between two legal vectors in the largest picture.</summary>
    private const int MagnitudeLimit = 1 << 14;

    /// <summary>The width of a data bit followed by a continuation bit.</summary>
    private const int PairBits = 2;

    /// <summary>Reads two differences and checks their required emulation prevention bit.</summary>
    /// <param name="bits">The reader at the horizontal difference.</param>
    /// <param name="predictor">The median-derived predictor.</param>
    /// <returns>The absolute vector in half-luma-pixel units.</returns>
    /// <exception cref="InvalidDataException">The difference is incomplete or missing its required protection bit.</exception>
    internal static H263MotionVector Read(scoped ref MostSignificantBitReader bits, H263MotionVector predictor)
    {
        var horizontal = ReadComponent(ref bits);
        var vertical = ReadComponent(ref bits);
        if ((horizontal == 1 && vertical == 1 && !bits.ReadBit()) || bits.IsOverrun)
        {
            throw new InvalidDataException("Invalid H.263 extended motion vector.");
        }

        return new(predictor.X + horizontal, predictor.Y + vertical);
    }

    /// <summary>Writes two differences with the required emulation prevention bit.</summary>
    /// <param name="writer">The writer at the vector field.</param>
    /// <param name="vector">The absolute vector to write.</param>
    /// <param name="predictor">The median-derived predictor.</param>
    internal static void Write(scoped ref MostSignificantBitWriter writer, H263MotionVector vector, H263MotionVector predictor)
    {
        var horizontal = vector.X - predictor.X;
        var vertical = vector.Y - predictor.Y;
        WriteComponent(ref writer, horizontal);
        WriteComponent(ref writer, vertical);
        if (horizontal == 1 && vertical == 1)
        {
            writer.Write(1, 1);
        }
    }

    /// <summary>Reads a signed difference, bounded before shifting an untrusted code.</summary>
    /// <param name="bits">The reader at the start of the difference.</param>
    /// <returns>The signed difference in half pixels.</returns>
    /// <exception cref="InvalidDataException">The magnitude exceeds the maximum legal difference.</exception>
    private static int ReadComponent(scoped ref MostSignificantBitReader bits)
    {
        if (bits.ReadBit())
        {
            return 0;
        }

        var magnitude = 1;
        while (magnitude < MagnitudeLimit)
        {
            var pair = bits.Read(PairBits);
            var digit = (int)(pair >> 1);
            if ((pair & 1) == 0)
            {
                return digit == 0 ? magnitude : -magnitude;
            }

            magnitude = (magnitude << 1) | digit;
        }

        throw new InvalidDataException("An H.263 extended motion difference is too large.");
    }

    /// <summary>Writes the self-delimiting magnitude followed by the sign.</summary>
    /// <param name="writer">The writer at the difference field.</param>
    /// <param name="difference">The signed difference in half pixels.</param>
    private static void WriteComponent(scoped ref MostSignificantBitWriter writer, int difference)
    {
        writer.Write(difference == 0 ? 1U : 0U, 1);
        if (difference == 0)
        {
            return;
        }

        var magnitude = (uint)Math.Abs(difference);
        for (var index = BitOperations.Log2(magnitude) - 1; index >= 0; index--)
        {
            writer.Write((((magnitude >> index) & 1) << 1) | 1, PairBits);
        }

        const uint NegativeSign = 0b10;
        writer.Write(difference < 0 ? NegativeSign : 0U, PairBits);
    }
}
