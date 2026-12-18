// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.JpegXs;

/// <summary>The parameters for mapping signed wavelet samples to unsigned pixels.</summary>
/// <param name="Shift">The wavelet precision minus the component precision.</param>
/// <param name="Offset">The signed-to-unsigned offset in wavelet units.</param>
/// <param name="Maximum">The largest value at component precision.</param>
internal readonly record struct JpegXsScaling(int Shift, int Offset, int Maximum);
