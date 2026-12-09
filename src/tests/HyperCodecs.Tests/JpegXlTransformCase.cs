// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>A colour transform variant with the coded samples and the colour it restores.</summary>
/// <param name="Name">The case name shown in the test report.</param>
/// <param name="Variant">The variant number.</param>
/// <param name="Coded">The three coded samples of the pixel.</param>
/// <param name="Restored">The red, green and blue samples restored from them.</param>
public sealed record JpegXlTransformCase(string Name, int Variant, int[] Coded, byte[] Restored)
{
    /// <inheritdoc />
    public override string ToString() => Name;
}
