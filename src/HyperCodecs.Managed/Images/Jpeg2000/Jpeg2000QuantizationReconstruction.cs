// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>The reconstruction properties of a truncated or complete code-block.</summary>
/// <param name="HalfScale">The quantizer step divided by two to preserve half-bit precision.</param>
/// <param name="Midpoint">The midpoint of the last bit-plane reconstructed in this block, in half units.</param>
/// <param name="UnrefinedThreshold">The boundary for coefficients that missed the current refinement pass.</param>
internal readonly record struct Jpeg2000QuantizationReconstruction(float HalfScale, int Midpoint, int UnrefinedThreshold)
{
    /// <summary>Gets whether an integer coefficient may have one or more missing low bits.</summary>
    internal bool HasReversibleMidpoint => Midpoint > 1 || UnrefinedThreshold != int.MaxValue;

    /// <summary>Finds the magnitude intervals implied by the final pass (T.800 D.3 and E.1.1.2).</summary>
    /// <param name="packet">The coding passes in the packet.</param>
    /// <param name="scale">The step size of the parent subband.</param>
    /// <returns>The reconstruction properties for the available codeword.</returns>
    internal static Jpeg2000QuantizationReconstruction ForPacket(Jpeg2000Packet packet, float scale)
    {
        const int PassesPerPlane = 3;
        const int AfterPropagation = 2;
        var plane = packet.BitPlanes - 1 - ((packet.Passes + 1) / PassesPerPlane);
        return AtPlane(plane, (uint)packet.Passes % PassesPerPlane == AfterPropagation, scale);
    }

    /// <summary>Finds the reconstruction midpoint for a final restored plane.</summary>
    /// <param name="plane">The last available magnitude plane.</param>
    /// <param name="afterPropagation">Whether the final pass did not refine previously significant coefficients.</param>
    /// <param name="scale">The parent subband's quantizer scale.</param>
    /// <returns>The available magnitude intervals.</returns>
    internal static Jpeg2000QuantizationReconstruction AtPlane(int plane, bool afterPropagation, float scale)
    {
        const float Half = 0.5F;
        var midpoint = 1 << plane;
        var threshold = afterPropagation ? midpoint + midpoint : int.MaxValue;
        return new(scale * Half, midpoint, threshold);
    }

    /// <summary>Rounds the center of a partial magnitude toward zero, preserving the coefficient's sign.</summary>
    /// <param name="value">The known signed magnitude.</param>
    /// <returns>The integer coefficient from T.800 E.1.2.2.</returns>
    internal int RestoreReversible(int value)
    {
        var interval = Math.Abs(value) >= UnrefinedThreshold ? UnrefinedThreshold : Midpoint;
        return value + (Math.Sign(value) * (interval >> 1));
    }
}
