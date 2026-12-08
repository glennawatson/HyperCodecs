// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>A named JPEG XT specification payload.</summary>
/// <param name="Name">The case name shown in the test report.</param>
/// <param name="Specification">The payload of the specification box.</param>
public sealed record JpegXtSpecificationCase(string Name, byte[] Specification)
{
    /// <inheritdoc />
    public override string ToString() => Name;
}
