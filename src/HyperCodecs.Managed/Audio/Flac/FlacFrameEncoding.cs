// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using HyperCodecs.Bits;
using HyperCodecs.Checksums;

namespace HyperCodecs.Flac;

/// <summary>Plans and writes complete native FLAC frames into caller-owned storage.</summary>
internal static class FlacFrameEncoding
{
    /// <summary>The highest number of independent audio channels.</summary>
    private const int MaximumChannels = 8;

    /// <summary>The assignment code for left and side.</summary>
    private const int LeftSide = MaximumChannels;

    /// <summary>The assignment code for side and right.</summary>
    private const int SideRight = LeftSide + 1;

    /// <summary>The assignment code for mid and side.</summary>
    private const int MidSide = SideRight + 1;

    /// <summary>The channel depth whose stereo difference does not fit in an int.</summary>
    private const int FullDepth = 32;

    /// <summary>The maximum size of the frame footer.</summary>
    private const int FooterBytes = sizeof(ushort);

    /// <summary>The number of bits in a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>Writes every frame using caller storage and one reusable interleaving buffer if needed.</summary>
    /// <param name="samples">The validated PCM input.</param>
    /// <param name="format">The fixed stream format.</param>
    /// <param name="destination">The native FLAC writer.</param>
    /// <param name="cancellationToken">Cancels before each frame is published.</param>
    internal static void WriteFrames(ReadOnlySpan<int> samples, FlacEncodingFormat format, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        var stereo = format.Channels == FlacChannelEncoding.Stereo && format.BitsPerSample < FullDepth;
        var planeCount = stereo ? FlacChannelEncoding.StereoPlanes : format.Channels;
        var buffer = planeCount > 1 ? ArrayPool<int>.Shared.Rent(planeCount * format.BlockSize) : null;
        try
        {
            WriteBlocks(samples, format, buffer, destination, cancellationToken);
        }
        finally
        {
            if (buffer is not null)
            {
                ArrayPool<int>.Shared.Return(buffer);
            }
        }
    }

    /// <summary>Plans each frame independently, including the shorter final block.</summary>
    /// <param name="samples">The remaining input samples.</param>
    /// <param name="format">The fixed stream format.</param>
    /// <param name="buffer">The channel-plane buffer, or null for a mono stream.</param>
    /// <param name="destination">The native FLAC writer.</param>
    /// <param name="cancellationToken">Cancels frame planning and writing.</param>
    private static void WriteBlocks(ReadOnlySpan<int> samples, FlacEncodingFormat format, int[]? buffer, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        Span<FlacSubframePlan> plans = stackalloc FlacSubframePlan[MaximumChannels];
        var blockSamples = format.BlockSize * format.Channels;
        var stereo = format.Channels == FlacChannelEncoding.Stereo && format.BitsPerSample < FullDepth;
        var number = 0U;
        while (!samples.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var length = Math.Min(blockSamples, samples.Length);
            var size = length / format.Channels;
            var source = samples[..length];
            if (buffer is not null)
            {
                FlacChannelEncoding.Gather(source, buffer, format.Channels, size, stereo);
                source = buffer;
            }

            var assignment = PlanChannels(source, format, size, stereo, plans);
            WriteFrame(source, format, new(size, assignment, number), plans, destination, cancellationToken);
            number++;
            samples = samples[length..];
        }
    }

    /// <summary>Picks the smallest independent or decorrelated representation for the channel data.</summary>
    /// <param name="planes">Contiguous original channel and candidate stereo planes.</param>
    /// <param name="format">The original PCM format.</param>
    /// <param name="size">The samples in each plane.</param>
    /// <param name="stereo">Whether the decorrelated representations were prepared.</param>
    /// <param name="plans">Receives the subframe plans for each candidate plane.</param>
    /// <returns>The selected FLAC channel assignment.</returns>
    private static int PlanChannels(ReadOnlySpan<int> planes, FlacEncodingFormat format, int size, bool stereo, Span<FlacSubframePlan> plans)
    {
        var count = stereo ? FlacChannelEncoding.StereoPlanes : format.Channels;
        for (var channel = 0; channel < count; channel++)
        {
            var depth = format.BitsPerSample + (stereo && channel == FlacChannelEncoding.SidePlane ? 1 : 0);
            plans[channel] = FlacSubframeEncoding.Choose(planes.Slice(channel * size, size), depth);
        }

        return stereo ? SelectStereo(plans) : format.Channels - 1;
    }

