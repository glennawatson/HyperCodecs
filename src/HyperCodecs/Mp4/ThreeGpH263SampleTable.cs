// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;

namespace HyperCodecs.Mp4;

/// <summary>Writes a 3GP H.263 sample description and the index of one contiguous video chunk.</summary>
internal static class ThreeGpH263SampleTable
{
    /// <summary>The full box flags and entry count at the start of a list.</summary>
    private const int CountedHeaderBytes = Mp4Boxes.FullBoxSize + sizeof(uint);

    /// <summary>The fields in one visual sample entry before the decoder box.</summary>
    private const int VisualEntryBytes = 78;

    /// <summary>The vendor, decoder version, level and profile fields in the decoder box.</summary>
    private const int DecoderPayloadBytes = sizeof(uint) + (sizeof(byte) * 3);

    /// <summary>The sample entry size, including the visual fields and decoder box.</summary>
    private const int SampleEntryBytes = Mp4Boxes.HeaderSize + VisualEntryBytes + Mp4Boxes.HeaderSize + DecoderPayloadBytes;

    /// <summary>The payload of the sample description with one entry.</summary>
    private const int DescriptionPayloadBytes = CountedHeaderBytes + SampleEntryBytes;

    /// <summary>The payload for one sample-to-chunk mapping.</summary>
    private const int ChunkMapPayloadBytes = CountedHeaderBytes + (sizeof(uint) * 3);

    /// <summary>The two fields per decoding time run.</summary>
    private const int TimingEntryBytes = sizeof(uint) * 2;

    /// <summary>The sample-size payload fields before any individual sizes.</summary>
    private const int SizeHeaderBytes = CountedHeaderBytes + sizeof(uint);

    /// <summary>The number of size entries written in one request for an output span.</summary>
    private const int SizeBatchEntries = 256;

    /// <summary>The bit position of the integer part in 16.16 fixed-point values.</summary>
    private const int ResolutionShift = 16;

    /// <summary>Measures the payload of the sample table, including the required nested boxes.</summary>
    /// <param name="statistics">The measured sample counts.</param>
    /// <param name="wideOffset">Whether to write a 64-bit chunk offset.</param>
    /// <returns>The sample table payload size.</returns>
    internal static ulong Measure(in ThreeGpSampleStatistics statistics, bool wideOffset) =>
        Mp4BoxOutput.Size(DescriptionPayloadBytes)
        + Mp4BoxOutput.Size(TimingPayloadBytes(statistics.TimingRuns))
        + Mp4BoxOutput.Size(ChunkMapPayloadBytes)
        + Mp4BoxOutput.Size(SizePayloadBytes(in statistics))
        + Mp4BoxOutput.Size((uint)OffsetPayloadBytes(wideOffset))
        + (statistics.SyncCount == statistics.Count ? 0 : Mp4BoxOutput.Size(SyncPayloadBytes(statistics.SyncCount)));

    /// <summary>Writes the sample description, sizes, decoding time runs, chunk map and sync sample indices.</summary>
    /// <param name="destination">The output for the sample table.</param>
    /// <param name="track">The H.263 picture dimensions and decoder configuration.</param>
    /// <param name="samples">The samples in decode order.</param>
    /// <param name="statistics">The measured sample counts.</param>
    /// <param name="layout">The layout used for the file's chunk offset.</param>
    /// <param name="cancellationToken">Cancels sample table emission.</param>
    internal static void Write(
        IBufferWriter<byte> destination,
        in H263ThreeGpTrack track,
        ReadOnlySpan<H263ThreeGpSample> samples,
        in ThreeGpSampleStatistics statistics,
        in ThreeGpMovieLayout layout,
        CancellationToken cancellationToken)
    {
        WriteDescription(destination, in track);
        WriteTiming(destination, samples, statistics.TimingRuns, cancellationToken);
        WriteChunkMap(destination, statistics.Count);
        WriteSampleSizes(destination, samples, in statistics, cancellationToken);
        WriteChunkOffset(destination, in layout);
        if (statistics.SyncCount != statistics.Count)
        {
            WriteSyncSamples(destination, samples, statistics.SyncCount, cancellationToken);
        }
    }

