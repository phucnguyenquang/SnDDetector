using System;
using System.Collections.Generic;
using cAlgo.API;
using cAlgo.API.Internals;

namespace SnDDetector.Integration
{
    internal sealed class CTraderMultiTimeframeBarSource : IMultiTimeframeBarSource
    {
        private readonly Dictionary<DetectorFrame, Bars> _bars;
        private readonly Bars _m1;

        public DateTime LatestM1Open => _m1.Count > 0 ? ToUtc(_m1.OpenTimes[_m1.Count - 1]) : DateTime.MinValue;

        public void SubscribeMinute(Action<BarOpenedEventArgs> opened) => _m1.BarOpened += opened;
        public void UnsubscribeMinute(Action<BarOpenedEventArgs> opened) => _m1.BarOpened -= opened;

        public CTraderMultiTimeframeBarSource(MarketData marketData, string symbolName)
        {
            if (marketData == null)
                throw new ArgumentNullException(nameof(marketData));
            if (string.IsNullOrWhiteSpace(symbolName))
                throw new ArgumentException("A chart symbol is required.", nameof(symbolName));

            _m1 = marketData.GetBars(TimeFrame.Minute, symbolName);
            _bars = new Dictionary<DetectorFrame, Bars>();
            _bars.Add(DetectorFrame.H4, marketData.GetBars(TimeFrame.Hour4, symbolName));
            _bars.Add(DetectorFrame.H1, marketData.GetBars(TimeFrame.Hour, symbolName));
            _bars.Add(DetectorFrame.M30, marketData.GetBars(TimeFrame.Minute30, symbolName));
            _bars.Add(DetectorFrame.M5, marketData.GetBars(TimeFrame.Minute5, symbolName));
        }

        public IReadOnlyList<RawCandle> GetLatest(DetectorFrame frame, int maximumRawBars)
        {
            if (!_bars.TryGetValue(frame, out var bars) || bars == null || bars.Count == 0 || maximumRawBars <= 0)
                return Array.Empty<RawCandle>();

            var start = Math.Max(0, bars.Count - maximumRawBars);
            var candles = new List<RawCandle>(bars.Count - start);
            for (var index = start; index < bars.Count; index++)
            {
                candles.Add(new RawCandle(
                    ToUtc(bars.OpenTimes[index]),
                    bars.OpenPrices[index],
                    bars.HighPrices[index],
                    bars.LowPrices[index],
                    bars.ClosePrices[index]));
            }

            return candles;
        }

        public int RawCount(DetectorFrame frame) => _bars.TryGetValue(frame, out var bars) && bars != null ? bars.Count : 0;

        public void Subscribe(DetectorFrame frame, Action changed, Action recovered, out Action<BarOpenedEventArgs> opened, out Action<BarsHistoryLoadedEventArgs> historyLoaded, out Action<BarsHistoryLoadedEventArgs> reloaded)
        {
            var bars = _bars[frame];
            opened = _ => changed();
            historyLoaded = _ => changed();
            reloaded = _ => recovered();
            bars.BarOpened += opened;
            bars.HistoryLoaded += historyLoaded;
            bars.Reloaded += reloaded;
        }

        public void Unsubscribe(DetectorFrame frame, Action<BarOpenedEventArgs> opened, Action<BarsHistoryLoadedEventArgs> historyLoaded, Action<BarsHistoryLoadedEventArgs> reloaded)
        {
            var bars = _bars[frame];
            if (opened != null)
                bars.BarOpened -= opened;
            if (historyLoaded != null)
                bars.HistoryLoaded -= historyLoaded;
            if (reloaded != null)
                bars.Reloaded -= reloaded;
        }

        public void RequestMoreHistory(DetectorFrame frame, Action completed)
        {
            _bars[frame].LoadMoreHistoryAsync(_ => completed?.Invoke());
        }

        // The indicator is declared TimeZones.UTC, while cTrader may still surface an
        // Unspecified DateTime. Preserve that UTC clock reading rather than applying the
        // workstation's local offset.
        private static DateTime ToUtc(DateTime time) => DateTime.SpecifyKind(time, DateTimeKind.Utc);
    }
}
