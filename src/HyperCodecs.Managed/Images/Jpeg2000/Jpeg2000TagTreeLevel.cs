// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>A two-dimensional level in the packed tag tree.</summary>
/// <param name="Offset">The offset of the top-left node.</param>
/// <param name="Width">The number of nodes per row.</param>
internal readonly record struct Jpeg2000TagTreeLevel(int Offset, int Width);
