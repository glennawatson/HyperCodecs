// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jbig2;

/// <summary>The base symbol data and optional lossless refinement dictionary for a batch.</summary>
/// <param name="originals">The directly coded base dictionary payload.</param>
/// <param name="refinements">The refinement dictionary payload, or empty when not used.</param>
internal readonly ref struct SharedDictionaryPayload(ReadOnlySpan<byte> originals, ReadOnlySpan<byte> refinements)
{
    /// <summary>Gets the base symbol dictionary payload.</summary>
    internal ReadOnlySpan<byte> Originals { get; } = originals;

    /// <summary>Gets the optional refinement dictionary payload.</summary>
    internal ReadOnlySpan<byte> Refinements { get; } = refinements;

    /// <summary>Gets the complete encoded globals size including both segment headers when present.</summary>
    internal long Length => (long)Originals.Length + Jbig2Encoder.SegmentHeaderLength
        + (Refinements.IsEmpty ? 0 : (long)Refinements.Length + SharedBilevelSegments.TextHeaderLength);
}
