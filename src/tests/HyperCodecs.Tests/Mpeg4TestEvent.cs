// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>One hand-made coefficient event.</summary>
/// <param name="Kind">How the event is coded.</param>
/// <param name="Symbol">The index of the listed event, for the kinds that use one.</param>
/// <param name="Negative">Whether the level is negative.</param>
/// <param name="Last">Whether the event ends the block, for the escapes that write it out.</param>
/// <param name="Run">The run, for the escapes that write it out.</param>
/// <param name="Level">The level, for the escapes that write it out.</param>
internal sealed record Mpeg4TestEvent(Mpeg4TestEventKind Kind, int Symbol, bool Negative, bool Last, int Run, int Level)
{
    /// <summary>Makes a listed event.</summary>
    /// <param name="symbol">The index of the event in its table.</param>
    /// <param name="negative">Whether the level is negative.</param>
    /// <returns>The event.</returns>
    internal static Mpeg4TestEvent Plain(int symbol, bool negative = false) => new(Mpeg4TestEventKind.Plain, symbol, negative, false, 0, 0);

    /// <summary>Makes an event written with the first escape.</summary>
    /// <param name="symbol">The index of the event in its table.</param>
    /// <param name="negative">Whether the level is negative.</param>
    /// <returns>The event.</returns>
    internal static Mpeg4TestEvent First(int symbol, bool negative = false) => new(Mpeg4TestEventKind.FirstEscape, symbol, negative, false, 0, 0);

    /// <summary>Makes an event written with the second escape.</summary>
    /// <param name="symbol">The index of the event in its table.</param>
    /// <param name="negative">Whether the level is negative.</param>
    /// <returns>The event.</returns>
    internal static Mpeg4TestEvent Second(int symbol, bool negative = false) => new(Mpeg4TestEventKind.SecondEscape, symbol, negative, false, 0, 0);

    /// <summary>Makes an event written with the third escape.</summary>
    /// <param name="last">Whether the event ends the block.</param>
    /// <param name="run">The run.</param>
    /// <param name="level">The signed level.</param>
    /// <returns>The event.</returns>
    internal static Mpeg4TestEvent Third(bool last, int run, int level) => new(Mpeg4TestEventKind.ThirdEscape, 0, false, last, run, level);

    /// <summary>Makes an event written with the reversible escape.</summary>
    /// <param name="last">Whether the event ends the block.</param>
    /// <param name="run">The run.</param>
    /// <param name="level">The level magnitude.</param>
    /// <param name="negative">Whether the level is negative.</param>
    /// <returns>The event.</returns>
    internal static Mpeg4TestEvent Reversible(bool last, int run, int level, bool negative = false) => new(Mpeg4TestEventKind.ReversibleEscape, 0, negative, last, run, level);
}
