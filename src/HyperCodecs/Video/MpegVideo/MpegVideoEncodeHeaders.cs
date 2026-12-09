// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;
using HyperCodecs.Bits;

namespace HyperCodecs.Video.MpegVideo;

/// <summary>Writes the MPEG sequence, group and picture headers of a progressive stream.</summary>
internal static class MpegVideoEncodeHeaders
{
    /// <summary>The largest total size of the sequence, extension, group and end headers.</summary>
    internal const int SequenceOverhead = 34;

    /// <summary>The number of distinct temporal reference values.</summary>
    internal const int TemporalCount = 1 << TemporalBits;

    /// <summary>The base header's size field width.</summary>
    private const int DimensionBits = 12;

    /// <summary>The low-bit count of the sequence's bitrate value.</summary>
    private const int BitRateBits = 18;

    /// <summary>The low-bit count of the video buffer size.</summary>
    private const int BufferBits = 10;

    /// <summary>The picture temporal-reference field width.</summary>
    private const int TemporalBits = 10;

    /// <summary>The MPEG start-code prefix, followed by an empty marker byte.</summary>
    private const uint Prefix = 0x00000100;

    /// <summary>Appends the sequence header and a closed group with starting time code zero.</summary>
    /// <param name="destination">Receives the headers.</param>
    /// <param name="layout">The profile, frame rate and sample grid of the sequence.</param>
    internal static void WriteSequence(IBufferWriter<byte> destination, in MpegVideoEncodeLayout layout)
    {
        const int AspectAndRateBits = 4;
        const int DisabledFlags = 3;
        const int SquareSamples = 1;
        var bits = new MostSignificantBitWriter(destination.GetSpan(SequenceOverhead));
        WriteStart(ref bits, MpegVideoStartCodes.Sequence);
        bits.Write((uint)layout.Sequence.Width, DimensionBits);
        bits.Write((uint)layout.Sequence.Height, DimensionBits);
        bits.Write(SquareSamples, AspectAndRateBits);
        bits.Write((uint)layout.Rate.Code, AspectAndRateBits);
        bits.Write((uint)layout.BitRateCode & ((1U << BitRateBits) - 1), BitRateBits);
        bits.Write(1, 1);
        bits.Write((uint)layout.Profile.BufferUnits & ((1U << BufferBits) - 1), BufferBits);
        bits.Write(0, DisabledFlags);
        if (layout.Sequence.Mpeg2)
        {
            WriteSequenceExtension(ref bits, layout);
        }

        WriteGroupHeader(ref bits, 0, layout.Rate);
        destination.Advance(bits.Complete());
    }

    /// <summary>Appends a closed group when the next encoded picture restarts its temporal reference.</summary>
    /// <param name="destination">Receives the group start code and time code.</param>
    /// <param name="pictureNumber">The absolute presentation index of the next picture.</param>
    /// <param name="rate">The sequence frame rate.</param>
    internal static void WriteGroup(IBufferWriter<byte> destination, int pictureNumber, MpegVideoEncodeRate rate)
    {
        const int GroupBytes = sizeof(uint) + sizeof(uint);
        var bits = new MostSignificantBitWriter(destination.GetSpan(GroupBytes));
        WriteGroupHeader(ref bits, pictureNumber, rate);
        destination.Advance(bits.Complete());
    }

    /// <summary>Writes an independent intra picture header and its MPEG-2 coding extension if needed.</summary>
    /// <param name="bits">The output writer at a byte boundary.</param>
    /// <param name="layout">The sequence's codec and chroma sampling.</param>
    /// <param name="temporalReference">The frame's temporal reference in the GOP, modulo 1024.</param>
    internal static void WritePicture(scoped ref MostSignificantBitWriter bits, in MpegVideoEncodeLayout layout, int temporalReference)
    {
        const int PictureTypeBits = 3;
        const int DelayBits = 16;
        WriteStart(ref bits, MpegVideoStartCodes.Picture);
        bits.Write((uint)temporalReference, TemporalBits);
        bits.Write((uint)MpegVideoPictureType.Intra, PictureTypeBits);
        bits.Write(ushort.MaxValue, DelayBits);
        bits.Write(0, 1);
        _ = bits.Complete();
        if (!layout.Sequence.Mpeg2)
        {
            return;
        }

        WritePictureExtension(ref bits, layout.Sequence.Chroma);
    }

