// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg;

/// <summary>The common geometry of the component planes.</summary>
/// <param name="Sampling">The maximum sampling factors.</param>
/// <param name="InterleavedUnits">The interleaved minimum coded unit grid.</param>
/// <param name="UnitCount">The combined length of the planes in data units.</param>
internal readonly record struct JpegLayout(ImageSize Sampling, ImageSize InterleavedUnits, int UnitCount);
