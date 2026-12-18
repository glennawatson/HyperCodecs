// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Svg;

/// <summary>An absolute SVG dash length or a fraction of the current viewport diagonal.</summary>
/// <param name="Value">The absolute length or percentage expressed as a fraction.</param>
/// <param name="Relative">Whether the value is a viewport fraction.</param>
internal readonly record struct SvgDashLength(float Value, bool Relative)
{
    /// <summary>Reads an inherited dash offset, retaining the inherited value if this declaration is invalid.</summary>
    /// <param name="source">The trimmed presentation value.</param>
    /// <param name="fallback">The inherited offset.</param>
    /// <returns>The parsed offset or the fallback.</returns>
    internal static SvgDashLength Read(ReadOnlySpan<char> source, SvgDashLength fallback)
    {
        if (source.SequenceEqual("initial"))
        {
            return default;
        }

        return TryRead(source, out var length) ? length : fallback;
    }

    /// <summary>Reads a supported CSS length or percentage under SVG 2 §13.5.6.</summary>
    /// <param name="source">One trimmed length token.</param>
    /// <param name="length">Receives the numeric length and its reference frame.</param>
    /// <returns>True if the token is a supported finite value.</returns>
    internal static bool TryRead(ReadOnlySpan<char> source, out SvgDashLength length)
    {
        var value = SvgLengths.Read(source, 1, float.NaN);
        length = new(value, source.EndsWith("%", StringComparison.Ordinal));
        return float.IsFinite(value);
    }

    /// <summary>Resolves a dash length in the same coordinate space as its outline.</summary>
    /// <param name="diagonal">The normalized viewport diagonal in user units.</param>
    /// <param name="pathScale">The ratio of the physical path length to the author's declared length.</param>
    /// <returns>The resolved dash distance.</returns>
    internal double Resolve(float diagonal, double pathScale) => (Relative ? (double)Value * diagonal : Value) * pathScale;
}
