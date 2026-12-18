// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using HyperCodecs.Mp3;

namespace HyperCodecs.Mp2;

/// <summary>
/// Decodes MPEG audio layers 1 and 2 (ISO/IEC 11172-3 and, for the low sampling frequencies, ISO/IEC 13818-3). A packet is one frame
/// with its header. A frame whose protection check does not match comes out as silence. Free format frames take their length from the packet.
/// </summary>
[DebuggerDisplay("Mp2Decoder: {SampleRate} Hz, {Channels} channels")]
public sealed class Mp2Decoder : AudioDecoder
{
    /// <summary>The polyphase filter of each channel.</summary>
    private readonly Mp3Synthesis[] _synthesis = [new(), new()];

    /// <summary>The buffers a frame is read into.</summary>
    private readonly Mp2FrameState _state = new();

    /// <summary>The sound of the frame being decoded, interleaved by the frame's channels.</summary>
    private readonly float[] _frame = new float[Mp2Tables.ChannelSamples * Mp2Tables.MostChannels];

    /// <summary>Initializes a new instance of the <see cref="Mp2Decoder"/> class.</summary>
    /// <param name="track">The track.</param>
    private Mp2Decoder(MediaTrack track)
        : base(track.SampleRate, track.Channels)
    {
    }

    /// <summary>Makes a decoder for a track.</summary>
    /// <param name="track">The layer 1 or 2 track.</param>
    /// <returns>The decoder.</returns>
    public static Mp2Decoder Create(MediaTrack track)
    {
        ArgumentNullException.ThrowIfNull(track);
        return new(track);
    }

    /// <inheritdoc/>
    public override void Reset()
    {
        foreach (var filter in _synthesis)
        {
            filter.Reset();
        }
    }

    /// <inheritdoc/>
    public override void Decode(MediaPacket packet, PcmBuffer output)
    {
        ArgumentNullException.ThrowIfNull(packet);
        ArgumentNullException.ThrowIfNull(output);
        var data = packet.Data;
        if (!Mp3FrameHeader.TryParseFreeFormat(data, out var header) || header.Layer == Mp3FrameHeader.Layer3)
        {
            throw new InvalidDataException("The MPEG audio frame header is not valid.");
        }

        var frameLength = header.IsFreeFormat ? data.Length : header.FrameLength;
        if (data.Length < frameLength)
        {
            throw new InvalidDataException("The MPEG audio frame is shorter than its header says.");
        }

        var frame = _frame.AsSpan(0, header.SamplesPerFrame * header.Channels);
        frame.Clear();
        if (Mp2Frames.Read(header, data[..frameLength], _state))
        {
            Synthesize(header, frame);
        }

        Emit(header, frame, output);
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        // Nothing is held that needs to be freed.
    }

    /// <summary>Turns the subband samples of a frame into sound.</summary>
    /// <param name="header">The frame header.</param>
    /// <param name="frame">Receives the interleaved sound.</param>
    private void Synthesize(in Mp3FrameHeader header, Span<float> frame)
    {
        var channels = header.Channels;
        var steps = header.SamplesPerFrame / Mp2Tables.Subbands;
        for (var channel = 0; channel < channels; channel++)
        {
            _synthesis[channel].Run(_state.Samples.AsSpan(channel * Mp2Tables.ChannelSamples, steps * Mp2Tables.Subbands), steps, frame, channel, channels);
        }
    }

    /// <summary>Appends a frame's sound to the output.</summary>
    /// <param name="header">The frame header.</param>
    /// <param name="frame">The frame's sound, interleaved by the frame's channels.</param>
    /// <param name="output">Receives the sound.</param>
    private void Emit(in Mp3FrameHeader header, ReadOnlySpan<float> frame, PcmBuffer output)
    {
        var target = output.Append(header.SamplesPerFrame * Channels);
        var source = header.Channels;
        for (var sample = 0; sample < header.SamplesPerFrame; sample++)
        {
            Mp3ChannelMixer.WriteSample(frame.Slice(sample * source, source), target.Slice(sample * Channels, Channels));
        }
    }
}
