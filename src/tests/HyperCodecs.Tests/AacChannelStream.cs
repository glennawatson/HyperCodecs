// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;

namespace HyperCodecs.Tests;

/// <summary>What a test writes for one AAC channel: the window, the sections and the tools it uses.</summary>
public sealed record AacChannelStream
{
    /// <summary>Gets the global gain.</summary>
    public int GlobalGain { get; init; } = 100;

    /// <summary>Gets the window sequence: 0 long, 1 start, 2 eight short, 3 stop.</summary>
    public int Sequence { get; init; }

    /// <summary>Gets the number of bands the window codes.</summary>
    public int MaximumBands { get; init; } = 4;

    /// <summary>Gets the grouping bits of eight short windows.</summary>
    public int Grouping { get; init; }

    /// <summary>Gets a value indicating whether the stream says it uses prediction.</summary>
    public bool Prediction { get; init; }

    /// <summary>Gets the sections of each group, or <see langword="null"/> for one section of zero bands for each group.</summary>
    public AacSection[][]? Sections { get; init; }

    /// <summary>Gets the first noise energy.</summary>
    public int NoiseStart { get; init; }

    /// <summary>Gets what the test writes in place of the scalefactors, or <see langword="null"/> to write no change for each band.</summary>
    public Action<FlacBitWriter>? ScaleFactors { get; init; }

    /// <summary>Gets what the test writes after the pulse flag set, or <see langword="null"/> for no pulses.</summary>
    public Action<FlacBitWriter>? Pulse { get; init; }

    /// <summary>Gets what the test writes after the TNS flag set, or <see langword="null"/> for no TNS.</summary>
    public Action<FlacBitWriter>? TemporalNoiseShaping { get; init; }

    /// <summary>Gets what the test writes as the spectral data, or <see langword="null"/> for none.</summary>
    public Action<FlacBitWriter>? Spectrum { get; init; }

    /// <summary>Gets a value indicating whether the stream says it uses gain control.</summary>
    public bool GainControl { get; init; }

    /// <summary>Gets the number of groups the grouping bits make.</summary>
    public int GroupCount
    {
        get
        {
            const int Windows = 8;
            const int EightShort = 2;
            const int GroupingMask = 0x7F;
            return Sequence == EightShort ? Windows - BitOperations.PopCount((uint)(Grouping & GroupingMask)) : 1;
        }
    }
}