    /// <summary>Writes the visual H.263 sample entry and its required decoder information.</summary>
    /// <param name="destination">The output for the sample description.</param>
    /// <param name="track">The coded dimensions and H.263 profile and level.</param>
    private static void WriteDescription(IBufferWriter<byte> destination, in H263ThreeGpTrack track)
    {
        const int DecoderLevelOffset = Mp4Boxes.HeaderSize + sizeof(uint) + sizeof(byte);
        var description = Mp4BoxOutput.BeginFixedBox(destination, Mp4Boxes.Stsd, DescriptionPayloadBytes);
        BinaryPrimitives.WriteUInt32BigEndian(description[Mp4Boxes.FullBoxSize..], 1);
        var entry = description[CountedHeaderBytes..];
        BinaryPrimitives.WriteUInt32BigEndian(entry, SampleEntryBytes);
        "s263"u8.CopyTo(entry[sizeof(uint)..]);
        WriteVisualFields(entry[Mp4Boxes.HeaderSize..], in track);

        var decoder = entry[(Mp4Boxes.HeaderSize + VisualEntryBytes)..];
        BinaryPrimitives.WriteUInt32BigEndian(decoder, Mp4Boxes.HeaderSize + DecoderPayloadBytes);
        "d263"u8.CopyTo(decoder[sizeof(uint)..]);
        decoder[DecoderLevelOffset] = track.Level;
        decoder[DecoderLevelOffset + 1] = track.Profile;
        destination.Advance(Mp4Boxes.HeaderSize + description.Length);
    }

    /// <summary>Writes the nonzero 3GP visual sample entry fields.</summary>
    /// <param name="entry">The zeroed bytes of the visual entry following its box header.</param>
    /// <param name="track">The coded picture dimensions.</param>
    private static void WriteVisualFields(Span<byte> entry, in H263ThreeGpTrack track)
    {
        const int DataReferenceOffset = 6;
        const int WidthOffset = 24;
        const int HeightOffset = WidthOffset + sizeof(ushort);
        const int HorizontalResolutionOffset = 28;
        const int VerticalResolutionOffset = HorizontalResolutionOffset + sizeof(uint);
        const int FrameCountOffset = 40;
        const int DepthOffset = VisualEntryBytes - sizeof(uint);
        const int DisplayResolution = 72 << ResolutionShift;
        const ushort Depth = 24;
        BinaryPrimitives.WriteUInt16BigEndian(entry[DataReferenceOffset..], 1);
        BinaryPrimitives.WriteUInt16BigEndian(entry[WidthOffset..], (ushort)track.Width);
        BinaryPrimitives.WriteUInt16BigEndian(entry[HeightOffset..], (ushort)track.Height);
        BinaryPrimitives.WriteUInt32BigEndian(entry[HorizontalResolutionOffset..], DisplayResolution);
        BinaryPrimitives.WriteUInt32BigEndian(entry[VerticalResolutionOffset..], DisplayResolution);
        BinaryPrimitives.WriteUInt16BigEndian(entry[FrameCountOffset..], 1);
        BinaryPrimitives.WriteUInt16BigEndian(entry[DepthOffset..], Depth);
        BinaryPrimitives.WriteInt16BigEndian(entry[(DepthOffset + sizeof(ushort))..], -1);
    }

    /// <summary>Writes decoding time runs without building a separate run table.</summary>
    /// <param name="destination">The output for the timing box.</param>
    /// <param name="samples">The samples in decode order.</param>
    /// <param name="runCount">The already measured number of runs.</param>
    /// <param name="cancellationToken">Cancels writing the table.</param>
    private static void WriteTiming(IBufferWriter<byte> destination, ReadOnlySpan<H263ThreeGpSample> samples, int runCount, CancellationToken cancellationToken)
    {
        WriteCountedHeader(destination, Mp4Boxes.Stts, TimingPayloadBytes(runCount), runCount);
        var duration = samples[0].Duration;
        if (runCount == 1)
        {
            WriteTimingRun(destination, samples.Length, duration);
            return;
        }

        var first = 0;
        for (var index = 1; index < samples.Length; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (samples[index].Duration == duration)
            {
                continue;
            }

            WriteTimingRun(destination, index - first, duration);
            first = index;
            duration = samples[index].Duration;
        }

        WriteTimingRun(destination, samples.Length - first, duration);
    }

