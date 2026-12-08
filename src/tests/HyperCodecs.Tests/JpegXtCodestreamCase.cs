// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>A named JPEG XT codestream.</summary>
/// <param name="Name">The case name shown in the test report.</param>
/// <param name="Codestream">The encoded bytes.</param>
public sealed record JpegXtCodestreamCase(string Name, byte[] Codestream)
{
    /// <inheritdoc />
    public override string ToString() => Name;
}
