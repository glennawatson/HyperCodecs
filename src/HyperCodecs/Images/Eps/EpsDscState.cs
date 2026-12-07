// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Eps;

/// <summary>The mutable parse position represented as successive DSC snapshots.</summary>
/// <param name="Bounds">The outer bounding box, when resolved.</param>
/// <param name="Preview">The outer EPSI preview, when found.</param>
/// <param name="Depth">The number of nested documents.</param>
/// <param name="InHeader">Whether the DSC header is open.</param>
/// <param name="InTrailer">Whether the outer trailer has started.</param>
/// <param name="DeferredBounds">Whether the header defers the bounding box to the trailer.</param>
internal readonly record struct EpsDscState(EpsBounds? Bounds, EpsPreview Preview, int Depth, bool InHeader, bool InTrailer, bool DeferredBounds);