    /// <summary>Considers independent stereo and all three decorrelated pairs.</summary>
    /// <param name="plans">The left, right, side and mid subframe plans, in that order.</param>
    /// <returns>The smallest frame assignment.</returns>
    private static int SelectStereo(ReadOnlySpan<FlacSubframePlan> plans)
    {
        var choice = 1;
        var cost = plans[0].Bits + plans[1].Bits;
        var side = plans[FlacChannelEncoding.SidePlane].Bits;
        if (plans[0].Bits + side < cost)
        {
            choice = LeftSide;
            cost = plans[0].Bits + side;
        }

        if (plans[1].Bits + side < cost)
        {
            choice = SideRight;
            cost = plans[1].Bits + side;
        }

        return plans[FlacChannelEncoding.MidPlane].Bits + side < cost ? MidSide : choice;
    }

    /// <summary>Writes a planned frame and its required footer CRC before advancing the writer.</summary>
    /// <param name="planes">Contiguous original and alternative channel planes.</param>
    /// <param name="format">The stream format.</param>
    /// <param name="layout">The frame's assignment, size and number.</param>
    /// <param name="plans">The subframe plans selected during analysis.</param>
    /// <param name="destination">The native FLAC writer.</param>
    /// <param name="cancellationToken">Cancels before frame publication.</param>
    private static void WriteFrame(
        ReadOnlySpan<int> planes,
        FlacEncodingFormat format,
        FlacFrameLayout layout,
        ReadOnlySpan<FlacSubframePlan> plans,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken)
    {
        var bits = 0;
        for (var channel = 0; channel < format.Channels; channel++)
        {
            bits += plans[GetPlane(layout.Assignment, channel)].Bits;
        }

        var capacity = FlacFrameHeader.MaximumLength + ((bits + ByteBits - 1) / ByteBits) + FooterBytes;
        var encoded = destination.GetSpan(capacity);
        var prefix = FlacWriteHeaders.WriteFrameHeader(encoded, format, layout.Size, layout.Assignment, layout.Number);
        var writer = new MostSignificantBitWriter(encoded[prefix..]);
        for (var channel = 0; channel < format.Channels; channel++)
        {
            var plane = GetPlane(layout.Assignment, channel);
            var depth = format.BitsPerSample + (layout.Assignment >= LeftSide && plane == FlacChannelEncoding.SidePlane ? 1 : 0);
            FlacSubframeEncoding.Write(ref writer, planes.Slice(plane * layout.Size, layout.Size), depth, in plans[plane]);
        }

        var length = prefix + writer.Complete();
        BinaryPrimitives.WriteUInt16BigEndian(encoded[length..], CyclicRedundancyCheck16.Compute(encoded[..length]));
        cancellationToken.ThrowIfCancellationRequested();
        destination.Advance(length + FooterBytes);
    }

    /// <summary>Maps a frame channel to the selected input plane.</summary>
    /// <param name="assignment">The chosen FLAC channel assignment.</param>
    /// <param name="channel">The channel ordinal within the frame.</param>
    /// <returns>The plane ordinal in the candidate storage.</returns>
    private static int GetPlane(int assignment, int channel)
    {
        ReadOnlySpan<byte> stereoOrder = [0, FlacChannelEncoding.SidePlane, FlacChannelEncoding.SidePlane, 1, FlacChannelEncoding.MidPlane, FlacChannelEncoding.SidePlane];
        return assignment < LeftSide ? channel : stereoOrder[((assignment - LeftSide) * FlacChannelEncoding.Stereo) + channel];
    }
}
