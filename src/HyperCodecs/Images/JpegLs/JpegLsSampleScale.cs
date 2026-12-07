// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.JpegLs;

/// <summary>Defines the inverse point transform and normalization for the RGBA8 output.</summary>
/// <param name="Maximum">The maximum value after the point transform.</param>
/// <param name="Point">The number of low-order bits omitted by the encoder.</param>
internal readonly record struct JpegLsSampleScale(int Maximum, int Point);
