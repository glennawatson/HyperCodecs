// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.Psd;

/// <summary>Restores the sample values written with ZIP prediction.</summary>
internal static class PsdPrediction
{
    /// <summary>Reverses prediction independently for one scanline.</summary>
    /// <param name="samples">The predicted samples, in place.</param>
    /// <param name="depth">The bits per sample.</param>
    internal static void Decode(Span<byte> samples, int depth)
    {
        if (depth == PsdHeader.WordDepth)
        {
            DecodeWords(samples);
            return;
        }

        // The 32-bit predictor runs across all four byte planes of the row.
        byte previous = 0;
        for (var index = 0; index < samples.Length; index++)
        {
            previous = unchecked((byte)(previous + samples[index]));
            samples[index] = previous;
        }
    }

    /// <summary>Restores the big-endian 16-bit samples using modulo-65536 addition.</summary>
    /// <param name="samples">The predicted 16-bit words, in place.</param>
    private static void DecodeWords(Span<byte> samples)
    {
        ushort previous = 0;
        for (var index = 0; index < samples.Length; index += sizeof(ushort))
        {
            var word = samples[index..];
            previous = unchecked((ushort)(previous + BinaryPrimitives.ReadUInt16BigEndian(word)));
            BinaryPrimitives.WriteUInt16BigEndian(word, previous);
        }
    }
}
