// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>A tree property, its split threshold and the plane the split produces.</summary>
/// <param name="Name">The case name shown in the test report.</param>
/// <param name="Property">The property number.</param>
/// <param name="Threshold">The packed threshold token.</param>
/// <param name="Plane">The expected samples in raster order.</param>
public sealed record JpegXlPropertyCase(string Name, uint Property, uint Threshold, byte[] Plane)
{
    /// <inheritdoc />
    public override string ToString() => Name;
}
