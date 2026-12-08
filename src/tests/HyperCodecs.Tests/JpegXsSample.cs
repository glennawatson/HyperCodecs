// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>A synthetic JPEG XS stream with a known first sample.</summary>
/// <param name="Name">The case name shown in the test report.</param>
/// <param name="Options">The stream description.</param>
/// <param name="Expected">The expected value of the first sample.</param>
public sealed record JpegXsSample(string Name, JpegXsTestOptions Options, byte Expected)
{
    /// <inheritdoc />
    public override string ToString() => Name;
}
