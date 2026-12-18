// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg;

/// <summary>The mapping from one reconstructed plane to full-resolution eight-bit samples.</summary>
/// <param name="ComponentSampling">The component sampling factors.</param>
/// <param name="FrameSampling">The maximum sampling factors for the frame.</param>
/// <param name="Transform">The number of omitted low bits to restore as zero.</param>
/// <param name="Maximum">The maximum sample at the original precision.</param>
internal readonly record struct JpegLosslessScale(ImageSize ComponentSampling, ImageSize FrameSampling, int Transform, int Maximum);
