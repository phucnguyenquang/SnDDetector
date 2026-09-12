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

    /// <summary>Broker evidence captured once on the host thread, never a workstation clock.</summary>
    public sealed class BarClosureContext
    {
        public BarClosureContext(bool marketOpen, DateTime serverTimeUtc)
        {
            MarketOpen = marketOpen;
            ServerTimeUtc = serverTimeUtc;
        }

        public bool MarketOpen { get; }
        public DateTime ServerTimeUtc { get; }

        public bool TerminalClosed(DetectorFrame frame, RawCandle candle)
        {
            if (MarketOpen || ServerTimeUtc.Kind != DateTimeKind.Utc)
                return false;
            var minutes = frame == DetectorFrame.H4 ? 240 : frame == DetectorFrame.H1 ? 60 : frame == DetectorFrame.M30 ? 30 : 5;
            return candle.OpenTimeUtc <= ServerTimeUtc.AddMinutes(-minutes);
        }
    }

    /// <summary>
    /// Retains the dashboard's closed depths. Successor bars establish closure during trading;
    /// closed-session evidence admits elapsed terminal bars without waiting for Monday's tick.
    /// </summary>
    public sealed class ClosedSnapshotBuilder
    {
        public const int H4RawLimit = 181;
        public const int H1RawLimit = 169;
        public const int M30RawLimit = 193;
        public const int M5RawLimit = 289;

        private readonly IMultiTimeframeBarSource _source;

        public ClosedSnapshotBuilder(IMultiTimeframeBarSource source)
        {
            _source = source ?? throw new ArgumentNullException(nameof(source));
        }

        public ClosedMarketSnapshot Capture(BarClosureContext context = null)
        {
            return new ClosedMarketSnapshot(
                Closed(DetectorFrame.H4, H4RawLimit, context),
                Closed(DetectorFrame.H1, H1RawLimit, context),
                Closed(DetectorFrame.M30, M30RawLimit, context),
                Closed(DetectorFrame.M5, M5RawLimit, context));
        }

        public bool HasUsableClosedData(ClosedMarketSnapshot snapshot, out string status)
        {
            // Fixed-window reconstruction is behavioral: a shorter source window can lose
            // older formations and lifecycle events while still looking superficially valid.
            // Reserve one extra raw row for the forming terminal bar during trading.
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

        public DateTime LatestClosedOpen(DetectorFrame frame, BarClosureContext context)
        {
            var raw = _source.GetLatest(frame, 2) ?? Array.Empty<RawCandle>();
            var count = ClosedCount(frame, raw, context);
            return count == 0 ? DateTime.MinValue : raw[count - 1].OpenTimeUtc;
        }

        private static int ClosedCount(DetectorFrame frame, IReadOnlyList<RawCandle> raw, BarClosureContext context)
        {
            if (raw.Count == 0)
                return 0;
            return context != null && context.TerminalClosed(frame, raw[raw.Count - 1]) ? raw.Count : raw.Count - 1;
        }

        private IReadOnlyList<RawCandle> Closed(DetectorFrame frame, int rawLimit, BarClosureContext context)
        {
            var raw = _source.GetLatest(frame, rawLimit) ?? Array.Empty<RawCandle>();
            var count = ClosedCount(frame, raw, context);
            return raw.Take(count).Skip(Math.Max(0, count - (rawLimit - 1))).ToArray();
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
        /// Promotion depends on bid and spread as well as closed bars. A changed quote
        /// invalidates the cached projection; the host uses promotion-only reranking when
        /// its formation inventory is current. Equal quote updates remain coalesced.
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
    /// Bounds async history requests: only one pending request per timeframe and retries only after
    /// added bars or an explicit source reload.  This avoids an endless no-progress reload loop.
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

        // Reset only the recovered frame. Pending requests remain pending; multiple reload
        // notifications coalesce into one retry after that request completes.
        public void OnReloaded(DetectorFrame frame) => _lastRequestedAtCount.Remove(frame);

        public void Complete(DetectorFrame frame) => _pending.Remove(frame);
    }
}
