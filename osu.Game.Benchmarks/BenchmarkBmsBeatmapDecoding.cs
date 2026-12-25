// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.IO;
using System.Text;
using BenchmarkDotNet.Attributes;
using osu.Game.Beatmaps;
using osu.Game.IO;
using osu.Game.Rulesets.BMS.Beatmaps;

namespace osu.Game.Benchmarks
{
    public class BenchmarkBmsBeatmapDecoding : BenchmarkTest
    {
        private byte[] chartData = [];

        [Params(128, 1024, 4096)]
        public int Measures { get; set; }

        public override void SetUp()
        {
            var chart = new StringBuilder();
            chart.AppendLine("#TITLE Decoder benchmark");
            chart.AppendLine("#BPM 120");
            chart.AppendLine("#BPM01 180");
            chart.AppendLine("#STOP01 24");
            chart.AppendLine("#SCROLL01 0.75");
            chart.AppendLine("#WAV01 hit.wav");
            chart.AppendLine("#WAV02 bgm.wav");
            chart.AppendLine("#BMP01 frame.bmp");

            for (int measure = 0; measure < Measures; measure++)
            {
                int channelMeasure = measure;
                chart.AppendLine($"#{channelMeasure:D3}01:02000000");
                chart.AppendLine($"#{channelMeasure:D3}03:0100");
                chart.AppendLine($"#{channelMeasure:D3}04:0100");
                chart.AppendLine($"#{channelMeasure:D3}08:0100");
                chart.AppendLine($"#{channelMeasure:D3}09:0100");
                chart.AppendLine($"#{channelMeasure:D3}SC:0100");
                chart.AppendLine($"#{channelMeasure:D3}11:0100010001000100");
                chart.AppendLine($"#{channelMeasure:D3}16:0001000000010000");
                chart.AppendLine($"#{channelMeasure:D3}51:0100000001000000");
                chart.AppendLine($"#{channelMeasure:D3}31:0001000000000000");
                chart.AppendLine($"#{channelMeasure:D3}D1:0000000100000000");
            }

            chartData = Encoding.UTF8.GetBytes(chart.ToString());
        }

        [Benchmark]
        public Beatmap DecodeSyntheticChart()
        {
            using var stream = new MemoryStream(chartData, writable: false);
            using var reader = new LineBufferedReader(stream);
            return new BMSBeatmapDecoder().Decode(reader);
        }
    }
}
