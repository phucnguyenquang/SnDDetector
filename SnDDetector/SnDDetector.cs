using cAlgo.API;
using cAlgo.API.Internals;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using SnDDetector.Core;
using SnDDetector.Integration;
using SnDDetector.Rendering;

namespace cAlgo.Indicators
{
    /// <summary>
    /// cTrader overlay host for the supply-and-demand detector.
    ///
    /// This host adapts fixed cTrader bars to the pure detector; it has no trading,
    /// account, network, or filesystem behavior.
    /// </summary>
    [Indicator(
        IsOverlay = true,
        TimeZone = TimeZones.UTC,
        AutoRescale = false,
        AccessRights = AccessRights.None)]
    public class SnDDetector : Indicator
    {
        private const string InstancePrefix = "snd-v1";
        private readonly string _runtimeInstanceId = Guid.NewGuid().ToString("N");
        private readonly List<Subscription> _subscriptions = new List<Subscription>();
        private readonly BoundedHistoryRequests _historyRequests = new BoundedHistoryRequests();
        private readonly RecomputeScheduler _scheduler = new RecomputeScheduler();
        private readonly Dictionary<DetectorFrame, DateTime> _closedOpens = new Dictionary<DetectorFrame, DateTime>();

        private CTraderMultiTimeframeBarSource _source;
        private ClosedSnapshotBuilder _snapshots;
        private DetectorEngine _detector;
        private ZoneRenderer _renderer;
        private CTraderZoneChartSurface _chartSurface;
        private IList<ZoneCandidate> _cachedCandidates;
        private bool _sourceGenerationDirty = true;
        private bool _destroyed;
        private bool _historyHydrationReady;
        private bool _historyLoadInFlight;
        private int _evaluationInFlight;
        private int _sourceGeneration;
        private string _instancePrefix;

        [Parameter("Maximum zones", DefaultValue = 8, MinValue = 1, MaxValue = 8)]
        public int MaximumZones { get; set; }

        [Parameter("Outline thickness", DefaultValue = 1, MinValue = 1, MaxValue = 4)]
        public int OutlineThickness { get; set; }

        [Parameter("Label font size", DefaultValue = 10, MinValue = 6, MaxValue = 20)]
        public int LabelFontSize { get; set; }

        [Parameter("Show labels", DefaultValue = true)]
        public bool ShowLabels { get; set; }

        [Parameter("Show quality in labels", DefaultValue = false)]
        public bool ShowQuality { get; set; }

        [Parameter("Status at top", DefaultValue = false)]
        public bool StatusAtTop { get; set; }

        [Parameter("Show structural bounds", DefaultValue = true)]
        public bool ShowStructuralBounds { get; set; }

        [Parameter("Supply color", DefaultValue = "#B49AFF")]
        public Color SupplyColor { get; set; }

        [Parameter("Demand color", DefaultValue = "#58D6E7")]
        public Color DemandColor { get; set; }

        [Parameter("Border opacity (%)", DefaultValue = 100, MinValue = 0, MaxValue = 100)]
        public int BorderOpacity { get; set; }

        [Parameter("Fill opacity (%)", DefaultValue = 12, MinValue = 0, MaxValue = 100)]
        public int FillOpacity { get; set; }

        [Parameter("Projection horizon (hours)", DefaultValue = 24, MinValue = 1, MaxValue = 240)]
        public int ProjectionHorizonHours { get; set; }

        [Parameter("Instance tag", DefaultValue = "")]
        public string InstanceTag { get; set; }

        protected override void Initialize()
        {
            _source = new CTraderMultiTimeframeBarSource(MarketData, SymbolName);
            _snapshots = new ClosedSnapshotBuilder(_source);
            _detector = new DetectorEngine();
            _instancePrefix = InstancePrefix + ":" + SymbolName + ":" + (InstanceTag ?? string.Empty) + ":" + _runtimeInstanceId;
            _chartSurface = new CTraderZoneChartSurface(Chart, StatusAtTop);
            _renderer = new ZoneRenderer(
                _chartSurface,
                new ZoneRenderSettings
                {
                    MaximumZones = Math.Min(8, Math.Max(1, MaximumZones)),
                    OutlineThickness = OutlineThickness,
                    LabelFontSize = LabelFontSize,
                    ShowLabels = ShowLabels,
                    ShowQuality = ShowQuality,
                    ShowStructuralBounds = ShowStructuralBounds,
                    SupplyOutline = WithOpacity(SupplyColor, BorderOpacity),
                    SupplyEntryFill = WithOpacity(SupplyColor, FillOpacity),
                    DemandOutline = WithOpacity(DemandColor, BorderOpacity),
                    DemandEntryFill = WithOpacity(DemandColor, FillOpacity)
                },
                _instancePrefix);

            foreach (DetectorFrame frame in Enum.GetValues(typeof(DetectorFrame)))
            {
                _source.Subscribe(frame, OnBarsChanged, () => OnBarsReloaded(frame), out var opened, out var historyLoaded, out var reloaded);
                _subscriptions.Add(new Subscription(frame, opened, historyLoaded, reloaded));
            }
            _scheduler.MarkDirty();
            Timer.Start(1);

            // Newly acquired cTrader series hydrate asynchronously and can emit hundreds of
            // per-row callbacks. Let that initial burst settle before deciding whether an
            // explicit bounded history request is still necessary.
            Task.Delay(TimeSpan.FromSeconds(2)).ContinueWith(_ =>
            {
                BeginInvokeOnMainThread(() =>
                {
                    if (_destroyed)
                        return;
                    _historyHydrationReady = true;
                    RequestBoundedHistory();
                    if (!_historyLoadInFlight)
                        Calculate(Bars.Count - 1);
                });
            }, TaskScheduler.Default);
        }

