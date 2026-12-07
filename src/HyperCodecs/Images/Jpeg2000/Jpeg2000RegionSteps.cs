// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Holds the separate magnitude intervals after realigning an ROI code-block.</summary>
/// <param name="Background">The interval when the coefficient is outside the region.</param>
/// <param name="Region">The interval when the coefficient belongs to the region.</param>
internal readonly record struct Jpeg2000RegionSteps(Jpeg2000QuantizationReconstruction Background, Jpeg2000QuantizationReconstruction Region)
{
    /// <summary>Determines the precision remaining in the ROI and the background.</summary>
    /// <param name="packet">The number of coded planes and available passes.</param>
    /// <param name="parameters">The unshifted subband precision and quantizer step.</param>
    /// <returns>The two restoration intervals.</returns>
    internal static Jpeg2000RegionSteps ForPacket(Jpeg2000Packet packet, Jpeg2000QuantizationParameters parameters)
    {
        const int AfterPropagation = 2;
        var plane = Jpeg2000CodingPasses.Plane(packet.BitPlanes, packet.Passes - 1);
        var propagation = (uint)packet.Passes % Jpeg2000CodingPasses.PassesPerPlane == AfterPropagation;
        var shifted = plane - parameters.RegionShift;
        return new(
            Jpeg2000QuantizationReconstruction.AtPlane(Math.Min(plane, parameters.BitPlanes), propagation, parameters.Scale),
            Jpeg2000QuantizationReconstruction.AtPlane(Math.Max(0, shifted), propagation && shifted >= 0, parameters.Scale));
    }
}
