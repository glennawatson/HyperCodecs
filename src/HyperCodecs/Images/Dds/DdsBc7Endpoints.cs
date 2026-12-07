// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Dds;

/// <summary>Expands the endpoint fields of BC7 modes 0 through 7 to RGBA8.</summary>
internal static class DdsBc7Endpoints
{
    /// <summary>The largest number of endpoints in a block.</summary>
    internal const int MaximumEndpoints = 6;

    /// <summary>The byte index of alpha in an RGBA pixel.</summary>
    internal const int AlphaChannel = ImageSize.PixelBytes - 1;

    /// <summary>The number of bits per expanded component.</summary>
    internal const int ChannelBits = 8;

    /// <summary>Reads channel-major endpoints and appends the per-endpoint or shared P-bits.</summary>
    /// <param name="bits">The block cursor after mode, partition and selector fields.</param>
    /// <param name="mode">The endpoint layout.</param>
    /// <param name="endpoints">Space for the expanded RGBA8 endpoints.</param>
    internal static void Read(ref UInt128 bits, in DdsBc7Mode mode, Span<uint> endpoints)
    {
        Span<uint> parity = stackalloc uint[MaximumEndpoints];
        var count = endpoints.Length;
        var hasP = mode.EndpointsPerPBit != 0;
        var alphaStart = ((AlphaChannel * mode.ColorBits) + mode.AlphaBits) * count;
        ReadPBits(bits >> alphaStart, mode.EndpointsPerPBit, parity[..count]);

        ReadChannel(ref bits, endpoints, parity, mode.ColorBits, hasP, 0);
        ReadChannel(ref bits, endpoints, parity, mode.ColorBits, hasP, ChannelBits);
        ReadChannel(ref bits, endpoints, parity, mode.ColorBits, hasP, ChannelBits + ChannelBits);
        if (mode.AlphaBits != 0)
        {
            ReadChannel(ref bits, endpoints, parity, mode.AlphaBits, hasP, AlphaChannel * ChannelBits);
        }

        bits >>= hasP ? count / mode.EndpointsPerPBit : 0;
    }

    /// <summary>Expands P-bits to one slot per endpoint so all colour channels use the same mapping.</summary>
    /// <param name="bits">The block cursor at the first P-bit.</param>
    /// <param name="sharing">The number of endpoints sharing one bit, or zero when absent.</param>
    /// <param name="parity">One slot per endpoint.</param>
    private static void ReadPBits(UInt128 bits, int sharing, Span<uint> parity)
    {
        if (sharing == 0)
        {
            parity.Clear();
            return;
        }

        var packed = (uint)bits;
        for (var i = 0; i < parity.Length; i += sharing)
        {
            parity.Slice(i, sharing).Fill(packed & 1);
            packed >>= 1;
        }
    }

    /// <summary>Reads one channel and fills the low bits by replicating its most significant bits.</summary>
    /// <param name="bits">The block cursor at the start of the channel.</param>
    /// <param name="endpoints">The packed output endpoints.</param>
    /// <param name="parity">The expanded P-bits.</param>
    /// <param name="width">The component precision in the bitstream.</param>
    /// <param name="hasP">Whether to append a P-bit.</param>
    /// <param name="shift">The position of this channel in the output endpoint.</param>
    private static void ReadChannel(ref UInt128 bits, Span<uint> endpoints, ReadOnlySpan<uint> parity, int width, bool hasP, int shift)
    {
        var extra = hasP ? 1 : 0;
        var actualWidth = width + extra;
        for (var i = 0; i < endpoints.Length; i++)
        {
            var value = ((uint)DdsBc7Bits.Take(ref bits, width) << extra) | parity[i];
            var expanded = (value << (ChannelBits - actualWidth)) | (value >> ((actualWidth + actualWidth) - ChannelBits));
            endpoints[i] |= expanded << shift;
        }
    }
}
