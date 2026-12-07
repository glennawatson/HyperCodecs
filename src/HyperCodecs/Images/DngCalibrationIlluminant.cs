// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images;

/// <summary>The standard illuminant under which the DNG color matrix was calibrated.</summary>
public enum DngCalibrationIlluminant
{
    /// <summary>No calibration illuminant was recorded.</summary>
    Unknown = 0,

    /// <summary>Natural daylight.</summary>
    Daylight = 1,

    /// <summary>Tungsten incandescent light.</summary>
    Tungsten = 3,

    /// <summary>CIE standard illuminant A.</summary>
    StandardLightA = 17,

    /// <summary>CIE standard illuminant B.</summary>
    StandardLightB = 18,

    /// <summary>CIE standard illuminant C.</summary>
    StandardLightC = 19,

    /// <summary>CIE standard illuminant D55.</summary>
    D55 = 20,

    /// <summary>CIE standard illuminant D65.</summary>
    D65 = 21,

    /// <summary>CIE standard illuminant D75.</summary>
    D75 = 22,

    /// <summary>CIE standard illuminant D50.</summary>
    D50 = 23,
}
