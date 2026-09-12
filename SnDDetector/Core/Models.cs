using System;
using System.Collections.Generic;

namespace SnDDetector.Core
{
    /// <summary>A normalized OHLC row. All times are interpreted as UTC.</summary>
    public sealed class Candle
    {
        public Candle(DateTime openTimeUtc, double open, double high, double low, double close, bool isClosed)
        {
            OpenTimeUtc = openTimeUtc.Kind == DateTimeKind.Utc
                ? openTimeUtc
                : openTimeUtc.ToUniversalTime();
            Open = open;
            High = high;
            Low = low;
            Close = close;
            IsClosed = isClosed;
        }

        public DateTime OpenTimeUtc { get; private set; }
        public double Open { get; private set; }
        public double High { get; private set; }
        public double Low { get; private set; }
        public double Close { get; private set; }
        public bool IsClosed { get; private set; }
    }

    /// <summary>Cycle-owned input. H4 is confluence only; H1/M30 form inventory; M5 supplies ATR ranking context.</summary>
    public sealed class MarketSnapshot
    {
        public MarketSnapshot(
            IList<Candle> h4,
            IList<Candle> h1,
            IList<Candle> m30,
            IList<Candle> m5,
            double bid,
            double spread)
        {
            H4 = h4 ?? new List<Candle>();
            H1 = h1 ?? new List<Candle>();
            M30 = m30 ?? new List<Candle>();
            M5 = m5 ?? new List<Candle>();
            Bid = bid;
            Spread = spread;
        }

        public IList<Candle> H4 { get; private set; }
        public IList<Candle> H1 { get; private set; }
        public IList<Candle> M30 { get; private set; }
        public IList<Candle> M5 { get; private set; }
        public double Bid { get; private set; }
        public double Spread { get; private set; }
    }

    /// <summary>Complete detector evidence for an original zone or a role-reversal child.</summary>
    public sealed class ZoneCandidate
    {
        public string FormationId { get; internal set; }
        public string Type { get; internal set; }
        public string Timeframe { get; internal set; }
        public string CandidateKind { get; internal set; }
        public string SourceDirection { get; internal set; }
        public string ExecutionRole { get; internal set; }
        public string BaseOriginKind { get; internal set; }
        public string LifecycleState { get; internal set; }
        public string Role { get; internal set; }
        public string ReferenceRole { get; internal set; }
        public string ParentFormationId { get; internal set; }
        public string EvidenceCode { get; internal set; }
        public string QualificationPath { get; internal set; }
        public string Reaction { get; internal set; }
        public string DetectorVersion { get; internal set; }
        public string ExecutionTier { get; internal set; }
        public string Origin { get; internal set; }
        public string SessionName { get; internal set; }
        public double StructuralLow { get; internal set; }
        public double StructuralHigh { get; internal set; }
        public double EntryLow { get; internal set; }
        public double EntryHigh { get; internal set; }
        public double FormationAtr { get; internal set; }
        public double OriginalWidthAtr { get; internal set; }
        public double WidthAtr { get; internal set; }
        public double DepartureAtr { get; internal set; }
        public double QualityScore { get; internal set; }
        public double DepartureComponent { get; internal set; }
        public double StructureComponent { get; internal set; }
        public double CompactnessComponent { get; internal set; }
        public double LifecycleComponent { get; internal set; }
        public double H4Component { get; internal set; }
        public IDictionary<string, double> QualityBreakdown { get; internal set; }
        public double ContextScore { get; internal set; }
        public double? WouldScore { get; internal set; }
        public double? Distance { get; internal set; }
        public double MaxPenetrationFraction { get; internal set; }
        public double FavorableExcursionAtr { get; internal set; }
        public double[] EvidenceLevels { get; internal set; }
        public DateTime OriginAtUtc { get; internal set; }
        public DateTime DisplacementAtUtc { get; internal set; }
        public DateTime FormedAtUtc { get; internal set; }
        public DateTime? ConfirmedAtUtc { get; internal set; }
        public DateTime? ActionableAtUtc { get; internal set; }
        public DateTime? BreakAtUtc { get; internal set; }
        public DateTime? ReactionAtUtc { get; internal set; }
        public DateTime? BosConfirmedAtUtc { get; internal set; }
        public DateTime? FirstTouchAtUtc { get; internal set; }
        public DateTime? ReactionConfirmedAtUtc { get; internal set; }
        public DateTime? PivotAtUtc { get; internal set; }
        public DateTime? PivotConfirmedAtUtc { get; internal set; }
        public DateTime? BreachedPivotAtUtc { get; internal set; }
        public DateTime? BreachedPivotConfirmedAtUtc { get; internal set; }
        public DateTime[] EvidenceTimestampsUtc { get; internal set; }
        public int DepartureBars { get; internal set; }
        public int StructureScore { get; internal set; }
        public int StrengthScore { get; internal set; }
        public int Tested { get; internal set; }
        public int MaxDwellBars { get; internal set; }
        public int AgeBars { get; internal set; }
        public int NumBase { get; internal set; }
        public int NumLeg { get; internal set; }
        public int PivotCount { get; internal set; }
        public int CandlesSinceForm { get; internal set; }
        public int? CandlesSincePartial { get; internal set; }
        public bool StructureConfirmed { get; internal set; }
        public bool Strong { get; internal set; }
        public bool Broken { get; internal set; }
        public bool Expired { get; internal set; }
        public bool LifecycleUnknown { get; internal set; }
        public bool Actionable { get; internal set; }
        public bool Fvg { get; internal set; }
        public DateTime? FvgAnchorAtUtc { get; internal set; }
        public bool H4Confluence { get; internal set; }
        public bool SweepAligned { get; internal set; }
        public bool SessionOrigin { get; internal set; }
        public bool Conflict { get; internal set; }
        public bool SameSideOverlap { get; internal set; }
        public bool Partial { get; internal set; }
        public bool BosPivotExternalToBase { get; internal set; }
        public double BosClearanceAtr { get; internal set; }

        // Python's dictionary contract also exposes these compatibility aliases.
        public double Low { get { return EntryLow; } }
        public double High { get { return EntryHigh; } }

        internal ZoneCandidate Clone()
        {
            return (ZoneCandidate)MemberwiseClone();
        }
    }

    public sealed class DetectionResult
    {
        public DetectionResult(IList<ZoneCandidate> candidates, IList<ZoneCandidate> promoted, double currentM5Atr = 0)
        {
            Candidates = candidates;
            Promoted = promoted;
            CurrentM5Atr = currentM5Atr;
        }

        /// <summary>Closed M5 ATR used for this promotion pass; zero means unavailable.</summary>
        public double CurrentM5Atr { get; private set; }

        /// <summary>Every deduplicated candidate, including inactive and non-promoted evidence.</summary>
        public IList<ZoneCandidate> Candidates { get; private set; }
        /// <summary>At most four non-colliding active zones for each side.</summary>
        public IList<ZoneCandidate> Promoted { get; private set; }
    }
}
