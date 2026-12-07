// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jbig2;

/// <summary>A page association and its resolved JBIG2 metadata.</summary>
/// <param name="Number">The page association used by its segments.</param>
/// <param name="Information">The page's dimensions and composition rules.</param>
internal readonly record struct Jbig2PageSelection(uint Number, PageInformation Information);
