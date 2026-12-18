// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Av1;

/// <summary>Reference and motion fields for a monochrome inter picture.</summary>
/// <param name="References">The seven three-bit slot numbers in LAST to ALTREF order.</param>
/// <param name="IntegerMotion">Whether motion-vector syntax infers whole-pixel precision.</param>
/// <param name="HighPrecision">Whether motion vectors carry an eighth-pixel component.</param>
/// <param name="SwitchableFilter">Whether non-global motion carries a tile interpolation symbol.</param>
/// <param name="MissingTemporalMotion">Whether a temporal scan runs but no reference contains a motion field.</param>
internal readonly record struct Av1InterFrame(uint References, bool IntegerMotion, bool HighPrecision, bool SwitchableFilter, bool MissingTemporalMotion)
{
    /// <summary>The count of named references in an inter frame.</summary>
    internal const int Count = 7;

    /// <summary>The width of a decoded reference slot address.</summary>
    internal const int SlotBits = 3;

    /// <summary>Looks up the slot assigned to a reference name.</summary>
    /// <param name="reference">Zero-based reference in LAST to ALTREF order.</param>
    /// <returns>The reference slot address.</returns>
    internal int GetSlot(int reference) => (int)(References >> (reference * SlotBits)) & ((1 << SlotBits) - 1);
}
