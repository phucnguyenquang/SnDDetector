using System;
using System.Collections.Generic;
using System.Linq;

namespace SnDDetector.Integration
{
    public enum DetectorFrame
    {
        H4,
        H1,
        M30,
        M5
    }

    public sealed class RawCandle
    {
        public RawCandle(DateTime openTimeUtc, double open, double high, double low, double close)
        {
            OpenTimeUtc = DateTime.SpecifyKind(openTimeUtc, DateTimeKind.Utc);
            Open = open;
            High = high;
            Low = low;
            Close = close;
        }

        public DateTime OpenTimeUtc { get; }
        public double Open { get; }
        public double High { get; }
        public double Low { get; }
        public double Close { get; }
    }

    public interface IMultiTimeframeBarSource
    {
        IReadOnlyList<RawCandle> GetLatest(DetectorFrame frame, int maximumRawBars);
    }

    public sealed class ClosedMarketSnapshot
    {
        public ClosedMarketSnapshot(IReadOnlyList<RawCandle> h4, IReadOnlyList<RawCandle> h1, IReadOnlyList<RawCandle> m30, IReadOnlyList<RawCandle> m5)
        {
            H4 = h4;
            H1 = h1;
            M30 = m30;
            M5 = m5;
        }

        public IReadOnlyList<RawCandle> H4 { get; }
        public IReadOnlyList<RawCandle> H1 { get; }
        public IReadOnlyList<RawCandle> M30 { get; }
        public IReadOnlyList<RawCandle> M5 { get; }
        public DateTime LatestClosedAtUtc => new[] { Last(H4), Last(H1), Last(M30), Last(M5) }.Max();

        private static DateTime Last(IReadOnlyList<RawCandle> candles) => candles != null && candles.Count > 0 ? candles[candles.Count - 1].OpenTimeUtc : DateTime.MinValue;
    }

    /// <summary>
    /// Captures the fixed detector timeframes.  The final raw bar is always omitted because
    /// cTrader exposes it while it is still forming.  It never synthesizes missing history.
    /// </summary>
    public sealed class ClosedSnapshotBuilder
    {
        public const int H4RawLimit = 180;
        public const int H1RawLimit = 168;
        public const int M30RawLimit = 192;
        public const int M5RawLimit = 288;

        private readonly IMultiTimeframeBarSource _source;

        public ClosedSnapshotBuilder(IMultiTimeframeBarSource source)
        {
            _source = source ?? throw new ArgumentNullException(nameof(source));
        }

        public ClosedMarketSnapshot Capture()
        {
            return new ClosedMarketSnapshot(
                Closed(DetectorFrame.H4, H4RawLimit),
                Closed(DetectorFrame.H1, H1RawLimit),
                Closed(DetectorFrame.M30, M30RawLimit),
                Closed(DetectorFrame.M5, M5RawLimit));
        }

        public bool HasUsableClosedData(ClosedMarketSnapshot snapshot, out string status)
        {
            // Fixed-window reconstruction is behavioral: a shorter source window can lose
            // older formations and lifecycle events while still looking superficially valid.
            // Each raw limit includes cTrader's forming terminal bar, removed by Capture().
            if (snapshot.H4.Count < H4RawLimit - 1 ||
                snapshot.H1.Count < H1RawLimit - 1 ||
                snapshot.M30.Count < M30RawLimit - 1 ||
                snapshot.M5.Count < M5RawLimit - 1)
            {
                status = "SnDDetector: insufficient closed history (H4 " + snapshot.H4.Count + ", H1 " + snapshot.H1.Count + ", M30 " + snapshot.M30.Count + ", M5 " + snapshot.M5.Count + ").";
                return false;
            }

            status = string.Empty;
            return true;
        }

        private IReadOnlyList<RawCandle> Closed(DetectorFrame frame, int rawLimit)
        {
            var raw = _source.GetLatest(frame, rawLimit) ?? Array.Empty<RawCandle>();
            if (raw.Count <= 1)
                return Array.Empty<RawCandle>();
            return raw.Take(raw.Count - 1).ToArray();
        }
    }

    /// <summary>Coalesces repeat Calculate/event notifications into one detector evaluation.</summary>
    public sealed class RecomputeScheduler
    {
        private bool _dirty = true;
        private DateTime _lastM5ClosedAtUtc = DateTime.MinValue;
        private bool _hasQuoteContext;
        private double _lastBid;
        private double _lastSpread;

        public void MarkDirty() => _dirty = true;

        public bool TryBegin(DateTime latestM5ClosedAtUtc)
        {
            return TryBegin(latestM5ClosedAtUtc, double.NaN, double.NaN);
        }

        /// <summary>
        /// Promotion depends on bid and spread as well as closed bars. The current core only
        /// exposes Evaluate, so a changed quote deliberately invalidates the cached projection.
        /// Equal quote updates remain coalesced; a future core promotion-only API can remove the
        /// full evaluation needed for changed quotes.
        /// </summary>
        public bool TryBegin(DateTime latestM5ClosedAtUtc, double bid, double spread)
        {
            if (latestM5ClosedAtUtc > _lastM5ClosedAtUtc)
                _dirty = true;
            if (!double.IsNaN(bid) && (!_hasQuoteContext || bid != _lastBid || spread != _lastSpread))
                _dirty = true;
            if (!_dirty)
                return false;

            _dirty = false;
            _lastM5ClosedAtUtc = latestM5ClosedAtUtc;
            if (!double.IsNaN(bid))
            {
                _hasQuoteContext = true;
                _lastBid = bid;
                _lastSpread = spread;
            }
            return true;
        }
    }

    /// <summary>
    /// Bounds async history requests: only one pending request per timeframe and never retries
    /// without evidence that cTrader added bars.  This avoids an endless no-progress reload loop.
    /// </summary>
    public sealed class BoundedHistoryRequests
    {
        private readonly Dictionary<DetectorFrame, int> _lastRequestedAtCount = new Dictionary<DetectorFrame, int>();
        private readonly HashSet<DetectorFrame> _pending = new HashSet<DetectorFrame>();

        public bool ShouldRequest(DetectorFrame frame, int currentRawCount, int desiredRawCount)
        {
            if (currentRawCount >= desiredRawCount || _pending.Contains(frame))
                return false;
            if (_lastRequestedAtCount.TryGetValue(frame, out var previous) && currentRawCount <= previous)
                return false;

            _lastRequestedAtCount[frame] = currentRawCount;
            _pending.Add(frame);
            return true;
        }

        public void Complete(DetectorFrame frame) => _pending.Remove(frame);
    }
}
