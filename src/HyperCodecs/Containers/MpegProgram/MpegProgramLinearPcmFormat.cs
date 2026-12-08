// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Containers.MpegProgram;

/// <summary>The sound format in the header DVD-Video puts before the linear PCM of each packet of private stream 1.</summary>
/// <param name="BitsPerSample">The bits in each sample: 16, 20 or 24.</param>
/// <param name="SampleRate">The samples a second for each channel.</param>
/// <param name="Channels">The channels.</param>
internal readonly record struct MpegProgramLinearPcmFormat(int BitsPerSample, int SampleRate, int Channels)
{
    /// <summary>The bytes of the header: the sub-stream identifier, the frame count, the first access unit pointer, the frame flags, the format and the dynamic range.</summary>
    internal const int HeaderLength = 7;

    /// <summary>The bits in a sample of the first quantization.</summary>
    private const int Quantization16 = 16;

    /// <summary>The bits more in each step of the quantization code.</summary>
    private const int BitsPerQuantizationStep = 4;

    /// <summary>The sample rate of the first rate code.</summary>
    private const int Rate48000 = 48_000;

    /// <summary>The sample rate of the second rate code.</summary>
    private const int Rate96000 = 96_000;

    /// <summary>The offset of the format byte in the header.</summary>
    private const int FormatOffset = 5;

    /// <summary>The shift of the quantization code in the format byte.</summary>
    private const int QuantizationShift = 6;

    /// <summary>The shift of the sample rate code in the format byte.</summary>
    private const int RateShift = 4;

    /// <summary>The mask of the two bit quantization and rate codes.</summary>
    private const int CodeMask = 3;

    /// <summary>The mask of the channel count code, which is one less than the channels.</summary>
    private const int ChannelsMask = 7;

    /// <summary>The quantization code that is reserved.</summary>
    private const int ReservedQuantization = 3;

    /// <summary>Reads the format from a packet's header.</summary>
    /// <param name="header">The first bytes of the packet's payload, which start with the sub-stream identifier.</param>
    /// <param name="format">Receives the format.</param>
    /// <returns>Whether the header is whole and its codes are valid.</returns>
    internal static bool TryRead(ReadOnlySpan<byte> header, out MpegProgramLinearPcmFormat format)
    {
        format = default;
        if (header.Length < HeaderLength)
        {
            return false;
        }

        var code = header[FormatOffset];
        var quantization = (code >> QuantizationShift) & CodeMask;
        var rate = (code >> RateShift) & CodeMask;
        if (quantization == ReservedQuantization || rate > 1)
        {
            return false;
        }

        format = new(Quantization16 + (quantization * BitsPerQuantizationStep), rate == 0 ? Rate48000 : Rate96000, (code & ChannelsMask) + 1);
        return true;
    }
}
