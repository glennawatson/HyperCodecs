// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>A named JPEG XL file built from boxes.</summary>
/// <param name="Name">The case name shown in the test report.</param>
/// <param name="File">The encoded bytes.</param>
public sealed record JpegXlBoxCase(string Name, byte[] File)
{
    /// <inheritdoc />
    public override string ToString() => Name;
}
