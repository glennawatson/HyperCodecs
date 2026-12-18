// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Walks the affine inverse by adding the integer step and carrying the fractional step.</summary>
/// <param name="index">The first unclipped sample index.</param>
/// <param name="phase">The first fractional sample phase.</param>
/// <param name="step">The whole-sample increment.</param>
/// <param name="delta">The fractional increment.</param>
/// <param name="interval">The denominator of the fractional increment.</param>
internal ref struct Jpeg2000RegistrationAxisCursor(long index, long phase, long step, long delta, long interval)
{
    /// <summary>The unclipped index of the next native sample.</summary>
    private long _index = index;

    /// <summary>The current fractional displacement within the sample interval.</summary>
    private long _phase = phase;

    /// <summary>Returns the native index and advances to the next position.</summary>
    /// <returns>An unclipped native index.</returns>
    internal long Next()
    {
        var current = _index;
        var nextPhase = _phase + delta;
        if (nextPhase >= interval)
        {
            nextPhase -= interval;
            _index++;
        }

        _phase = nextPhase;
        _index += step;
        return current;
    }
}