    /// <summary>Writes the duration and sample count of one timing run.</summary>
    /// <param name="destination">The output for the timing box.</param>
    /// <param name="count">The number of samples with this duration.</param>
    /// <param name="duration">The duration of one sample in the media clock.</param>
    private static void WriteTimingRun(IBufferWriter<byte> destination, int count, uint duration)
    {
        var entry = destination.GetSpan(TimingEntryBytes);
        BinaryPrimitives.WriteUInt32BigEndian(entry, (uint)count);
        BinaryPrimitives.WriteUInt32BigEndian(entry[sizeof(uint)..], duration);
        destination.Advance(TimingEntryBytes);
    }

    /// <summary>Writes one sample-to-chunk mapping for all media data.</summary>
    /// <param name="destination">The output for the sample-to-chunk box.</param>
    /// <param name="sampleCount">The number of samples in the chunk.</param>
    private static void WriteChunkMap(IBufferWriter<byte> destination, int sampleCount)
    {
        var payload = Mp4BoxOutput.BeginFixedBox(destination, Mp4Boxes.Stsc, ChunkMapPayloadBytes);
        BinaryPrimitives.WriteUInt32BigEndian(payload[Mp4Boxes.FullBoxSize..], 1);
        var entry = payload[CountedHeaderBytes..];
        BinaryPrimitives.WriteUInt32BigEndian(entry, 1);
        BinaryPrimitives.WriteUInt32BigEndian(entry[sizeof(uint)..], (uint)sampleCount);
        BinaryPrimitives.WriteUInt32BigEndian(entry[sizeof(ulong)..], 1);
        destination.Advance(Mp4Boxes.HeaderSize + payload.Length);
    }

    /// <summary>Writes the sample size table, using a single common size when available.</summary>
    /// <param name="destination">The output for the sample size box.</param>
    /// <param name="samples">The samples in decode order.</param>
    /// <param name="statistics">The sample count and common size.</param>
    /// <param name="cancellationToken">Cancels writing the table.</param>
    private static void WriteSampleSizes(
        IBufferWriter<byte> destination,
        ReadOnlySpan<H263ThreeGpSample> samples,
        in ThreeGpSampleStatistics statistics,
        CancellationToken cancellationToken)
    {
        Mp4BoxOutput.WriteHeader(destination, Mp4Boxes.Stsz, SizePayloadBytes(in statistics));
        var header = destination.GetSpan(SizeHeaderBytes);
        BinaryPrimitives.WriteUInt32BigEndian(header, 0);
        BinaryPrimitives.WriteUInt32BigEndian(header[Mp4Boxes.FullBoxSize..], (uint)statistics.UniformSize);
        BinaryPrimitives.WriteUInt32BigEndian(header[CountedHeaderBytes..], (uint)statistics.Count);
        destination.Advance(SizeHeaderBytes);
        if (statistics.UniformSize == 0)
        {
            WriteVariableSizes(destination, samples, cancellationToken);
        }
    }

    /// <summary>Writes variable sample sizes in small batches directly to the output.</summary>
    /// <param name="destination">The output for the sample size box.</param>
    /// <param name="samples">The samples in decode order.</param>
    /// <param name="cancellationToken">Cancels writing the table.</param>
    private static void WriteVariableSizes(IBufferWriter<byte> destination, ReadOnlySpan<H263ThreeGpSample> samples, CancellationToken cancellationToken)
    {
        while (!samples.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var count = Math.Min(samples.Length, SizeBatchEntries);
            var bytes = destination.GetSpan(count * sizeof(uint));
            for (var index = 0; index < count; index++)
            {
                BinaryPrimitives.WriteUInt32BigEndian(bytes[(index * sizeof(uint))..], (uint)samples[index].Data.Length);
            }

            destination.Advance(count * sizeof(uint));
            samples = samples[count..];
        }
    }

