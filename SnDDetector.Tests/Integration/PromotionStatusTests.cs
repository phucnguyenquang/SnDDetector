using System;
using System.Collections.Generic;
using System.Linq;
using SnDDetector.Core;
using SnDDetector.Integration;
using Xunit;

namespace SnDDetector.Tests.Integration
{
    public sealed class PromotionStatusTests
    {
        [Fact]
        public void FullAndCachedPromotion_ReportUnavailableAtrAndRecoverWithNewBars()
        {
            var start = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            var h1 = Enumerable.Range(0, 168).Select(i => new Candle(start.AddHours(i), 100, 101, 99, 100, true)).ToList();
            h1[166] = new Candle(start.AddHours(166), 104, 106, 103, 105, true);
            h1[167] = new Candle(start.AddHours(167), 104, 105, 103, 104, true);
            var flat = Enumerable.Range(0, 288).Select(i => new Candle(start.AddMinutes(5 * i), 102, 102, 102, 102, true)).ToList();
            var engine = new DetectorEngine();
            var full = engine.Evaluate(new MarketSnapshot(new List<Candle>(), h1, new List<Candle>(), flat, 102, 0));
            Assert.NotEmpty(full.Candidates);
            Assert.Empty(full.Promoted);
            Assert.Equal(0, full.CurrentM5Atr);
            Assert.Contains("ATR unavailable", CoreDetectorBridge.StatusFor(full));
            var cached = engine.Promote(full.Candidates, flat, 102.1, 0);
            Assert.Empty(cached.Promoted);
            Assert.Equal(CoreDetectorBridge.StatusFor(full), CoreDetectorBridge.StatusFor(cached));
            flat[287] = new Candle(flat[287].OpenTimeUtc, 102, 104, 100, 102, true);
            var recovered = engine.Promote(full.Candidates, flat, 102, 0);
            Assert.True(recovered.CurrentM5Atr > 0);
            Assert.NotEmpty(recovered.Promoted);
            Assert.DoesNotContain("unavailable", CoreDetectorBridge.StatusFor(recovered));
        }

        [Fact]
        public void ValidAtrWithoutFormations_IsAnOrdinaryEmptyResult()
        {
            var start = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            var m5 = Enumerable.Range(0, 15).Select(i => new Candle(start.AddMinutes(5 * i), 100, 101, 99, 100, true)).ToList();
            var result = new DetectorEngine().Promote(new List<ZoneCandidate>(), m5, 100, 0);
            Assert.Equal("SnDDetector: 0 promoted zone(s).", CoreDetectorBridge.StatusFor(result));
        }
    }
}
