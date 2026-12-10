// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Images.Svg;

/// <summary>A run of characters in a text buffer.</summary>
/// <param name="Start">The first character.</param>
/// <param name="End">The character after the last.</param>
[DebuggerDisplay("SvgTextRange {Start} to {End}")]
internal readonly record struct SvgTextRange(int Start, int End)
{
    /// <summary>Gets the run from a buffer, or empty text when the run is empty.</summary>
    /// <param name="text">The buffer holding the run.</param>
    /// <returns>The characters.</returns>
    internal ReadOnlyMemory<char> Slice(char[] text) => End == Start ? default : text.AsMemory(Start, End - Start);
}
