// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H264;

/// <summary>Reads the macroblocks of a CABAC slice, whatever its type.</summary>
internal static class H264ContextAdaptiveBinaryArithmeticCodingSliceLoop
{
    /// <summary>Decodes the macroblocks of a slice.</summary>
    /// <typeparam name="TDecoder">The decoder of the slice's macroblocks.</typeparam>
    /// <param name="decoder">The decoder that reads and reconstructs the macroblocks.</param>
    /// <param name="picture">The picture being decoded.</param>
    /// <param name="start">What the context states are initialised from.</param>
    /// <param name="rawByteSequencePayload">The payload of the slice's NAL unit.</param>
    /// <param name="dataBit">The bit index where the slice data starts (before the alignment bits).</param>
    /// <param name="firstMacroblock">The address of the slice's first macroblock.</param>
    /// <exception cref="InvalidDataException">The slice data is damaged.</exception>
    internal static void Run<TDecoder>(
        TDecoder decoder,
        H264Picture picture,
        H264ContextAdaptiveBinaryArithmeticCodingSliceStart start,
        ReadOnlySpan<byte> rawByteSequencePayload,
        long dataBit,
        int firstMacroblock)
        where TDecoder : class, IH264ContextAdaptiveBinaryArithmeticCodingMacroblocks
    {
        H264ContextAdaptiveBinaryArithmeticCodingContexts.Initialize(start.Contexts, start.IsIntra, start.InitialisationIndicator, start.Quantiser);
        var engine = new CabacEngine(rawByteSequencePayload, (dataBit + H264Layout.SampleBits - 1) / H264Layout.SampleBits * H264Layout.SampleBits, start.Contexts);
        var total = picture.MacroblockWidth * picture.MacroblockHeight;
        var address = firstMacroblock;
        do
        {
            if (address >= total)
            {
                throw new InvalidDataException("An H.264 slice has more macroblocks than the picture.");
            }

            decoder.DecodeMacroblock(ref engine, rawByteSequencePayload, address);
            H264Deblocking.MacroblockDecoded(picture, address);
            address++;
        }
        while (engine.DecodeTerminate() == 0 && !engine.IsOverrun);
        if (engine.IsOverrun)
        {
            throw new InvalidDataException("An H.264 slice is cut short.");
        }
    }
}
