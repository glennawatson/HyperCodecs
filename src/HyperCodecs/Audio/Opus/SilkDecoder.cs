// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Opus;

/// <summary>
/// The SILK layer of an Opus decoder (RFC 6716 section 4.2): linear predictive speech coding at 8, 12 or 16 kHz, which is resampled to 48 kHz.
/// A packet holds one to three frames of 20 ms, or one of 10 ms; stereo is coded as mid and side channels.
/// </summary>
internal sealed class SilkDecoder
{
    /// <summary>The bits of every table's total.</summary>
    private const int TotalBits = 8;

    /// <summary>The samples of history in front of a frame, which stereo and the resampler read.</summary>
    private const int FrameHistory = 2;

    /// <summary>The most samples of 48 kHz output in a frame of 20 ms.</summary>
    private const int MaximumOutput = 20 * SilkResampler.OutputKilohertz;

    /// <summary>The rate the output is resampled to, in Hz.</summary>
    private const int OutputRateHertz = SilkResampler.OutputKilohertz * SilkConstants.HertzPerKilohertz;

    /// <summary>The bits a rate in Hz is shifted down by to find its kHz less one.</summary>
    private const int RateShift = 10;

    /// <summary>The milliseconds of a 10 ms frame.</summary>
    private const int ShortFrameMilliseconds = 10;

    /// <summary>The milliseconds of a 40 ms packet, which holds two frames.</summary>
    private const int TwoFramesMilliseconds = 40;

    /// <summary>The milliseconds of a 60 ms packet, which holds three frames.</summary>
    private const int ThreeFramesMilliseconds = 60;

    /// <summary>The frames in a packet of 40 ms.</summary>
    private const int TwoFrames = 2;

    /// <summary>The frames in a packet of 60 ms.</summary>
    private const int ThreeFrames = 3;

    /// <summary>The channel states.</summary>
    private readonly SilkChannel[] _channels = [new(), new()];

    /// <summary>The stereo state.</summary>
    private readonly SilkStereo _stereo = new();

    /// <summary>The arrays the synthesis works in.</summary>
    private readonly SilkSynthesisScratch _scratch = new();

    /// <summary>The decoded frame of each channel, with two samples of history in front.</summary>
    private readonly short[][] _frames = [new short[SilkConstants.MaximumFrameLength + FrameHistory], new short[SilkConstants.MaximumFrameLength + FrameHistory]];

    /// <summary>Room for the resampled frame of a channel when the output is stereo.</summary>
    private readonly short[] _resampled = new short[MaximumOutput];

    /// <summary>The channels the stream coded in the last packet.</summary>
    private int _streamChannels;

    /// <summary>Whether the last frame had only the mid channel.</summary>
    private bool _previousMidOnly;

    /// <summary>Initializes a new instance of the <see cref="SilkDecoder"/> class.</summary>
    internal SilkDecoder() => Reset();

    /// <summary>Puts the decoder back to the state before any frame.</summary>
    internal void Reset()
    {
        foreach (var channel in _channels)
        {
            channel.Initialize();
        }

        _stereo.Reset();
        _streamChannels = 0;
        _previousMidOnly = false;
    }

    /// <summary>Decodes one frame of a packet.</summary>
    /// <param name="decoder">The range decoder.</param>
    /// <param name="control">What the packet is like.</param>
    /// <param name="lost">Whether the packet was lost and is to be concealed.</param>
    /// <param name="firstFrame">Whether this is the first frame of the packet.</param>
    /// <param name="output">Receives the samples at 48 kHz, the channels interleaved.</param>
    /// <returns>The samples of each channel written.</returns>
    internal int Decode(ref OpusRangeDecoder decoder, SilkControl control, bool lost, bool firstFrame, Span<short> output)
    {
        var stereoToMono = BeginFrame(control, firstFrame);
        if (!lost && _channels[0].FramesDecoded == 0)
        {
            ReadFrameFlags(ref decoder, control.InternalChannels);
        }

        Span<int> predictors = stackalloc int[SilkConstants.Pair];
        var midOnly = ReadStereoSide(ref decoder, control.InternalChannels, lost, predictors);
        var samples = DecodeChannels(ref decoder, control.InternalChannels, lost, midOnly);
        FinishFrame(control.InternalChannels, lost, midOnly);
        return Emit(control, predictors, samples, stereoToMono, output);
    }

