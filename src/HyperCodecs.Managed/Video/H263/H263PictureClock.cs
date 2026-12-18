// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Video.H263;

/// <summary>Sets the H.263 picture clock. The default value uses the standard CIF picture clock.</summary>
[DebuggerDisplay("Divisor = {Divisor}, fractional = {UsesFractionalPeriods}")]
public readonly record struct H263PictureClock
{
    /// <summary>The highest divisor that fits in the seven-bit clock field.</summary>
    private const int MaximumDivisor = 127;

    /// <summary>The bit selecting a conversion factor of 1001 instead of 1000.</summary>
    private const byte FractionalClockFlag = 0x80;

    /// <summary>Initializes a new instance of the <see cref="H263PictureClock"/> struct.</summary>
    /// <param name="divisor">The divisor from 1 to 127. The clock frequency is 1,800,000 divided by the divisor and conversion factor.</param>
    /// <param name="usesFractionalPeriods">Whether the conversion factor is 1001 instead of 1000.</param>
    /// <exception cref="ArgumentOutOfRangeException">The divisor is not in the permitted interval.</exception>
    public H263PictureClock(int divisor, bool usesFractionalPeriods)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(divisor);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(divisor, MaximumDivisor);
        Divisor = divisor;
        UsesFractionalPeriods = usesFractionalPeriods;
    }

    /// <summary>Gets the divisor, or zero when using the standard CIF clock.</summary>
    public int Divisor { get; }

    /// <summary>Gets whether the custom clock uses the 1001 conversion factor.</summary>
    public bool UsesFractionalPeriods { get; }

    /// <summary>Gets the complete custom picture clock frequency code.</summary>
    internal uint Code => (uint)Divisor | (UsesFractionalPeriods ? FractionalClockFlag : 0U);

    /// <summary>Gets whether the clock uses ten temporal reference bits.</summary>
    internal bool IsCustom => Divisor != 0;
}
