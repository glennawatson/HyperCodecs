// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Dng;

/// <summary>A segment's stored bounds and the part that intersects the image.</summary>
/// <param name="X">The left column.</param>
/// <param name="Y">The top row.</param>
/// <param name="Width">The width inside the image.</param>
/// <param name="Height">The height inside the image.</param>
/// <param name="StoredWidth">The encoded full width.</param>
/// <param name="StoredHeight">The encoded full height.</param>
/// <param name="Plane">The sample plane when the image uses separate planes.</param>
internal readonly record struct DngSegment(int X, int Y, int Width, int Height, int StoredWidth, int StoredHeight, int Plane);