    /// <summary>Reads which frames of a channel have redundancy.</summary>
    /// <param name="decoder">The range decoder.</param>
    /// <param name="channel">The channel.</param>
    private static void ReadRedundancyFlags(ref OpusRangeDecoder decoder, SilkChannel channel)
    {
        Array.Clear(channel.LowBitRateRedundancyFlags);
        if (!channel.LowBitRateRedundancyFlag)
        {
            return;
        }

        if (channel.FramesPerPacket == 1)
        {
            channel.LowBitRateRedundancyFlags[0] = true;
            return;
        }

        var table = channel.FramesPerPacket == TwoFrames ? SilkTables.LowBitRateRedundancy2ProbabilityTable : SilkTables.LowBitRateRedundancy3ProbabilityTable;
        var symbol = decoder.ReadSymbol(table, TotalBits) + 1;
        for (var index = 0; index < channel.FramesPerPacket; index++)
        {
            channel.LowBitRateRedundancyFlags[index] = ((symbol >> index) & 1) != 0;
        }
    }

    /// <summary>Resets the side channel for its first frame after the mid channel was coded alone.</summary>
    /// <param name="channel">The side channel.</param>
    private static void ResetSideChannel(SilkChannel channel)
    {
        Array.Clear(channel.OutputBuffer);
        Array.Clear(channel.LinearPredictionState);
        channel.PreviousLag = SilkChannel.InitialLag;
        channel.LastGainIndex = SilkChannel.InitialGainIndex;
        channel.PreviousSignalType = SilkConstants.TypeNoVoiceActivity;
        channel.FirstFrameAfterReset = true;
    }

    /// <summary>Gets how many frames a packet of a duration holds.</summary>
    /// <param name="payloadMilliseconds">The milliseconds of sound in the packet.</param>
    /// <returns>1, 2 or 3.</returns>
    private static int GetFrameCount(int payloadMilliseconds) => payloadMilliseconds switch
    {
        TwoFramesMilliseconds => TwoFrames,
        ThreeFramesMilliseconds => ThreeFrames,
        _ => 1,
    };

    /// <summary>Remembers what the next frame needs to know of this one.</summary>
    /// <param name="internalChannels">The channels the stream codes.</param>
    /// <param name="lost">Whether the frame was lost.</param>
    /// <param name="midOnly">Whether only the mid channel was coded.</param>
    private void FinishFrame(int internalChannels, bool lost, bool midOnly)
    {
        if (lost)
        {
            ForgetGains(internalChannels);
            return;
        }

        _previousMidOnly = midOnly;
    }

    /// <summary>Prepares the channels for a frame: counts a new packet, sets up the sizes and notes a change in the number of channels.</summary>
    /// <param name="control">What the packet is like.</param>
    /// <param name="firstFrame">Whether this is the first frame of the packet.</param>
    /// <returns><see langword="true"/> when the stream has just changed from stereo to mono at the same rate.</returns>
    private bool BeginFrame(SilkControl control, bool firstFrame)
    {
        var internalChannels = control.InternalChannels;
        if (firstFrame)
        {
            for (var internalChannelIndex = 0; internalChannelIndex < internalChannels; internalChannelIndex++)
            {
                _channels[internalChannelIndex].FramesDecoded = 0;
            }
        }

        if (internalChannels > _streamChannels)
        {
            _channels[1].Initialize();
        }

        var stereoToMono = IsStereoToMono(control);
        if (_channels[0].FramesDecoded == 0)
        {
            Configure(control);
        }

        if (IsMonoToStereo(control))
        {
            _stereo.Reset();
            _channels[1].CopyResamplerFrom(_channels[0]);
        }

        _streamChannels = internalChannels;
        return stereoToMono;
    }

