// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>A predictor and the plane it produces from unit residuals.</summary>
/// <param name="Name">The case name shown in the test report.</param>
/// <param name="Predictor">The predictor number.</param>
/// <param name="Plane">The expected samples in raster order.</param>
public sealed record JpegXlPlaneCase(string Name, uint Predictor, byte[] Plane)
{
    /// <inheritdoc />
    public override string ToString() => Name;
}
