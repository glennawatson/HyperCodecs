// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.MpegVideo;

/// <summary>The inverse-transform syntax selected for one picture (H.262 6.3.10).</summary>
/// <param name="ExtraConstantCoefficientBits">The number of bits in addition to the default eight-bit constant coefficient precision.</param>
/// <param name="FramePrediction">Whether every macroblock uses frame-based DCT.</param>
/// <param name="NonlinearScale">Whether the quantizer index uses the nonlinear mapping.</param>
/// <param name="TableOne">Whether to use Annex B's second intra AC code table.</param>
/// <param name="AlternateScan">Whether to map runs with the alternate coefficient scan.</param>
/// <param name="TopFieldFirst">Whether the top field is earlier in display order.</param>
/// <param name="Structure">The scan lines included in the coded picture.</param>
/// <param name="ConcealmentVectors">Whether intra macroblocks also transmit a concealment vector.</param>
/// <param name="RepeatFirstField">Whether presentation repeats the first field.</param>
internal readonly record struct MpegVideoPictureCoding(
    int ExtraConstantCoefficientBits,
    bool FramePrediction,
    bool NonlinearScale,
    bool TableOne,
    bool AlternateScan,
    bool TopFieldFirst,
    MpegVideoPictureStructure Structure,
    bool ConcealmentVectors,
    bool RepeatFirstField)
{
    /// <summary>Gets the implicit picture coding used without an MPEG-2 picture extension.</summary>
    internal static MpegVideoPictureCoding Frame => new(0, true, false, false, false, false, MpegVideoPictureStructure.Frame, false, false);

    /// <summary>Gets whether the picture carries just one field.</summary>
    internal bool IsField => Structure != MpegVideoPictureStructure.Frame;

    /// <summary>Gets zero for the top field or one for the bottom field.</summary>
    internal int Parity => Structure == MpegVideoPictureStructure.BottomField ? 1 : 0;
}