    /// <summary>Tells whether the stream has just changed from stereo to mono at the same rate.</summary>
    /// <param name="control">What the packet is like.</param>
    /// <returns><see langword="true"/> for such a change.</returns>
    private bool IsStereoToMono(SilkControl control) =>
        control.InternalChannels == 1 && _streamChannels == SilkConstants.Pair
        && control.InternalRateHertz == SilkConstants.HertzPerKilohertz * _channels[0].SampleRateKilohertz;

    /// <summary>Tells whether the output is stereo and the stream has just started to code both channels.</summary>
    /// <param name="control">What the packet is like.</param>
    /// <returns><see langword="true"/> for such a change.</returns>
    private bool IsMonoToStereo(SilkControl control) =>
        control.Channels == SilkConstants.Pair && control.InternalChannels == SilkConstants.Pair && _streamChannels == 1;

    /// <summary>Sets up the channels for a packet: how many frames and subframes, and the sampling rate.</summary>
    /// <param name="control">What the packet is like.</param>
    private void Configure(SilkControl control)
    {
        var rateKilohertz = (control.InternalRateHertz >> RateShift) + 1;
        for (var internalChannelIndex = 0; internalChannelIndex < control.InternalChannels; internalChannelIndex++)
        {
            var channel = _channels[internalChannelIndex];
            channel.FramesPerPacket = GetFrameCount(control.PayloadMilliseconds);
            channel.SubframeCount = control.PayloadMilliseconds <= ShortFrameMilliseconds ? SilkConstants.MaximumSubframes >> 1 : SilkConstants.MaximumSubframes;
            channel.SetSampleRate(rateKilohertz, OutputRateHertz);
        }
    }

    /// <summary>Reads the voice activity and redundancy flags that open a packet, and skips the redundancy frames.</summary>
    /// <param name="decoder">The range decoder.</param>
    /// <param name="internalChannels">The channels the stream codes.</param>
    private void ReadFrameFlags(ref OpusRangeDecoder decoder, int internalChannels)
    {
        for (var internalChannelIndex = 0; internalChannelIndex < internalChannels; internalChannelIndex++)
        {
            var channel = _channels[internalChannelIndex];
            for (var index = 0; index < channel.FramesPerPacket; index++)
            {
                channel.VoiceActivityDetectionFlags[index] = decoder.ReadBit(1);
            }

            channel.LowBitRateRedundancyFlag = decoder.ReadBit(1);
        }

        for (var internalChannelIndex = 0; internalChannelIndex < internalChannels; internalChannelIndex++)
        {
            ReadRedundancyFlags(ref decoder, _channels[internalChannelIndex]);
        }

        for (var index = 0; index < _channels[0].FramesPerPacket; index++)
        {
            for (var internalChannelIndex = 0; internalChannelIndex < internalChannels; internalChannelIndex++)
            {
                SkipRedundancyFrame(ref decoder, index, internalChannelIndex, internalChannels);
            }
        }
    }

