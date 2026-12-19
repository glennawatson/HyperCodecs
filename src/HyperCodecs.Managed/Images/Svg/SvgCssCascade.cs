// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Svg;

/// <summary>Holds the author-cascade winners for one SVG element without a heap dictionary.</summary>
internal ref struct SvgCssCascade
{
    /// <summary>The property slots, including the unused zero value.</summary>
    internal const int Count = (int)SvgStyle.Property.DashOffset + 1;

    /// <summary>The priority boost that puts all important declarations above all normal declarations.</summary>
    private const int ImportantPriority = 2;

    /// <summary>The winning candidate for each property, in property order.</summary>
    private Choices _choices;

    /// <summary>Submits a declaration in source order.</summary>
    /// <param name="declaration">The declaration from a matching rule or style attribute.</param>
    /// <param name="specificity">The rule's selector specificity.</param>
    /// <param name="inline">Whether the declaration came from the style attribute.</param>
    internal void Consider(in SvgCssDeclaration declaration, SvgCssSpecificity specificity, bool inline)
    {
        if (declaration.Property == SvgStyle.Property.Other)
        {
            return;
        }

        var priority = 1 + (declaration.Important ? ImportantPriority : 0) + (inline ? 1 : 0);
        ref var choice = ref _choices[(int)declaration.Property];
        if (priority > choice.Priority || (priority == choice.Priority && specificity.Compare(choice.Specificity) >= 0))
        {
            choice = new(declaration.Value, priority, specificity);
        }
    }

    /// <summary>Reads the author declarations in a style attribute.</summary>
    /// <param name="declarations">The style attribute text, if any.</param>
    internal void AddInline(ReadOnlyMemory<char> declarations)
    {
        while (SvgCssDeclaration.Read(ref declarations, out var declaration))
        {
            Consider(declaration, default, inline: true);
        }
    }

    /// <summary>Reads the winning value for one presentation property.</summary>
    /// <param name="property">The property whose author declaration is requested.</param>
    /// <returns>The winning value, or an empty memory when no rule supplied it.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal readonly ReadOnlyMemory<char> Value(SvgStyle.Property property) => _choices[(int)property].Value;

    /// <summary>The winner for one presentation property.</summary>
    /// <param name="Value">The declaration text.</param>
    /// <param name="Priority">The importance and inline origin.</param>
    /// <param name="Specificity">The selector specificity used to break priority ties.</param>
    private readonly record struct Choice(ReadOnlyMemory<char> Value, int Priority, SvgCssSpecificity Specificity);

    /// <summary>A stack-local buffer that can contain the managed references in declarations.</summary>
    [InlineArray(Count)]
    private struct Choices
    {
        /// <summary>The first result in property order.</summary>
        private Choice _first;

        /// <summary>Gets the first result, which the inline array layout is built on.</summary>
        [UnscopedRef]
        internal ref Choice First => ref _first;
    }
}
