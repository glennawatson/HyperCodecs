// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Dds;

/// <summary>Holds the wire format identifiers for the selected encoding.</summary>
/// <param name="Storage">The translated pixel or block layout.</param>
/// <param name="FourCc">The legacy compression identifier, or zero for explicit masks.</param>
/// <param name="Dxgi">The DXGI format if an extension is required.</param>
internal readonly record struct DdsWriteFormat(DdsStorage Storage, uint FourCc, DdsDxgi Dxgi)
{
    /// <summary>Maps an encoder choice to the DDS header fields and payload layout.</summary>
    /// <param name="encoding">The encoder choice.</param>
    /// <returns>The wire format identifiers.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The encoding is not defined.</exception>
    internal static DdsWriteFormat FromEncoding(DdsEncoding encoding) => encoding switch
    {
        DdsEncoding.Rgba32 => new(new(DdsBlockFormat.None, DdsMasks.Rgba8, DdsAlphaMode.Straight), 0, default),
        DdsEncoding.Bgra32 => new(new(DdsBlockFormat.None, DdsMasks.Bgra8, DdsAlphaMode.Straight), 0, default),
        DdsEncoding.Rgba32Dx10 => Dx10(DdsDxgi.Rgba8, DdsAlphaMode.Straight),
        DdsEncoding.Bc1 => Legacy(0x31545844),
        DdsEncoding.Bc2 => Legacy(0x33545844),
        DdsEncoding.Bc3 => Legacy(0x35545844),
        DdsEncoding.Bc4Unsigned => Dx10(DdsDxgi.Bc4Unsigned, DdsAlphaMode.Opaque),
        DdsEncoding.Bc4Signed => Dx10(DdsDxgi.Bc4Signed, DdsAlphaMode.Opaque),
        DdsEncoding.Bc5Unsigned => Dx10(DdsDxgi.Bc5Unsigned, DdsAlphaMode.Opaque),
        DdsEncoding.Bc5Signed => Dx10(DdsDxgi.Bc5Signed, DdsAlphaMode.Opaque),
        DdsEncoding.Bc7 => Dx10(DdsDxgi.Bc7, DdsAlphaMode.Straight),
        _ => throw new ArgumentOutOfRangeException(nameof(encoding)),
    };

    /// <summary>Identifies a legacy compressed format.</summary>
    /// <param name="fourCc">The legacy FourCC.</param>
    /// <returns>The legacy format identifiers.</returns>
    private static DdsWriteFormat Legacy(uint fourCc) => new(DdsStorage.FromFourCc(fourCc), fourCc, default);

    /// <summary>Identifies a format selected by a DX10 extension.</summary>
    /// <param name="format">The DXGI format.</param>
    /// <param name="alpha">The alpha convention.</param>
    /// <returns>The DX10 format identifiers.</returns>
    private static DdsWriteFormat Dx10(DdsDxgi format, DdsAlphaMode alpha) =>
        new(DdsStorage.FromDxgi(format, alpha), DdsStorage.Dx10, format);
}
