// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Tests;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures warmed packet decoding with legacy Vorbis Floor 0 curves.</summary>
public class VorbisFloorZeroBenchmarks
{
    /// <summary>The reused PCM output.</summary>
    private readonly PcmBuffer _output = new();

    /// <summary>The decoder for the selected Floor 0 order.</summary>
    private AudioDecoder? _decoder;

    /// <summary>A packet with nonzero floor and residue.</summary>
    private MediaPacket _packet = new();

    /// <summary>Gets or sets the number of odd or even line spectral pair angles.</summary>
    [Params(VorbisFloorZeroInput.ShortOdd, VorbisFloorZeroInput.ShortEven, VorbisFloorZeroInput.LongOdd, VorbisFloorZeroInput.LongEven)]
    public int Order { get; set; }

    /// <summary>Creates the decoder and warms its overlap and PCM buffers.</summary>
    /// <exception cref="InvalidDataException">The synthetic track does not decode.</exception>
    [GlobalSetup]
    public void Setup()
    {
        _decoder = AudioDecoders.Create(VorbisFloorZeroInput.CreateTrack(Order)) ?? throw new InvalidDataException("The synthetic Floor 0 track did not open.");
        _packet = VorbisFloorZeroInput.CreatePacket(Order, alternate: false);
        _decoder.Decode(_packet, _output);
        _decoder.Decode(_packet, _output);
        if (_output.Count == 0)
        {
            throw new InvalidDataException("The synthetic Floor 0 track did not produce PCM.");
        }

        _output.Clear();
    }

    /// <summary>Disposes the warmed decoder.</summary>
    [GlobalCleanup]
    public void Cleanup() => _decoder?.Dispose();

    /// <summary>Decodes one packet using existing overlap and output storage.</summary>
    /// <returns>The number of samples written.</returns>
    [Benchmark]
    public int DecodePacket()
    {
        _output.Clear();
        Required.Value(_decoder).Decode(_packet, _output);
        return _output.Count;
    }
}