    /// <summary>Appends a start code on a byte boundary.</summary>
    /// <param name="bits">The active bitstream writer.</param>
    /// <param name="marker">The start code's final byte.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void WriteStart(scoped ref MostSignificantBitWriter bits, byte marker) => bits.Write(Prefix | marker, sizeof(uint) * VideoFrame.ByteSampleBits);

    /// <summary>Appends the start code that terminates the video sequence.</summary>
    /// <param name="destination">Receives the final marker.</param>
    internal static void WriteEnd(IBufferWriter<byte> destination)
    {
        ReadOnlySpan<byte> end = [0x00, 0x00, 0x01, 0xB7];
        destination.Write(end);
    }

    /// <summary>Writes a closed group header with a non-drop time code.</summary>
    /// <param name="bits">The byte-aligned bit writer.</param>
    /// <param name="pictureNumber">The absolute presentation index of the first picture in the group.</param>
    /// <param name="rate">The frame rate from which to derive nominal time code ticks.</param>
    private static void WriteGroupHeader(scoped ref MostSignificantBitWriter bits, int pictureNumber, MpegVideoEncodeRate rate)
    {
        const int HourBits = 5;
        const int TimeFieldBits = 6;
        const int SecondsPerMinute = 60;
        const int MinutesPerHour = 60;
        const int HoursPerDay = 24;
        var nominalRate = (rate.Numerator + (rate.Denominator >> 1)) / rate.Denominator;
        var seconds = pictureNumber / nominalRate;
        var minutes = seconds / SecondsPerMinute;
        WriteStart(ref bits, MpegVideoStartCodes.Group);
        bits.Write(0, 1);
        bits.Write((uint)((minutes / MinutesPerHour) % HoursPerDay), HourBits);
        bits.Write((uint)(minutes % MinutesPerHour), TimeFieldBits);
        bits.Write(1, 1);
        bits.Write((uint)(seconds % SecondsPerMinute), TimeFieldBits);
        bits.Write((uint)(pictureNumber % nominalRate), TimeFieldBits);
        bits.Write(1, 1);
        bits.Write(0, 1);
    }

    /// <summary>Writes a progressive MPEG-2 extension with an unmodified base frame rate.</summary>
    /// <param name="bits">The active sequence buffer.</param>
    /// <param name="layout">The exact profile and video buffer parameters.</param>
    private static void WriteSequenceExtension(scoped ref MostSignificantBitWriter bits, in MpegVideoEncodeLayout layout)
    {
        const int ChromaBits = 2;
        const int SizeExtensionBits = 4;
        const int BitRateExtensionBits = 12;
        const int FrameRateExtensionBits = 7;
        WriteStart(ref bits, MpegVideoStartCodes.Extension);
        bits.Write(MpegVideoHeaders.SequenceExtension, MpegVideoHeaders.ExtensionBits);
        bits.Write(layout.Profile.Code, VideoFrame.ByteSampleBits);
        bits.Write(1, 1);
        bits.Write((uint)layout.Sequence.Chroma, ChromaBits);
        bits.Write(0, SizeExtensionBits);
        bits.Write((uint)(layout.BitRateCode >> BitRateBits), BitRateExtensionBits);
        bits.Write(1, 1);
        bits.Write((uint)(layout.Profile.BufferUnits >> BufferBits), VideoFrame.ByteSampleBits);
        bits.Write(1, 1);
        bits.Write(0, FrameRateExtensionBits);
    }

    /// <summary>Writes frame-based transform flags with linear quantization and normal scan order.</summary>
    /// <param name="bits">The byte-aligned picture writer.</param>
    /// <param name="chroma">The picture's chroma sampling.</param>
    private static void WritePictureExtension(scoped ref MostSignificantBitWriter bits, int chroma)
    {
        const uint FrameWithNoMotion = 0x8FFFF3;
        const int InitialBits = 24;
        const uint FrameDiscreteCosineTransform = 0x40;
        const uint ProgressiveFrame = 0x80;
        WriteStart(ref bits, MpegVideoStartCodes.Extension);
        bits.Write(FrameWithNoMotion, InitialBits);
        bits.Write(FrameDiscreteCosineTransform | (chroma == ChromaSampling.Yuv420 ? 1U : 0U), VideoFrame.ByteSampleBits);
        bits.Write(ProgressiveFrame, VideoFrame.ByteSampleBits);
    }
}
