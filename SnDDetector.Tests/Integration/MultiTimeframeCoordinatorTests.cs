using System;
using System.Collections.Generic;
using SnDDetector.Integration;
using Xunit;

namespace SnDDetector.Tests.Integration
{
    public sealed class MultiTimeframeCoordinatorTests
    {
        [Fact]
        public void Capture_UsesFixedRawLimitsAndDropsTheStillFormingRow()
        {
            var source = new RecordingSource();
            source.Set(DetectorFrame.H4, Candles(200));
            source.Set(DetectorFrame.H1, Candles(200));
            source.Set(DetectorFrame.M30, Candles(200));
            source.Set(DetectorFrame.M5, Candles(400));

            var snapshot = new ClosedSnapshotBuilder(source).Capture();

            Assert.Equal(180, snapshot.H4.Count);
            Assert.Equal(168, snapshot.H1.Count);
            Assert.Equal(192, snapshot.M30.Count);
            Assert.Equal(288, snapshot.M5.Count);
            Assert.Equal(ClosedSnapshotBuilder.H4RawLimit, source.Requested[DetectorFrame.H4]);
            Assert.Equal(ClosedSnapshotBuilder.H1RawLimit, source.Requested[DetectorFrame.H1]);
            Assert.Equal(ClosedSnapshotBuilder.M30RawLimit, source.Requested[DetectorFrame.M30]);
            Assert.Equal(ClosedSnapshotBuilder.M5RawLimit, source.Requested[DetectorFrame.M5]);
            Assert.True(new ClosedSnapshotBuilder(source).HasUsableClosedData(snapshot, out var status), status);
        }

