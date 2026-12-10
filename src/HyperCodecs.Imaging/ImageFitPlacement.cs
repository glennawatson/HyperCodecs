// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using HyperCodecs.Images;

namespace HyperCodecs.Imaging;

/// <summary>Which part of the content is drawn, and where it lands in the box.</summary>
/// <param name="SourceArea">The part of the content that is drawn.</param>
/// <param name="TargetArea">Where that part lands in the box.</param>
[DebuggerDisplay("ImageFitPlacement {SourceArea} into {TargetArea}")]
public readonly record struct ImageFitPlacement(ImageRectangle SourceArea, ImageRectangle TargetArea);
