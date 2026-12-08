// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Identifies the metadata to write around one codestream.</summary>
/// <param name="Options">The colour and opacity declarations.</param>
/// <param name="Jpx">Whether to use Part 2 box semantics.</param>
internal readonly record struct Jpeg2000FileHeaderWrapper(Jpeg2000FileOptions Options, bool Jpx)
{
    /// <summary>Gets or initializes whether the codestream uses Annex K point transforms.</summary>
    internal bool HasNonlinearity { get; init; }

    /// <summary>Gets or initializes whether the codestream uses high throughput block coding, which selects the JPH brand (T.814 D.3).</summary>
    internal bool HighThroughput { get; init; }
}