    /// <summary>Reads past one redundancy frame, which a decoder that is not recovering from a loss does not use.</summary>
    /// <param name="decoder">The range decoder.</param>
    /// <param name="frame">The index of the frame in the packet.</param>
    /// <param name="channelIndex">The channel.</param>
    /// <param name="internalChannels">The channels the stream codes.</param>
    private void SkipRedundancyFrame(ref OpusRangeDecoder decoder, int frame, int channelIndex, int internalChannels)
    {
        var channel = _channels[channelIndex];
        if (!channel.LowBitRateRedundancyFlags[frame])
        {
            return;
        }

        if (internalChannels == SilkConstants.Pair && channelIndex == 0)
        {
            Span<int> ignored = stackalloc int[SilkConstants.Pair];
            SilkStereo.ReadPredictors(ref decoder, ignored);
            if (!_channels[1].LowBitRateRedundancyFlags[frame])
            {
                _ = SilkStereo.ReadMidOnly(ref decoder);
            }
        }

        var coding = frame > 0 && channel.LowBitRateRedundancyFlags[frame - 1] ? SilkConstants.CodeConditionally : SilkConstants.CodeIndependently;
        SilkIndexReader.Read(channel, ref decoder, frame, redundant: true, coding);
        SilkPulses.Decode(ref decoder, _scratch.Pulses, channel.Indices.SignalType, channel.Indices.QuantisationOffsetType, channel.FrameLength);
    }

    /// <summary>Reads the weights that predict the side channel from the mid channel, and whether the side is left out.</summary>
    /// <param name="decoder">The range decoder.</param>
    /// <param name="internalChannels">The channels the stream codes.</param>
    /// <param name="lost">Whether the packet was lost.</param>
    /// <param name="predictors">Receives the weights.</param>
    /// <returns><see langword="true"/> when only the mid channel is coded.</returns>
    private bool ReadStereoSide(ref OpusRangeDecoder decoder, int internalChannels, bool lost, scoped Span<int> predictors)
    {
        if (internalChannels != SilkConstants.Pair)
        {
            return false;
        }

        if (lost)
        {
            _stereo.PreviousPredictors.AsSpan().CopyTo(predictors);
            return false;
        }

        SilkStereo.ReadPredictors(ref decoder, predictors);
        return !_channels[1].VoiceActivityDetectionFlags[_channels[0].FramesDecoded] && SilkStereo.ReadMidOnly(ref decoder);
    }

    /// <summary>Decodes the frame of each channel.</summary>
    /// <param name="decoder">The range decoder.</param>
    /// <param name="internalChannels">The channels the stream codes.</param>
    /// <param name="lost">Whether the packet was lost.</param>
    /// <param name="midOnly">Whether only the mid channel is coded.</param>
    /// <returns>The samples of a frame.</returns>
    private int DecodeChannels(ref OpusRangeDecoder decoder, int internalChannels, bool lost, bool midOnly)
    {
        if (internalChannels == SilkConstants.Pair && !midOnly && _previousMidOnly)
        {
            ResetSideChannel(_channels[1]);
        }

        var hasSide = lost ? !_previousMidOnly : !midOnly;
        var samples = 0;
        for (var internalChannelIndex = 0; internalChannelIndex < internalChannels; internalChannelIndex++)
        {
            var frame = _frames[internalChannelIndex].AsSpan(FrameHistory);
            if (internalChannelIndex == 0 || hasSide)
            {
                samples = SilkFrame.Decode(_channels[internalChannelIndex], ref decoder, frame, lost, GetCodingMode(internalChannelIndex), _scratch);
            }
            else
            {
                frame[..samples].Clear();
            }

            _channels[internalChannelIndex].FramesDecoded++;
        }

        return samples;
    }

    /// <summary>Works out how a frame is coded: on its own when nothing came before it, otherwise depending on the frame before.</summary>
    /// <param name="channelIndex">The channel.</param>
    /// <returns>The coding mode.</returns>
    private int GetCodingMode(int channelIndex)
    {
        if (_channels[0].FramesDecoded <= channelIndex)
        {
            return SilkConstants.CodeIndependently;
        }

        return channelIndex > 0 && _previousMidOnly ? SilkConstants.CodeIndependentlyNoLongTermPredictionScaling : SilkConstants.CodeConditionally;
    }

    /// <summary>After a lost packet, lets the gain of the next frame rise freely instead of being held to the one before.</summary>
    /// <param name="internalChannels">The channels the stream codes.</param>
    private void ForgetGains(int internalChannels)
    {
        for (var internalChannelIndex = 0; internalChannelIndex < internalChannels; internalChannelIndex++)
        {
            _channels[internalChannelIndex].LastGainIndex = SilkChannel.InitialGainIndex;
        }
    }