    /// <summary>Writes the absolute offset of the only media chunk.</summary>
    /// <param name="destination">The output for the offset box.</param>
    /// <param name="layout">The offset and its selected integer width.</param>
    private static void WriteChunkOffset(IBufferWriter<byte> destination, in ThreeGpMovieLayout layout)
    {
        var type = layout.WideOffset ? Mp4Boxes.Co64 : Mp4Boxes.Stco;
        var payload = Mp4BoxOutput.BeginFixedBox(destination, type, OffsetPayloadBytes(layout.WideOffset));
        BinaryPrimitives.WriteUInt32BigEndian(payload[Mp4Boxes.FullBoxSize..], 1);
        if (layout.WideOffset)
        {
            BinaryPrimitives.WriteUInt64BigEndian(payload[CountedHeaderBytes..], layout.ChunkOffset);
        }
        else
        {
            BinaryPrimitives.WriteUInt32BigEndian(payload[CountedHeaderBytes..], (uint)layout.ChunkOffset);
        }

        destination.Advance(Mp4Boxes.HeaderSize + payload.Length);
    }

    /// <summary>Writes the one-based indices of independently decodable samples.</summary>
    /// <param name="destination">The output for the sync sample box.</param>
    /// <param name="samples">The samples in decode order.</param>
    /// <param name="syncCount">The number of sync samples.</param>
    /// <param name="cancellationToken">Cancels writing the table.</param>
    private static void WriteSyncSamples(IBufferWriter<byte> destination, ReadOnlySpan<H263ThreeGpSample> samples, int syncCount, CancellationToken cancellationToken)
    {
        WriteCountedHeader(destination, Mp4Boxes.Stss, SyncPayloadBytes(syncCount), syncCount);
        for (var index = 0; index < samples.Length; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!samples[index].IsSync)
            {
                continue;
            }

            BinaryPrimitives.WriteUInt32BigEndian(destination.GetSpan(sizeof(uint)), (uint)index + 1);
            destination.Advance(sizeof(uint));
        }
    }

    /// <summary>Writes a full-box header followed by the entry count.</summary>
    /// <param name="destination">The output for the file.</param>
    /// <param name="type">The box type.</param>
    /// <param name="payloadBytes">The total bytes after the box header.</param>
    /// <param name="count">The number of entries that follow.</param>
    private static void WriteCountedHeader(IBufferWriter<byte> destination, uint type, ulong payloadBytes, int count)
    {
        Mp4BoxOutput.WriteHeader(destination, type, payloadBytes);
        var header = destination.GetSpan(CountedHeaderBytes);
        BinaryPrimitives.WriteUInt32BigEndian(header, 0);
        BinaryPrimitives.WriteUInt32BigEndian(header[Mp4Boxes.FullBoxSize..], (uint)count);
        destination.Advance(CountedHeaderBytes);
    }

    /// <summary>Measures the payload including all duration runs.</summary>
    /// <param name="runs">The number of runs.</param>
    /// <returns>The timing box payload size.</returns>
    private static ulong TimingPayloadBytes(int runs) => CountedHeaderBytes + ((ulong)runs * TimingEntryBytes);

    /// <summary>Measures the sample size payload.</summary>
    /// <param name="statistics">The sample count and common size.</param>
    /// <returns>The sample size box payload size.</returns>
    private static ulong SizePayloadBytes(in ThreeGpSampleStatistics statistics) =>
        SizeHeaderBytes + (statistics.UniformSize == 0 ? (ulong)statistics.Count * sizeof(uint) : 0);

    /// <summary>Measures the offset payload.</summary>
    /// <param name="wideOffset">Whether the offset is stored as 64 bits.</param>
    /// <returns>The chunk offset box payload size.</returns>
    private static int OffsetPayloadBytes(bool wideOffset) => CountedHeaderBytes + (wideOffset ? sizeof(ulong) : sizeof(uint));

    /// <summary>Measures the sync sample payload.</summary>
    /// <param name="count">The number of sync samples.</param>
    /// <returns>The sync sample box payload size.</returns>
    private static ulong SyncPayloadBytes(int count) => CountedHeaderBytes + ((ulong)count * sizeof(uint));
}