        public override void Calculate(int index)
        {
            // cTrader invokes Calculate for every retained bar during initialization. Only the
            // right edge may mutate this overlay; BarOpened/history events make that edge dirty.
            if (_destroyed || _source == null || index != Bars.Count - 1)
                return;

            var bid = Symbol.Bid;
            var spread = Symbol.Spread;
            if (!IsUsableQuote(bid, spread))
            {
                // Do not consume or cache a source generation against a transiently
                // unavailable quote. The next valid tick must still run full detection.
                _scheduler.MarkDirty();
                var unavailableEdge = LatestRawOpen(DetectorFrame.M5, DateTime.SpecifyKind(Bars.OpenTimes[Bars.Count - 1], DateTimeKind.Utc))
                    .AddHours(Math.Max(1, ProjectionHorizonHours));
                _renderer.Render(Array.Empty<ZoneRenderItem>(), unavailableEdge, "SnDDetector: current Bid/spread unavailable.");
                return;
            }

            if (!_historyHydrationReady)
                return;

            // Loading history can emit a burst of bar callbacks. Keep the host responsive by
            // waiting until the bounded sequence settles before capturing or drawing anything.
            RequestBoundedHistory();
            if (_historyLoadInFlight)
                return;

            // BarClosed waits for the next tick, including across weekends. Polling broker
            // session evidence lets an elapsed terminal bar enter exactly one new generation.
            var context = new BarClosureContext(Symbol.MarketHours.IsOpened(), DateTime.SpecifyKind(Server.TimeInUtc, DateTimeKind.Utc));
            RefreshClosedGeneration(context);
            var latestM5 = _closedOpens[DetectorFrame.M5];
            if (!_scheduler.TryBegin(latestM5, bid, spread))
                return;

            var closed = _snapshots.Capture(context);
            var rightEdge = LatestRawOpen(DetectorFrame.M5, closed.LatestClosedAtUtc).AddHours(Math.Max(1, ProjectionHorizonHours));
            if (!_snapshots.HasUsableClosedData(closed, out var status))
            {
                _cachedCandidates = null;
                _renderer.Render(Array.Empty<ZoneRenderItem>(), rightEdge, status);
                return;
            }

            var snapshot = CoreDetectorBridge.ToCoreSnapshot(closed, bid, spread);
            DetectionResult result;
            if (_sourceGenerationDirty || _cachedCandidates == null)
            {
                StartFullEvaluation(snapshot, rightEdge);
                return;
            }
            else
            {
                // Quote-only changes affect canonical promotion, not formation/lifecycle/H4 facts.
                result = _detector.Promote(_cachedCandidates, snapshot.M5, snapshot.Bid, snapshot.Spread);
            }
            _renderer.Render(CoreDetectorBridge.ToRenderItems(result.Promoted), rightEdge, CoreDetectorBridge.StatusFor(result));
        }

        protected override void OnTimer()
        {
            _chartSurface?.RefreshLabels();
            if (!_destroyed && Bars.Count > 0)
                Calculate(Bars.Count - 1);
        }

        protected override void OnDestroy()
        {
            _destroyed = true;
            Timer.Stop();
            Interlocked.Increment(ref _sourceGeneration);
            foreach (var subscription in _subscriptions)
                _source.Unsubscribe(subscription.Frame, subscription.Opened, subscription.HistoryLoaded, subscription.Reloaded);
            _subscriptions.Clear();
            _renderer?.Clear();
            _chartSurface?.Dispose();
            base.OnDestroy();
        }

        private void OnBarsReloaded(DetectorFrame frame)
        {
            _historyRequests.OnReloaded(frame);
            OnBarsChanged();
        }

        private void OnBarsChanged()
        {
            _sourceGenerationDirty = true;
            Interlocked.Increment(ref _sourceGeneration);
            _scheduler.MarkDirty();
        }

        private void StartFullEvaluation(MarketSnapshot snapshot, DateTime rightEdge)
        {
            if (Interlocked.CompareExchange(ref _evaluationInFlight, 1, 0) != 0)
            {
                // A quote or source callback arrived while the immutable snapshot was being
                // evaluated. Preserve that work request for the completion pass.
                _scheduler.MarkDirty();
                return;
            }

            var generation = Volatile.Read(ref _sourceGeneration);
            _renderer.Render(Array.Empty<ZoneRenderItem>(), rightEdge, "SnDDetector: calculating zones...");

            Task.Run(() => _detector.Evaluate(snapshot)).ContinueWith(task =>
            {
                BeginInvokeOnMainThread(() => CompleteFullEvaluation(task, generation, rightEdge));
            }, TaskScheduler.Default);
        }

