// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.H263;

/// <summary>The selected luma vectors and their differential predictors in a four-vector macroblock.</summary>
/// <param name="Vectors">The four luma displacements.</param>
/// <param name="Predictors">The four corresponding predictors from Figure F.1.</param>
internal readonly record struct H263FourVectorCoding(H263LumaMotion Vectors, H263LumaMotion Predictors);
