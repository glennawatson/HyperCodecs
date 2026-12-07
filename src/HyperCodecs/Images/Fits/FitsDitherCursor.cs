// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Fits;

/// <summary>The current start selector and the noise index within its run.</summary>
/// <param name="Offset">The current selector in the table.</param>
/// <param name="Index">The value used by the next pixel.</param>
internal readonly record struct FitsDitherCursor(int Offset, int Index)
{
    /// <summary>Gets the remaining values up to the next change of starting offset.</summary>
    internal ReadOnlySpan<float> Remaining => FitsDither.Remaining(Index);

    /// <summary>Moves past up to one contiguous run of values.</summary>
    /// <param name="count">The consumed count within the current run.</param>
    /// <returns>The next cursor.</returns>
    internal FitsDitherCursor Advance(int count) => Index + count == FitsDither.Length ? FitsDither.At((Offset + 1) % FitsDither.Length) : this with { Index = Index + count };
}
