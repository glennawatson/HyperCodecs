// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>A named way of writing part of a built JPEG XL group.</summary>
/// <param name="Name">The case name shown in the test report.</param>
/// <param name="Transforms">The writer of the part.</param>
public sealed record JpegXlStreamCase(string Name, Action<JpegXlTestBits> Transforms)
{
    /// <inheritdoc />
    public override string ToString() => Name;
}
