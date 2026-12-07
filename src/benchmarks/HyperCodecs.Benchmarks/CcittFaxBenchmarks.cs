// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;

namespace HyperCodecs.Benchmarks;

/// <summary>Decodes the same bilevel page with each fax coding and reuses the packed output.</summary>
public class CcittFaxBenchmarks
{
    /// <summary>The width of the shared fax pattern.</summary>
    private const int Width = 2641;

    /// <summary>The height of the shared fax pattern.</summary>
    private const int Height = 19;

    /// <summary>The location of the single MH strip inside the TIFF fixture.</summary>
    private const int MhStripOffset = 302;

    /// <summary>The number of bytes in the MH strip.</summary>
    private const int MhStripLength = 282;

    /// <summary>The encoded block, excluding the enclosing TIFF for MH.</summary>
    private ReadOnlyMemory<byte> _source;

    /// <summary>The block dimensions and coding for this benchmark case.</summary>
    private CcittFaxOptions _options;

    /// <summary>The caller-owned packed output.</summary>
    private byte[] _output = [];

    /// <summary>Gets or sets the scan-line compression.</summary>
    [ParamsAllValues]
    public CcittFaxCompression Compression { get; set; }

    /// <summary>Loads the Ghostscript encoding and allocates the output outside the measurement.</summary>
    [GlobalSetup]
    public void Load()
    {
        var name = Compression switch
        {
            CcittFaxCompression.ModifiedHuffman => "image-ccitt-huffman.tif",
            CcittFaxCompression.Group3OneDimensional => "ccitt-faxg3.ccitt",
            CcittFaxCompression.Group3Mixed => "ccitt-faxg32d.ccitt",
            _ => "ccitt-faxg4.ccitt",
        };
        var file = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", name));
        _source = Compression == CcittFaxCompression.ModifiedHuffman ? file.AsMemory(MhStripOffset, MhStripLength) : file;
        _options = new(new(Width, Height), Compression, false);
        _output = new byte[_options.PackedByteCount];
    }

    /// <summary>Decodes one image into the reused output buffer.</summary>
    /// <returns>The first byte of the final output row.</returns>
    [Benchmark]
    public byte DecodePacked()
    {
        CcittFax.Decode(_source.Span, _output, _options, CancellationToken.None);
        return _output[^_options.RowBytes];
    }
}
