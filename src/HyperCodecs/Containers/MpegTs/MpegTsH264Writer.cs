// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;

namespace HyperCodecs.Containers.MpegTs;

/// <summary>Multiplexes one Annex B H.264 video stream into 188-byte MPEG transport packets.</summary>
/// <remarks>The caller supplies decoder-compliant input timing and packet delivery. This writer does not pace output or model decoder buffers.</remarks>
[System.Diagnostics.DebuggerDisplay("MpegTsAvcWriter: {Destination}")]
public sealed class MpegTsH264Writer
{
    /// <summary>The number of 27 MHz clock ticks in the 100 ms limit in H.222.0 §2.7.2.</summary>
    private const long MaximumProgramClockReferenceInterval = 2_700_000;

    /// <summary>The smallest Annex B input with a delimiter and a subsequent network abstraction layer unit.</summary>
    private const int MinimumAccessUnitLength = 11;

    /// <summary>The offset of the access unit delimiter's RBSP byte.</summary>
    private const int DelimiterPayloadOffset = 5;

    /// <summary>The delimiter's rbsp_stop_one_bit followed by four zero bits.</summary>
    private const byte DelimiterTrailingBits = 0x10;

    /// <summary>Masks the delimiter's three-bit primary picture type.</summary>
    private const byte DelimiterTrailingMask = 0x1F;

    /// <summary>Initializes a new instance of the <see cref="MpegTsH264Writer"/> class.</summary>
    /// <param name="destination">The destination. It remains owned by the caller.</param>
    /// <exception cref="ArgumentNullException">The destination is null.</exception>
    public MpegTsH264Writer(IBufferWriter<byte> destination)
    {
        ArgumentNullException.ThrowIfNull(destination);
        Destination = destination;
    }

    /// <summary>Gets the caller-owned destination.</summary>
    private IBufferWriter<byte> Destination { get; }

    /// <summary>Gets or sets the next video continuity counter.</summary>
    private int VideoContinuity { get; set; }

    /// <summary>Gets or sets the next continuity counter shared by the equally frequent program association table and program map table.</summary>
    private int TableContinuity { get; set; }

    /// <summary>Gets or sets the last program clock reference, or -1 before the first access unit.</summary>
    private long PreviousClock { get; set; } = -1;

    /// <summary>Gets or sets the last program clock reference at which the tables were emitted.</summary>
    private long PreviousTableClock { get; set; } = -1;

    /// <summary>Gets or sets the last decoding time.</summary>
    private long PreviousDecodingTime { get; set; }

    /// <summary>Gets or sets whether a write is active or stopped midway through.</summary>
    private bool IncompleteWrite { get; set; }

    /// <summary>Appends one complete access unit without modifying the supplied video bytes.</summary>
    /// <param name="annexB">An ordinary H.264 access unit starting with a four-byte start code and an access unit delimiter, with required parameter sets in band.</param>
    /// <param name="timing">Nonnegative clock readings before 33-bit wrapping. program clock references must increase by at most 100 ms, and decoding timestamp cannot go backwards.</param>
    /// <param name="cancellationToken">Cancels writing. If cancellation interrupts output, this writer cannot be used again.</param>
    /// <exception cref="ArgumentException">The access unit lacks the required leading delimiter.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The access unit is too short, or its timing is out of range.</exception>
    /// <exception cref="InvalidOperationException">This writer is in use or its previous write was interrupted.</exception>
    /// <exception cref="OperationCanceledException">The request was cancelled.</exception>
    public void WriteAccessUnit(ReadOnlySpan<byte> annexB, MpegTsH264Timing timing, CancellationToken cancellationToken)
    {
        if (IncompleteWrite)
        {
            throw new InvalidOperationException("The transport stream writer is in use or its previous write was interrupted.");
        }

        cancellationToken.ThrowIfCancellationRequested();
        CheckDelimiter(annexB);
        CheckTiming(timing);

        IncompleteWrite = true;
        var clock = timing.ProgramClockReference;
        if (PreviousTableClock < 0 || clock - PreviousTableClock >= MaximumProgramClockReferenceInterval)
        {
            MpegTsProgramTables.Write(Destination, TableContinuity);
            TableContinuity = MpegTsPackets.NextContinuity(TableContinuity);
            PreviousTableClock = clock;
        }

        VideoContinuity = MpegTsPackets.WriteAccessUnit(annexB, timing, VideoContinuity, Destination, cancellationToken);
        PreviousClock = clock;
        PreviousDecodingTime = timing.DecodingTimestamp;
        IncompleteWrite = false;
    }

    /// <summary>Checks the first network abstraction layer unit required by H.222.0 §2.14.1.</summary>
    /// <param name="annexB">The complete access unit.</param>
    /// <exception cref="ArgumentException">The access unit delimiter is missing or malformed.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The access unit is too short.</exception>
    private static void CheckDelimiter(ReadOnlySpan<byte> annexB)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(annexB.Length, MinimumAccessUnitLength, nameof(annexB));
        ReadOnlySpan<byte> delimiter = [0x00, 0x00, 0x00, 0x01, 0x09];
        if (!annexB.StartsWith(delimiter) || (annexB[DelimiterPayloadOffset] & DelimiterTrailingMask) != DelimiterTrailingBits)
        {
            throw new ArgumentException("An Annex B access unit must start with a four-byte start code and a valid access unit delimiter.", nameof(annexB));
        }
    }

    /// <summary>Checks the time ordering and bounds the interval between program clock references.</summary>
    /// <param name="timing">Absolute timestamps for this access unit.</param>
    /// <exception cref="ArgumentOutOfRangeException">The clock readings are out of range.</exception>
    private void CheckTiming(MpegTsH264Timing timing)
    {
        var (presentation, decoding, clock) = timing;
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(clock, PreviousClock, nameof(timing));
        ArgumentOutOfRangeException.ThrowIfLessThan(decoding, PreviousDecodingTime, nameof(timing));
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(decoding, clock / MpegTsPackets.ClockRatio, nameof(timing));
        ArgumentOutOfRangeException.ThrowIfLessThan(presentation, decoding, nameof(timing));
        if (PreviousClock >= 0)
        {
            ArgumentOutOfRangeException.ThrowIfGreaterThan(clock - PreviousClock, MaximumProgramClockReferenceInterval, nameof(timing));
        }
    }
}
