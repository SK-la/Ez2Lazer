// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

namespace osu.Game.Rulesets.BMS.Beatmaps
{
    /// <summary>
    /// Lightweight chart header/channel metadata scanned without constructing hit objects.
    /// Mirrors the metadata rules used by the local BMS library index so Backbeat rows and local rows
    /// display the same values.
    /// </summary>
    public sealed class BmsChartMetadata
    {
        public string Title { get; init; } = string.Empty;
        public string SubTitle { get; init; } = string.Empty;
        public string Artist { get; init; } = string.Empty;
        public string SubArtist { get; init; } = string.Empty;
        public string Genre { get; init; } = string.Empty;

        public int PlayLevel { get; init; }
        public int Rank { get; init; } = 2;
        public double Total { get; init; } = 100;

        public double Bpm { get; init; } = 130;
        public double MinBpm { get; init; } = 130;
        public double MaxBpm { get; init; } = 130;
        public double Duration { get; init; }

        public int KeyCount { get; init; }
        public int TotalNotes { get; init; }
        public int LongNoteCount { get; init; }

        public int PreviewTime { get; init; } = -1;
        public string AudioFile { get; init; } = string.Empty;
        public string PreviewFile { get; init; } = string.Empty;

        public string StageFile { get; init; } = string.Empty;
        public string BackBmpFile { get; init; } = string.Empty;
        public string BannerFile { get; init; } = string.Empty;

        public int LnType { get; init; } = 1;

        public bool HasScratch { get; init; }
        public bool HasLongNotes { get; init; }
        public bool HasStopSequence { get; init; }
        public bool HasScrollChanges { get; init; }
        public bool HasBgaLayer { get; init; }

        public IReadOnlyList<string> KeysoundFiles { get; init; } = Array.Empty<string>();
    }

    internal static class BmsChartMetadataParser
    {
        public static BmsChartMetadata? TryParse(ReadOnlySpan<byte> chartBytes, IReadOnlyCollection<string>? assetPaths = null, string songFolder = "",
                                                 CancellationToken cancellationToken = default)
        {
            if (chartBytes.IsEmpty)
                return TryParseLines(Array.Empty<string>(), songFolder, cancellationToken);

            string text = BmsChartTextEncoding.DecodeBytesWithAssetReferences(chartBytes.ToArray(), assetPaths);
            return TryParseLines(BmsChartTextEncoding.SplitLines(text), songFolder, cancellationToken);
        }

        public static BmsChartMetadata TryParseLines(string[] lines, string songFolder = "", CancellationToken cancellationToken = default)
        {
            var metadata = new Builder(songFolder);
            metadata.Scan(lines, cancellationToken);
            return metadata.Build();
        }

        internal static string? SanitiseAudioReference(string? raw, string? baseFolder)
        {
            if (string.IsNullOrWhiteSpace(raw))
                return null;

            string trimmed = raw.Trim();
            trimmed = trimmed.Replace('\\', '/');

            if (!Path.IsPathRooted(trimmed))
                return trimmed;

            if (!string.IsNullOrWhiteSpace(baseFolder))
            {
                try
                {
                    string fullBase = Path.GetFullPath(baseFolder);
                    string fullPath = Path.GetFullPath(trimmed);
                    string relative = Path.GetRelativePath(fullBase, fullPath);

                    if (!relative.StartsWith("..", StringComparison.Ordinal) && !Path.IsPathRooted(relative))
                        return relative.Replace('\\', '/');
                }
                catch
                {
                    // Fall back to file name below.
                }
            }

            return Path.GetFileName(trimmed);
        }

        private sealed class Builder
        {
            private readonly Dictionary<string, string> wavDefinitions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            private readonly HashSet<string> keysoundFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            private readonly HashSet<string> noteChannels = new HashSet<string>(StringComparer.Ordinal);
            private readonly List<double> bpmValues = new List<double>();
            private readonly string songFolder;

            private string title = string.Empty;
            private string subTitle = string.Empty;
            private string artist = string.Empty;
            private string subArtist = string.Empty;
            private string genre = string.Empty;
            private string stageFile = string.Empty;
            private string backBmpFile = string.Empty;
            private string bannerFile = string.Empty;
            private string explicitPreviewFile = string.Empty;
            private string? previewAudioFile;
            private int playLevel;
            private int rank = 2;
            private double total = 100;
            private double baseBpm = 130;
            private int lnType = 1;
            private int noteCount;
            private int longNoteCount;
            private int maxMeasure;
            private int previewMeasure = int.MaxValue;
            private double previewPosition = double.MaxValue;
            private bool hasLongNotes;
            private bool hasScratch;
            private bool hasStopSequence;
            private bool hasScrollChanges;
            private bool hasBgaLayer;

            public Builder(string songFolder)
            {
                this.songFolder = songFolder;
            }

