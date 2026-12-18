// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Icc;

/// <summary>Selects the tag used by each ICC.1 rendering intent.</summary>
internal static class IccRenderingTags
{
    /// <summary>The perceptual profile connection space-to-device tag.</summary>
    internal const uint PerceptualOutput = 0x42324130;

    /// <summary>The perceptual device-to-profile connection space tag.</summary>
    internal const uint PerceptualInput = 0x41324230;

    /// <summary>Finds a lookup tag, falling back to the first tag for the selected direction.</summary>
    /// <param name="profile">The profile supplying the transform.</param>
    /// <param name="intent">The selected rendering intent.</param>
    /// <param name="first">The perceptual tag signature for the transform direction.</param>
    /// <param name="token">Cancels searching the profile.</param>
    /// <returns>The selected tag, or an empty span when the profile supplies no lookup.</returns>
    internal static ReadOnlySpan<byte> Find(IccProfile profile, IccLookupIntent intent, uint first, CancellationToken token)
    {
        var selected = intent == IccLookupIntent.AbsoluteColorimetric ? IccLookupIntent.RelativeColorimetric : intent;
        var tag = profile.GetTag(first + (uint)selected, token);
        return tag.IsEmpty && selected != IccLookupIntent.Perceptual ? profile.GetTag(first, token) : tag;
    }
}
