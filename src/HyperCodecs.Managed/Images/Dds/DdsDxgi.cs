// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Dds;

/// <summary>Identifies the supported typed values of the Microsoft DXGI_FORMAT enumeration.</summary>
internal enum DdsDxgi : uint
{
    /// <summary>The graphics format R16G16B16A16_UNORM.</summary>
    RedGreenBlueAlpha16 = 11,

    /// <summary>The graphics format R10G10B10A2_UNORM.</summary>
    RedGreenBlue10A2 = 24,

    /// <summary>The graphics format R8G8B8A8_UNORM.</summary>
    RedGreenBlueAlpha8 = 28,

    /// <summary>The graphics format R8G8B8A8_UNORM_SRGB.</summary>
    RedGreenBlueAlpha8Srgb = 29,

    /// <summary>The graphics format R16G16_UNORM.</summary>
    RedGreen16 = 35,

    /// <summary>The graphics format R8G8_UNORM.</summary>
    RedGreen8 = 49,

    /// <summary>The graphics format R16_UNORM.</summary>
    R16 = 56,

    /// <summary>The graphics format R8_UNORM.</summary>
    R8 = 61,

    /// <summary>The graphics format A8_UNORM.</summary>
    A8 = 65,

    /// <summary>The graphics format BC1_UNORM.</summary>
    Bc1 = 71,

    /// <summary>The graphics format BC1_UNORM_SRGB.</summary>
    Bc1Srgb = 72,

    /// <summary>The graphics format BC2_UNORM.</summary>
    Bc2 = 74,

    /// <summary>The graphics format BC2_UNORM_SRGB.</summary>
    Bc2Srgb = 75,

    /// <summary>The graphics format BC3_UNORM.</summary>
    Bc3 = 77,

    /// <summary>The graphics format BC3_UNORM_SRGB.</summary>
    Bc3Srgb = 78,

    /// <summary>The graphics format BC4_UNORM.</summary>
    Bc4Unsigned = 80,

    /// <summary>The graphics format BC4_SNORM.</summary>
    Bc4Signed = 81,

    /// <summary>The graphics format BC5_UNORM.</summary>
    Bc5Unsigned = 83,

    /// <summary>The graphics format BC5_SNORM.</summary>
    Bc5Signed = 84,

    /// <summary>The graphics format B5G6R5_UNORM.</summary>
    BlueGreenRed565 = 85,

    /// <summary>The graphics format B5G5R5A1_UNORM.</summary>
    BlueGreenRed555A1 = 86,

    /// <summary>The graphics format B8G8R8A8_UNORM.</summary>
    BlueGreenRedAlpha8 = 87,

    /// <summary>The graphics format B8G8R8X8_UNORM.</summary>
    BlueGreenRedUnused8 = 88,

    /// <summary>The graphics format B8G8R8A8_UNORM_SRGB.</summary>
    BlueGreenRedAlpha8Srgb = 91,

    /// <summary>The graphics format B8G8R8X8_UNORM_SRGB.</summary>
    BlueGreenRedUnused8Srgb = 93,

    /// <summary>The graphics format BC7_UNORM.</summary>
    Bc7 = 98,

    /// <summary>The graphics format BC7_UNORM_SRGB.</summary>
    Bc7Srgb = 99,

    /// <summary>The graphics format B4G4R4A4_UNORM.</summary>
    BlueGreenRedAlpha4444 = 115,
}
