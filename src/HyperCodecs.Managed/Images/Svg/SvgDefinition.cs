// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Svg;

/// <summary>A local reference target identified by a stable range of streamed XML start tags.</summary>
/// <param name="Name">The target's local SVG element name.</param>
/// <param name="Start">The start tag's ordinal.</param>
/// <param name="End">The last descendant's ordinal, or the start for a leaf.</param>
/// <param name="Style">The inherited presentation state at the target.</param>
internal readonly record struct SvgDefinition(string Name, int Start, int End, SvgDefinitionStyle Style);
