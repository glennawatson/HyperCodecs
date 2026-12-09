// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;

namespace HyperCodecs.Video.MpegVideo;

/// <summary>Reconstructs frame or field vectors and tracks the predictors within one slice.</summary>
internal ref struct MpegVideoMotionState
{
    /// <summary>The motion code magnitude and packed-value bias in Table B.10.</summary>
    private const int MotionMagnitude = 16;

    /// <summary>The greatest permitted H.262 motion vector range code.</summary>
    private const int MaximumRangeCode = 9;

    /// <summary>Gets the directions enabled in the preceding predicted macroblock.</summary>
    internal MpegVideoMacroblockMode Directions { readonly get; private set; }

    /// <summary>Gets the most recently decoded forward motion predictor.</summary>
    internal MpegVideoMotionDirection Forward { readonly get; private set; }

    /// <summary>Gets the most recently decoded backward motion predictor.</summary>
    internal MpegVideoMotionDirection Backward { readonly get; private set; }

    /// <summary>Gets the lattice of the current motion prediction.</summary>
    internal MpegVideoMotionMode Mode { readonly get; private set; }

    /// <summary>Gets the short differential of a dual-prime opposite-parity vector.</summary>
    internal MpegVideoVector Differential { readonly get; private set; }

    /// <summary>Reads the H.262 Table B.11 short differential.</summary>
    /// <param name="bits">The slice at the start of the differential.</param>
    /// <returns>Zero, positive one or negative one.</returns>
    /// <exception cref="InvalidDataException">The slice ends during the differential.</exception>
    internal static int ReadDifferential(scoped ref MostSignificantBitReader bits)
    {
        if (!bits.ReadBit())
        {
            return 0;
        }

        var negative = bits.ReadBit();
        if (bits.IsOverrun)
        {
            throw new InvalidDataException("Truncated MPEG-2 dual-prime differential.");
        }

        return negative ? -1 : 1;
    }

    /// <summary>Updates active motion predictors for a coded frame-based macroblock.</summary>
    /// <param name="bits">The macroblock at its optional motion vectors.</param>
    /// <param name="mode">Its macroblock type.</param>
    /// <param name="plan">The picture type, structure and vector ranges.</param>
    /// <param name="lattice">The coordinate lattice of the coded vectors.</param>
    /// <exception cref="InvalidDataException">The picture does not permit dual-prime motion.</exception>
    internal void Read(scoped ref MostSignificantBitReader bits, MpegVideoMacroblockMode mode, in MpegVideoSlicePlan plan, MpegVideoMotionMode lattice)
    {
        Mode = lattice;
        Directions = mode & (MpegVideoMacroblockMode.Forward | MpegVideoMacroblockMode.Backward);
        if (lattice == MpegVideoMotionMode.DualPrime)
        {
            if (plan.Header.Type != MpegVideoPictureType.Predictive)
            {
                throw new InvalidDataException("Dual-prime motion is only permitted in MPEG-2 P-pictures.");
            }

            ReadDualPrime(ref bits, plan.Header.Forward);
            return;
        }

        if ((Directions & MpegVideoMacroblockMode.Forward) != 0)
        {
            Forward = ReadDirection(ref bits, plan.Header.Forward, Forward, lattice, plan.Picture.IsField);
        }
        else if (plan.Header.Type == MpegVideoPictureType.Predictive)
        {
            UseZeroForward(plan.Picture);
        }

        if ((Directions & MpegVideoMacroblockMode.Backward) != 0)
        {
            Backward = ReadDirection(ref bits, plan.Header.Backward, Backward, lattice, plan.Picture.IsField);
        }
    }

    /// <summary>Sets the implicit zero vector for a skipped or unpredicted P macroblock.</summary>
    /// <param name="picture">The frame or single field to predict.</param>
    internal void UseZeroForward(in MpegVideoPictureCoding picture)
    {
        Forward = default;
        Directions = MpegVideoMacroblockMode.Forward;
        UseSkippedLattice(picture);
    }

    /// <summary>Uses the frame predictors or the same-parity field predictors for a skipped macroblock.</summary>
    /// <param name="picture">The frame or field being predicted.</param>
    internal void UseSkippedLattice(in MpegVideoPictureCoding picture)
    {
        Mode = picture.IsField ? MpegVideoMotionMode.Field : MpegVideoMotionMode.Frame;
        if (!picture.IsField)
        {
            return;
        }

        Forward = Forward with { TopReference = picture.Parity };
        Backward = Backward with { TopReference = picture.Parity };
    }

    /// <summary>Updates the forward predictor with an intra concealment vector without using it to reconstruct the block.</summary>
    /// <param name="bits">The coded concealment motion vector followed by its marker.</param>
    /// <param name="plan">The picture structure and forward motion range.</param>
    /// <exception cref="InvalidDataException">The concealment motion vector has no valid marker.</exception>
    internal void ReadConcealment(scoped ref MostSignificantBitReader bits, in MpegVideoSlicePlan plan)
    {
        var field = plan.Picture.IsField;
        var mode = field ? MpegVideoMotionMode.Field : MpegVideoMotionMode.Frame;
        Forward = ReadDirection(ref bits, plan.Header.Forward, Forward, mode, field);
        Directions = MpegVideoMacroblockMode.None;
        if (!bits.ReadBit())
        {
            throw new InvalidDataException("Missing MPEG-2 concealment motion marker.");
        }
    }

    /// <summary>Decodes the vectors and reference parity bits for one prediction direction.</summary>
    /// <param name="bits">The bitstream at the direction's first motion field.</param>
    /// <param name="code">The motion range of each component.</param>
    /// <param name="prior">The predictors in frame units.</param>
    /// <param name="lattice">Whether this macroblock predicts its fields separately.</param>
    /// <param name="fieldPicture">Whether the enclosing coded picture is a single field.</param>
    /// <returns>The current motion predictors, still stored in frame units.</returns>
    private static MpegVideoMotionDirection ReadDirection(
        scoped ref MostSignificantBitReader bits,
        MpegVideoVectorCode code,
        MpegVideoMotionDirection prior,
        MpegVideoMotionMode lattice,
        bool fieldPicture)
    {
        if (lattice == MpegVideoMotionMode.Frame)
        {
            var vector = ReadVector(ref bits, code, prior.Top, 0);
            return new(vector, vector, 0, 0);
        }

        var topReference = (int)bits.Read(1);
        var top = ReadVector(ref bits, code, prior.Top, 1);
        if (fieldPicture && lattice == MpegVideoMotionMode.Field)
        {
            return new(top, top, topReference, topReference);
        }

        var bottomReference = (int)bits.Read(1);
        var bottom = ReadVector(ref bits, code, prior.Bottom, 1);
        return new(top, bottom, topReference, bottomReference);
    }

    /// <summary>Decodes both components of one prediction vector.</summary>
    /// <param name="bits">The slice at the first vector component.</param>
    /// <param name="code">The available range in both directions.</param>
    /// <param name="prior">The last vector on this lattice.</param>
    /// <param name="lineShift">An exponent of one for field-sized rows.</param>
    /// <returns>The updated predictor, before applying MPEG-1 full-pel scaling.</returns>
    private static MpegVideoVector ReadVector(scoped ref MostSignificantBitReader bits, MpegVideoVectorCode code, MpegVideoVector prior, int lineShift) =>
        new(ReadComponent(ref bits, code.Horizontal, prior.X), ReadComponent(ref bits, code.Vertical, prior.Y >> lineShift) << lineShift);

    /// <summary>Reads a differential motion component and wraps the sum into its signed range.</summary>
    /// <param name="bits">The slice at one motion component.</param>
    /// <param name="rangeCode">The f_code for this component.</param>
    /// <param name="prior">The last coded value in this direction.</param>
    /// <returns>The current motion component.</returns>
    /// <exception cref="InvalidDataException">The motion range is reserved or the code is incomplete.</exception>
    private static int ReadComponent(scoped ref MostSignificantBitReader bits, int rangeCode, int prior)
    {
        if (rangeCode is < 1 or > MaximumRangeCode)
        {
            throw new InvalidDataException("Reserved MPEG motion vector range.");
        }

        var code = MpegVideoVariableLengthCode.Read(ref bits, MpegVideoPredictionVlcs.MotionCode) - MotionMagnitude;
        if (code == 0)
        {
            return prior;
        }

        var residualBits = rangeCode - 1;
        var scale = 1 << residualBits;
        var residual = (int)bits.Read(residualBits);
        var delta = Math.Sign(code) * (((Math.Abs(code) - 1) * scale) + residual + 1);
        var boundary = MotionMagnitude * scale;
        var mask = (boundary << 1) - 1;
        if (bits.IsOverrun || delta >= boundary)
        {
            throw new InvalidDataException("Invalid MPEG motion vector differential.");
        }

        return ((prior + delta + boundary) & mask) - boundary;
    }

    /// <summary>Reads the shared same-field vector and the two interleaved dual-prime differential codes.</summary>
    /// <param name="bits">The predictor's motion syntax.</param>
    /// <param name="code">The available range of the two components.</param>
    private void ReadDualPrime(scoped ref MostSignificantBitReader bits, MpegVideoVectorCode code)
    {
        var x = ReadComponent(ref bits, code.Horizontal, Forward.Top.X);
        var deltaX = ReadDifferential(ref bits);
        var y = ReadComponent(ref bits, code.Vertical, Forward.Top.Y >> 1);
        var deltaY = ReadDifferential(ref bits);
        var vector = new MpegVideoVector(x, y << 1);
        Forward = new(vector, vector, 0, 1);
        Differential = new(deltaX, deltaY);
    }
}
