// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures PDF JPEG decoding into a reusable component buffer.</summary>
public class JpegPdfImagesBenchmarks
{
    /// <summary>The number of columns in the generated image.</summary>
    private const int Width = 1_025;

    /// <summary>The number of rows in the generated image.</summary>
    private const int Height = 769;

    /// <summary>The JPEG quality used for the generated image.</summary>
    private const int Quality = 91;

    /// <summary>The generated discrete cosine transform stream.</summary>
    private byte[] _encoded = [];

    /// <summary>The reused destination planes.</summary>
    private byte[] _samples = [];

    /// <summary>Gets or sets the PDF colour transform to apply.</summary>
    [Params(JpegPdfColorTransform.None, JpegPdfColorTransform.Convert)]
    public JpegPdfColorTransform Transform { get; set; }

    /// <summary>Gets or sets whether the encoded stream uses progressive scans.</summary>
    [Params(false, true)]
    public bool Progressive { get; set; }

    /// <summary>Builds a synthetic image at odd dimensions with subsampled chroma.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int RedGreenBlueChannels = 3;
        var size = new ImageSize(Width, Height);
        var pixels = new byte[Width * Height * RedGreenBlueChannels];
        for (var y = 0; y < Height; y++)
        {
            for (var x = 0; x < Width; x++)
            {
                var offset = ((y * Width) + x) * RedGreenBlueChannels;
                pixels[offset] = (byte)x;
                pixels[offset + 1] = (byte)y;
                pixels[offset + RedGreenBlueChannels - 1] = (byte)(x + y);
            }
        }

        var output = new ArrayBufferWriter<byte>();
        var options = new JpegEncodingOptions(Quality, 0) { Progressive = Progressive };
        JpegEncoder.EncodeRedGreenBlue24(pixels, size, options, JpegChromaSubsampling.Yuv420, output, CancellationToken.None);
        _encoded = output.WrittenSpan.ToArray();
        _samples = new byte[pixels.Length];
    }

    /// <summary>Decodes all the component planes.</summary>
    /// <returns>The reconstructed frame and plane layout.</returns>
    [Benchmark]
    public JpegPdfInformation Decode() => JpegPdfImages.Decode(_encoded, _samples, Transform, CancellationToken.None);

    /// <summary>Reconstructs a damaged Huffman image into the same reusable planes.</summary>
    /// <returns>The reconstructed frame and plane layout.</returns>
    [Benchmark]
    public JpegPdfInformation DecodeTruncated() =>
        JpegPdfImages.Decode(_encoded.AsSpan(0, _encoded.Length - sizeof(uint)), _samples, Transform, JpegPdfReadMode.Compatible, CancellationToken.None);
}
