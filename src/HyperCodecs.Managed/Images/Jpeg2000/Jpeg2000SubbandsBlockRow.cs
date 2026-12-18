// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>The vertical extent of one clipped code-block row in the coefficient plane.</summary>
/// <param name="Top">The first plane row.</param>
/// <param name="Height">The number of plane rows.</param>
internal readonly record struct Jpeg2000SubbandsBlockRow(int Top, int Height);
