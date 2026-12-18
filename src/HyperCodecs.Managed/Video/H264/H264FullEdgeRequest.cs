// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H264;

/// <summary>Names the block whose neighbouring samples an intra prediction needs.</summary>
/// <param name="Plane">The colour plane the block belongs to.</param>
/// <param name="X">The column of the block in the macroblock.</param>
/// <param name="Y">The row of the block in the macroblock.</param>
/// <param name="Width">The number of samples above the block.</param>
/// <param name="Height">The number of samples to the left of the block.</param>
/// <param name="TopRight">The number of samples above and to the right, or 0 when the prediction does not use them.</param>
internal readonly record struct H264FullEdgeRequest(int Plane, int X, int Y, int Width, int Height, int TopRight);
