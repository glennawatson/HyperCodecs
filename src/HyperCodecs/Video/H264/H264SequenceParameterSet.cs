// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.H264;

/// <summary>A sequence parameter set: what is the same for every picture of a coded video sequence.</summary>
/// <param name="ProfileIndicator">The profile.</param>
/// <param name="LevelIndicator">The level.</param>
/// <param name="Identifier">The set's number.</param>
/// <param name="ChromaFormat">How the colour planes are sampled: 0 for grey, 1 for 4:2:0, 2 for 4:2:2, 3 for 4:4:4.</param>
/// <param name="SeparateColourPlanes">Whether the three colour planes of 4:4:4 video are coded as three pictures.</param>
/// <param name="BitDepthLuma">The bits of a luma sample.</param>
/// <param name="BitDepthChroma">The bits of a chroma sample.</param>
/// <param name="TransformBypass">Whether blocks may bypass the transform when the quantiser is 0.</param>
/// <param name="SequenceScaling">The scaling lists the set carries, or <see langword="null"/> when it carries none.</param>
/// <param name="Log2MaxFrameNumber">The bits of the frame number.</param>
/// <param name="PictureOrderCount">How the picture order count is worked out.</param>
/// <param name="MaxReferenceFrames">The most reference frames.</param>
/// <param name="GapsAllowed">Whether frame numbers may skip.</param>
/// <param name="WidthInMacroblocks">The width of the pictures in macroblocks.</param>
/// <param name="HeightInMapUnits">The height of the pictures in map units: macroblocks, or pairs of them when fields can be coded.</param>
/// <param name="FrameMacroblocksOnly">Whether every picture is a frame of progressive macroblocks.</param>
/// <param name="MacroblockAdaptiveFrameField">Whether frames can code macroblocks as field or frame pairs.</param>
/// <param name="Direct8x8Inference">Whether direct prediction works on 8x8 blocks.</param>
/// <param name="Crop">The cropping.</param>
/// <param name="MaxNumberReorderFrames">The most pictures that precede any picture in decoding order and follow it in output order, or -1 when the sequence does not say.</param>
[DebuggerDisplay("H264SequenceParameterSet: identifier {Identifier}, {WidthInMacroblocks}x{HeightInMapUnits} map units, profile {ProfileIndicator}")]
internal sealed record H264SequenceParameterSet(
    int ProfileIndicator,
    int LevelIndicator,
    int Identifier,
    int ChromaFormat,
    bool SeparateColourPlanes,
    int BitDepthLuma,
    int BitDepthChroma,
    bool TransformBypass,
    H264ScalingLists? SequenceScaling,
    int Log2MaxFrameNumber,
    H264PictureOrderCountSettings PictureOrderCount,
    int MaxReferenceFrames,
    bool GapsAllowed,
    int WidthInMacroblocks,
    int HeightInMapUnits,
    bool FrameMacroblocksOnly,
    bool MacroblockAdaptiveFrameField,
    bool Direct8x8Inference,
    VideoCrop Crop,
    int MaxNumberReorderFrames)
{
    /// <summary>The profile indicator of the Extended profile, which has data partitioning and switching slices.</summary>
    internal const int ExtendedProfile = 88;

    /// <summary>The most frames a decoded picture buffer ever holds.</summary>
    private const int MaxDecodedPictureBufferFrames = 16;

    /// <summary>The chroma format of 4:2:0 video.</summary>
    private const int Format420 = 1;

    /// <summary>The chroma format of 4:2:2 video.</summary>
    private const int Format422 = 2;

    /// <summary>The luma samples a subsampled chroma sample covers along an axis, and the fields in a frame.</summary>
    private const int Subsampled = 2;

    /// <summary>The bit depth at which the quantiser range starts at zero.</summary>
    private const int BaseBitDepth = 8;

    /// <summary>The steps the quantiser range grows by for each bit of depth beyond 8.</summary>
    private const int QuantiserStepsPerBit = 6;

    /// <summary>Gets the scaling lists of the sequence: the ones it carries, or lists that scale nothing.</summary>
    internal H264ScalingLists Scaling => SequenceScaling ?? H264ScalingLists.FlatLists;

    /// <summary>Gets the most frames the decoded picture buffer may hold for the level and picture size, at most 16 (Table A-1).</summary>
    internal int DecodedPictureBufferFrames
    {
        get
        {
            var levels = LevelIndicators;
            var limits = MaxDecodedPictureBufferMacroblocks;
            var index = 0;
            while (index < levels.Length - 1 && levels[index] < LevelIndicator)
            {
                index++;
            }

            return Math.Clamp(limits[index] / (WidthInMacroblocks * HeightInMacroblocks), 1, MaxDecodedPictureBufferFrames);
        }
    }

    /// <summary>Gets the height of the pictures in macroblocks.</summary>
    internal int HeightInMacroblocks => FrameMacroblocksOnly ? HeightInMapUnits : HeightInMapUnits << 1;

    /// <summary>Gets the type of colour array the slices use: the chroma format, or 0 when the planes are coded separately.</summary>
    internal int ChromaArrayType => SeparateColourPlanes ? 0 : ChromaFormat;

    /// <summary>Gets the pixels across a luma sample that a chroma sample covers: 2 for 4:2:0 and 4:2:2, otherwise 1.</summary>
    internal int ChromaWidthDivisor => ChromaFormat is Format420 or Format422 ? Subsampled : 1;

    /// <summary>Gets the pixels down a luma sample that a chroma sample covers: 2 for 4:2:0, otherwise 1.</summary>
    internal int ChromaHeightDivisor => ChromaFormat == Format420 ? Subsampled : 1;

    /// <summary>Gets the luma samples that one unit of the cropping offsets covers across a picture.</summary>
    internal int CropUnitX => ChromaArrayType == 0 ? 1 : ChromaWidthDivisor;

    /// <summary>Gets the luma lines that one unit of the cropping offsets covers down a picture.</summary>
    internal int CropUnitY => (ChromaArrayType == 0 ? 1 : ChromaHeightDivisor) * (FrameMacroblocksOnly ? 1 : Subsampled);

    /// <summary>Gets how far the quantiser range of the luma samples reaches below zero: 6 for each bit beyond 8.</summary>
    internal int QuantiserBitDepthOffsetLuma => QuantiserStepsPerBit * (BitDepthLuma - BaseBitDepth);

    /// <summary>Gets how far the quantiser range of the chroma samples reaches below zero: 6 for each bit beyond 8.</summary>
    internal int QuantiserBitDepthOffsetChroma => QuantiserStepsPerBit * (BitDepthChroma - BaseBitDepth);

    /// <summary>Gets the level_idc values of Table A-1, in order.</summary>
    private static ReadOnlySpan<byte> LevelIndicators => [0x09, 0x0A, 0x0B, 0x0C, 0x0D, 0x14, 0x15, 0x16, 0x1E, 0x1F, 0x20, 0x28, 0x29, 0x2A, 0x32, 0x33, 0x34];

    /// <summary>Gets the macroblocks the decoded picture buffer may hold at each of those levels (MaxDpbMbs).</summary>
    private static ReadOnlySpan<int> MaxDecodedPictureBufferMacroblocks =>
    [
        0x018C, 0x018C, 0x0384, 0x0948, 0x0948, 0x0948, 0x1290, 0x1FA4, 0x1FA4, 0x4650, 0x5000, 0x8000, 0x8000, 0x8800, 0x1AF40, 0x2D000, 0x2D000,
    ];
}
