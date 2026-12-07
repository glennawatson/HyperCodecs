// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jbig2;

/// <summary>The dimensions, default pixel and composition rules of a JBIG2 page.</summary>
/// <param name="Size">The page size, with zero height until an unknown height is resolved.</param>
/// <param name="Black">Whether the page starts black rather than white.</param>
/// <param name="Combination">The default page composition operator.</param>
/// <param name="AllowCombinationOverride">Whether a region may choose another operator.</param>
/// <param name="MaximumStripeHeight">The maximum stripe height, or zero for an unstriped page.</param>
internal readonly record struct PageInformation(ImageSize Size, bool Black, byte Combination, bool AllowCombinationOverride, int MaximumStripeHeight);
