// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using HyperCodecs.Bits;

namespace HyperCodecs.Video.H263;

/// <summary>Reads and writes the Annex P.2 reference picture resampling parameters.</summary>
internal static class H263ReferenceWarpHeader
{
    /// <summary>The greatest permitted absolute displacement in half-luma-pixel units.</summary>
    private const int MaximumDisplacement = 4_095;

    /// <summary>The width of a warping accuracy or fill mode field.</summary>
    private const int FieldBits = 2;

    /// <summary>The code for half-sample accuracy.</summary>
    private const uint HalfPixelCode = 0b10;

    /// <summary>The code for sixteenth-sample accuracy.</summary>
    private const uint SixteenthPixelCode = 0b11;

    /// <summary>The mask that maps fill modes from their bitstream order.</summary>
    private const uint FillModeMask = 0b11;

    /// <summary>The bit width of a fill color component.</summary>
    private const int ColorBits = 8;

    /// <summary>Reads an explicit warp before PQUANT.</summary>
    /// <param name="reader">The reader at the first warping displacement accuracy bit.</param>
    /// <returns>The resampling parameters for the current picture.</returns>
    /// <exception cref="InvalidDataException">The accuracy, displacement or fill fields are invalid.</exception>
    internal static H263ReferenceWarp Read(scoped ref MostSignificantBitReader reader)
    {
        var precision = reader.Read(FieldBits) switch
        {
            HalfPixelCode => H263WarpPrecision.HalfPixel,
            SixteenthPixelCode => H263WarpPrecision.SixteenthPixel,
            _ => throw new InvalidDataException("Invalid H.263 warping displacement accuracy."),
        };
        var translation = ReadOffset(ref reader);
        var across = ReadOffset(ref reader);
        var down = ReadOffset(ref reader);
        var crossTerm = ReadOffset(ref reader);
        var fill = (H263WarpFill)(reader.Read(FieldBits) ^ FillModeMask);
        var color = fill == H263WarpFill.Color ? ReadColor(ref reader) : default;
        return new(translation, across, down, crossTerm, precision, fill, color);
    }

    /// <summary>Checks that an application's warp fits the permitted field ranges.</summary>
    /// <param name="warp">The warp to encode.</param>
    /// <exception cref="ArgumentOutOfRangeException">A field is outside its supported range.</exception>
    internal static void Validate(in H263ReferenceWarp warp)
    {
        if (warp.Precision is not (H263WarpPrecision.SixteenthPixel or H263WarpPrecision.HalfPixel)
            || warp.Fill is < H263WarpFill.Clip or > H263WarpFill.Color
            || !Fits(warp.Translation) || !Fits(warp.Across) || !Fits(warp.Down) || !Fits(warp.CrossTerm))
        {
            throw new ArgumentOutOfRangeException(nameof(warp), "An H.263 reference warp parameter is outside its permitted range.");
        }
    }

    /// <summary>Writes a validated explicit warp before PQUANT.</summary>
    /// <param name="writer">The output at RPRP.</param>
    /// <param name="warp">The chosen resampling parameters.</param>
    internal static void Write(scoped ref MostSignificantBitWriter writer, in H263ReferenceWarp warp)
    {
        writer.Write(warp.Precision == H263WarpPrecision.HalfPixel ? HalfPixelCode : SixteenthPixelCode, FieldBits);
        WriteOffset(ref writer, warp.Translation);
        WriteOffset(ref writer, warp.Across);
        WriteOffset(ref writer, warp.Down);
        WriteOffset(ref writer, warp.CrossTerm);
        writer.Write((uint)warp.Fill ^ FillModeMask, FieldBits);
        if (warp.Fill != H263WarpFill.Color)
        {
            return;
        }

        writer.Write(warp.FillColor.Luma, ColorBits);
        writer.Write(1, 1);
        writer.Write(warp.FillColor.BlueDifference, ColorBits);
        writer.Write(1, 1);
        writer.Write(warp.FillColor.RedDifference, ColorBits);
    }

    /// <summary>Checks that both terms fit the Annex P range.</summary>
    /// <param name="offset">The terms to check.</param>
    /// <returns>Whether the terms can be signalled.</returns>
    private static bool Fits(H263WarpOffset offset) =>
        offset.Horizontal is >= -MaximumDisplacement and <= MaximumDisplacement
        && offset.Vertical is >= -MaximumDisplacement and <= MaximumDisplacement;

    /// <summary>Reads one pair with the Table D.3 emulation prevention rule.</summary>
    /// <param name="reader">The reader before the pair.</param>
    /// <returns>The offset terms.</returns>
    /// <exception cref="InvalidDataException">A term is too large.</exception>
    private static H263WarpOffset ReadOffset(scoped ref MostSignificantBitReader reader)
    {
        var vector = H263ExtendedMotionCodes.Read(ref reader, default);
        var offset = new H263WarpOffset(vector.X, vector.Y);
        return Fits(offset) ? offset : throw new InvalidDataException("An H.263 warp displacement is outside its permitted range.");
    }

    /// <summary>Writes one pair with the Table D.3 emulation prevention rule.</summary>
    /// <param name="writer">The output before the pair.</param>
    /// <param name="offset">The offset terms.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void WriteOffset(scoped ref MostSignificantBitWriter writer, H263WarpOffset offset) =>
        H263ExtendedMotionCodes.Write(ref writer, new(offset.Horizontal, offset.Vertical), default);

    /// <summary>Reads the fill samples and validates both marker bits.</summary>
    /// <param name="reader">The reader at the luma fill sample.</param>
    /// <returns>The three fill samples.</returns>
    /// <exception cref="InvalidDataException">The required emulation prevention bits are absent.</exception>
    private static H263WarpColor ReadColor(scoped ref MostSignificantBitReader reader)
    {
        var luma = (byte)reader.Read(ColorBits);
        var blueMarker = reader.ReadBit();
        var blueDifference = (byte)reader.Read(ColorBits);
        var redMarker = reader.ReadBit();
        var redDifference = (byte)reader.Read(ColorBits);
        return blueMarker && redMarker
            ? new(luma, blueDifference, redDifference)
            : throw new InvalidDataException("Invalid H.263 warp fill color marker.");
    }
}
