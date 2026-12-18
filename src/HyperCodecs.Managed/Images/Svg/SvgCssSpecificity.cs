// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Svg;

/// <summary>The three CSS selector specificity columns, compared independently.</summary>
/// <param name="Identifiers">The number of identifier selectors.</param>
/// <param name="Classes">The number of classes and pseudo-classes.</param>
/// <param name="Types">The number of non-universal type selectors.</param>
internal readonly record struct SvgCssSpecificity(int Identifiers, int Classes, int Types)
{
    /// <summary>Compares the specificity columns in descending significance.</summary>
    /// <param name="other">The competing selector's specificity.</param>
    /// <returns>Positive for a stronger selector, negative for a weaker one, zero for a tie.</returns>
    internal int Compare(SvgCssSpecificity other)
    {
        if (Identifiers != other.Identifiers)
        {
            return Identifiers.CompareTo(other.Identifiers);
        }

        return Classes != other.Classes ? Classes.CompareTo(other.Classes) : Types.CompareTo(other.Types);
    }
}
