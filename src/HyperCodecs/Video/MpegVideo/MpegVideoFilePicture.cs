// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.MpegVideo;

/// <summary>The indexed headers of one coded frame or field.</summary>
/// <param name="Offset">The access unit start, including its leading headers.</param>
/// <param name="PictureOffset">The first byte of the picture start code.</param>
/// <param name="Header">The picture type and relative presentation order.</param>
/// <param name="Coding">The field layout and repetition flags.</param>
/// <param name="Sequence">The rate and geometry active for the picture.</param>
/// <param name="HasSequenceHeader">Whether it includes the sequence initialization.</param>
internal readonly record struct MpegVideoFilePicture(
    long Offset,
    long PictureOffset,
    MpegVideoPictureHeader Header,
    MpegVideoPictureCoding Coding,
    MpegVideoSequence Sequence,
    bool HasSequenceHeader)
{
    /// <summary>Gets whether the picture needs no older reference frame.</summary>
    internal bool IsKey => Header.Type is MpegVideoPictureType.Intra or MpegVideoPictureType.ConstantCoefficientsOnly;

    /// <summary>Gets the display duration of the completed frame in seconds.</summary>
    internal double Duration
    {
        get
        {
            var framePeriod = (double)Sequence.FrameRate.Denominator / Sequence.FrameRate.Numerator;
            return Coding.IsField || !Coding.RepeatFirstField ? framePeriod : framePeriod * RepetitionMultiplier(Sequence.Progressive, Coding.TopFieldFirst);
        }
    }

    /// <summary>Gets the duration of a repeated frame in units of the normal frame period.</summary>
    /// <param name="progressive">Whether the stream presents whole frames.</param>
    /// <param name="topFieldFirst">Whether a progressive frame is repeated twice.</param>
    /// <returns>The added presentation time, including the original frame.</returns>
    private static double RepetitionMultiplier(bool progressive, bool topFieldFirst)
    {
        const double ThreeFields = 1.5;
        const int RepeatedTwice = 3;
        const int RepeatedOnce = 2;
        if (!progressive)
        {
            return ThreeFields;
        }

        return topFieldFirst ? RepeatedTwice : RepeatedOnce;
    }
}
