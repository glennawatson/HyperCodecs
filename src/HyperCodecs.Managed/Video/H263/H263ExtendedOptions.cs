// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.H263;

/// <summary>The source format and settings that can be inherited from a full extended picture header.</summary>
/// <param name="Source">The visible and coded picture format.</param>
/// <param name="MotionMode">The motion rules for pictures that use a reference.</param>
/// <param name="CustomClockTicks">The ticks per picture clock period, or zero for the standard clock.</param>
internal readonly record struct H263ExtendedOptions(H263SourceFormat Source, H263MotionMode MotionMode, int CustomClockTicks)
{
    /// <summary>The common time base defined by H.263 section 5.1.7.</summary>
    internal const double ClockRate = 1_800_000D;

    /// <summary>The number of ticks per period at the standard CIF picture clock frequency.</summary>
    private const int StandardClockTicks = 60_060;

    /// <summary>Gets whether Annex F advanced prediction is enabled.</summary>
    internal bool UsesAdvancedPrediction { get; init; }

    /// <summary>Gets whether Annex J filters reconstructed picture edges.</summary>
    internal bool UsesDeblockingFilter { get; init; }

    /// <summary>Gets whether Annex F, Annex J or the Sorenson Spark syntax permits four vectors in inter macroblocks.</summary>
    internal bool AllowsFourVectors => UsesAdvancedPrediction || UsesDeblockingFilter || SorensonVersion != H263SorensonVersion.None;

    /// <summary>Gets whether Annex T changes quantizer updates and transform levels.</summary>
    internal bool UsesModifiedQuantization { get; init; }

    /// <summary>Gets whether intra macroblocks use Annex I coefficient prediction.</summary>
    internal bool UsesAdvancedIntra { get; init; }

    /// <summary>Gets whether inter macroblocks can use the Annex S code tables.</summary>
    internal bool UsesAlternativeInterCodes { get; init; }

    /// <summary>Gets the Annex K slice layout and transmission order.</summary>
    internal H263SliceMode SliceMode { get; init; }

    /// <summary>Gets the Sorenson Spark format version, or <see cref="H263SorensonVersion.None"/> for an H.263 picture.</summary>
    internal H263SorensonVersion SorensonVersion { get; init; }

    /// <summary>Gets the ticks per period of the selected clock.</summary>
    internal int ClockTicks => CustomClockTicks == 0 ? StandardClockTicks : CustomClockTicks;
}
