using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using SnDDetector.Core;
using SnDDetector.Integration;
using Xunit;

namespace SnDDetector.Tests.Integration
{
    public sealed class WeekendClosureTests
    {
        [Fact]
        public void WeekendSnapshotMatchesDashboardPromotionsAndRejectedCompetitors()
        {
            using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "CorrectedIntegration", "weekend-20260912.json")));
            var root = document.RootElement;
            var source = new Source();
            foreach (DetectorFrame frame in Enum.GetValues(typeof(DetectorFrame)))
                source.Rows[frame] = root.GetProperty("frames").GetProperty(frame.ToString()).EnumerateArray()
                    .Select(x => new RawCandle(Parse(x.GetProperty("dt").GetString()), x.GetProperty("open").GetDouble(), x.GetProperty("high").GetDouble(), x.GetProperty("low").GetDouble(), x.GetProperty("close").GetDouble())).ToList();
            var builder = new ClosedSnapshotBuilder(source);
            var context = new BarClosureContext(false, Parse(root.GetProperty("server_time").GetString()));
            var snapshot = builder.Capture(context);
            Assert.True(builder.HasUsableClosedData(snapshot, out var status), status);
            Assert.Equal(180, snapshot.H4.Count);
            Assert.Equal(168, snapshot.H1.Count);
            Assert.Equal(192, snapshot.M30.Count);
            Assert.Equal(288, snapshot.M5.Count);
            var engine = new DetectorEngine();
            var result = engine.Evaluate(Core(snapshot, root));
            Assert.Equal(root.GetProperty("promoted").EnumerateArray().Select(x => x.GetProperty("formation_id").GetString()), result.Promoted.Select(x => x.FormationId));
            foreach (var expected in root.GetProperty("promoted").EnumerateArray().Concat(root.GetProperty("rejected_competitors").EnumerateArray()))
            {
                var actual = Assert.Single(result.Candidates, x => x.FormationId == expected.GetProperty("formation_id").GetString());
                Assert.Equal(expected.GetProperty("role").GetString(), actual.Role);
                Assert.Equal(expected.GetProperty("quality_score").GetDouble(), actual.QualityScore);
                Assert.Equal(expected.GetProperty("structural_low").GetDouble(), actual.StructuralLow);
                Assert.Equal(expected.GetProperty("structural_high").GetDouble(), actual.StructuralHigh);
                Assert.Equal(expected.GetProperty("entry_low").GetDouble(), actual.EntryLow);
                Assert.Equal(expected.GetProperty("entry_high").GetDouble(), actual.EntryHigh);
            }

            // The old exclusion policy reproduces the screenshot, not the dashboard.
            var old = engine.Evaluate(Core(builder.Capture(), root));
            Assert.Contains(old.Promoted, x => x.Type == "supply" && x.EntryLow == 4360.80 && x.QualityScore == 1.10);
            Assert.Contains(old.Promoted, x => x.Type == "demand" && x.EntryLow == 4322.62 && x.QualityScore == 1.05);
        }

        [Theory]
        [InlineData(DetectorFrame.M5, 5)]
        [InlineData(DetectorFrame.M30, 30)]
        [InlineData(DetectorFrame.H1, 60)]
        [InlineData(DetectorFrame.H4, 240)]
        public void TerminalClosureRequiresClosedSessionAndElapsedPeriod(DetectorFrame frame, int minutes)
        {
            var open = new DateTime(2026, 9, 11, 20, 0, 0, DateTimeKind.Utc);
            var candle = new RawCandle(open, 100, 102, 99, 101);
            Assert.False(new BarClosureContext(false, open.AddMinutes(minutes).AddTicks(-1)).TerminalClosed(frame, candle));
            Assert.True(new BarClosureContext(false, open.AddMinutes(minutes)).TerminalClosed(frame, candle));
            Assert.False(new BarClosureContext(true, open.AddDays(1)).TerminalClosed(frame, candle));
            Assert.False(new BarClosureContext(false, DateTime.SpecifyKind(open.AddDays(1), DateTimeKind.Unspecified)).TerminalClosed(frame, candle));
        }

        [Fact]
        public void ClosingWithoutTicksAdvancesWatermarkAndOpeningKeepsNewFormingBarOut()
        {
            var source = new Source();
            var open = new DateTime(2026, 9, 11, 20, 45, 0, DateTimeKind.Utc);
            foreach (DetectorFrame frame in Enum.GetValues(typeof(DetectorFrame)))
                source.Rows[frame] = new List<RawCandle> { new RawCandle(open.AddHours(-4), 100, 102, 99, 101), new RawCandle(open, 100, 102, 99, 101) };
            var builder = new ClosedSnapshotBuilder(source);
            var scheduler = new RecomputeScheduler();
            var active = new BarClosureContext(true, open.AddMinutes(4));
            var weekend = new BarClosureContext(false, open.AddDays(1));
            Assert.True(scheduler.TryBegin(open));
            Assert.NotEqual(builder.LatestClosedOpen(DetectorFrame.M5, active), builder.LatestClosedOpen(DetectorFrame.M5, weekend));
            // The host explicitly rearms on a closed-session source transition, even without M1 ticks.
            scheduler.MarkDirty();
            Assert.True(scheduler.TryBegin(open));
            Assert.False(scheduler.TryBegin(open));
            source.Rows[DetectorFrame.M5].Add(new RawCandle(open.AddDays(3), 101, 103, 100, 102));
            Assert.Equal(open, builder.LatestClosedOpen(DetectorFrame.M5, new BarClosureContext(true, open.AddDays(3))));
        }

        private static DateTime Parse(string value) => DateTime.Parse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind).ToUniversalTime();
        private static MarketSnapshot Core(ClosedMarketSnapshot snapshot, JsonElement input) => new MarketSnapshot(Candles(snapshot.H4), Candles(snapshot.H1), Candles(snapshot.M30), Candles(snapshot.M5), input.GetProperty("bid").GetDouble(), input.GetProperty("spread").GetDouble());
        private static IList<Candle> Candles(IReadOnlyList<RawCandle> rows) => rows.Select(x => new Candle(x.OpenTimeUtc, x.Open, x.High, x.Low, x.Close, true)).ToList();

        private sealed class Source : IMultiTimeframeBarSource
        {
            public Dictionary<DetectorFrame, List<RawCandle>> Rows { get; } = new Dictionary<DetectorFrame, List<RawCandle>>();
            public IReadOnlyList<RawCandle> GetLatest(DetectorFrame frame, int maximumRawBars) => Rows[frame].Skip(Math.Max(0, Rows[frame].Count - maximumRawBars)).ToArray();
        }
    }
}
