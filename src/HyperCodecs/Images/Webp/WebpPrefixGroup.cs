// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Webp;

/// <summary>The tree indices for literals, match lengths, cache indices and distances.</summary>
/// <param name="Green">The shared tree for green literals, lengths and cache indices.</param>
/// <param name="Red">The red literal tree.</param>
/// <param name="Blue">The blue literal tree.</param>
/// <param name="Alpha">The alpha literal tree.</param>
/// <param name="Distance">The match distance tree.</param>
internal readonly record struct WebpPrefixGroup(int Green, int Red, int Blue, int Alpha, int Distance);
