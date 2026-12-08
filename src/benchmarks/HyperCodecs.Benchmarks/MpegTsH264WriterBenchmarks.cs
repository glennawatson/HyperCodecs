// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Containers.MpegTs;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures small packetized elementary stream payloads and larger video frames using a warmed destination.</summary>
public class MpegTsH264WriterBenchmarks
{
    /// <summary>A small access unit with short-packet stuffing.</summary>
    private const int ShortPayload = 82;

    /// <summary>An access unit fitting in the declared 16-bit packetized elementary stream length.</summary>
    private const int MediumPayload = 32_768;

    /// <summary>A video access unit large enough to need an unspecified packetized elementary stream length.</summary>
    private const int LargePayload = 1_048_576;

    /// <summary>The frame interval for 30 fps in the 90 kHz clock.</summary>
    private const int TimestampStep = 3_000;

    /// <summary>The lead time between arrival and decoding in 90 kHz ticks.</summary>
    private const int DecoderDelay = 9_000;

    /// <summary>The number of 27 MHz program clock reference ticks in one 90 kHz tick.</summary>
    private const int ProgramClockReferenceRatio = 300;

    /// <summary>Conservatively reserves room for TS packet headers and repeated tables.</summary>
    private const int ReserveDivisor = 16;

    /// <summary>Space for the tables and the adaptation-stuffed final packet.</summary>
    private const int PacketOverhead = 1_024;

    /// <summary>Gets or sets the number of Annex B bytes per access unit.</summary>
    [Params(ShortPayload, MediumPayload, LargePayload)]
    public int AccessUnitSize { get; set; }

    /// <summary>Gets or sets the caller-owned transport buffer.</summary>
    private ArrayBufferWriter<byte> Output { get; set; } = new();

    /// <summary>Gets or sets the warmed muxer.</summary>
    private MpegTsH264Writer Writer { get => Required.Value(field); set; }

    /// <summary>Gets or sets the constant Annex B input for this benchmark case.</summary>
    private byte[] AccessUnit { get; set; } = [];

    /// <summary>Gets or sets the next input arrival time in 90 kHz ticks.</summary>
    private long Arrival { get; set; }

    /// <summary>Allocates the output and initializes the steady-state writer.</summary>
    [GlobalSetup]
    public void Setup()
    {
        AccessUnit = new byte[AccessUnitSize];
        new SeededRandom(0x4D504547).NextBytes(AccessUnit);
        ReadOnlySpan<byte> delimiterAndNetworkAbstractionLayer = [0x00, 0x00, 0x00, 0x01, 0x09, 0x10, 0x00, 0x00, 0x01, 0x65];
        delimiterAndNetworkAbstractionLayer.CopyTo(AccessUnit);
        Output = new(AccessUnitSize + (AccessUnitSize / ReserveDivisor) + PacketOverhead);
        Writer = new(Output);
        Arrival = 0;
    }

    /// <summary>Writes one access unit and maintains continuity into the next invocation.</summary>
    /// <returns>The number of transport bytes generated.</returns>
    [Benchmark]
    public int WriteAccessUnit()
    {
        Output.ResetWrittenCount();
        var decoding = Arrival + DecoderDelay;
        Writer.WriteAccessUnit(AccessUnit, new(decoding, decoding, Arrival * ProgramClockReferenceRatio), CancellationToken.None);
        Arrival += TimestampStep;
        return Output.WrittenCount;
    }
}
