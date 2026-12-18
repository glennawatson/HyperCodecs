// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;

namespace HyperCodecs.Video.MpegVideo;

/// <summary>Reads macroblock type codes and their optional transform layout and block mask.</summary>
internal static class MpegVideoMacroblockModes
{
    /// <summary>Reads the flags selecting intra, prediction and transform data.</summary>
    /// <param name="bits">The macroblock at its type code.</param>
    /// <param name="type">The current picture type.</param>
    /// <returns>The macroblock flags.</returns>
    internal static MpegVideoMacroblockMode Read(scoped ref MostSignificantBitReader bits, MpegVideoPictureType type) => type switch
    {
        MpegVideoPictureType.Intra => ReadIntra(ref bits),
        MpegVideoPictureType.Predictive => (MpegVideoMacroblockMode)MpegVideoVariableLengthCode.Read(ref bits, MpegVideoPredictionVlcs.ForwardMacroblocks),
        MpegVideoPictureType.Bidirectional => (MpegVideoMacroblockMode)MpegVideoVariableLengthCode.Read(ref bits, MpegVideoPredictionVlcs.BidirectionalMacroblocks),
        _ => ReadConstantCoefficientMode(ref bits),
    };

    /// <summary>Reads the motion mode when it is not inferred from the picture header.</summary>
    /// <param name="bits">The slice immediately after the macroblock type.</param>
    /// <param name="mode">The macroblock flags that indicate whether there is a motion mode.</param>
    /// <param name="picture">The picture structure and implied motion mode.</param>
    /// <returns>The motion lattice used by the macroblock.</returns>
    /// <exception cref="InvalidDataException">The motion mode is missing or reserved.</exception>
    internal static MpegVideoMotionMode ReadMotionMode(scoped ref MostSignificantBitReader bits, MpegVideoMacroblockMode mode, in MpegVideoPictureCoding picture)
    {
        const int MotionTypeBits = 2;
        if (picture.FramePrediction || (mode & (MpegVideoMacroblockMode.Forward | MpegVideoMacroblockMode.Backward)) == 0)
        {
            return picture.IsField ? MpegVideoMotionMode.Field : MpegVideoMotionMode.Frame;
        }

        var type = (MpegVideoMotionMode)bits.Read(MotionTypeBits);
        if (type == 0)
        {
            throw new InvalidDataException("Reserved MPEG-2 frame motion type.");
        }

        return picture.IsField && type == MpegVideoMotionMode.Frame ? MpegVideoMotionMode.Field16By8 : type;
    }

    /// <summary>Reads a coded block pattern, or infers it for an entirely intra or uncoded macroblock.</summary>
    /// <param name="bits">The slice at the optional coded block pattern.</param>
    /// <param name="mode">The macroblock type.</param>
    /// <param name="sequence">The chroma layout.</param>
    /// <returns>The coded block flags, in descending bit order.</returns>
    /// <exception cref="InvalidDataException">The mask is empty or missing despite the macroblock flag.</exception>
    internal static int ReadPattern(scoped ref MostSignificantBitReader bits, MpegVideoMacroblockMode mode, MpegVideoSequence sequence)
    {
        const int BaseBlocks = 6;
        var count = MpegVideoMacroblockBlocks.Count(sequence);
        if ((mode & MpegVideoMacroblockMode.Intra) != 0)
        {
            return (1 << count) - 1;
        }

        if ((mode & MpegVideoMacroblockMode.Pattern) == 0)
        {
            return 0;
        }

        var pattern = MpegVideoVariableLengthCode.Read(ref bits, MpegVideoPredictionVlcs.CodedBlockPattern);
        var extra = count - BaseBlocks;
        pattern = (pattern << extra) | (int)bits.Read(extra);
        if (pattern == 0 || bits.IsOverrun)
        {
            throw new InvalidDataException("Invalid MPEG coded block pattern.");
        }

        return pattern;
    }

    /// <summary>Reads one of the two intra macroblock types (H.262 Table B.2).</summary>
    /// <param name="bits">The start of the macroblock.</param>
    /// <returns>Intra, with or without a new quantizer scale.</returns>
    /// <exception cref="InvalidDataException">The type is not a valid intra code.</exception>
    private static MpegVideoMacroblockMode ReadIntra(scoped ref MostSignificantBitReader bits)
    {
        if (bits.ReadBit())
        {
            return MpegVideoMacroblockMode.Intra;
        }

        if (!bits.ReadBit())
        {
            throw new InvalidDataException("Invalid MPEG intra macroblock type.");
        }

        return MpegVideoMacroblockMode.Intra | MpegVideoMacroblockMode.Quantizer;
    }

    /// <summary>Reads the only macroblock type code permitted in an MPEG-1 D-picture.</summary>
    /// <param name="bits">The macroblock type bit.</param>
    /// <returns>The intra macroblock flag.</returns>
    /// <exception cref="InvalidDataException">The D-picture type bit is missing or zero.</exception>
    private static MpegVideoMacroblockMode ReadConstantCoefficientMode(scoped ref MostSignificantBitReader bits) =>
        bits.ReadBit() ? MpegVideoMacroblockMode.Intra : throw new InvalidDataException("Invalid MPEG-1 D-picture macroblock type.");
}