            public void Scan(string[] lines, CancellationToken cancellationToken = default)
            {
                foreach (string line in lines)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    if (!line.StartsWith('#'))
                        continue;

                    string upperLine = line.ToUpperInvariant();

                    if (upperLine.StartsWith("#TITLE ", StringComparison.Ordinal))
                        title = line.Substring(7).Trim();
                    else if (upperLine.StartsWith("#SUBTITLE ", StringComparison.Ordinal))
                        subTitle = line.Substring(10).Trim();
                    else if (upperLine.StartsWith("#ARTIST ", StringComparison.Ordinal))
                        artist = line.Substring(8).Trim();
                    else if (upperLine.StartsWith("#SUBARTIST ", StringComparison.Ordinal))
                        subArtist = line.Substring(11).Trim();
                    else if (upperLine.StartsWith("#GENRE ", StringComparison.Ordinal))
                        genre = line.Substring(7).Trim();
                    else if (upperLine.StartsWith("#STAGEFILE ", StringComparison.Ordinal))
                        stageFile = line.Substring(11).Trim();
                    else if (upperLine.StartsWith("#BACKBMP ", StringComparison.Ordinal))
                        backBmpFile = line.Substring(9).Trim();
                    else if (upperLine.StartsWith("#BANNER ", StringComparison.Ordinal))
                        bannerFile = line.Substring(8).Trim();
                    else if (upperLine.StartsWith("#PLAYLEVEL ", StringComparison.Ordinal))
                    {
                        if (int.TryParse(line.Substring(11).Trim(), out int level))
                            playLevel = level;
                    }
                    else if (upperLine.StartsWith("#RANK ", StringComparison.Ordinal))
                    {
                        if (int.TryParse(line.Substring(6).Trim(), out int parsedRank))
                            rank = parsedRank;
                    }
                    else if (upperLine.StartsWith("#TOTAL ", StringComparison.Ordinal))
                    {
                        if (double.TryParse(line.Substring(7).Trim(), out double parsedTotal))
                            total = parsedTotal;
                    }
                    else if (upperLine.StartsWith("#BPM ", StringComparison.Ordinal) && !upperLine.StartsWith("#BPM0", StringComparison.Ordinal))
                    {
                        if (double.TryParse(line.Substring(5).Trim(), out double bpm))
                        {
                            baseBpm = bpm;
                            bpmValues.Add(bpm);
                        }
                    }
                    else if (upperLine.StartsWith("#BPM", StringComparison.Ordinal))
                    {
                        int spaceIndex = line.IndexOf(' ');

                        if (spaceIndex > 4 && double.TryParse(line.Substring(spaceIndex + 1).Trim(), out double bpmValue))
                            bpmValues.Add(bpmValue);
                    }
                    else if (upperLine.StartsWith("#WAV", StringComparison.Ordinal))
                    {
                        int spaceIndex = line.IndexOf(' ');

                        if (spaceIndex > 4)
                        {
                            string key = line.Substring(4, spaceIndex - 4).Trim();
                            string soundFile = line.Substring(spaceIndex + 1).Trim();

                            if (!string.IsNullOrEmpty(soundFile))
                            {
                                keysoundFiles.Add(soundFile);

                                if (!string.IsNullOrEmpty(key))
                                    wavDefinitions[key] = soundFile;
                            }
                        }
                    }
                    else if (upperLine.StartsWith("#LNTYPE ", StringComparison.Ordinal) || upperLine.StartsWith("#LNOBJ ", StringComparison.Ordinal))
                    {
                        hasLongNotes = true;

                        if (upperLine.StartsWith("#LNTYPE ", StringComparison.Ordinal)
                            && int.TryParse(line.Substring(8).Trim(), out int parsedLnType))
                            lnType = parsedLnType;
                    }
                    else if (upperLine.StartsWith("#PREVIEW ", StringComparison.Ordinal))
                        explicitPreviewFile = line.Substring(9).Trim();
                    else if (upperLine.StartsWith("#SCROLL", StringComparison.Ordinal))
                        hasScrollChanges = true;
                    else if (line.Length > 6 && line[6] == ':')
                    {
                        if (int.TryParse(line.AsSpan(1, 3), out int measureNum) && measureNum > maxMeasure)
                            maxMeasure = measureNum;

                        string channel = line.Substring(4, 2);

                        if (isNoteChannel(channel))
                        {
                            noteChannels.Add(channel);
                            string data = line.Substring(7);
                            int notesInChannel = countNotes(data);
                            noteCount += notesInChannel;

                            if (isScratchChannel(channel))
                                hasScratch = true;

                            if (isLongNoteChannel(channel))
                            {
                                hasLongNotes = true;
                                longNoteCount += notesInChannel;
                            }
                        }
                        else if (isBackgroundSoundChannel(channel))
                        {
                            var firstObject = findFirstObjectKey(line.Substring(7));

                            if (firstObject.HasValue
                                && wavDefinitions.TryGetValue(firstObject.Value.Key, out string? audioFile)
                                && (measureNum < previewMeasure || measureNum == previewMeasure && firstObject.Value.Position < previewPosition))
                            {
                                previewMeasure = measureNum;
                                previewPosition = firstObject.Value.Position;
                                previewAudioFile = audioFile;
                            }
                        }

                        if (channel == "09")
                            hasStopSequence = true;
                        else if (channel is "04" or "06" or "07")
                            hasBgaLayer = true;
                    }
                }
            }

