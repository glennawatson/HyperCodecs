// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.JpegXl;

/// <summary>The decoded extent and workspace needs of a prediction tree.</summary>
/// <param name="Nodes">The number of nodes.</param>
/// <param name="Contexts">The number of residual contexts.</param>
/// <param name="Weighted">Whether any leaf or decision uses weighted prediction.</param>
internal readonly record struct JpegXlTreeLayout(int Nodes, int Contexts, bool Weighted);
