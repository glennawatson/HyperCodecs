// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Mjpeg;

/// <summary>Holds a prepared JPEG scan and its tables without copying them.</summary>
[System.Diagnostics.DebuggerDisplay("JpegRtpFrame: {ScanLength}")]
public readonly ref struct JpegRtpFrame
{
    /// <summary>Initializes a new instance of the <see cref="JpegRtpFrame"/> struct.</summary>
    /// <param name="scan">The single, validated entropy-coded scan.</param>
    /// <param name="tables">The luminance and chrominance quantization tables.</param>
    /// <param name="format">The validated baseline frame parameters.</param>
    internal JpegRtpFrame(ReadOnlySpan<byte> scan, ReadOnlySpan<byte> tables, JpegRtpFrameFormat format)
    {
        Scan = scan;
        Tables = tables;
        Format = format;
    }

    /// <summary>Gets the number of encoded scan bytes to transmit.</summary>
    public int ScanLength => Scan.Length;

    /// <summary>Gets the source of the scan fragments.</summary>
    internal ReadOnlySpan<byte> Scan { get; }

    /// <summary>Gets the two eight-bit quantization tables.</summary>
    internal ReadOnlySpan<byte> Tables { get; }

    /// <summary>Gets the fixed frame parameters to repeat in the headers.</summary>
    internal JpegRtpFrameFormat Format { get; }
}
