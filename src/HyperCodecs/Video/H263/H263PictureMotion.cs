// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.H263;

/// <summary>The motion vector and interpolation rules for one picture.</summary>
/// <param name="Mode">The vector coding and reference extension mode.</param>
/// <param name="RoundsDown">Whether Figure 13 uses the lower rounding offsets.</param>
internal readonly record struct H263PictureMotion(H263MotionMode Mode, bool RoundsDown)
{
    /// <summary>Gets whether Annex F permits four vectors and blends neighbouring luma predictions.</summary>
    internal bool UsesAdvancedPrediction { get; init; }

    /// <summary>Gets whether the picture uses Annex J in-loop deblocking.</summary>
    internal bool UsesDeblockingFilter { get; init; }

    /// <summary>
    /// Gets whether the picture follows the Sorenson Spark vector rules: baseline-range vectors that may address samples outside the reference,
    /// and inter macroblocks that may carry four vectors without overlapped prediction.
    /// </summary>
    internal bool UsesSorensonVectors { get; init; }

    /// <summary>Gets whether inter macroblocks can transmit four motion vectors.</summary>
    internal bool AllowsFourVectors => UsesAdvancedPrediction || UsesDeblockingFilter || UsesSorensonVectors;

    /// <summary>Gets whether the encoder needs an extended picture header.</summary>
    internal bool UsesExtendedHeader => Mode >= H263MotionMode.ExtendedBounded;

    /// <summary>Gets whether vectors can address samples outside the reference picture.</summary>
    internal bool ExtendsReference => AllowsFourVectors || Mode is not (H263MotionMode.Bounded or H263MotionMode.ExtendedBounded);

    /// <summary>Gets whether differences use Annex D Table D.3 instead of Table 14.</summary>
    internal bool UsesExtendedVectors => Mode is H263MotionMode.ExtendedLimited or H263MotionMode.ExtendedUnlimited;
}
