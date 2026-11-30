// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace HyperCodecs.H265;

/// <summary>A motion vector split into whole samples and a fraction of a sample.</summary>
/// <param name="WholeX">The whole samples to move across.</param>
/// <param name="WholeY">The whole samples to move down.</param>
/// <param name="FractionX">The fraction across, in quarter samples for luma and eighth samples for chroma.</param>
/// <param name="FractionY">The fraction down.</param>
internal readonly record struct H265FractionalMove(int WholeX, int WholeY, int FractionX, int FractionY);