    /// <summary>Turns the decoded channels into the output: joins mid and side, resamples to 48 kHz and interleaves.</summary>
    /// <param name="control">What the packet is like.</param>
    /// <param name="predictors">The weights of the side predictors.</param>
    /// <param name="samples">The samples of a decoded frame.</param>
    /// <param name="stereoToMono">Whether the stream has just changed from stereo to mono.</param>
    /// <param name="output">Receives the samples.</param>
    /// <returns>The samples of each channel written.</returns>
    private int Emit(SilkControl control, ReadOnlySpan<int> predictors, int samples, bool stereoToMono, Span<short> output)
    {
        var rateKilohertz = _channels[0].SampleRateKilohertz;
        if (control.Channels == SilkConstants.Pair && control.InternalChannels == SilkConstants.Pair)
        {
            _stereo.ToLeftRight(_frames[0], _frames[1], predictors, rateKilohertz, samples);
        }
        else
        {
            _stereo.MidHistory.CopyTo(_frames[0], 0);
            _frames[0].AsSpan(samples, FrameHistory).CopyTo(_stereo.MidHistory);
        }

        var written = samples * OutputRateHertz / (rateKilohertz * SilkConstants.HertzPerKilohertz);
        var channels = Math.Min(control.Channels, control.InternalChannels);
        for (var channelIndex = 0; channelIndex < channels; channelIndex++)
        {
            ResampleChannel(channelIndex, _frames[channelIndex].AsSpan(1, samples), control.Channels, written, output);
        }

        if (control.Channels == SilkConstants.Pair && control.InternalChannels == 1)
        {
            ExpandToStereo(stereoToMono, samples, written, output);
        }

        return written;
    }

    /// <summary>Resamples one channel and, when the output is stereo, interleaves it.</summary>
    /// <param name="channelIndex">The channel.</param>
    /// <param name="input">The channel's decoded samples.</param>
    /// <param name="outputChannels">The channels of the output.</param>
    /// <param name="written">The samples of output for each channel.</param>
    /// <param name="output">Receives the samples.</param>
    private void ResampleChannel(int channelIndex, ReadOnlySpan<short> input, int outputChannels, int written, Span<short> output)
    {
        var resampler = _channels[channelIndex].Resampler;
        if (outputChannels != SilkConstants.Pair)
        {
            resampler.Resample(output, input);
            return;
        }

        resampler.Resample(_resampled, input);
        for (var writtenIndex = 0; writtenIndex < written; writtenIndex++)
        {
            output[channelIndex + (SilkConstants.Pair * writtenIndex)] = _resampled[writtenIndex];
        }
    }

    /// <summary>Fills the second output channel when the stream is mono: with the same samples, or resampled separately right after a change from stereo.</summary>
    /// <param name="stereoToMono">Whether the stream has just changed from stereo to mono.</param>
    /// <param name="samples">The samples of a decoded frame.</param>
    /// <param name="written">The samples of output for each channel.</param>
    /// <param name="output">The interleaved output; the right channel is filled in.</param>
    private void ExpandToStereo(bool stereoToMono, int samples, int written, Span<short> output)
    {
        if (stereoToMono)
        {
            _channels[1].Resampler.Resample(_resampled, _frames[0].AsSpan(1, samples));
            for (var writtenIndex = 0; writtenIndex < written; writtenIndex++)
            {
                output[1 + (SilkConstants.Pair * writtenIndex)] = _resampled[writtenIndex];
            }

            return;
        }

        for (var writtenIndex = 0; writtenIndex < written; writtenIndex++)
        {
            output[1 + (SilkConstants.Pair * writtenIndex)] = output[SilkConstants.Pair * writtenIndex];
        }
    }
}
