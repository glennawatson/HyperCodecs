// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Webp;

namespace HyperCodecs.Video.Vp8;

/// <summary>Reference slot operations applied after a picture has been reconstructed and filtered.</summary>
/// <param name="RefreshLast">Whether this picture becomes the last reference.</param>
/// <param name="RefreshGolden">Whether this picture becomes the golden reference.</param>
/// <param name="RefreshAlternate">Whether this picture becomes the alternate reference.</param>
/// <param name="CopyGolden">The copy operation for the golden reference.</param>
/// <param name="CopyAlternate">The copy operation for the alternate reference.</param>
/// <param name="GoldenBias">Whether golden motion uses the opposite direction.</param>
/// <param name="AlternateBias">Whether alternate motion uses the opposite direction.</param>
/// <param name="RefreshEntropy">Whether to keep changed probability tables for the next packet.</param>
internal readonly record struct Vp8ReferenceUpdate(
    bool RefreshLast,
    bool RefreshGolden,
    bool RefreshAlternate,
    int CopyGolden,
    int CopyAlternate,
    bool GoldenBias,
    bool AlternateBias,
    bool RefreshEntropy)
{
    /// <summary>The width of the reference buffer copy selector.</summary>
    private const int CopyBits = 2;

    /// <summary>The selector for the other long-term reference.</summary>
    private const int CopyOther = 2;

    /// <summary>Reads the reference refresh, copy and sign flags in wire order.</summary>
    /// <param name="bits">The current position in the boolean-coded partition.</param>
    /// <param name="key">Whether the frame is independently coded.</param>
    /// <returns>The decoded values for the current frame or prediction unit.</returns>
    internal static Vp8ReferenceUpdate Read(scoped ref Vp8Boolean bits, bool key)
    {
        if (key)
        {
            return new(true, true, true, 0, 0, false, false, bits.Flag());
        }

        var golden = bits.Flag();
        var alternate = bits.Flag();
        var copyGolden = golden ? 0 : ReadCopy(ref bits);
        var copyAlternate = alternate ? 0 : ReadCopy(ref bits);
        var goldenBias = bits.Flag();
        var alternateBias = bits.Flag();
        var entropy = bits.Flag();
        return new(bits.Flag(), golden, alternate, copyGolden, copyAlternate, goldenBias, alternateBias, entropy);
    }

    /// <summary>Resolves the sign convention used by an inter reference.</summary>
    /// <param name="reference">The reference frame selector.</param>
    /// <returns>Whether to reverse a vector that uses this reference.</returns>
    internal bool Bias(Vp8Reference reference) => (reference == Vp8Reference.Golden && GoldenBias)
        || (reference == Vp8Reference.Alternate && AlternateBias);

    /// <summary>Reads a validated reference copy mode.</summary>
    /// <param name="bits">The current position in the boolean-coded partition.</param>
    /// <returns>The validated reference copy selector.</returns>
    /// <exception cref="InvalidDataException">The bitstream uses a reserved reference copy selector.</exception>
    private static int ReadCopy(scoped ref Vp8Boolean bits)
    {
        var mode = bits.Literal(CopyBits);
        return mode <= CopyOther ? mode : throw new InvalidDataException("Reserved VP8 reference copy mode.");
    }
}