        private void CompleteFullEvaluation(Task<DetectionResult> task, int generation, DateTime rightEdge)
        {
            Interlocked.Exchange(ref _evaluationInFlight, 0);
            if (_destroyed)
                return;

            if (task.IsFaulted || task.IsCanceled)
            {
                var error = task.Exception?.GetBaseException();
                Print("SnDDetector evaluation failed: {0}", error?.Message ?? "cancelled");
                _renderer.Render(Array.Empty<ZoneRenderItem>(), rightEdge, "SnDDetector: detector evaluation failed; see log.");
                return;
            }

            if (generation != Volatile.Read(ref _sourceGeneration))
            {
                // Never publish a result assembled from an obsolete mixed-timeframe snapshot.
                _scheduler.MarkDirty();
                Calculate(Bars.Count - 1);
                return;
            }

            var result = task.Result;
            _cachedCandidates = result.Candidates;
            _sourceGenerationDirty = false;
            _renderer.Render(CoreDetectorBridge.ToRenderItems(result.Promoted), rightEdge, CoreDetectorBridge.StatusFor(result));

            // Coalesced quote callbacks during the background pass are deliberately replayed
            // against the cached candidates using the cheap promotion-only path.
            Calculate(Bars.Count - 1);
        }

        private void RequestBoundedHistory()
        {
            if (_destroyed || _historyLoadInFlight)
                return;

            if (RequestHistory(DetectorFrame.H4, ClosedSnapshotBuilder.H4RawLimit)) return;
            if (RequestHistory(DetectorFrame.H1, ClosedSnapshotBuilder.H1RawLimit)) return;
            if (RequestHistory(DetectorFrame.M30, ClosedSnapshotBuilder.M30RawLimit)) return;
            RequestHistory(DetectorFrame.M5, ClosedSnapshotBuilder.M5RawLimit);
        }

        private bool RequestHistory(DetectorFrame frame, int desiredRawCount)
        {
            if (!_historyRequests.ShouldRequest(frame, _source.RawCount(frame), desiredRawCount))
                return false;

            _historyLoadInFlight = true;
            _source.RequestMoreHistory(frame, () =>
            {
                BeginInvokeOnMainThread(() =>
                {
                    if (_destroyed)
                        return;

                    _historyRequests.Complete(frame);
                    _historyLoadInFlight = false;
                    _sourceGenerationDirty = true;
                    Interlocked.Increment(ref _sourceGeneration);
                    _scheduler.MarkDirty();
                    RequestBoundedHistory();
                    if (!_historyLoadInFlight)
                        Calculate(Bars.Count - 1);
                });
            });
            return true;
        }

        private void RefreshClosedGeneration(BarClosureContext context)
        {
            var changed = false;
            foreach (DetectorFrame frame in Enum.GetValues(typeof(DetectorFrame)))
            {
                var latest = _snapshots.LatestClosedOpen(frame, context);
                if (!_closedOpens.TryGetValue(frame, out var previous) || previous != latest)
                {
                    _closedOpens[frame] = latest;
                    changed = true;
                }
            }
            if (changed)
                OnBarsChanged();
        }

        private DateTime LatestRawOpen(DetectorFrame frame, DateTime fallbackUtc)
        {
            var raw = _source.GetLatest(frame, 1);
            if (raw.Count != 0)
                return raw[raw.Count - 1].OpenTimeUtc;
            if (fallbackUtc != DateTime.MinValue)
                return fallbackUtc;
            return DateTime.SpecifyKind(Bars.OpenTimes[Bars.Count - 1], DateTimeKind.Utc);
        }

        private static RenderColor WithOpacity(Color color, int opacityPercent)
        {
            var alpha = (byte)Math.Max(0, Math.Min(255, (int)Math.Round(255.0 * Math.Max(0, Math.Min(100, opacityPercent)) / 100.0)));
            return new RenderColor(alpha, color.R, color.G, color.B);
        }

        private static bool IsUsableQuote(double bid, double spread)
        {
            return !double.IsNaN(bid) && !double.IsInfinity(bid) && bid > 0 &&
                !double.IsNaN(spread) && !double.IsInfinity(spread) && spread >= 0;
        }

        private sealed class Subscription
        {
            public Subscription(DetectorFrame frame, Action<BarOpenedEventArgs> opened, Action<BarsHistoryLoadedEventArgs> historyLoaded, Action<BarsHistoryLoadedEventArgs> reloaded)
            {
                Frame = frame;
                Opened = opened;
                HistoryLoaded = historyLoaded;
                Reloaded = reloaded;
            }

            public DetectorFrame Frame { get; }
            public Action<BarOpenedEventArgs> Opened { get; }
            public Action<BarsHistoryLoadedEventArgs> HistoryLoaded { get; }
            public Action<BarsHistoryLoadedEventArgs> Reloaded { get; }
        }
    }
}
