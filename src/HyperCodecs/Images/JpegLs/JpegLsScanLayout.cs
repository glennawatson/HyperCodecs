// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.JpegLs;

/// <summary>The subset of frame components and the order to use when writing one scan.</summary>
/// <param name="Size">The size shared by these components.</param>
/// <param name="FirstComponent">The source channel of the first scan component.</param>
/// <param name="Components">The number of components written in this scan.</param>
/// <param name="Interleave">Whether the components are coded by line, by sample, or independently.</param>
internal readonly record struct JpegLsScanLayout(ImageSize Size, int FirstComponent, int Components, JpegLsInterleave Interleave);