            public BmsChartMetadata Build()
            {
                int previewTime = -1;

                if (baseBpm > 0 && previewMeasure != int.MaxValue)
                    previewTime = (int)Math.Max(0, (previewMeasure * 4 + previewPosition * 4) * 60000.0 / baseBpm);

                double duration = baseBpm > 0 && maxMeasure > 0 ? (maxMeasure + 1) * 4.0 * 60000.0 / baseBpm : 0;
                double minBpm = bpmValues.Count > 0 ? bpmValues.Min() : baseBpm;
                double maxBpm = bpmValues.Count > 0 ? bpmValues.Max() : baseBpm;

                return new BmsChartMetadata
                {
                    Title = title,
                    SubTitle = subTitle,
                    Artist = artist,
                    SubArtist = subArtist,
                    Genre = genre,
                    PlayLevel = playLevel,
                    Rank = rank,
                    Total = total,
                    Bpm = baseBpm,
                    MinBpm = minBpm,
                    MaxBpm = maxBpm,
                    Duration = duration,
                    KeyCount = Math.Max(1, determineKeyCount(noteChannels)),
                    TotalNotes = noteCount,
                    LongNoteCount = longNoteCount,
                    PreviewTime = previewTime,
                    AudioFile = SanitiseAudioReference(previewAudioFile, songFolder) ?? string.Empty,
                    PreviewFile = SanitiseAudioReference(explicitPreviewFile, songFolder) ?? string.Empty,
                    StageFile = stageFile,
                    BackBmpFile = backBmpFile,
                    BannerFile = bannerFile,
                    LnType = lnType,
                    HasScratch = hasScratch,
                    HasLongNotes = hasLongNotes,
                    HasStopSequence = hasStopSequence,
                    HasScrollChanges = hasScrollChanges,
                    HasBgaLayer = hasBgaLayer,
                    KeysoundFiles = keysoundFiles.ToArray(),
                };
            }

            private static bool isNoteChannel(string channel)
            {
                if (channel.Length != 2)
                    return false;

                char first = channel[0];
                char second = channel[1];

                if (first == '1' && second >= '1' && second <= '9') return true;
                if (first == '2' && second >= '1' && second <= '9') return true;
                if (first == '5' && second >= '1' && second <= '9') return true;
                if (first == '6' && second >= '1' && second <= '9') return true;

                return false;
            }

            private static bool isScratchChannel(string channel) => channel == "16" || channel == "26" || channel == "56" || channel == "66";

            private static bool isLongNoteChannel(string channel)
                => channel.Length == 2 && (channel[0] == '5' || channel[0] == '6');

            private static bool isBackgroundSoundChannel(string channel)
            {
                if (isNoteChannel(channel))
                    return false;

                return channel is not "02" and not "03" and not "04" and not "06" and not "07" and not "08" and not "09";
            }

            private static int countNotes(string data)
            {
                int count = 0;

                for (int i = 0; i + 1 < data.Length; i += 2)
                {
                    if (data[i] != '0' || data[i + 1] != '0')
                        count++;
                }

                return count;
            }

            private static (string Key, double Position)? findFirstObjectKey(string data)
            {
                int objectCount = data.Length / 2;

                if (objectCount <= 0)
                    return null;

                for (int i = 0; i + 1 < data.Length; i += 2)
                {
                    if (data[i] == '0' && data[i + 1] == '0')
                        continue;

                    return (data.Substring(i, 2), (double)i / 2 / objectCount);
                }

                return null;
            }

            private static int determineKeyCount(HashSet<string> channels)
            {
                bool hasPlayerTwo = channels.Any(c => c[0] is '2' or '6');

                if (hasPlayerTwo)
                {
                    int playerOneKeys = channels.Count(c => c[0] is '1' or '5' && c[1] is not '6' and not '7');
                    int playerTwoKeys = channels.Count(c => c[0] is '2' or '6' && c[1] is not '6' and not '7');
                    return playerOneKeys + playerTwoKeys;
                }

                if (channels.Contains("11") && channels.Contains("12") && channels.Contains("13") && channels.Contains("14") && channels.Contains("15")
                    && channels.Contains("18") && channels.Contains("19"))
                    return 7;

                return channels.Count(c => c[0] is '1' or '5' && c[1] is not '6' and not '7');
            }
        }
    }
}
