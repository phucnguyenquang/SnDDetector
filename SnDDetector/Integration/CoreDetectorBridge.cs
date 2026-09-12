using System;
using System.Collections.Generic;
using System.Linq;
using SnDDetector.Core;
using SnDDetector.Rendering;

namespace SnDDetector.Integration
{
    public static class CoreDetectorBridge
    {
        public static string StatusFor(DetectionResult result)
        {
            if (result == null)
                throw new ArgumentNullException(nameof(result));
            return result.CurrentM5Atr > 0
                ? "SnDDetector: " + result.Promoted.Count + " promoted zone(s)."
                : "SnDDetector: current closed M5 ATR unavailable; no zones promoted.";
        }

        public static MarketSnapshot ToCoreSnapshot(ClosedMarketSnapshot snapshot, double bid, double spread)
        {
            if (snapshot == null)
                throw new ArgumentNullException(nameof(snapshot));
            return new MarketSnapshot(
                ToCoreCandles(snapshot.H4),
                ToCoreCandles(snapshot.H1),
                ToCoreCandles(snapshot.M30),
                ToCoreCandles(snapshot.M5),
                bid,
                spread);
        }

        public static IReadOnlyList<ZoneRenderItem> ToRenderItems(IEnumerable<ZoneCandidate> promoted)
        {
            return (promoted ?? Enumerable.Empty<ZoneCandidate>())
                .Where(candidate => candidate != null && candidate.Actionable && candidate.ConfirmedAtUtc.HasValue)
                .Select(candidate => new ZoneRenderItem(
                    candidate.FormationId,
                    candidate.Type,
                    candidate.Timeframe,
                    candidate.StructuralLow,
                    candidate.StructuralHigh,
                    candidate.EntryLow,
                    candidate.EntryHigh,
                    candidate.ConfirmedAtUtc.Value,
                    candidate.QualityScore))
                .ToArray();
        }

        private static IList<Candle> ToCoreCandles(IEnumerable<RawCandle> raw)
        {
            return (raw ?? Enumerable.Empty<RawCandle>())
                .Select(candle => new Candle(candle.OpenTimeUtc, candle.Open, candle.High, candle.Low, candle.Close, true))
                .ToList();
        }
    }
}
