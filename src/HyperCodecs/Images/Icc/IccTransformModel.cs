// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Icc;

/// <summary>Distinguishes the linear matrix from the two grayscale connection spaces.</summary>
internal enum IccTransformModel
{
    /// <summary>No transform has been read.</summary>
    Uninitialized = 0,

    /// <summary>The tone response curve yields relative luminance.</summary>
    GrayXyz = 1,

    /// <summary>The tone response curve yields normalized L* lightness.</summary>
    GrayLab = 2,

    /// <summary>Three linear samples are combined with the profile's matrix columns.</summary>
    RedGreenBlue = 3,
}
