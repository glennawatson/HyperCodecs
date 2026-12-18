// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using HyperCodecs.Bits;

namespace HyperCodecs.H265;

/// <summary>The profile and level a stream says it needs.</summary>
/// <param name="Profile">The general_profile_idc: 1 is Main, 2 is Main 10, 3 is Main Still Picture, 4 and up are the extensions.</param>
/// <param name="Level">The general_level_idc: 30 times the level number.</param>
[DebuggerDisplay("H265ProfileTier: {Profile}, {Level}")]
public readonly record struct H265ProfileTier(int Profile, int Level)
{
    /// <summary>The bits of the profile space and tier flag, before the profile number.</summary>
    private const int SpaceTierBits = 3;

    /// <summary>The bits of the profile number.</summary>
    private const int ProfileBits = 5;

    /// <summary>The bits of the profile compatibility flags, source flags and constraint flags that follow the profile number.</summary>
    private const int ConstraintBits = 32 + 4 + 43 + 1;

    /// <summary>The bits of the level.</summary>
    private const int LevelBits = 8;

    /// <summary>The bits of the sub-layer profile information.</summary>
    private const int SubLayerProfileBits = SpaceTierBits + ProfileBits + ConstraintBits;

    /// <summary>The number of sub-layers the reserved bits pad up to.</summary>
    private const int MaximumSubLayers = 8;

    /// <summary>The bits of the reserved padding for each missing sub-layer.</summary>
    private const int PaddingBits = 2;

    /// <summary>Reads profile_tier_level() with the profile present.</summary>
    /// <param name="reader">The bits.</param>
    /// <param name="maximumSubLayersMinus1">The number of temporal sub-layers less one.</param>
    /// <returns>The general profile and level.</returns>
    internal static H265ProfileTier Read(ref MostSignificantBitReader reader, int maximumSubLayersMinus1)
    {
        reader.Skip(SpaceTierBits);
        var profile = (int)reader.Read(ProfileBits);
        BitHelpers.Skip(ref reader, ConstraintBits);
        var level = (int)reader.Read(LevelBits);
        SkipSubLayers(ref reader, maximumSubLayersMinus1);
        return new(profile, level);
    }

    /// <summary>Skips the profile and level of the sub-layers.</summary>
    /// <param name="reader">The bits.</param>
    /// <param name="maximumSubLayersMinus1">The number of temporal sub-layers less one.</param>
    private static void SkipSubLayers(ref MostSignificantBitReader reader, int maximumSubLayersMinus1)
    {
        var profilePresent = 0UL;
        var levelPresent = 0UL;
        for (var index = 0; index < maximumSubLayersMinus1; index++)
        {
            profilePresent |= (ulong)reader.Read(1) << index;
            levelPresent |= (ulong)reader.Read(1) << index;
        }

        if (maximumSubLayersMinus1 > 0)
        {
            BitHelpers.Skip(ref reader, (MaximumSubLayers - maximumSubLayersMinus1) * PaddingBits);
        }

        for (var outerIndex = 0; outerIndex < maximumSubLayersMinus1; outerIndex++)
        {
            if (((profilePresent >> outerIndex) & 1) != 0)
            {
                BitHelpers.Skip(ref reader, SubLayerProfileBits);
            }

            if (((levelPresent >> outerIndex) & 1) != 0)
            {
                reader.Skip(LevelBits);
            }
        }
    }
}
