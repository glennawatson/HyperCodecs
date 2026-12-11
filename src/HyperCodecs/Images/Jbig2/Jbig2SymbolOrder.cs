// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jbig2;

/// <summary>A symbol's key in height-class transmission order.</summary>
/// <param name="Size">The bitmap dimensions.</param>
/// <param name="Identifier">The symbol's discovery order.</param>
internal readonly record struct Jbig2SymbolOrder(ImageSize Size, int Identifier) : IComparable<Jbig2SymbolOrder>
{
    /// <summary>Orders symbols by height, then width, then discovery order.</summary>
    /// <param name="other">The other symbol.</param>
    /// <returns>The relative order of the symbols.</returns>
    public int CompareTo(Jbig2SymbolOrder other)
    {
        var height = Size.Height.CompareTo(other.Size.Height);
        if (height != 0)
        {
            return height;
        }

        var width = Size.Width.CompareTo(other.Size.Width);
        return width != 0 ? width : Identifier.CompareTo(other.Identifier);
    }
}