        [Fact]
        public void Readiness_ReportsInsufficientClosedInputsWithoutInventingCandles()
        {
            var source = new RecordingSource();
            source.Set(DetectorFrame.H4, Candles(2));
            source.Set(DetectorFrame.H1, Candles(3));
            source.Set(DetectorFrame.M30, Candles(3));
            source.Set(DetectorFrame.M5, Candles(15));
            var builder = new ClosedSnapshotBuilder(source);

            var usable = builder.HasUsableClosedData(builder.Capture(), out var status);

            Assert.False(usable);
            Assert.Contains("insufficient closed history", status, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public void SchedulerAndHistoryRequests_CoalesceTicksAndStopOnNoProgress()
        {
            var scheduler = new RecomputeScheduler();
            var time = new DateTime(2026, 9, 12, 10, 0, 0, DateTimeKind.Utc);
            Assert.True(scheduler.TryBegin(time));
            Assert.False(scheduler.TryBegin(time));
            // Repeated ticks cannot advance the M1 opening watermark.
            for (var tick = 0; tick < 1000; tick++)
                Assert.False(scheduler.TryBegin(time));
            Assert.True(scheduler.TryBegin(time.AddMinutes(1)));
            scheduler.MarkDirty();
            Assert.True(scheduler.TryBegin(time.AddMinutes(1)));

            var history = new BoundedHistoryRequests();
            Assert.True(history.ShouldRequest(DetectorFrame.H1, 20, 168));
            Assert.False(history.ShouldRequest(DetectorFrame.H1, 20, 168));
            history.Complete(DetectorFrame.H1);
            Assert.False(history.ShouldRequest(DetectorFrame.H1, 20, 168));
            Assert.True(history.ShouldRequest(DetectorFrame.H1, 21, 168));
        }

        [Fact]
        public void Scheduler_UsesObservedM1AndCoalescesRecoveryWithoutCatchupStorms()
        {
            var scheduler = new RecomputeScheduler();
            var minute = new DateTime(2026, 9, 12, 10, 0, 0, DateTimeKind.Utc);
            Assert.False(scheduler.TryBegin(DateTime.MinValue));
            Assert.True(scheduler.TryBegin(minute));
            Assert.False(scheduler.TryBegin(minute.AddMinutes(-1)));
            scheduler.MarkDirty();
            scheduler.MarkDirty();
            Assert.True(scheduler.TryBegin(minute));
            Assert.False(scheduler.TryBegin(minute));
            // A delayed callback evaluates only the latest available minute.
            Assert.True(scheduler.TryBegin(minute.AddMinutes(7)));
            Assert.False(scheduler.TryBegin(minute.AddMinutes(7)));
            Assert.True(scheduler.TryBegin(minute.AddDays(3)));
        }

        [Fact]
        public void HistoryRequests_RetryOnlyAfterPrependIncreasesRawCount()
        {
            var history = new BoundedHistoryRequests();

            Assert.True(history.ShouldRequest(DetectorFrame.M30, 100, 192));
            Assert.False(history.ShouldRequest(DetectorFrame.M30, 100, 192));
            history.Complete(DetectorFrame.M30);
            Assert.False(history.ShouldRequest(DetectorFrame.M30, 100, 192));

            // cTrader prepends history; the end bar has not changed, but total count has.
            Assert.True(history.ShouldRequest(DetectorFrame.M30, 150, 192));
            history.Complete(DetectorFrame.M30);
            Assert.False(history.ShouldRequest(DetectorFrame.M30, 150, 192));
            Assert.False(history.ShouldRequest(DetectorFrame.M30, 192, 192));
        }

        [Fact]
        public void Capture_ExcludesTerminalFormingMutation()
        {
            var source = new RecordingSource();
            source.Set(DetectorFrame.H4, Candles(180));
            source.Set(DetectorFrame.H1, Candles(168));
            source.Set(DetectorFrame.M30, Candles(192));
            source.Set(DetectorFrame.M5, CandlesWithTerminalClose(289, 999));
            var builder = new ClosedSnapshotBuilder(source);

            var before = builder.Capture();
            source.Set(DetectorFrame.M5, CandlesWithTerminalClose(289, 12345));
            var after = builder.Capture();

            Assert.Equal(288, before.M5.Count);
            Assert.Equal(before.M5[before.M5.Count - 1].Close, after.M5[after.M5.Count - 1].Close);
            Assert.NotEqual(999, before.M5[before.M5.Count - 1].Close);
            Assert.NotEqual(12345, after.M5[after.M5.Count - 1].Close);
        }

        [Theory]
        [InlineData(100)]
        [InlineData(90)]
        public void HistoryRecovery_AllowsOneRetryAtSameOrLowerCount(int recoveredCount)
        {
            var history = new BoundedHistoryRequests();
            Assert.True(history.ShouldRequest(DetectorFrame.H4, 100, 181));
            history.Complete(DetectorFrame.H4);
            Assert.False(history.ShouldRequest(DetectorFrame.H4, recoveredCount, 181));
            history.OnReloaded(DetectorFrame.H4);
            history.OnReloaded(DetectorFrame.H4);
            Assert.True(history.ShouldRequest(DetectorFrame.H4, recoveredCount, 181));
            Assert.False(history.ShouldRequest(DetectorFrame.H4, recoveredCount, 181));
            history.Complete(DetectorFrame.H4);
            Assert.False(history.ShouldRequest(DetectorFrame.H4, recoveredCount, 181));
        }

        [Fact]
        public void HistoryRecovery_PreservesPendingRequestAndOtherFrameExhaustion()
        {
            var history = new BoundedHistoryRequests();
            Assert.True(history.ShouldRequest(DetectorFrame.H4, 100, 181));
            Assert.True(history.ShouldRequest(DetectorFrame.H1, 100, 169));
            history.Complete(DetectorFrame.H1);
            history.OnReloaded(DetectorFrame.H4);
            history.OnReloaded(DetectorFrame.H4);
            Assert.False(history.ShouldRequest(DetectorFrame.H4, 100, 181));
            Assert.False(history.ShouldRequest(DetectorFrame.H1, 100, 169));
            history.Complete(DetectorFrame.H4);
            Assert.True(history.ShouldRequest(DetectorFrame.H4, 100, 181));
            history.Complete(DetectorFrame.H4);
            Assert.False(history.ShouldRequest(DetectorFrame.H4, 100, 181));
        }

        private static IReadOnlyList<RawCandle> Candles(int count)
        {
            var result = new List<RawCandle>();
            for (var index = 0; index < count; index++)
                result.Add(new RawCandle(new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMinutes(index), 100, 102, 99, 101));
            return result;
        }

        private static IReadOnlyList<RawCandle> CandlesWithTerminalClose(int count, double terminalClose)
        {
            var candles = new List<RawCandle>(Candles(count));
            var terminal = candles[candles.Count - 1];
            candles[candles.Count - 1] = new RawCandle(terminal.OpenTimeUtc, terminal.Open, terminal.High, terminal.Low, terminalClose);
            return candles;
        }

        private sealed class RecordingSource : IMultiTimeframeBarSource
        {
            private readonly Dictionary<DetectorFrame, IReadOnlyList<RawCandle>> _candles = new Dictionary<DetectorFrame, IReadOnlyList<RawCandle>>();
            public Dictionary<DetectorFrame, int> Requested { get; } = new Dictionary<DetectorFrame, int>();

            public void Set(DetectorFrame frame, IReadOnlyList<RawCandle> candles) => _candles[frame] = candles;
            public IReadOnlyList<RawCandle> GetLatest(DetectorFrame frame, int maximumRawBars)
            {
                Requested[frame] = maximumRawBars;
                var candles = _candles[frame];
                var start = Math.Max(0, candles.Count - maximumRawBars);
                var copy = new List<RawCandle>();
                for (var index = start; index < candles.Count; index++)
                    copy.Add(candles[index]);
                return copy;
            }
        }
    }
}
