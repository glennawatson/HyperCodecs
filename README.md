# HyperCodecs

Managed C# codecs for .NET 10 and .NET 11. Read, edit and write images, or decode and encode selected audio and video formats. The `HyperCodecs.Managed` package requires no native libraries and supports trimming and Native AOT on Linux, Windows and macOS.

[![Build](https://github.com/glennawatson/HyperCodecs/actions/workflows/ci.yml/badge.svg)](https://github.com/glennawatson/HyperCodecs/actions/workflows/ci.yml)

## Install

```console
dotnet add package HyperCodecs.Managed
```

The packages are:

| Package | What it holds |
|---|---|
| `HyperCodecs` | The common types every package shares: media tracks and packets, `VideoDecoder`, `VideoFrame`, `IStreamingAudioOutput`, image sizes and formats, and the helpers the managed and system codecs have in common. `HyperCodecs.Managed` and every platform package use it. |
| `HyperCodecs.Managed` | The codecs written in C#. |
| `HyperCodecs.Imaging` | Image editing. |
| `HyperCodecs.Playback` | Plays the sound and pictures of an audio or video file in step with each other, and reads SubRip captions. |
| `HyperCodecs.Platform.Windows`, `.Android`, `.Linux`, `.Mac`, `.iOS`, `.tvOS`, `.MacCatalyst` | Sound output, hardware video decoding and system image codecs for one system. |
| `HyperCodecs.Platform.Apple` | The Apple frameworks code the Mac, iOS, tvOS and Mac Catalyst packages share. Reference one of those instead. |

## Supported formats

| What you can do | Formats |
|---|---|
| Containers | MP4 and M4A (including fragmented files), Matroska and WebM, Ogg, Flash Video (FLV), AVI including OpenDML, ASF (.asf, .wmv, .wma), MPEG-1 Systems and MPEG-2 program streams (.mpg, .mpeg, .vob), MPEG-2 transport streams (.ts), WAVE, RF64 and BW64 audio, FLAC files, raw ADTS AAC, MP3 and MPEG audio layers 1 and 2 (`.mp1`, `.mp2`, `.mpa`) |
| Sound | AAC-LC, MP3, MP1 and MP2 (MPEG audio layers 1 and 2, including free format, CRC, joint stereo and MPEG-2 LSF), FLAC, Opus, Vorbis (Floors 0 and 1), PCM |
| Encode audio | PCM and G.711 WAVE/RF64, native FLAC, mono DVI4 RTP payloads |
| Decode video | H.264, H.265, H.263 and selected H.263+ modes, Sorenson Spark (Flash H.263), MPEG-4 Part 2 Simple and Advanced Simple (DivX, Xvid, `mp4v`), On2 VP6 including VP6A alpha, Flash Screen Video versions 1 and 2, FFV1 v3 in Matroska, VP8, Motion JPEG including QuickTime A and B, Motion JPEG 2000, subsets of MPEG-1 and MPEG-2, and subsets of VP9 and AV1 |
| Encode video | H.264 and H.265 lossless PCM pictures, H.263 and selected H.263+ modes, VP8 keyframes, FFV1, and ProRes 4:2:2 |
| Raster images | PNG, JPEG, GIF, WebP, TIFF, BigTIFF, BMP, ICO, CUR, DDS, KTX 1 and 2, FITS, and other formats |
| Vector images | Static SVG and SVGZ, plus subsets of EPS, EMF, EMF+, WMF and PICT |

## Decode audio and video

Open a file, read its packets and give them to a decoder.

```csharp
using HyperCodecs;

using var container = MediaContainers.Open("song.m4a") ?? throw new InvalidDataException("Unsupported file.");
var index = container.FindTrack(MediaTrackKind.Audio);
if (index < 0)
{
    throw new InvalidDataException("The file has no audio track.");
}

using var decoder = AudioDecoders.Create(container.Tracks[index]) ?? throw new InvalidDataException("Unsupported codec.");

var pcm = new PcmBuffer();
var packet = new MediaPacket();
while (container.ReadPacket(packet))
{
    if (packet.Track == index)
    {
        decoder.Decode(packet, pcm);

        // Read pcm.Samples here (interleaved floats between -1 and 1), then clear the buffer for the next packet.
        pcm.Clear();
    }
}
```

Video works the same way with `VideoDecoders.Create` and a `List<VideoFrame>` for the output. Give frames back with `VideoDecoder.Recycle` so the decoder can reuse their planes.

The managed H.264 and H.265 decoders use one thread by default. Set `VideoDecoder.MaximumThreads` to let them decode several pictures at once, each picture waiting only for the rows of the pictures it refers to. Pictures are the same whatever the number, but each comes back a few calls to `Decode` later, so call `Flush` at the end of the stream. A decoder keeps its threads until it is disposed.

The H.264 decoder reads the Baseline, Constrained Baseline, Main, Extended, High, High 10, High 4:2:2 and High 4:4:4 Predictive profiles. That covers progressive frames, field pictures and macroblock-adaptive frame and field pairs, CAVLC and CABAC, 4:0:0, 4:2:0, 4:2:2 and 4:4:4 video (including separate colour planes), 8 to 14 bits a sample, lossless macroblocks, 8x8 transforms, scaling matrices, weighted prediction, long-term references, and flexible macroblock ordering, arbitrary slice order, redundant slices, data partitioning and SP and SI slices. A damaged stream gives whole frames or `InvalidDataException`.

The video encoders write selected profiles, not general-purpose transcodes. `H264PulseCodeModulationEncoder` and `H265PcmEncoder` write standalone Annex B pictures without inter-frame compression. Separate writers are available for Matroska, AVI, YUV4MPEG2 and AVC MPEG-TS.

`MpegVideoIntraEncoder` writes progressive MPEG-1 or MPEG-2 elementary video from packed eight-bit sample planes. MPEG-1 uses 4:2:0. MPEG-2 supports 4:2:0 and 4:2:2. The encoder writes independent pictures. A single-picture sequence can be placed in a `V_MPEG1` or `V_MPEG2` Matroska block without private configuration data.

`MediaContainers.Open` reads bare MPEG-1 and MPEG-2 video and every readable track of MPEG-1 Systems and MPEG-2 program streams (`.mpg`, `.mpeg` and `.vob`): MPEG-1, MPEG-2, H.264 and MPEG-4 Part 2 video, MPEG audio layers 1, 2 and 3, and 16-bit DVD linear PCM, with times, key frames and seeking. The program stream map names the stream types, and video without a map is named from its bytes. AC-3, DTS, sub-pictures and DVD navigation data are skipped.

`MediaContainers.Open` reads Flash Video (`.flv`) files with one video and one sound stream. Video can be Sorenson Spark (`MediaCodec.SorensonSpark`), On2 VP6 (`MediaCodec.Vp6Flash`), VP6 with an alpha plane (`MediaCodec.Vp6Alpha`, which fills `VideoFrame.Alpha`), Flash Screen Video (`MediaCodec.ScreenVideo` and `MediaCodec.ScreenVideo2`, whose pictures come out as full-range BT.601 with a colour sample for every pixel) or H.264. Sound can be AAC, MP3, PCM, A-law or μ-law. Other FLV codecs appear as tracks with `MediaCodec.Unknown`. Sorenson Spark disposable pictures are shown but never used as references.

`MediaContainers.Open` reads AVI (`.avi`) files, including OpenDML files larger than one RIFF segment, and exposes every video and sound stream. Video can be VP6 (`MediaCodec.Vp6`, stored bottom row first), VP6 in its Flash forms, Motion JPEG, Sorenson Spark, H.263, MPEG-1 and MPEG-2 video, MPEG-4 Part 2 (DivX, Xvid and related codes), VP8, FFV1 or H.264 with an `avcC` configuration. Sound can be PCM, floating-point PCM, A-law, μ-law, MP2 (format tag 0x0050), MP3 or AAC. Other codes appear as tracks with `MediaCodec.Unknown`. Key frames come from the OpenDML or original index; a stream with no index has only key frames, and an empty chunk keeps its place in time without becoming a packet.

`MediaContainers.Open` reads ASF (`.asf`, `.wmv` and `.wma`) files and exposes every sound and picture stream. The reader joins media objects that span payloads, reads compressed payloads, and uses the simple index or index object to start seeks. Picture codecs the library decodes (H.264, Motion JPEG, MPEG-1 and MPEG-2 video, MPEG-4 Part 2, VP6 and others that AVI names with the same codes) and sound as PCM, MP2, MP3 or AAC map to their codecs. Windows Media Audio and Video and other codes appear as tracks with `MediaCodec.Unknown`; this library does not decode them.

`MediaContainers.Open` reads H.263 elementary streams and 3GP files. `H263Encoder.Encode` writes eight-bit 4:2:0 intra and half-pixel predicted pictures. It writes an intra picture first, or whenever you set `forceIntraPicture`. Pass `H263MotionMode.Unrestricted` for classic Annex D, or use `ExtendedBounded`, `ExtendedLimited`, or `ExtendedUnlimited` for H.263+ headers. The extended modes accept custom sizes, pixel aspect ratios, and a custom `H263PictureClock`. Use `forceIntraPicture` for an independent picture at a new size, or `EncodeResampled` for a predicted picture at a new size. `EncodeResampled` also accepts an explicit `H263ReferenceWarp` to select the offsets, precision, and border fill. The decoder applies both forms of Annex P reference resampling when reading P pictures. Read the visible size and `SampleAspectRatio` from each decoded `VideoFrame`. Use `H263IntraEncoder.Encode` for an all-intra sequence at a standard size. Other optional coding modes and picture types are not supported.

Set `useModifiedQuantization: true` in the `H263Encoder` constructor with an extended motion mode to use Annex T. To vary the quantizer, pass one luma quantizer (1 through 31) per macroblock in row order to `Encode` or `EncodeResampledWithQuantizers`. Include partial macroblocks at the right and bottom. The decoder reads both Annex T update forms and extended coefficient levels in I and P pictures.

For Annex I, use `H263Encoder.Create` with an extended motion mode in `H263EncoderOptions`. Set `IntraPrediction` to `ConstantCoefficient`, `FromAbove`, or `FromLeft` to select the predictor for intra pictures. The decoder also accepts streams that mix these predictors across macroblocks, including intra macroblocks in P pictures.

Set `H263EncoderOptions.AdvancedPrediction` to `MacroblockVectors` or `BlockVectors` to use Annex F overlapped motion compensation in predicted pictures. `MacroblockVectors` searches one vector per macroblock. `BlockVectors` searches one per 8×8 luma block. Both work with classic and extended headers; the decoder accepts mixed one- and four-vector macroblocks.

Set `H263EncoderOptions.UseDeblockingFilter` with an extended motion mode to use Annex J. The encoder and decoder filter both luma and chroma before retaining the picture as a reference. Annex J permits up to four motion vectors per macroblock without Annex F overlap; you can also enable both modes together.

Set `H263EncoderOptions.Slices` to use Annex K. `MacroblocksPerSlice` limits the number of macroblocks per slice. A positive `ColumnsPerSlice` adds a width limit and makes the slices rectangular; zero makes them free-running. `UseArbitraryOrder` writes them in reverse address order. The decoder accepts both slice shapes in either sequential or arbitrary order.

Set `H263EncoderOptions.UseAlternativeInterCodes` to use Annex S in H.263+ streams. The encoder uses the alternative coefficient table only when it saves bits and the decoder can distinguish it from the standard table. With Annex S enabled, both tables can occur in the same picture.

Use `ThreeGpH263Writer.Write` in `HyperCodecs.Mp4` to put encoded pictures in a standalone 3GP file. Supply the actual H.263 profile and level, a track clock, and each picture's duration and sync flag. Profile 5 allows classic Annex D and `ExtendedLimited`; Annex X defines no profile for `ExtendedUnlimited`. The Boolean returned by `H263Encoder.Encode` is its sync flag. The writer puts the index before the media, does not seek, and accepts pictures that have the same decode and display order.

`VideoDecoders` reads eight-bit grayscale and YCbCr JPEG pictures from Matroska `V_MJPEG` and QuickTime `jpeg`, `mjpa` and `mjpb` tracks, including interlaced fields. It returns full-range samples; use `ColorMatrix.Bt601Full` for JFIF frames. Encode each picture with `JpegEncoder` and pass the packets to `MatroskaVideoEncoder`, or use `QuickTimeMotionJpeg.WriteA` or `WriteB` to package baseline JPEGs as QuickTime video samples.

For `mjp2` tracks, `VideoDecoders` reads progressive pictures and pairs of fields, including a shared codestream prefix. It preserves YCbCr samples through 16 bits and converts sRGB to full-range BT.601. `MotionJpeg2000.WriteSample` packages codestreams from `Jpeg2000Encoder` for an MJ2 sample entry. Embedded ICC profiles and shifted component origins in video are not supported.

The managed FFV1 v3 decoder reads grayscale and YCbCr at 8 to 16 bits, including non-keyframes. Use `VideoFrame.BitsPerSample` to choose between `Y`/`U`/`V` for 8-bit pictures and `Y16`/`U16`/`V16` for higher precision. `ChromaWidth` and `ChromaHeight` give the stored chroma dimensions. `LumaChromaConverter` and `VideoScaler` can preview either precision as 8-bit BGRA.

The managed VP8 decoder reads keyframes and interframes at fixed coded dimensions. VP9 reads eight-bit lossless YCbCr keyframes in profiles 0 and 1 and can display stored reference pictures. It does not decode lossy or inter-coded VP9 pictures. AV1 is limited to selected 8-bit monochrome Main-profile pictures with one prediction block, including some skipped interframes.

`Ffv1Encoder` writes grayscale and 4:4:4 keyframes. For 9 to 16 bits, set `Ffv1Format.BitsPerSample`, choose `Ffv1PixelFormat.Gray16` or `YCbCr444`, and call `EncodeHighPrecision` with `ushort` planes. The default is 8-bit range coding. `Ffv1Coding.GolombRice` is available at 8 bits only. RGB, alpha and earlier FFV1 versions are not supported.

## Write audio

Use `HyperCodecs.Audio.WaveEncoder.EncodePcm16(samples, sampleRate, channels, destination, cancellationToken)` to write normalized interleaved floats as 16-bit PCM. This clips values outside `[-1, 1]` and writes silence for NaN. For already packed little-endian PCM or G.711 bytes, use `WaveEncoder.Encode` with a `WaveEncodingFormat`. The stream overload takes a known frame count, works without seeking, and uses RF64 when the file outgrows RIFF's 32-bit size fields.

For signed PCM16 input, use `G711Encoder.Encode` to produce A-law or mu-law bytes, or `WaveEncoder.EncodeG711` to write them directly into a WAVE file. `Dvi4Audio` encodes and decodes mono DVI4 payloads for RTP; it does not write a WAVE IMA ADPCM block.

Use `HyperCodecs.Flac.FlacEncoder.Encode(samples, sampleRate, channels, bitsPerSample, destination, cancellationToken)` to write native FLAC to an `IBufferWriter<byte>`. Pass signed `int` samples in channel order, interleaved and right-aligned at the declared 4- to 32-bit depth. For example, 16-bit silence is `0` and the lowest sample is `-32768`.

The writer selects constant, verbatim or fixed-predictor coding per block. It can decorrelate stereo at depths up to 31 bits and writes 32-bit stereo as independent channels. The reader also accepts decorrelated 32-bit stereo from other encoders. The writer commits complete frames one at a time, so cancellation can leave a valid frame prefix rather than a complete file.

## Read, edit and save images

```csharp
using HyperCodecs.Images;

var image = await ImageFiles.LoadAsync("original.png", cancellationToken);
var rotated = ImageEdits.RotateClockwise(image, cancellationToken);
await ImageFiles.SaveAsync("rotated.tiff", rotated, cancellationToken);
```

Image files are detected by their contents on load, except for raw JBIG1 (`.jbg`, `.jbig`, or `.bie`). The destination extension selects the writer on save. Use `ImageEncoders.TryGetFormat` to check an extension, or `ImageEncoders.Encode` to write to your own buffer writer by extension or `ImageFileFormat`. Both methods accept character spans or UTF-8 extensions such as `".png"u8`.

Use `ImageFileFormat.PbmPlain`, `PgmPlain`, or `PpmPlain` to write ASCII Netpbm images (P1, P2, or P3). Use `.svgz` to write gzip-compressed SVG.

Use `ImageEdits.ReduceArea` to make previews by halving each side one or more times. It averages colour in linear light, weights it by alpha, and keeps partial blocks at the edges. The buffer overload also accepts premultiplied BGRA, grayscale, and coverage masks.

Use `ImageEdits.ResizeBilinear` when you need exact dimensions. It interpolates the stored samples and weights straight RGBA colours by alpha to avoid fringes. The caller-buffer overload also accepts grayscale, RGBX and premultiplied BGRA.

Use `ImageEdits.Downsample` to shrink a packed buffer to exact dimensions. It averages whole boxes first when both axes shrink by at least two. Use `ImageEdits.ReduceBox` and `GetBoxReducedSize` to do that first step separately with any positive box size. Box reduction averages stored samples, unlike the linear-light `ReduceArea`.

Use `ImageDrawing.DrawPremultiplied` to draw part of a premultiplied four-byte image into a rectangle of another, such as a frame buffer with padded rows. `ImageDrawOptions` sets the source part, the target rectangle, nearest or bilinear sampling, the `Source`, `SourceOver` or `Plus` blend, an optional clip and an opacity. Pixels outside the frame or the clip are left alone, and the draw allocates nothing.

Choose a format that can represent your samples. PNG, QOI, WebP lossless, JP2 and BigTIFF preserve straight RGBA8. GIF and XPM need binary transparency. The JPEG-LS writer requires opaque input. Managed AVIF writes opaque grayscale with up to eight luma values per coded tile. Larger or asymmetric images use a HEIF grid of 64-by-64 tiles. General AVIF colour and transparency are not supported. Baseline JPEG and RGB-only formats such as PPM discard alpha. `TiffImages.Encode` offers PackBits, LZW, Deflate and Zstandard. For BigTIFF Deflate, use `EncodeDeflate` with a buffer writer or `EncodeDeflateAsync` with a seekable output stream, both on `HyperCodecs.Images.Tiff.BigTiffEncoder`. `PngAnimationEncoder.Encode` writes full-canvas APNG frames with explicit delays. Pass `interlaced: true` to `PngEncoder.Encode` or `PngAnimationEncoder.Encode` for Adam7 progressive display. Camera RAW DNG, TIFF-FX and multipage DCX use their format-specific writers.

Use `TiffImages.EncodeLumaChroma(pixels, size, destination, subsampling, compression, cancellationToken)` to write a classic TIFF with centred, full-range YCbCr. It ignores alpha and supports uncompressed, LZW and Deflate strips. The dimensions must be divisible by the selected factors. For example, `TiffChromaSubsampling.HalfBoth` (4:2:0) requires an even width and height, while `Full` accepts any otherwise valid dimensions.

Use `TiffImages.EncodeJpeg` to write a classic TIFF with baseline JPEG strips at quality 1 to 100. It accepts RGBA8, ignores alpha, and supports 4:4:4, 4:2:2 and 4:2:0 sampling, including odd dimensions. Use `TiffImages.EncodeJpegGray` for one byte per pixel. Both choose the strip height and write the JPEG tables once per image.

Use `TiffImages.EncodeJpegTiles` or `EncodeJpegGrayTiles` to choose a tile size instead. Each tile dimension must be a multiple of 16 from 16 through 65,520. Pass only the visible pixels. The writer extends the last row and column inside edge tiles and keeps the original page dimensions.

For BigTIFF, `BigTiffEncoder` provides `EncodeJpegAsync`, `EncodeJpegGrayAsync`, `EncodeJpegTilesAsync` and `EncodeJpegGrayTilesAsync`. These read packed pixels from a stream and write 64-bit segment offsets to a seekable output. Only multi-column tiles require seekable input. The writer buffers one segment at a time and leaves both streams open.

For a PDF JBIG2 image, pass the embedded page segments, separate `JBIG2Globals` bytes, and the image dictionary dimensions to `Jbig2Images.DecodeEmbeddedBilevel`. It writes packed one-bit rows without expanding to RGBA. It reads generic regions with the extended adaptive template, arithmetic- or MMR-coded halftones with local or global pattern dictionaries, and Huffman text and dictionaries with refined or composite symbols. It also reads dictionaries that reuse bitmap contexts from earlier dictionaries. `EncodeEmbeddedBilevel` writes lossless page segments you can store under `/JBIG2Decode` without a globals stream. Both APIs use zero for black, one for white, and most-significant-bit-first rows with each row starting on a byte boundary.

`Jbig2Images.EncodeArithmeticEmbeddedBilevel` writes the same packed samples using generic arithmetic coding with typical-line prediction instead of MMR. It does not need a globals stream.

To share lossless JBIG2 symbols across PDF images, pass a `Jbig2BilevelPage` for each image to `Jbig2Images.EncodeSharedEmbeddedBilevel`. Use a separate writer for each page and another for the shared dictionary. When that dictionary writer receives bytes, store them in one PDF stream and point each image's `/DecodeParms /JBIG2Globals` at it. The encoder only merges identical symbols, so it preserves every visible bit.

Use `Jbig2Images.EncodeSmallestEmbeddedBilevel` when size matters more than always sharing symbols. It compares independent MMR and arithmetic pages with text pages that share one dictionary. It counts the dictionary in the total and returns `true` only if it writes that dictionary. If it does, attach the same globals stream to every image in the batch.

Use `Jbig2Images.EncodeApproximateEmbeddedBilevel` only when pixel changes are acceptable. It can merge glyphs of the same dimensions up to your per-glyph pixel difference limit. Even one changed pixel can alter a character. The result tells you whether to attach `JBIG2Globals` and whether any output page actually changed. A zero limit uses lossless size selection.

For PDF `/CCITTFaxDecode` streams, use `CcittFax.EncodePdf` and `CcittFax.DecodePdf` with `CcittPdfFaxOptions`. These APIs work on packed one-bit rows and support Group 4, one-dimensional and mixed Group 3, PDF row framing, and either bit polarity. `DecodePdf` returns the number of rows written.

Pass a buffer writer by `ref` to `EncodePdf` to write directly into a stack-backed or pooled buffer. Use `DecodePdfRaster` when the image dimensions differ from the encoded `/Columns` or `/Rows`. It clips excess samples and fills missing samples with white in the requested polarity.

Set `CcittPdfFaxOptions.DamagedRowsBeforeError` to the PDF decoder parameter when reading Group 3 with `EndOfLine` enabled. The decoder resynchronizes at the next line marker and copies the previous intact row, or inserts white when there is no intact preceding row. The default is zero, which rejects damage instead of replacing rows.

For PDF `/DCTDecode` streams, call `JpegPdfImages.GetInformation` to size the output buffer, then `JpegPdfImages.Decode` to fill it. It returns full-resolution eight-bit planes in component order and honors Adobe APP14 and the PDF `/ColorTransform` setting. Apply the PDF colour space and `/Decode` array separately.

The default is strict. To recover physically truncated Huffman DCT images, pass `JpegPdfReadMode.Compatible` to both calls. This mode also accepts two-component DCT and reduces twelve-bit DCT samples to eight bits. It does not forgive invalid markers or tables.

For PDF `/FlateDecode` or `/LZWDecode` image streams, pass the decompressed bytes and the `/DecodeParms` layout to `PdfPredictorRows.Decode`. It restores TIFF or PNG prediction in place and returns the length of the decoded prefix. Use `DecodeAvailable` to recover the bytes present in a truncated final row. Its optional recovery rules can treat unknown PNG tags as unfiltered rows or reconstruct packed TIFF padding; the defaults still reject unknown tags and leave padding bits alone. To write predicted rows, use `GetEncodedLength` to size the destination, call `Encode`, then compress the returned bytes. These methods do not handle compression or PDF stream framing.

Use `TiffImages.DecodeBilevel` to read a one-bit grayscale TIFF or BigTIFF page directly into packed rows. Use `TiffImages.GetSize` and `size.BilevelByteCount` to size the buffer. The rows stay in file order, start at a byte boundary, and use one for white. The decoder normalizes the TIFF fill order and leaves unused low bits zero.

For a seekable TIFF or BigTIFF stream, use `TiffStreams.DecodeBilevelAsync` to read the first page in the same packed layout. It reads strips or tiles as needed and leaves the stream open. Group 3 honors the TIFF end-of-line alignment flag. If a Group 4 end-of-block marker appears before the declared height, the decoder pads the rest of that strip or tile with CCITT white before applying TIFF polarity.

Use `TiffImages.OpenRaster` to import a TIFF or BigTIFF page without expanding it to RGBA. Allocate `ByteCount` bytes and call `Decode`. The view reports `Format` and `RowBytes` for packed bilevel, Gray8, RGB24, or straight BGRA32 output. It supports grayscale, RGB, palette, and CMYK pages in stored row order. For JPEG-compressed, YCbCr, CIELAB, or mask pages, use `TiffImages.Decode`.

Pass `TiffRasterConversion.Truncate` to `OpenRaster` to keep the high byte of unsigned 16-bit samples and discard fractions when converting CMYK inks or restoring straight colours. The overload without a conversion argument keeps the existing rounding behavior. Neither option applies an ICC profile.

Use `TiffImages.OpenRasterSpan` if you have a span rather than memory. Keep the input unchanged while using the returned view.

For the LZW compression step, `HyperCodecs.Compression.PdfLzw` reads and writes `/LZWDecode` data with either `/EarlyChange` setting. Use `GetMaximumEncodedLength` for one-pass encoding into a reusable buffer, or `GetEncodedLength` when you need the exact size. `Decode` returns the actual expanded size and uses your destination length as its output limit. `DecodeAvailable` appends the readable prefix to a caller-owned `ILzwDecodeBuffer` and reports whether an undefined code stopped decoding.

The other PDF and PostScript stream filters are in `HyperCodecs.Compression` too, all span-based and allocation-free:

| Type | Filter | Notes |
|---|---|---|
| `PdfAscii85` | `/ASCII85Decode` | `Decode` returns the bytes written and whether the text followed every rule. Damaged text still decodes as far as it can. |
| `PdfAsciiHex` | `/ASCIIHexDecode` | Same result shape as `PdfAscii85`. |
| `PdfRunLength` | `/RunLengthDecode` | `GetDecodedLength` gives the exact output size before decoding. |
| `PackBits` | TIFF PackBits | Rows never share a run. `Encode` with an empty destination counts the bytes instead. |

Each type has a `GetMaximumEncodedLength` for sizing the encode destination. The general building blocks are public as well:
- `Zlib`, `GzipMember` and `ZstandardFrames` decode into a destination of the known output size.
- `ZstandardFrameEncoder` writes Zstandard frames.
- `Adler32` and `CyclicRedundancyCheck32` compute checksums.
- `MostSignificantBitWriter`, `ExponentialGolomb` and `BitHelpers` are in `HyperCodecs.Bits`.

To turn packed 1, 2, 4, 8 or 16-bit image rows into one byte per sample, call `PackedSamples.Unpack` from `HyperCodecs.Images`. Its overload with lookup tables also maps each sample through its component's 256-entry table, which is how a PDF `/Decode` array is applied. `IccSrgbTransfer` in `HyperCodecs.Images.Icc` converts between linear light and 8-bit sRGB exactly.

For lossless multiresolution JPEG 2000, use `Jpeg2000Encoder.EncodeJp2(pixels, size, decompositionLevels, destination, cancellationToken)` from `HyperCodecs.Images.Jpeg2000`. Set `decompositionLevels` from 0 to 32. `EncodeCodestream` writes raw J2K and omits alpha. The extension-based writers still use zero decompositions.

Pass `Jpeg2000EncodingOptions` instead of the level count to choose tile and precinct sizes or split the bitplanes into quality layers. `QuantizationStep = 0` keeps the reversible 5/3 transform. A positive step selects lossy 9/7 encoding. Set `Progression` to choose any of the five Part 1 orders. `CodeBlockSize` accepts power-of-two sides from 4 to 1024, with at most 4096 samples per block. `PacketMarkers` enables SOP, EPH, or both. Layers do not target a bitrate.

For different lossy steps by band, set `SubbandQuantizationSteps` in QCD order: LL, then HL, LH and HH from coarsest to finest. The values use eight-bit sample units, as does `QuantizationStep`.

Set `BlockStyle` to combine the Part 1 coding modes: bypass, context reset, termination at each pass, vertically causal contexts, predictable termination, and segmentation symbols. Leave it unset to use continuous arithmetic coding for one layer or reset and terminate each pass for multiple layers.

Set `ColorTransform = true` to decorrelate the first three components using the reversible or irreversible transform that matches your wavelet. Those components must have the same bit depth and sampling grid. Opacity and other planes do not participate in the colour transform.

For native `/JPXDecode` samples, use `Jpeg2000Decoder.GetComponentInformation` and `DecodeComponents` with a caller-owned `Span<int>`. The decoder keeps each component's bit depth and sign and writes planes in codestream order. Pass the same `reduction` to both calls to omit one or more of the finest wavelet resolutions. Native Part 1 decoding accepts up to 16,384 non-subsampled components of up to 24 bits within the supported coefficient range. This includes CMYK plus a separate opacity plane. This path does not apply palette, colour profile, or opacity mappings.

For Part 1 samples through 38 bits, use `GetWidePlanarInformation` and `DecodeWidePlanar` with a `Span<long>`. These calls keep each component's sampling grid and support reversible 5/3, irreversible 9/7 and Maxshift. Use `EncodeWidePlanarCodestream`, `EncodeWidePlanarJp2` or `EncodeWidePlanarJpx` for matching planar input. Some valid 38-bit sample values need more coefficient bits than Part 1 can signal with a given transform and tiling. The lossless writer rejects those settings and samples rather than truncating them. The wide path does not decode HTJ2K or apply wrapper presentation metadata.

For interleaved unsigned samples through 38 bits, use `EncodePackedCodestream`, `EncodePackedJp2` or `EncodePackedJpx`. Samples use big-endian byte order and occupy the fewest whole bytes that fit the declared precision. The writer reads each tile directly from the interleaved input.

For subsampled JPEG 2000 components, use `GetPlanarInformation` and `DecodePlanar` instead. `GetPlanarInformation` gives each plane's size, origin, sample spacing, precision, and offset into the caller's sample buffer. The decoder leaves the planes at their native size so the caller can choose how to resample them. The planar methods support the same wavelet reduction and accept raw codestreams, JP2, and single-codestream JPX.

JPEG 2000 decoding honours component-specific coding styles (COC), including different wavelets, precincts, code-blocks and decomposition counts within a tile. A codestream can contain up to 32 decomposition levels. The requested reduction cannot exceed the count on any tile-component.

The decoder reads inline packet headers and headers packed in the main header (PPM) or tile-part headers (PPT), including interleaved tile-parts. It also reads progression-order changes (POC), which let the file change how it orders packets. Both features work with native sample and RGBA output.

The managed decoder also accepts High-Throughput JPEG 2000 (HTJ2K) codestreams and JPH files. It supports placeholder passes, multiple HT coding sets per block, and both optional refinement passes, with reversible or irreversible transforms. It reconstructs the last nonempty set. Mixed code-block coding, HT regions of interest and HTJ2K encoding are not supported.

To write byte rows from those planes, create `Jpeg2000SampleRows` with the file metadata, decoded layout and samples, and `PaletteSampleCount` slots of `long` scratch. Pass logical channel indices to `CopyRow` in the order your consumer needs. Use `CopyLumaChromaRowAsRedGreenBlue` to convert sYCC or e-sYCC at native precision to packed sRGB8. Both methods can write a separate opacity row and undo premultiplication before rounding. Use `CopyChromaKeyMask` for the JPX colour key or `CopyIndexRow` to keep native indices for an external colour table.

Use `Jpeg2000SampleRows.CreateWide` with 64-bit planes to apply those channel operations without narrowing samples first.

Use `Jpeg2000Decoder.DecodePlanarTiles` when you can consume tiles independently. It calls your handler in raster order with each tile's absolute origin, component layouts, and native samples. Consume or copy the samples before the handler returns. It reuses one sample buffer sized for the largest tile instead of a full-image destination. A single-tile file still needs that whole tile in memory.

Use `Jpeg2000Decoder.DecodePlanarRows` for large tiles, including single-tile PDF images. It reads compressed blocks as needed and delivers one borrowed native component row at a time, without storing a full tile of samples. Tiles arrive in raster order. Within each tile, callbacks follow the reduced reference-grid row and then the component number. Subsampled rows stay on their own grid. Consume or copy the samples before the handler returns.

For a truncated embedded codestream, the `Jpeg2000PdfReadMode.Compatible` row overload keeps complete packets, including those before the cut in the final tile. It fills missing tiles with neutral samples and accepts a missing end marker or a short final JP2 or JPX codestream box. Strict decoding remains the default.

To read only specific components, use the overload with `componentMask`. Bit zero selects component zero; for example, `1U << 3` reads only the fourth component. Callbacks keep the original component numbers. The decoder still reads every packet header and reconstructs any extra inputs required by the codestream's colour transform.

The native planar APIs report the codestream dimensions and leave its sample grid unchanged. To apply component registration (CRG) and single-codestream JPX layer registration (CREG) to sample rows, call `WithRegistration` with the decode reduction and one `Jpeg2000ComponentRegistration` slot per native component. Size the output from the returned reader's `Size`. `ImageDecoders.Decode` applies both kinds of registration to supported JPX layers, and `ImageDecoders.GetSize` reports the rendered dimensions. To write registration declarations, set `Jpeg2000EncodingOptions.ComponentRegistrations` or, for JPX, `Jpeg2000FileOptions.LayerRegistration`.

`ImageDecoders.Decode` applies JPX chroma-key opacity by matching every mapped channel at its native precision. To write a key, set `Jpeg2000FileOptions.ChromaKey` to one native code per colour component and use reversible JPX encoding without a separate opacity plane.

For single-codestream JPX with an embedded ICC profile, `ImageDecoders.Decode` applies the highest-precedence supported colour declaration and writes straight sRGB plus opacity. It handles restricted grayscale and RGB profiles, and device lookup profiles with `mft1`, `mft2` or `mAB` tags, including CMYK. It does not reduce native channel precision to eight bits before applying the profile.

For JPX e-sRGB or ROMM RGB, `ImageDecoders.Decode` converts the native colour codes to sRGB and clips colours outside the display gamut. To write native codes in either space, set `Jpeg2000FileOptions.ColorSpace` to `ExtendedSrgb` or `RommRedGreenBlue` and use `EncodePackedJpx` or `EncodePlanarJpx`. The writer preserves the supplied codes; it does not convert sRGB pixels into those spaces.

For PDF `/JPXDecode` data, call `Jpeg2000Decoder.GetFileMetadata` to inspect colour declarations, ICC profiles, palette and channel mappings, and opacity without decoding pixels. Pass the returned `Codestream` to `DecodePlanar` to reconstruct the native samples without scanning the wrapper again. The metadata borrows the input bytes and does not apply colour conversion or opacity.

For JPX files that declare Baseline compatibility, the JPX readers select the first codestream and its first-layer metadata, even when the file contains later codestreams or composition instructions. They do not render the full composition. The packed reader still prefers the JP2 fallback if the file declares JP2 compatibility.

The JPEG 2000 readers apply Annex K gamma, lookup table, and sign-magnitude transforms after reconstructing the native samples. Native descriptors report the transformed precision, and row and tile callbacks report the range for their own tile. Use `DecodeWidePlanar` when the transformed range is wider than 24 bits. Set `Jpeg2000EncodingOptions.NonlinearTransforms` for raw codestream or JPX output. Supply `NonlinearCodedPrecisions` to apply the selected forward transforms to source samples, or leave it empty if the samples are already transformed. JP2 does not support Annex K.

JPX codestream fragments in one contiguous run are read without copying. `ImageDecoders.GetSize` reads only the size marker from scattered local fragments. `ImageDecoders.Decode` assembles them in a temporary pooled buffer. For direct access to native samples, use `GetCodestreamScratchByteCount` and pass a buffer of that size to `GetFileMetadata`. Keep the buffer alive while using the returned codestream. External fragment references are not loaded.

JPX colour groups, palettes, channel mappings, opacity and registration can refer to data elsewhere in the same file. `ImageDecoders.Decode` resolves these references automatically. For native metadata access, use `GetPresentationScratchByteCount` and pass a separate buffer of that size to `GetFileMetadata` if a reference spans nonadjacent fragments. Keep both scratch buffers alive while using the returned metadata.

For JPX CIELab, pass `Jpeg2000ColorSpecification.CieLabParameters` and the logical Lab channels to `CopyLabRowAsRedGreenBlue`. An enumerated declaration with no parameters uses the standard defaults. You can also recover straight colour and write opacity separately. For a colour-temperature declaration, supply the source XYZ white in `Jpeg2000CieLabLayout.ReferenceWhite`. Set `Jpeg2000FileOptions.ColorSpace` to `CieLab` and optionally supply `CieLabParameters` to write the declaration without changing the native samples.

`Jpeg2000Encoder.EncodePlanarCodestream` writes native integer planes directly, including mixed precision, signed samples, and subsampling. It accepts up to 32 planes of 1–16 bits and can write lossless or lossy codestreams. Use `EncodePlanarJp2` or `EncodePlanarJpx` to declare colour, ICC profiles, and optional opacity. JPX supports CMYK and general ICC profiles; JP2 limits ICC to grayscale or RGB matrix profiles.

The packed writers read each tile directly from interleaved input, without allocating an image-sized conversion buffer. `DecodePlanar` reads single-codestream JPX files as native samples without applying their colour or opacity declarations.

For padded rows or non-RGBA PNG input, use `PngEncoder.Encode(pixels, size, stride, layout, interlaced, destination, cancellationToken)` from `HyperCodecs.Images.Png`. `PngInputLayout` supports grayscale, grayscale with alpha, RGB, straight RGBA, premultiplied BGRA, and BGRX. The encoder writes the matching PNG colour type without allocating a second raster.

Use `PngEncoder.Encode16` to preserve native `ushort` grayscale, grayscale with alpha, RGB, or RGBA samples. Its stride is measured in samples, not bytes. `EncodeGrayscale` packs one byte per input pixel into 1, 2, 4, or 8 bits without rescaling. `EncodeIndexed` takes one byte per index and a straight RGBA8 palette and chooses the smallest legal index depth. All three writers accept padded rows and Adam7.

Use `PngDecoder.OpenPacked` when you need the source samples or palette indices rather than RGBA. It gives you the original colour type, bit depth, palette and transparency data. Allocate `ByteCount` bytes and call `Decode`, or supply a stride larger than `RowBytes`. Sub-byte samples are high-bit first, and 16-bit samples are big-endian. This is useful when embedding packed samples in a PDF.

Use `PngDecoder.OpenPackedSpan` if you have a span rather than memory. Keep the input unchanged while using the returned view.

For a PNG import that needs display bytes, use the same packed view's `DecodeRaster` method. Allocate `RasterByteCount` bytes for consecutive rows or pass a stride of at least `RasterRowBytes`. `RasterFormat` tells you whether the result is packed one-is-white bilevel, Gray8, RGB24, or straight-alpha BGRA32. The decoder checks transparent colour keys against the original samples before taking the high byte of each 16-bit channel. Use `Decode` or `DecodeRedGreenBlueAlpha16` if you need to preserve all 16 bits.

Use `BmpImages.OpenIndexed` for an indexed BMP file, or `OpenIndexedDib` for a DIB without the file header. Allocate `ByteCount` bytes and call `Decode` for packed 1-, 4- or 8-bit indices in top-down row order, without BMP row alignment. This includes RLE4 and RLE8. Call `CopyPaletteRedGreenBlue` with three bytes per palette entry. If `IsBlackAndWhite` is true, `DecodeBilevel` instead normalizes the indices so that one means white.

The generic BMP writer uses 24-bit BGR for opaque images and 32-bit BGRA when any pixel uses alpha. Use `BmpImages.EncodeIndexed` for 1-, 4-, or 8-bit palette output, or `EncodeRunLength4` and `EncodeRunLength8` for compressed indices. `BmpImages` also writes RGB555, RGB565, 24-bit RGB, 32-bit RGB or RGBA, and caller-supplied bitfields. Use `EncodeEmbeddedJpeg` or `EncodeEmbeddedPng` to wrap a compressed image without transcoding it.

`BmpImages.OpenRaster` is strict by default. Use `BmpRasterReadMode.Compatible` to import files with a missing or inaccurate file size or an index beyond a short palette. This mode bounds all reads to the actual input and maps missing entries to the last declared colour.

Use `BmpImages.OpenRaster` or `OpenRasterDib` to write display pixels directly into a caller-owned buffer. Allocate `ByteCount` bytes and call `Decode`. `Format` reports one-is-white bilevel, RGB24, or straight BGRA32. The decoder ignores reserved bytes in BGRX pixels and uses only an explicit mask for alpha. Embedded JPEG or PNG payloads still use `BmpImages.Decode` or `DecodeDib`.

Use `GifImages.OpenFirstImage` to import the first GIF image rather than play the animation. If `IsOpaque` is true, allocate `RedGreenBlue24ByteCount` bytes and call `DecodeRedGreenBlue24`. Otherwise, allocate `Size.RedGreenBlueAlphaByteCount` bytes and call `DecodeBlueGreenRedAlpha32` for straight-alpha pixels. Areas outside the first image rectangle stay transparent, and later GIF blocks are not read. Use `ImageFrames` for playback.

Pass `GifFirstImageReadMode.PdfCompatible` to match HyperPDFLibrary's GIF import rules. It clips oversized frames to the screen, maps out-of-range indices to the last palette colour, and fills missing pixels from palette entry zero. The default still checks the image rectangle, indices and LZW end code.

Use `PngDecoder.DecodeRedGreenBlueAlpha16` to read a PNG into a caller-owned `Span<ushort>` without losing any of the stored sample bits. Read the dimensions with `ImageDecoders.GetSize` and use `size.RgbaSampleCount` for a packed buffer. The decoder expands lower sample depths to the full 16-bit range, preserves straight alpha, and accepts an optional row stride in samples through the strided overload. It decodes the default image of an APNG, not the animation.

Before recompressing a JPEG, use `JpegQuality.TryEstimate(jpeg, out quality, cancellationToken)` from `HyperCodecs.Images.Jpeg`. It reads the primary quantisation table, not the pixels. JPEG does not store the original quality setting, so treat the result as an estimate, especially for custom tables.

Use `DngImages.ReadUniqueCameraModel(encoded, cancellationToken)` to match a DNG camera model against a byte literal such as `"Camera Model"u8`. It returns a slice of the encoded file, without the terminating null or a string allocation. Use `DngImages.ReadMetadata` for the full metadata and a camera model string.

For JPEG, `HyperCodecs.Images.Jpeg.JpegEncoder` accepts RGBA8 or RGBX8 through `Encode`, packed RGB through `EncodeRedGreenBlue24`, and straight BGRA through `EncodeBlueGreenRedAlpha32`, which composites over white. The color writers support quality 1 to 100 and 4:4:4, 4:2:2 or 4:2:0 chroma sampling. Use `EncodeGray` for one byte per pixel. The format registry writes baseline JPEG at quality 90 with 4:4:4 sampling.

Use `EncodeCyanMagentaYellowBlack32` for standalone Adobe CMYK JPEG or `EncodeLumaChromaBlack` to reduce chroma resolution while keeping black at full resolution. Both take four packed ink bytes per pixel in C, M, Y, K order, with 0 for no ink and 255 for full ink. The writer applies the file's required inversion. These APIs write standalone JPEG, not TIFF JPEG strips.

Pass `new JpegEncodingOptions(quality, restartInterval)` instead of a quality integer to enable restart markers for any baseline input layout. The interval counts minimum coded units, not pixels or rows. Set it to 0 to omit restart markers.

Set `OptimizeHuffman = true` on those options to build tables from the image. Set `Progressive = true` to send a low-detail preview first, followed by two bands of detail. Set `SuccessiveApproximationBits` to a nonzero value to send the low coefficient bits in separate refinement passes. The progressive writer keeps quantised blocks on the stack for small frames and rents buffers for larger frames. It works with fixed or optimized Huffman tables. The default is baseline encoding with fixed tables.

For repeated decoding into a caller-owned buffer:

```csharp
var size = ImageDecoders.GetSize(encodedImage, cancellationToken);
var rgba = new byte[size.RedGreenBlueAlphaByteCount];
ImageDecoders.Decode(encodedImage, rgba, cancellationToken);
```

The output is packed RGBA8 with straight alpha and no automatic colour management. TIFF decodes the first page by default. Use `TiffImages` to select another page from memory. Use `TiffStreams.DecodeAsync` to read the first page of a seekable TIFF or BigTIFF without loading the whole file. It supports 8-bit grayscale, RGB, and YCbCr strips or tiles, including sequential JPEG (Compression 7). Use `SvgRenderer.Render` for SVG or SVGZ at a viewport size you choose. The SVG renderer supports dashed and dotted strokes from presentation attributes or inline styles.

For explicit ICC conversion, pass the profile bytes to `IccProfile.Read` in `HyperCodecs.Images.Icc`. `IccMatrixTransform` handles RGB matrix and grayscale profiles. `IccLookupTransform` handles ICC v2 and v4 device-to-PCS lookup tags (`mft1`, `mft2`, and `mAB`), including CMYK profiles. Use `ToXyz` for one device colour or `TransformToRedGreenBlue` for packed device bytes with no alpha or row padding. Both transforms borrow the profile bytes, which must remain unchanged while in use. For many 8-bit rows through one CMYK or RGB lookup, call `IccLookupTransform.Prepare` once: the returned `IccPreparedLookup` keeps a precomputed sRGB grid, needs no profile bytes, converts rows on any thread, and is disposed when done.

Select `IccLookupIntent.AbsoluteColorimetric` to preserve the source media white. For other intents, pass a mapping from `IccProfileConnectionSpaceAdjustment.BlackPointCompensation` to either transform's `Read` overload. Supply both black luminances, or supply an ICC source profile and the known destination black luminance, such as zero for ideal sRGB. Absolute colorimetry ignores black-point compensation.

To convert in the other direction, `IccOutputLookup` reads the destination profile's BToA lookup and writes normalized device components from one D50 XYZ colour or a whole row. It supports `mft1`, `mft2`, and `mBA` tags.

For packed image rows, call `TransformToBlueGreenRedAlpha` on either transform with an `IccPackedRow`. It accepts unsigned 1-, 2-, 4-, 8-, and 16-bit samples in high-bit-first order and preserves optional separate straight opacity. You can supply a start and end value per device component to invert or rescale samples before conversion. Express these endpoints in normalized ICC device units; the transform clips the mapped values to zero through one.

`DdsImages` and `KtxImages` read individual texture mip levels, including BC1 through BC5 and all eight BC7 modes. Pass `DdsEncoding.Bc7` or `KtxTextureEncoding.Bc7` to write BC7 using mode 6. RGBA8 remains the default for KTX 1 and 2. KTX 2 reads zlib and Zstandard on both .NET targets. `KtxImages.EncodeVersion2Zstandard` writes RGBA8 or BC7 with Zstandard supercompression. TIFF reads Zstandard strips and tiles. `TiffImages.Encode`, `TiffImages.EncodeLumaChroma`, and `BigTiffEncoder.EncodeZstandard` write Zstandard strips. Zstandard frames that require external dictionaries are not supported.

`FitsImages` reads uncompressed and lossless GZIP_1/GZIP_2 image planes, RICE_1 and HCOMPRESS_1 for 8-, 16- and 32-bit integers, and PLIO_1 for nonnegative integer mask labels up to 16,777,215. It also reads quantized `float` and `double` tiles. `ReadRaw` restores the logical samples; `ReadPhysical` also applies the image's calibration. The general image API returns a grayscale preview.

`EncodeTiledSamples` writes lossless tiles. `EncodeHCompressedSamples` accepts an absolute coefficient step for lossy integer HCOMPRESS. For floating-point images, `EncodeQuantizedSamples` accepts an absolute sample step and an optional subtractive dither seed. Tiles that cannot fit the requested grid use lossless gzip. Optional HCOMPRESS smoothing is not supported.

Still-image loading returns the default image. Use `ImageFrames` to count frames, read delays or decode a composited GIF, PNG or WebP frame. APNG replay composites into the destination with row-sized scratch space, not a second frame buffer. `ImageFiles.LoadFrameAsync` loads a frame directly from a file.

Use `PngAnimationEncoder.EncodeRectangles` with `PngAnimationRectangle` values to write smaller updates after a full-canvas first frame. Set `PngFrameBlend` to `Source` or `Over` and choose a `PngFrameDisposal` for each frame. To supply a separate still preview and start the animation with a smaller rectangle, use `EncodeWithDefaultImage`. The animation starts on a transparent canvas, not on the preview. Both methods can write Adam7.

Use `GifAnimationEncoder.Encode` in `HyperCodecs.Images.Gif` to write animated GIFs. Pass `GifAnimationFrame` values with packed RGBA8 pixels, frame delays and, for smaller updates, canvas offsets and a disposal method. Each frame can use up to 256 colours including transparency. Delays round to 10 ms. Pass a repeat count of `0` to loop forever, or `null` to omit loop information. The encoder does not quantize colours or accept partial opacity.

Use `WebpAnimationEncoder.Encode` in `HyperCodecs.Images.Webp` to write lossless RGBA8 animations to a seekable stream. `WebpAnimationFrame` supports full-canvas replacement, positioned rectangles, alpha blending and disposal to the background. Rectangle origins must be even. Delays are stored in milliseconds, and a loop count of zero repeats indefinitely.

`SvgRenderer` draws static shapes, paths, gradients, clipping paths and base64-embedded PNG or JPEG images. It reads the XML forward without building a document tree. Local stylesheets support type, ID and class selectors, child and descendant combinators, and `!important`. The renderer does not render text or animation, execute scripts, or load external resources. The SVG writer embeds a lossless PNG that can be rendered back into pixels.

## Edit images with HyperCodecs.Imaging

Install [HyperCodecs.Imaging](https://www.nuget.org/packages/HyperCodecs.Imaging) to edit images in memory. It works on `ImageFrame`, a frame of premultiplied RGBA pixels rented from the shared array pool. Dispose a frame when you finish with it.

```csharp
using HyperCodecs.Images;
using HyperCodecs.Imaging;

var image = await ImageFiles.LoadAsync("photo.jpg", cancellationToken);
using var frame = ImageFrame.FromStraight(image, cancellationToken);
using var upright = ImageReorient.ToFrame(frame, new(0, 0, frame.Size.Width, frame.Size.Height), ExifOrientation.RightTop, cancellationToken);
using var small = ImageResample.ToFrame(upright, new(640, 480), ImageResampleKernel.Lanczos3, cancellationToken);
ImageColorAdjust.Apply(small, ImageColorFilters.Sepia(0.8f).Then(ImageColorFilters.Contrast(1.2f)), cancellationToken);
ImageSharpen.Unsharp(small, deviation: 1, amount: 0.5f, cancellationToken);
await ImageFiles.SaveAsync("small.png", small.ToStraight(cancellationToken), cancellationToken);
```

`ImageFrameFiles` reads and writes frames directly, choosing the format from the file extension:

```csharp
using var photo = await ImageFrameFiles.ReadAsync("photo.jpg", cancellationToken);
_ = ImageQuantize.Reduce(photo, 256, ImageDither.FloydSteinberg, cancellationToken);
await ImageFrameFiles.WriteAsync(photo, "photo.gif", cancellationToken);
```

| Area | Classes | What they do |
|---|---|---|
| Files | `ImageFrame`, `ImageFrameFiles` | Decode straight into a pooled frame, read and write files, and encode to any HyperCodecs format. |
| Crop and turn | `ImageReorient`, `ImageTrim` | Crop, mirror, turn by quarter turns, undo any Exif orientation, and trim plain borders. |
| Size | `ImageResample`, `ImageFitting`, `ImageCanvas`, `ImageAnchors` | Resize with `Box`, `Triangle`, `CatmullRom`, `Mitchell` or `Lanczos3` weights; fit by `Stretch`, `Contain` or `Cover`; grow, shrink or pad the canvas at an anchor; flatten onto a background colour. |
| Transform | `ImageTransforms` | Rotate by any angle or apply any affine matrix, with nearest, bilinear or bicubic sampling. |
| Colour | `ImageColorAdjust`, `ImageColorFilters`, `ImageTone`, `ImageTones` | Brightness, contrast, saturation, grayscale, sepia, invert, hue and opacity (`Then` joins filters into one pass); levels, auto levels, gamma, curves, threshold and posterize. |
| One colour | `Argb`, `HsvColors`, `HslColors`, `ColorMath`, `PremultipliedColor` | Make an `0xAARRGGBB` colour from RGB, HSV or HSL numbers and read it back; mix colours; measure contrast and find a colour that reads on another; premultiply for a graphics card. |
| Filters | `ImageBlur`, `ImageSharpen`, `ImageConvolution`, `ImageKernels` | Gaussian and box blur, unsharp mask, and any convolution kernel, with ready-made sharpen, mean, emboss, outline and Sobel kernels. |
| Drawing | `ImageFill`, `ImageShapes`, `ImagePath`, `ImageStrokes`, `ImageGradients` | Fill rectangles; fill anti-aliased paths by non-zero or even-odd rules; stroke lines with caps and joins; paint linear, radial and conic gradients. |
| Layers | `ImageComposite`, `ImageLayers`, `ImageEffects` | Draw one frame over another with the 16 W3C blend modes, the 12 Porter-Duff operators and opacity; flatten a stack of layers; add drop shadows, vignettes and masks. |
| Palettes | `ImageQuantize`, `ImagePalette` | Reduce to 256 colours or fewer for GIF, with no dither, ordered dither or Floyd-Steinberg. |
| Inspect | `ImageHistogram`, `ImageAlpha` | Count channel values and find percentiles; premultiply and unpremultiply buffers. |

Every operation also takes a span and an `ImageBufferLayout`, so you can work on your own buffers, including padded rows. Working memory is a few rows from the shared pool whatever the image size, and no operation allocates except the frames, palettes and images it returns. Colour filters and blend modes follow the W3C Filter Effects and Compositing definitions.

## Play audio and video with HyperCodecs.Playback

Install [HyperCodecs.Playback](https://www.nuget.org/packages/HyperCodecs.Playback) to play a file. `MediaPlaybackFactory` makes a player from a sound output and, if you want one, a way to pick a video decoder. The player keeps the picture in step with what you hear, and reports its state through `Changes`.

```csharp
using HyperCodecs.Platform.Audio;
using HyperCodecs.Playback;

var factory = new MediaPlaybackFactory(() => PlatformAudioOutputs.Create() ?? new NullStreamingAudioOutput());
using var player = factory.Create(reduceMotion: false)!;
if (await player.Open("clip.mp4").ToTask())
{
    player.Play();
}
```

`SrtCaptions.Parse` reads a SubRip file into cues, and `SrtCaptions.TextAt` gives the caption for a position.

## Sound output and hardware video

Install the package for your system: [HyperCodecs.Platform.Windows](https://www.nuget.org/packages/HyperCodecs.Platform.Windows), [HyperCodecs.Platform.Android](https://www.nuget.org/packages/HyperCodecs.Platform.Android), [HyperCodecs.Platform.Linux](https://www.nuget.org/packages/HyperCodecs.Platform.Linux), [HyperCodecs.Platform.Mac](https://www.nuget.org/packages/HyperCodecs.Platform.Mac), [HyperCodecs.Platform.iOS](https://www.nuget.org/packages/HyperCodecs.Platform.iOS), [HyperCodecs.Platform.tvOS](https://www.nuget.org/packages/HyperCodecs.Platform.tvOS) or [HyperCodecs.Platform.MacCatalyst](https://www.nuget.org/packages/HyperCodecs.Platform.MacCatalyst). The managed codecs stay in `HyperCodecs.Managed`, which the platform packages fall back to.

The package a project references decides the platform. They declare the same types with the same names, so reference one of them for each target: an app for several systems has a project, or a target framework, for each. `IStreamingAudioOutput` is in the `HyperCodecs` package.

| Package | Target framework | Sound output (`IStreamingAudioOutput`) | Hardware video |
|---|---|---|---|
| `HyperCodecs.Platform.Windows` | `net10.0-windows10.0.19041.0`, `net11.0-windows10.0.19041.0` | WASAPI | Media Foundation |
| `HyperCodecs.Platform.Mac`, `.iOS`, `.tvOS`, `.MacCatalyst` | `net10.0`, `net11.0` | Audio Toolbox | VideoToolbox |
| `HyperCodecs.Platform.Android` | `net10.0-android36.0`, `net11.0-android37.0` | AudioTrack | MediaCodec |
| `HyperCodecs.Platform.Linux` | `net10.0`, `net11.0` | PulseAudio or PipeWire | VA-API |

The Apple packages share native bindings in `HyperCodecs.Platform.Apple`. Building these libraries requires only the .NET SDK. Audio Toolbox, VideoToolbox and Image I/O run on the Apple device.

Hardware decoders cover H.264 and H.265. `PlatformVideoDecoders.Create` uses the hardware first for large pictures and the managed decoder first for small ones.

`PlatformAudioOutputs.Create` makes a sound output. It accepts interleaved float PCM and reports latency so the player can sync audio and video. A missing sound device can make `Start` return `false`.

On Windows, macOS, iOS, tvOS, Mac Catalyst and Android 11 or later, `PlatformImageCodecs` can use the system's image readers and writers. The Linux package has none. Support varies by system and format; fall back to `ImageDecoders` or `ImageEncoders` when an operation returns `false`.

## Get help or contribute

Open a [GitHub issue](https://github.com/glennawatson/HyperCodecs/issues) for a bug or format request. See the [contributing guide](https://github.com/glennawatson/HyperCodecs/blob/main/CONTRIBUTING.md) for development, and the [security policy](https://github.com/glennawatson/HyperCodecs/blob/main/SECURITY.md) for private vulnerability reports.

## Licence

MIT. See [LICENSE.md](https://github.com/glennawatson/HyperCodecs/blob/main/LICENSE.md).
