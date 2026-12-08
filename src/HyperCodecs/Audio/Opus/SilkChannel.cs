// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Opus;

/// <summary>The state of the SILK decoder for one channel: what a frame needs from the frames before it, and the size of the frames being decoded.</summary>
internal sealed class SilkChannel
{
    /// <summary>The gain, in Q16, that leaves a signal unchanged.</summary>
    internal const int UnityGain = 1 << 16;

    /// <summary>The gain index the decoder starts from, and returns to after a loss.</summary>
    internal const int InitialGainIndex = 10;

    /// <summary>The pitch lag the decoder starts from.</summary>
    internal const int InitialLag = 100;

    /// <summary>The state of the 2x upsampler, one for each rate.</summary>
    private readonly SilkResampler?[] _resamplers = new SilkResampler?[3];

    /// <summary>Initializes a new instance of the <see cref="SilkChannel"/> class.</summary>
    internal SilkChannel() => Resampler = GetResampler(SilkConstants.NarrowbandKilohertz);

    /// <summary>Gets or sets the previous gain, in Q16.</summary>
    internal int PreviousGainFixedPoint16 { get; set; }

    /// <summary>Gets the excitation of the frame, in Q14.</summary>
    internal int[] Excitation { get; } = new int[SilkConstants.MaximumFrameLength];

    /// <summary>Gets the state of the short-term prediction filter, in Q14.</summary>
    internal int[] LinearPredictionState { get; } = new int[SilkConstants.MaximumLinearPredictionOrder];

    /// <summary>Gets the output of the frames before, which the long-term prediction reads.</summary>
    internal short[] OutputBuffer { get; } = new short[SilkConstants.OutputBufferLength];

    /// <summary>Gets or sets the pitch lag of the last subframe of the frame before.</summary>
    internal int PreviousLag { get; set; }

    /// <summary>Gets or sets the gain index of the last subframe of the frame before.</summary>
    internal int LastGainIndex { get; set; }

    /// <summary>Gets or sets the internal sampling rate in kHz, or zero before the first frame.</summary>
    internal int SampleRateKilohertz { get; set; }

    /// <summary>Gets or sets the output sampling rate in Hz, or zero before the first frame.</summary>
    internal int OutputRateHertz { get; set; }

    /// <summary>Gets or sets the number of subframes in a frame.</summary>
    internal int SubframeCount { get; set; }

    /// <summary>Gets or sets the samples in a frame.</summary>
    internal int FrameLength { get; set; }

    /// <summary>Gets or sets the samples in a subframe.</summary>
    internal int SubframeLength { get; set; }

    /// <summary>Gets or sets the samples of output the long-term prediction reads.</summary>
    internal int LongTermPredictionMemoryLength { get; set; }

    /// <summary>Gets or sets the order of the short-term prediction filter.</summary>
    internal int LinearPredictionOrder { get; set; }

    /// <summary>Gets the line spectral frequencies of the frame before, in Q15.</summary>
    internal short[] PreviousNormalisedLineSpectralFrequency { get; } = new short[SilkConstants.MaximumLinearPredictionOrder];

    /// <summary>Gets or sets a value indicating whether no frame has been decoded since the state was reset.</summary>
    internal bool FirstFrameAfterReset { get; set; }

    /// <summary>Gets or sets the frames of the packet decoded so far.</summary>
    internal int FramesDecoded { get; set; }

    /// <summary>Gets or sets the frames in the packet.</summary>
    internal int FramesPerPacket { get; set; }

    /// <summary>Gets or sets the signal type of the frame before, as the entropy coding sees it.</summary>
    internal int EntropyPreviousSignalType { get; set; }

    /// <summary>Gets or sets the pitch lag index of the frame before, as the entropy coding sees it.</summary>
    internal int EntropyPreviousLagIndex { get; set; }

    /// <summary>Gets the voice activity flag of each frame of the packet.</summary>
    internal bool[] VoiceActivityDetectionFlags { get; } = new bool[SilkConstants.MaximumFramesPerPacket];

    /// <summary>Gets or sets a value indicating whether the packet has redundancy frames for this channel.</summary>
    internal bool LowBitRateRedundancyFlag { get; set; }

    /// <summary>Gets the redundancy flag of each frame of the packet.</summary>
    internal bool[] LowBitRateRedundancyFlags { get; } = new bool[SilkConstants.MaximumFramesPerPacket];

    /// <summary>Gets the resampler for the current rate. Before the first frame it is the narrowband one, which a frame resets before it is used.</summary>
    internal SilkResampler Resampler { get; private set; }

    /// <summary>Gets or sets the codebook of the line spectral frequencies.</summary>
    internal SilkCodebook Codebook { get; set; }

    /// <summary>Gets the indices of the frame being decoded.</summary>
    internal SilkIndices Indices { get; } = new();

    /// <summary>Gets the comfort noise state.</summary>
    internal SilkComfortNoiseGenerationState ComfortNoiseGeneration { get; } = new();

    /// <summary>Gets or sets the frames lost in a row.</summary>
    internal int LossCount { get; set; }

    /// <summary>Gets or sets the signal type of the last good frame.</summary>
    internal int PreviousSignalType { get; set; }

    /// <summary>Gets the concealment state.</summary>
    internal SilkPacketLossConcealmentState PacketLossConcealment { get; } = new();

    /// <summary>Gets the parameters of the frame being decoded.</summary>
    internal SilkFrameParameters Parameters { get; } = new();

