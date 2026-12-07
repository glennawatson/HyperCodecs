// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;

namespace HyperCodecs.Audio;

/// <summary>Checks storage relationships for PCM16 conversions.</summary>
internal static class LinearPcmBuffer
{
    /// <summary>Checks overlap even when the PCM span is too large to reinterpret as one byte span.</summary>
    /// <param name="samples">The signed PCM buffer.</param>
    /// <param name="data">The encoded bytes.</param>
    /// <returns>Whether the buffers share storage.</returns>
    internal static bool Overlaps(ReadOnlySpan<short> samples, ReadOnlySpan<byte> data)
    {
        const int Limit = int.MaxValue / sizeof(short);
        while (samples.Length > Limit)
        {
            if (MemoryMarshal.AsBytes(samples[..Limit]).Overlaps(data))
            {
                return true;
            }

            samples = samples[Limit..];
        }

        return MemoryMarshal.AsBytes(samples).Overlaps(data);
    }
}
