#!/usr/bin/env -S dotnet run --file
#:property TargetFramework=net11.0

// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Xml;
using HyperCodecs.Scripts;

if (args.Length == 0 || args is ["--help"])
{
    Console.WriteLine("Usage: dotnet run --file tools/ReportLocalCoverage.cs -- <Cobertura report> [more per-target reports]");
    return args.Length == 0 ? 1 : 0;
}

return ReportLocalCoverage.Run(args);

namespace HyperCodecs.Scripts
{
    /// <summary>Separates unavailable native code from code eligible for local coverage.</summary>
    internal static class ReportLocalCoverage
    {
        /// <summary>The Cobertura container of executable source lines.</summary>
        private const string LineGroup = "lines";

        /// <summary>The constructor name used by the coverage collector.</summary>
        private const string Constructor = ".ctor";

        /// <summary>The smallest named native execution scope. Probes, fallback and independently testable layout helpers are not listed.</summary>
        private static readonly Dictionary<string, string[]> DrmMethods = new(StringComparer.Ordinal)
        {
            ["VaApiH264Decoder.cs"] = [Constructor, "Decode", "Flush", "Reset", "Dispose", "ReadNal", "ReadSlice", "DecodePicture",
                "PrepareBuffers", "AddBuffers", "WritePictureParameters", "WriteSliceParameters", "WriteReferenceLists", "ReleaseUnused"],
            ["VaApiH265Decoder.cs"] = [Constructor, "Decode", "Flush", "Reset", "Recycle", "Dispose"],
            ["VaApiH265Hardware.cs"] = [Constructor, "RentSurface", "ReturnSurface", "Decode", "Dispose", "CollectReferences", "WritePictureParameters",
                "WritePictureLevelParameters", "WriteTiles", "WriteSliceParameters", "WriteReferenceList", "Submit"],
            ["VaDecoderSession.cs"] = [Constructor, "Dispose", "Rent", "Return", "Begin", "Add", "End", "Read", "DestroyAll", "Start"],
            ["VaDisplay.cs"] = [Constructor, "get_Display", "Dispose", "ReleaseHandle"],
        };