    /// <summary>Gets the inverse cumulative frequencies of the low bits of the pitch lag.</summary>
    internal ReadOnlySpan<byte> PitchLagLowBitsProbabilityTable => SampleRateKilohertz switch
    {
        SilkConstants.WidebandKilohertz => SilkTables.Uniform8ProbabilityTable,
        SilkConstants.MediumbandKilohertz => SilkTables.Uniform6ProbabilityTable,
        _ => SilkTables.Uniform4ProbabilityTable,
    };

    /// <summary>Gets the inverse cumulative frequencies of the pitch contour.</summary>
    internal ReadOnlySpan<byte> PitchContourProbabilityTable => SampleRateKilohertz == SilkConstants.NarrowbandKilohertz ? NarrowContourProbabilityTable : WideContourProbabilityTable;

    /// <summary>Gets the inverse cumulative frequencies of the pitch contour at 8 kHz.</summary>
    private ReadOnlySpan<byte> NarrowContourProbabilityTable =>
        SubframeCount == SilkConstants.MaximumSubframes ? SilkTables.PitchContourNarrowProbabilityTable : SilkTables.PitchContour10MillisecondsNarrowProbabilityTable;

    /// <summary>Gets the inverse cumulative frequencies of the pitch contour at 12 and 16 kHz.</summary>
    private ReadOnlySpan<byte> WideContourProbabilityTable =>
        SubframeCount == SilkConstants.MaximumSubframes ? SilkTables.PitchContourProbabilityTable : SilkTables.PitchContour10MillisecondsProbabilityTable;

    /// <summary>Puts the state back to what it is before the first frame, like a newly made decoder.</summary>
    internal void Initialize()
    {
        PreviousGainFixedPoint16 = UnityGain;
        Array.Clear(Excitation);
        Array.Clear(LinearPredictionState);
        Array.Clear(OutputBuffer);
        Array.Clear(PreviousNormalisedLineSpectralFrequency);
        PreviousLag = 0;
        LastGainIndex = 0;
        SampleRateKilohertz = 0;
        OutputRateHertz = 0;
        SubframeCount = 0;
        FrameLength = 0;
        SubframeLength = 0;
        LongTermPredictionMemoryLength = 0;
        LinearPredictionOrder = 0;
        FirstFrameAfterReset = true;
        FramesDecoded = 0;
        FramesPerPacket = 0;
        EntropyPreviousSignalType = 0;
        EntropyPreviousLagIndex = 0;
        Array.Clear(VoiceActivityDetectionFlags);
        Array.Clear(LowBitRateRedundancyFlags);
        LowBitRateRedundancyFlag = false;
        Resampler = GetResampler(SilkConstants.NarrowbandKilohertz);
        LossCount = 0;
        PreviousSignalType = SilkConstants.TypeNoVoiceActivity;
        SilkComfortNoiseGeneration.Reset(this);
        SilkPacketLossConcealment.Reset(this);
        PacketLossConcealment.SampleRateKilohertz = 0;
        ComfortNoiseGeneration.SampleRateKilohertz = 0;
    }

    /// <summary>Sets the size of the frames from the sampling rate and the subframes in a frame, resetting what depends on the rate when it changes.</summary>
    /// <param name="rateKilohertz">The internal sampling rate in kHz: 8, 12 or 16.</param>
    /// <param name="outputRateHertz">The output sampling rate in Hz.</param>
    internal void SetSampleRate(int rateKilohertz, int outputRateHertz)
    {
        SubframeLength = SilkConstants.SubframeMilliseconds * rateKilohertz;
        var frameLength = SubframeCount * SubframeLength;
        if (SampleRateKilohertz != rateKilohertz || OutputRateHertz != outputRateHertz)
        {
            Resampler = GetResampler(rateKilohertz);
            Resampler.Reset();
            OutputRateHertz = outputRateHertz;
        }

        if (SampleRateKilohertz == rateKilohertz && frameLength == FrameLength)
        {
            return;
        }

        if (SampleRateKilohertz != rateKilohertz)
        {
            ResetForNewRate(rateKilohertz);
        }

        SampleRateKilohertz = rateKilohertz;
        FrameLength = frameLength;
    }

    /// <summary>Copies the resampler state of another channel, for a stream that changes from one channel to two.</summary>
    /// <param name="other">The channel to copy from.</param>
    internal void CopyResamplerFrom(SilkChannel other)
    {
        if (Resampler.InputKilohertz == other.Resampler.InputKilohertz)
        {
            Resampler.CopyFrom(other.Resampler);
        }
    }

    /// <summary>Gets the resampler for an internal rate, making it the first time.</summary>
    /// <param name="rateKilohertz">The internal rate in kHz.</param>
    /// <returns>The resampler.</returns>
    private SilkResampler GetResampler(int rateKilohertz) => _resamplers[SilkConstants.RateIndex(rateKilohertz)] ??= new SilkResampler(rateKilohertz);

    /// <summary>Resets what depends on the internal rate: the memory lengths, the codebook and the history.</summary>
    /// <param name="rateKilohertz">The new internal rate in kHz.</param>
    private void ResetForNewRate(int rateKilohertz)
    {
        LongTermPredictionMemoryLength = SilkConstants.LongTermPredictionMemoryMilliseconds * rateKilohertz;
        var wide = rateKilohertz == SilkConstants.WidebandKilohertz;
        LinearPredictionOrder = wide ? SilkConstants.MaximumLinearPredictionOrder : SilkConstants.MinimumLinearPredictionOrder;
        Codebook = new(wide);
        FirstFrameAfterReset = true;
        PreviousLag = InitialLag;
        LastGainIndex = InitialGainIndex;
        PreviousSignalType = SilkConstants.TypeNoVoiceActivity;
        Array.Clear(OutputBuffer);
        Array.Clear(LinearPredictionState);
    }
}