        /// <summary>Reports the local coverage target without changing the collector's results.</summary>
        /// <param name="paths">The local per-target Cobertura files.</param>
        /// <returns>The script exit code.</returns>
        internal static int Run(ReadOnlySpan<string> paths)
        {
            var drmUnavailable = OperatingSystem.IsLinux() && !HasDrmRenderNode();
            using var output = Console.OpenStandardOutput();
            using var writer = new Utf8JsonWriter(output, new JsonWriterOptions { Indented = true });
            writer.WriteStartObject();
            writer.WriteString("host", RuntimeInformation.OSDescription);
            writer.WriteBoolean("linuxDrmUnavailable", drmUnavailable);
            writer.WriteStartArray("reports");
            foreach (var path in paths)
            {
                WriteReport(writer, path, drmUnavailable);
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
            writer.Flush();
            return 0;
        }

        /// <summary>Checks the same render-node location used by the Linux VA-API backend.</summary>
        /// <returns>Whether at least one render node is present.</returns>
        private static bool HasDrmRenderNode()
        {
            const string DeviceFolder = "/dev/dri";
            if (!Directory.Exists(DeviceFolder))
            {
                return false;
            }

            using var nodes = Directory.EnumerateFileSystemEntries(DeviceFolder, "renderD*").GetEnumerator();
            return nodes.MoveNext();
        }

        /// <summary>Reports raw and locally eligible counts for one test target.</summary>
        /// <param name="writer">The output JSON document.</param>
        /// <param name="path">The raw Cobertura report from this host.</param>
        /// <param name="drmUnavailable">Whether this Linux host has no DRM render node.</param>
        /// <exception cref="InvalidDataException">The report contains no HyperCodecs library coverage.</exception>
        private static void WriteReport(Utf8JsonWriter writer, string path, bool drmUnavailable)
        {
            var lines = new Dictionary<SourceLine, LineCounts>();
            var excludedMethods = new SortedSet<string>(StringComparer.Ordinal);
            ReadLines(path, drmUnavailable, lines, excludedMethods);

            if (lines.Count == 0)
            {
                throw new InvalidDataException("The coverage report has no HyperCodecs library source lines.");
            }

            var target = default(CoverageTotals);
            var excluded = default(CoverageTotals);
            foreach (var line in lines.Values)
            {
                if (line.Unavailable)
                {
                    excluded = excluded.Add(line);
                }
                else
                {
                    target = target.Add(line);
                }
            }

            writer.WriteStartObject();
            writer.WriteString("report", Path.GetFileName(path));
            WriteCounts(writer, "allLibraryCode", target.Add(excluded));
            WriteCounts(writer, "localCoverageTarget", target);
            WriteCounts(writer, "excludedPlatformCode", excluded);
            writer.WriteStartArray("hardwareMethodsConsidered");
            foreach (var method in excludedMethods)
            {
                writer.WriteStringValue(method);
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        /// <summary>Streams library packages and their classes from a Cobertura report.</summary>
        /// <param name="path">The report's path.</param>
        /// <param name="drmUnavailable">Whether Linux has no DRM render node.</param>
        /// <param name="result">The counts indexed by source location.</param>
        /// <param name="excludedMethods">The names of excluded native methods.</param>
        private static void ReadLines(string path, bool drmUnavailable, Dictionary<SourceLine, LineCounts> result, SortedSet<string> excludedMethods)
        {
            using var reader = XmlReader.Create(path, new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null });
            while (reader.ReadToFollowing("package"))
            {
                if (!IsLibrary(reader.GetAttribute("name")))
                {
                    continue;
                }

                using var package = reader.ReadSubtree();
                while (package.ReadToFollowing("class"))
                {
                    using var type = package.ReadSubtree();
                    ReadType(type, drmUnavailable, result, excludedMethods);
                }
            }
        }

        /// <summary>Collects executable library lines and their host availability.</summary>
        /// <param name="type">A reader scoped to one Cobertura class.</param>
        /// <param name="drmUnavailable">Whether Linux has no DRM render node.</param>
        /// <param name="result">The counts indexed by source location.</param>
        /// <param name="excludedMethods">The names of excluded native methods.</param>
        private static void ReadType(XmlReader type, bool drmUnavailable, Dictionary<SourceLine, LineCounts> result, SortedSet<string> excludedMethods)
        {
            _ = type.MoveToContent();
            var path = type.GetAttribute("filename")?.Replace('\\', '/');
            if (path is null)
            {
                return;
            }

            var foreign = IsForeignPlatform(path);
            HashSet<int>? unavailable = null;
            while (type.Read())
            {
                if (type.Depth != 1 || type.NodeType != XmlNodeType.Element)
                {
                    continue;
                }

                if (type.LocalName == "methods")
                {
                    unavailable = ReadUnavailableMethods(type, path, drmUnavailable, excludedMethods);
                }
                else if (type.LocalName == LineGroup)
                {
                    using var lines = type.ReadSubtree();
                    ReadTypeLines(lines, path, foreign, unavailable, result);
                }
            }
        }

        /// <summary>Combines class coverage with other entries for the same source lines.</summary>
        /// <param name="lines">The reader scoped to the class's line entries.</param>
        /// <param name="path">The normalized library source path.</param>
        /// <param name="foreign">Whether the source belongs to another platform.</param>
        /// <param name="unavailable">The lines needing missing hardware.</param>
        /// <param name="result">The counts indexed by source location.</param>
        private static void ReadTypeLines(XmlReader lines, string path, bool foreign, HashSet<int>? unavailable, Dictionary<SourceLine, LineCounts> result)
        {
            while (lines.ReadToFollowing("line"))
            {
                var number = int.Parse(lines.GetAttribute("number").AsSpan(), NumberStyles.Integer, CultureInfo.InvariantCulture);
                var covered = IsCovered(lines);
                var branches = ReadBranches(lines.GetAttribute("condition-coverage"));
                var counts = new LineCounts(covered, branches, !covered && (foreign || unavailable?.Contains(number) == true));
                var key = new SourceLine(path, number);
                result[key] = result.TryGetValue(key, out var existing) ? existing.Merge(counts) : counts;
            }
        }

        /// <summary>Identifies a shipping library rather than a test assembly.</summary>
        /// <param name="package">The package name in the coverage report.</param>
        /// <returns>Whether the code is subject to library coverage requirements.</returns>
        private static bool IsLibrary(string? package) => package is "HyperCodecs" or "HyperCodecs.Platform" or "HyperCodecs.Platform.Linux";

        /// <summary>Finds lines belonging only to hardware methods that cannot be entered on this host.</summary>
        /// <param name="methods">The reader at the class's methods element.</param>
        /// <param name="path">The normalized library source path.</param>
        /// <param name="drmUnavailable">Whether this Linux host has no DRM render node.</param>
        /// <param name="excludedMethods">The hardware methods included in the report.</param>
        /// <returns>The source lines unavailable on this host.</returns>
        private static HashSet<int>? ReadUnavailableMethods(XmlReader methods, string path, bool drmUnavailable, SortedSet<string> excludedMethods)
        {
            var file = Path.GetFileName(path);
            return drmUnavailable && IsUnder(path, "HyperCodecs.Platform.Linux/Video/VaApi/") && DrmMethods.TryGetValue(file, out var names)
                ? GatherUnavailableMethods(methods, file, names, excludedMethods)
                : null;
        }

        /// <summary>Finds source lines that appear only in unavailable methods.</summary>
        /// <param name="reader">The reader at the class's methods element.</param>
        /// <param name="file">The source file name.</param>
        /// <param name="names">The methods that need hardware.</param>
        /// <param name="excludedMethods">The method names included in the report.</param>
        /// <returns>The source lines unavailable on this host.</returns>
        private static HashSet<int> GatherUnavailableMethods(XmlReader reader, string file, string[] names, SortedSet<string> excludedMethods)
        {
            var unavailable = new HashSet<int>();
            var eligible = new HashSet<int>();
            var numbers = new List<int>();
            using var methods = reader.ReadSubtree();
            while (methods.ReadToFollowing("method"))
            {
                var name = methods.GetAttribute("name");
                using var method = methods.ReadSubtree();
                var covered = ReadMethodLines(method, numbers);
                var native = Array.IndexOf(names, name) >= 0 && !covered;
                if (native)
                {
                    _ = excludedMethods.Add($"{file}:{name}");
                }

                (native ? unavailable : eligible).UnionWith(numbers);
            }

            unavailable.ExceptWith(eligible);
            return unavailable;
        }

        /// <summary>Checks whether a line ran in the supplied report.</summary>
        /// <param name="line">The reader at the collector's source line.</param>
        /// <returns>Whether the collector recorded at least one hit.</returns>
        private static bool IsCovered(XmlReader line) =>
            line.GetAttribute("hits") is { } hits && XmlConvert.ToInt64(hits) > 0;

        /// <summary>Collects executable lines and checks actual coverage before excluding a native method.</summary>
        /// <param name="method">The reader scoped to the method.</param>
        /// <param name="numbers">The reusable line number list.</param>
        /// <returns>Whether any of the lines ran.</returns>
        private static bool ReadMethodLines(XmlReader method, List<int> numbers)
        {
            numbers.Clear();
            var covered = false;
            while (method.ReadToFollowing("line"))
            {
                numbers.Add(int.Parse(method.GetAttribute("number").AsSpan(), NumberStyles.Integer, CultureInfo.InvariantCulture));
                covered |= IsCovered(method);
            }

            return covered;
        }

        /// <summary>Checks whether a backend source file is for another operating system.</summary>
        /// <param name="path">The normalized source path.</param>
        /// <returns>Whether this host cannot run that backend.</returns>
        private static bool IsForeignPlatform(string path) =>
            (IsUnder(path, "HyperCodecs.Platform/Platforms/windows/") && !OperatingSystem.IsWindows())
            || (IsUnder(path, "HyperCodecs.Platform/Platforms/apple/") && !IsApple())
            || (IsUnder(path, "HyperCodecs.Platform/Platforms/android/") && !OperatingSystem.IsAndroid())
            || (IsUnder(path, "HyperCodecs.Platform.Linux/") && !OperatingSystem.IsLinux());

        /// <summary>Matches the backend folder in an absolute or relative source path.</summary>
        /// <param name="path">The normalized source path.</param>
        /// <param name="directory">The backend folder, ending with a separator.</param>
        /// <returns>Whether the file is in that folder.</returns>
        private static bool IsUnder(string path, string directory)
        {
            var index = path.IndexOf(directory, StringComparison.Ordinal);
            return index == 0 || (index > 0 && path[index - 1] == '/');
        }

        /// <summary>Checks whether an Apple backend applies to this host.</summary>
        /// <returns>Whether the runtime is on an Apple operating system.</returns>
        private static bool IsApple() => OperatingSystem.IsMacOS() || OperatingSystem.IsIOS() || OperatingSystem.IsTvOS() || OperatingSystem.IsMacCatalyst();

        /// <summary>Reads the collector's parenthesized branch counts.</summary>
        /// <param name="condition">The condition coverage attribute, such as 50% (1/2).</param>
        /// <returns>The covered and instrumented branch counts.</returns>
        private static BranchCounts ReadBranches(string? condition)
        {
            if (condition is null)
            {
                return default;
            }

            var span = condition.AsSpan();
            var start = span.IndexOf('(');
            var divider = span.IndexOf('/');
            var end = span.IndexOf(')');
            return new(int.Parse(span[(start + 1)..divider], CultureInfo.InvariantCulture), int.Parse(span[(divider + 1)..end], CultureInfo.InvariantCulture));
        }

        /// <summary>Writes line and branch counts for one coverage scope.</summary>
        /// <param name="writer">The output JSON document.</param>
        /// <param name="name">The scope name.</param>
        /// <param name="totals">The totals across its unique source lines.</param>
        private static void WriteCounts(Utf8JsonWriter writer, string name, CoverageTotals totals)
        {
            writer.WriteStartObject(name);
            writer.WriteNumber("coveredLines", totals.CoveredLines);
            writer.WriteNumber(LineGroup, totals.Lines);
            writer.WriteNumber("coveredBranches", totals.CoveredBranches);
            writer.WriteNumber("branches", totals.Branches);
            writer.WriteEndObject();
        }

        /// <summary>Identifies one line in a library source file.</summary>
        /// <param name="File">The normalized source path.</param>
        /// <param name="Number">The one-based line number.</param>
        private readonly record struct SourceLine(string File, int Number);

        /// <summary>Counts branch alternatives on a source line.</summary>
        /// <param name="Covered">The alternatives exercised.</param>
        /// <param name="Total">The alternatives instrumented.</param>
        private readonly record struct BranchCounts(int Covered, int Total);

        /// <summary>Records coverage and eligibility for one source line.</summary>
        /// <param name="Covered">Whether the line ran.</param>
        /// <param name="Branches">The coverage of branch alternatives.</param>
        /// <param name="Unavailable">Whether the line requires an unavailable platform.</param>
        private readonly record struct LineCounts(bool Covered, BranchCounts Branches, bool Unavailable)
        {
            /// <summary>Keeps the strongest coverage at a shared source location.</summary>
            /// <param name="other">Another entry mapped to this line.</param>
            /// <returns>The merged coverage and availability.</returns>
            internal LineCounts Merge(LineCounts other) => new(
                Covered || other.Covered,
                new(Math.Max(Branches.Covered, other.Branches.Covered), Math.Max(Branches.Total, other.Branches.Total)),
                Unavailable && other.Unavailable);
        }

        /// <summary>The coverage of a group of unique source lines.</summary>
        /// <param name="CoveredLines">The lines that ran.</param>
        /// <param name="Lines">The instrumented lines.</param>
        /// <param name="CoveredBranches">The branch alternatives that ran.</param>
        /// <param name="Branches">The instrumented branch alternatives.</param>
        private readonly record struct CoverageTotals(int CoveredLines, int Lines, int CoveredBranches, int Branches)
        {
            /// <summary>Includes one line in this group.</summary>
            /// <param name="line">The source line.</param>
            /// <returns>The combined coverage counts.</returns>
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            internal CoverageTotals Add(LineCounts line) => Add(new CoverageTotals(line.Covered ? 1 : 0, 1, line.Branches.Covered, line.Branches.Total));

            /// <summary>Combines counts from disjoint groups.</summary>
            /// <param name="other">The second group's totals.</param>
            /// <returns>The combined coverage counts.</returns>
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            internal CoverageTotals Add(CoverageTotals other) => new(CoveredLines + other.CoveredLines, Lines + other.Lines, CoveredBranches + other.CoveredBranches, Branches + other.Branches);
        }
    }
}
