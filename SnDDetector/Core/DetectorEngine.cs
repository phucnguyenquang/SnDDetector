using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace SnDDetector.Core
{
    /// <summary>
    /// Pure closed-candle port of chat-v6.8-terminal-v3. It owns no cTrader,
    /// chart, account, network, or file-system state.
    /// </summary>
    public sealed class DetectorEngine
    {
        public const string DetectorVersion = "chat-v6.8-terminal-v3";
        public const int AtrPeriod = 14;
        public const int PromotedZonesPerSide = 4;
        public const double MinRisk = 3.0;
        public const double MaxRisk = 18.0;

        private const double BroadEntryCapAtr = 1.50;
        private const double BroadEdgeSnapAtr = 0.10;
        private const double SwingClusterSeparationAtr = 0.50;
        private const double ReactionEntryCapAtr = 0.50;
        private const double RejectionWickRatioMin = 0.40;
        private const double ReactionWickRatioMin = 0.30;
        private const double BroadBodyRatioMin = 0.50;
        private const int ReactionGroupLookbackRows = 4;
        private const double ConfirmationAtrMin = 0.50;
        private const int ConfirmationWindow = 3;

        public DetectionResult Evaluate(MarketSnapshot snapshot)
        {
            if (snapshot == null || !FinitePositive(snapshot.Bid))
                return new DetectionResult(new List<ZoneCandidate>(), new List<ZoneCandidate>());

            var candidates = new List<ZoneCandidate>();
            candidates.AddRange(Detect(snapshot.H1, "H1", snapshot.Bid));
            candidates.AddRange(Detect(snapshot.M30, "M30", snapshot.Bid));
            candidates = Deduplicate(candidates);
            candidates = ApplyH4Confluence(candidates, snapshot.H4);

            return Promote(candidates, snapshot.M5, snapshot.Bid, snapshot.Spread);
        }

        /// <summary>
        /// Re-rank an already detected inventory for a new quote without
        /// re-running formation, lifecycle, or H4-confluence detection.
        /// Input candidates are not relabelled or otherwise mutated.
        /// </summary>
        public DetectionResult Promote(IList<ZoneCandidate> candidates, IList<Candle> m5, double bid, double spread)
        {
            var inventory = (candidates ?? new List<ZoneCandidate>()).Where(z => z != null)
                .Select(z => z.Clone()).ToList();
            if (!FinitePositive(bid))
            {
                foreach (var candidate in inventory)
                {
                    candidate.Role = "evidence";
                    candidate.Actionable = false;
                    candidate.ReferenceRole = "candidate-evidence";
                }
                return new DetectionResult(inventory, new List<ZoneCandidate>());
            }

            var m5Atr = CurrentAtr14(m5);
            var promotedIds = new HashSet<string>(StringComparer.Ordinal);
            if (m5Atr > 0.0)
            {
                foreach (var side in new[] { "supply", "demand" })
                {
                    var selected = new List<ZoneCandidate>();
                    foreach (var zone in inventory.OrderBy(z => RankKey(z, bid, spread, m5Atr), RankComparer.Instance))
                    {
                        if (zone.Type != side || zone.LifecycleState != "active")
                            continue;
                        if ((side == "demand" && bid < zone.EntryLow) ||
                            (side == "supply" && bid > zone.EntryHigh))
                            continue;
                        if (selected.Any(other => zone.EntryLow <= other.EntryHigh && other.EntryLow <= zone.EntryHigh))
                            continue;
                        selected.Add(zone);
                        promotedIds.Add(zone.FormationId);
                        if (selected.Count >= PromotedZonesPerSide)
                            break;
                    }
                }
            }

            var promoted = new List<ZoneCandidate>();
            foreach (var zone in inventory)
            {
                var active = promotedIds.Contains(zone.FormationId);
                zone.Role = active ? "execution" : "evidence";
                zone.Actionable = active;
                zone.ReferenceRole = active ? null : "candidate-evidence";
                if (active)
                    promoted.Add(zone);
            }
            if (m5Atr > 0.0)
                promoted.Sort((a, b) => RankComparer.Instance.Compare(RankKey(a, bid, spread, m5Atr), RankKey(b, bid, spread, m5Atr)));
            return new DetectionResult(inventory, promoted, m5Atr);
        }

        private static List<ZoneCandidate> Detect(IList<Candle> raw, string tf, double price)
        {
            if ((tf != "H1" && tf != "M30") || !FinitePositive(price)) return new List<ZoneCandidate>();
            var candles = OrdinalCandles(raw);
            if (candles.Count < 3) return new List<ZoneCandidate>();
            var candidates = new List<ZoneCandidate>();
            candidates.AddRange(DetectFvgs(candles, tf, price));
            candidates.AddRange(DetectRejectionWicks(candles, tf, price));
            candidates.AddRange(DetectBroadReversals(candles, tf, price));
            candidates.AddRange(DetectSwingClusters(candles, tf, price));
            candidates.AddRange(DetectReactionClusters(candles, tf, price));
            var lifecycle = new List<ZoneCandidate>();
            foreach (var candidate in candidates) lifecycle.AddRange(ApplyLifecycle(candidate, candles));
            return Deduplicate(lifecycle);
        }

        private static List<Candle> OrdinalCandles(IList<Candle> raw)
        {
            return (raw ?? new List<Candle>()).Where(c => c != null && c.IsClosed && Valid(c))
                .OrderBy(c => c.OpenTimeUtc).GroupBy(c => c.OpenTimeUtc).Select(g => g.Last()).ToList();
        }

        private static bool Valid(Candle c)
        {
            return Finite(c.Open) && Finite(c.High) && Finite(c.Low) && Finite(c.Close)
                   && c.High >= Math.Max(c.Open, Math.Max(c.Close, c.Low))
                   && c.Low <= Math.Min(c.Open, Math.Min(c.Close, c.High)) && c.High > c.Low;
        }

        private static List<ZoneCandidate> DetectFvgs(List<Candle> c, string tf, double price)
        {
            var zones = new List<ZoneCandidate>();
            for (var i = 0; i < c.Count - 2; i++)
            {
                var left = c[i]; var right = c[i + 2];
                if (right.High < left.Low)
                {
                    var z = MakeZone(c, tf, price, right.High, left.Low, i + 2, i + 2, "fvg", "bearish", false,
                        right.High - right.Close, StructuralBreak(c, i + 2, "bearish"), 0, tf.ToLowerInvariant() + "-bearish-fvg", null, 0);
                    if (z != null) zones.Add(z);
                }
                else if (left.High < right.Low)
                {
                    var z = MakeZone(c, tf, price, left.High, right.Low, i + 2, i + 2, "fvg", "bullish", false,
                        right.Close - right.Low, StructuralBreak(c, i + 2, "bullish"), 0, tf.ToLowerInvariant() + "-bullish-fvg", null, 0);
                    if (z != null) zones.Add(z);
                }
            }
            return zones;
        }

        private static List<ZoneCandidate> DetectBroadReversals(List<Candle> c, string tf, double price)
        {
            var zones = new List<ZoneCandidate>();
            if (tf != "H1") return zones;
            for (var i = 1; i < c.Count - 1; i++)
            {
                var current = c[i]; var previous = c[i - 1];
                if (BodyRatio(current) < BroadBodyRatioMin || BodyRatio(previous) < BroadBodyRatioMin) continue;
                var bearish = current.Close < current.Open && previous.Close > previous.Open;
                var bullish = current.Close > current.Open && previous.Close < previous.Open;
                if (!bearish && !bullish) continue;
                var direction = bearish ? "bearish" : "bullish";
                var low = bearish ? SnapToPriorExtreme(c, i, current.Close, true) : Math.Min(current.Low, previous.Low);
                var high = bearish ? Math.Max(current.High, previous.High) : SnapToPriorExtreme(c, i, current.Close, true);
                var confirmation = ConfirmDeparture(c, i, direction, low, high, null);
                if (!confirmation.HasValue) continue;
                var x = confirmation.Value;
                var z = MakeZone(c, tf, price, low, high, i, x.Index, "broad-reversal", direction, true, x.Departure,
                    x.Structure, 0, "h1-" + direction + "-broad-reversal", null, 0);
                if (z != null) zones.Add(z);
            }
            return zones;
        }

        private static List<ZoneCandidate> DetectRejectionWicks(List<Candle> c, string tf, double price)
        {
            var zones = new List<ZoneCandidate>();
            for (var i = 0; i < c.Count - 1; i++)
            {
                var x = c[i]; var width = x.High - x.Low;
                var upper = (x.High - Math.Max(x.Open, x.Close)) / width;
                var lower = (Math.Min(x.Open, x.Close) - x.Low) / width;
                if (upper >= RejectionWickRatioMin) AddWick("bearish", Math.Max(x.Open, x.Close), x.High);
                if (lower >= RejectionWickRatioMin) AddWick("bullish", x.Low, Math.Min(x.Open, x.Close));

                void AddWick(string direction, double low, double high)
                {
                    var confirmed = ConfirmDeparture(c, i, direction, low, high, null);
                    if (!confirmed.HasValue) return;
                    var y = confirmed.Value;
                    var z = MakeZone(c, tf, price, low, high, i, y.Index, "rejection-wick", direction, y.Structure, y.Departure,
                        y.Structure, 0, tf.ToLowerInvariant() + "-" + direction + "-rejection-wick", null, 0);
                    if (z != null) zones.Add(z);
                }
            }
            return zones;
        }

        private static List<ZoneCandidate> DetectSwingClusters(List<Candle> c, string tf, double price)
        {
            var zones = new List<ZoneCandidate>();
            if (tf != "H1") return zones;
            foreach (var pair in new[] { new[] { "low", "bullish" }, new[] { "high", "bearish" } })
            {
                var side = pair[0]; var direction = pair[1]; var extrema = ReactionExtrema(c, side);
                foreach (var pivot in extrema)
                    foreach (var partner in extrema.Where(e => e.Index > pivot.Index &&
                        (IsPivot(c, pivot.Index, side) || IsPivot(c, e.Index, side)) &&
                        Math.Abs(e.Level - pivot.Level) > 0.0 && Math.Abs(e.Level - pivot.Level) <= SwingClusterSeparationAtr * AtrAt(c, e.Index)))
                    {
                        var low = Math.Min(pivot.Level, partner.Level); var high = Math.Max(pivot.Level, partner.Level);
                        var confirmed = ConfirmDeparture(c, partner.Index, direction, low, high, null);
                        if (!confirmed.HasValue) continue;
                        var pivotAvailableAt = new[] { pivot.Index, partner.Index }.Where(i => IsPivot(c, i, side)).Min() + 2;
                        var ci = Math.Max(confirmed.Value.Index, Math.Max(pivot.DefendedAt, Math.Max(partner.DefendedAt, pivotAvailableAt)));
                        var departure = direction == "bullish" ? c[ci].Close - high : low - c[ci].Close;
                        if (departure <= 0.0) continue;
                        var times = new[] { c[pivot.Index].OpenTimeUtc, c[partner.Index].OpenTimeUtc, CloseAt(c[ci], tf) };
                        var prefix = c.Take(ci + 1).ToList();
                        var pivots = (IsPivot(prefix, pivot.Index, side) ? 1 : 0) + (IsPivot(prefix, partner.Index, side) ? 1 : 0);
                        var z = MakeZone(c, tf, price, low, high, partner.Index, ci, "swing-cluster", direction, true, departure,
                            StructuralBreak(c, ci, direction), 0, "h1-defended-" + side + "-cluster", times, pivots);
                        if (z != null) zones.Add(z);
                    }
            }
            return zones;
        }

        private static List<ZoneCandidate> DetectReactionClusters(List<Candle> c, string tf, double price)
        {
            var zones = new List<ZoneCandidate>();
            if (tf != "M30" || c.Count < 2) return zones;
            foreach (var direction in new[] { "bullish", "bearish" })
            {
                var reactions = ConfirmedReactionRows(c, direction);
                for (var pos = 0; pos < reactions.Count; pos++)
                {
                    var anchor = reactions[pos]; var group = new List<Reaction> { anchor };
                    var commonLow = c[anchor.Index].Low; var commonHigh = c[anchor.Index].High;
                    for (var p = pos - 1; p >= 0; p--)
                    {
                        var prior = reactions[p];
                        if (group.Count >= 3 || anchor.Index - prior.Index > ReactionGroupLookbackRows) break;
                        if (prior.ConfirmedIndex > anchor.ConfirmedIndex) continue;
                        var nextLow = Math.Max(commonLow, c[prior.Index].Low); var nextHigh = Math.Min(commonHigh, c[prior.Index].High);
                        if (nextLow <= nextHigh) { group.Insert(0, prior); commonLow = nextLow; commonHigh = nextHigh; }
                    }
                    var indices = group.Select(r => r.Index).ToList();
                    var low = direction == "bullish" ? indices.Min(i => c[i].Low) : commonLow;
                    var high = direction == "bullish" ? commonHigh : indices.Max(i => c[i].High);
                    if (high <= low) continue;
                    var confirm = ConfirmDeparture(c, anchor.Index, direction, low, high, anchor.ConfirmedIndex);
                    if (!confirm.HasValue) continue;
                    var y = confirm.Value;
                    var times = indices.Select(i => c[i].OpenTimeUtc).Concat(new[] { CloseAt(c[y.Index], tf) }).ToArray();
                    var z = MakeZone(c, tf, price, low, high, anchor.Index, y.Index, "reaction-cluster", direction, y.Structure, y.Departure,
                        y.Structure, group.Count, "m30-" + direction + "-reaction-" + (direction == "bullish" ? "floor" : "cap"), times, 0);
                    if (z != null) zones.Add(z);
                }
            }
            return zones;
        }

        private static List<ZoneCandidate> ApplyLifecycle(ZoneCandidate zone, List<Candle> c)
        {
            var start = c.FindIndex(x => CloseAt(x, zone.Timeframe) == zone.ConfirmedAtUtc.Value);
            var tracked = TrackRole(zone, c, start, out var broken);
            if (broken == null) return new List<ZoneCandidate> { tracked };
            var atr = AtrAt(c, broken.Value);
            if (atr <= 0.0) return new List<ZoneCandidate> { tracked };
            var direction = zone.Type == "demand" ? "bearish" : "bullish";
            var low = zone.StructuralLow; var high = zone.StructuralHigh;
            EntryBand(ref low, ref high, direction, zone.CandidateKind, zone.Timeframe, atr);
            var child = zone.Clone();
            child.Type = direction == "bearish" ? "supply" : "demand";
            child.EntryLow = low; child.EntryHigh = high; child.SourceDirection = direction; child.ExecutionRole = "reversal";
            child.ParentFormationId = zone.FormationId; child.CandidateKind = "role-reversal"; child.BaseOriginKind = "role-reversal";
            child.Fvg = false; child.FvgAnchorAtUtc = null; child.DisplacementAtUtc = c[broken.Value].OpenTimeUtc; child.NumBase = 0; child.NumLeg = 0;
            child.PivotCount = 0; child.StructureScore = 0; child.StrengthScore = 0; child.Tested = 0; child.MaxPenetrationFraction = 0; child.MaxDwellBars = 0;
            child.FavorableExcursionAtr = 0; child.BreakAtUtc = null; child.QualificationPath = "role-reversal|source-break|awaiting-retest";
            child.OriginAtUtc = c[broken.Value].OpenTimeUtc; child.ConfirmedAtUtc = null; child.ActionableAtUtc = null; child.FormedAtUtc = CloseAt(c[broken.Value], zone.Timeframe);
            child.FormationAtr = atr; child.OriginalWidthAtr = (zone.StructuralHigh - zone.StructuralLow) / atr; child.WidthAtr = (high - low) / atr;
            child.DepartureAtr = 0; child.DepartureBars = 1; child.StructureConfirmed = false; child.H4Confluence = false; child.SweepAligned = false;
            child.Actionable = false; child.LifecycleState = "pending-reversal"; child.FormationId = zone.FormationId + "|pending|" + Iso(c[broken.Value].OpenTimeUtc);
            child.EvidenceCode = "source-break-awaiting-retest"; child.EvidenceLevels = new[] { zone.StructuralLow, zone.StructuralHigh };
            child.EvidenceTimestampsUtc = new[] { CloseAt(c[broken.Value], zone.Timeframe) };
            for (var i = broken.Value + 1; i < c.Count; i++)
            {
                var x = c[i];
                if (direction == "bearish" ? x.Close > zone.StructuralHigh : x.Close < zone.StructuralLow)
                {
                    child.LifecycleState = "cancelled-reversal"; child.Broken = true; child.BreakAtUtc = CloseAt(x, zone.Timeframe); break;
                }
                var wick = direction == "bearish" ? x.High - Math.Max(x.Open, x.Close) : Math.Min(x.Open, x.Close) - x.Low;
                var body = direction == "bearish" ? x.Close < x.Open : x.Close > x.Open;
                var reject = direction == "bearish" ? x.Close < low : x.Close > high;
                if (x.Low <= high && x.High >= low && reject && (body || wick / (x.High - x.Low) >= RejectionWickRatioMin))
                {
                    var confirmed = CloseAt(x, zone.Timeframe);
                    child.FormationId = FormationId(zone.Timeframe, "role-reversal", c[broken.Value].OpenTimeUtc, confirmed, low, high, direction) + "|parent|" + zone.FormationId;
                    child.ConfirmedAtUtc = confirmed; child.ActionableAtUtc = confirmed; child.FormedAtUtc = confirmed;
                    child.StructureConfirmed = true; child.StructureScore = 1; child.StrengthScore = 1; child.AgeBars = c.Count - 1 - i; child.NumLeg = i - broken.Value + 1;
                    child.QualificationPath = "role-reversal|source-break|confirmed-retest"; child.EvidenceCode = "source-break-confirmed-retest";
                    child.DepartureAtr = (direction == "bearish" ? low - x.Close : x.Close - high) / atr; child.DepartureBars = i - broken.Value;
                    child.EvidenceTimestampsUtc = child.EvidenceTimestampsUtc.Concat(new[] { confirmed }).ToArray();
                    return new List<ZoneCandidate> { tracked, TrackRole(child, c, i, out var ignored) };
                }
            }
            return new List<ZoneCandidate> { tracked, QualityZone(child) };
        }

        private static ZoneCandidate TrackRole(ZoneCandidate zone, List<Candle> c, int start, out int? broken)
        {
            var demand = zone.Type == "demand"; var armed = c[start].Low > zone.StructuralHigh || c[start].High < zone.StructuralLow;
            var inEpisode = false; var n = 0; var dwell = 0; var maxDwell = 0; var penetration = 0.0; var excursion = 0.0; broken = null;
            for (var i = start + 1; i < c.Count; i++)
            {
                var x = c[i]; var overlaps = x.Low <= zone.StructuralHigh && x.High >= zone.StructuralLow;
                if (overlaps)
                {
                    if (armed) { n++; armed = false; inEpisode = true; dwell = 0; }
                    if (inEpisode) { penetration = Math.Max(penetration, Math.Min(1.0, Math.Max(0.0, (demand ? zone.StructuralHigh - x.Low : x.High - zone.StructuralLow) / (zone.StructuralHigh - zone.StructuralLow)))); dwell++; maxDwell = Math.Max(maxDwell, dwell); }
                }
                else { armed = true; inEpisode = false; dwell = 0; }
                excursion = Math.Max(excursion, Math.Max(0.0, (demand ? x.High - zone.StructuralHigh : zone.StructuralLow - x.Low) / zone.FormationAtr));
                if (demand ? x.Close < zone.StructuralLow : x.Close > zone.StructuralHigh) { broken = i; break; }
            }
            var row = zone.Clone(); row.Tested = n; row.MaxPenetrationFraction = penetration; row.MaxDwellBars = maxDwell; row.FavorableExcursionAtr = excursion;
            row.Broken = broken.HasValue; row.Actionable = !broken.HasValue; row.LifecycleState = broken.HasValue ? "invalidated" : "active";
            row.BreakAtUtc = broken.HasValue ? CloseAt(c[broken.Value], zone.Timeframe) : (DateTime?)null; row.Reaction = n == 0 ? "untested" : "retested";
            return QualityZone(row);
        }

        private static ZoneCandidate MakeZone(List<Candle> c, string tf, double price, double low, double high, int formed, int confirmed, string kind, string direction, bool strong, double departure, bool structure, int numBase, string evidence, DateTime[] timestamps, int pivots)
        {
            var structuralLow = Round(low); var structuralHigh = Round(high); if (!Finite(structuralLow) || !Finite(structuralHigh) || structuralHigh <= structuralLow) return null;
            var atr = AtrAt(c, formed); if (atr <= 0) return null;
            var entryLow = structuralLow; var entryHigh = structuralHigh; EntryBand(ref entryLow, ref entryHigh, direction, kind, tf, atr);
            var confirmedAt = CloseAt(c[confirmed], tf); var origin = c[formed].OpenTimeUtc;
            var evidenceTimes = timestamps ?? new[] { origin, confirmedAt };
            var identity = FormationId(tf, kind, origin, confirmedAt, structuralLow, structuralHigh, direction);
            if (kind == "reaction-cluster" || kind == "swing-cluster")
            {
                // Distinct defense groups must not share evidence when entry caps match.
                var provenance = string.Join("|", evidenceTimes.Select(EvidenceIso));
                using var hash = SHA256.Create();
                identity += "|evidence|" + BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(provenance)))
                    .Replace("-", "").ToLowerInvariant();
            }
            return new ZoneCandidate
            {
                Type = direction == "bullish" ? "demand" : "supply",
                StructuralLow = structuralLow,
                StructuralHigh = structuralHigh,
                EntryLow = entryLow,
                EntryHigh = entryHigh,
                OriginalWidthAtr = (structuralHigh - structuralLow) / atr,
                DepartureBars = Math.Max(1, confirmed - formed),
                StructureConfirmed = structure,
                ExecutionRole = "original",
                LifecycleState = "active",
                ParentFormationId = null,
                BreakAtUtc = null,
                MaxPenetrationFraction = 0,
                MaxDwellBars = 0,
                FavorableExcursionAtr = 0,
                Timeframe = tf,
                Role = "execution",
                Actionable = true,
                ReferenceRole = null,
                DetectorVersion = DetectorVersion,
                FormationId = identity,
                OriginAtUtc = origin,
                DisplacementAtUtc = origin,
                ConfirmedAtUtc = confirmedAt,
                ActionableAtUtc = confirmedAt,
                FormedAtUtc = confirmedAt,
                FormationAtr = atr,
                WidthAtr = (entryHigh - entryLow) / atr,
                DepartureAtr = departure / atr,
                StructureScore = structure ? 1 : 0,
                QualityScore = 0,
                StrengthScore = structure ? 1 : 0,
                Strong = strong,
                Tested = 0,
                Broken = false,
                Expired = false,
                AgeBars = c.Count - 1 - confirmed,
                CandlesSinceForm = c.Count - 1 - confirmed,
                LifecycleUnknown = false,
                Reaction = "untested",
                NumBase = numBase,
                NumLeg = confirmed - formed + 1,
                Fvg = kind == "fvg",
                FvgAnchorAtUtc = kind == "fvg" ? origin : (DateTime?)null,
                BaseOriginKind = kind,
                CandidateKind = kind,
                SourceDirection = direction,
                EvidenceCode = evidence,
                EvidenceLevels = new[] { entryLow, entryHigh },
                EvidenceTimestampsUtc = evidenceTimes,
                PivotCount = pivots,
                ExecutionTier = DetectorVersion,
                QualificationPath = kind + "|ordinal-closed|" + (structure ? "structural-break" : kind == "fvg" ? "fresh-formation" : "departure-0.50-atr"),
                SweepAligned = false,
                SessionOrigin = false,
                H4Confluence = false,
                Conflict = false,
                SameSideOverlap = false,
                Origin = "chat-reaction",
                ContextScore = 0,
                SessionName = null,
                QualityBreakdown = new Dictionary<string, double>(),
                WouldScore = null,
                Distance = null,
                ReactionAtUtc = null,
                BosConfirmedAtUtc = null,
                FirstTouchAtUtc = null,
                ReactionConfirmedAtUtc = null,
                PivotAtUtc = null,
                PivotConfirmedAtUtc = null,
                BreachedPivotAtUtc = null,
                BreachedPivotConfirmedAtUtc = null,
                CandlesSincePartial = null,
                Partial = false,
                BosPivotExternalToBase = false,
                BosClearanceAtr = 0
            };
        }

        private static List<ZoneCandidate> ApplyH4Confluence(List<ZoneCandidate> zones, IList<Candle> h4)
        {
            var h = OrdinalCandles(h4); var output = new List<ZoneCandidate>();
            foreach (var zone in zones)
            {
                var row = zone.Clone(); var overlaps = false;
                if (h.Count > 0)
                {
                    var x = h[h.Count - 1]; var wickLow = zone.Type == "demand" ? x.Low : Math.Max(x.Open, x.Close); var wickHigh = zone.Type == "demand" ? Math.Min(x.Open, x.Close) : x.High;
                    overlaps = (wickHigh - wickLow) / (x.High - x.Low) >= RejectionWickRatioMin && Math.Min(zone.StructuralHigh, wickHigh) > Math.Max(zone.StructuralLow, wickLow);
                }
                row.H4Confluence = overlaps; output.Add(QualityZone(row));
            }
            return output;
        }

        private static ZoneCandidate QualityZone(ZoneCandidate z)
        {
            var n = Math.Max(0, z.Tested); var p = Math.Min(1, Math.Max(0, z.MaxPenetrationFraction)); var d = Math.Max(0, z.MaxDwellBars);
            z.DepartureComponent = .5 * Math.Min(1, Math.Max(0, z.DepartureAtr / Math.Max(1, z.DepartureBars)));
            z.StructureComponent = z.StructureConfirmed ? .4 : 0; z.CompactnessComponent = .3 * Math.Max(0, 1 - z.OriginalWidthAtr / 1.5);
            z.LifecycleComponent = .6 / (1 + n) * (1 - .5 * p) * Math.Min(1, 3.0 / Math.Max(1, d)); z.H4Component = z.H4Confluence ? .2 : 0;
            z.QualityBreakdown = new Dictionary<string, double>
            {
                { "departure", z.DepartureComponent }, { "structure", z.StructureComponent },
                { "compactness", z.CompactnessComponent }, { "lifecycle", z.LifecycleComponent }, { "h4", z.H4Component }
            };
            z.QualityScore = Round(z.DepartureComponent + z.StructureComponent + z.CompactnessComponent + z.LifecycleComponent + z.H4Component); z.Strong = z.QualityScore >= 1.5; return z;
        }

        private static List<ZoneCandidate> Deduplicate(IEnumerable<ZoneCandidate> zones) { return zones.GroupBy(z => z.FormationId, StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => g.Last()).ToList(); }
        private static List<Extreme> ReactionExtrema(List<Candle> c, string side) { var o = new List<Extreme>(); var direction = side == "low" ? "bullish" : "bearish"; for (var i = 0; i < c.Count - 1; i++) { var level = side == "low" ? c[i].Low : c[i].High; var x = ConfirmDeparture(c, i, direction, level, level, null); if (x.HasValue) o.Add(new Extreme(i, level, x.Value.Index)); } return o; }
        private static List<Reaction> ConfirmedReactionRows(List<Candle> c, string direction) { var o = new List<Reaction>(); for (var i = 0; i < c.Count - 1; i++) { var x = c[i]; var body = direction == "bullish" ? x.Close > x.Open : x.Close < x.Open; var wick = direction == "bullish" ? Math.Min(x.Open, x.Close) - x.Low : x.High - Math.Max(x.Open, x.Close); if (!(body && BodyRatio(x) >= .5) && wick / (x.High - x.Low) < ReactionWickRatioMin) continue; if (AtrAt(c, i) <= 0) continue; var y = ConfirmDeparture(c, i, direction, x.Low, x.High, null); if (y.HasValue) o.Add(new Reaction(i, y.Value.Index, y.Value.Departure, y.Value.Structure)); } return o; }
        private static Confirmation? ConfirmDeparture(List<Candle> c, int formed, string direction, double low, double high, int? earliest) { var atr = AtrAt(c, formed); if (atr <= 0) return null; var stop = Math.Min(c.Count, formed + ConfirmationWindow + 1); for (var i = Math.Max(formed + 1, earliest ?? 0); i < stop; i++) { var departure = direction == "bullish" ? c[i].Close - high : low - c[i].Close; var structure = StructuralBreak(c, i, direction); if (departure > 0 && (departure >= ConfirmationAtrMin * atr || structure)) return new Confirmation(i, Math.Max(0, departure), structure); } return null; }
        private static bool StructuralBreak(List<Candle> c, int i, string direction) { var side = direction == "bullish" ? "high" : "low"; for (var p = i - 3; p >= 2; p--) if (IsPivot(c, p, side, i)) { var level = side == "high" ? c[p].High : c[p].Low; return direction == "bullish" ? c[i - 1].Close <= level && level < c[i].Close : c[i].Close < level && level <= c[i - 1].Close; } return false; }
        private static bool IsPivot(List<Candle> c, int i, string side) { if (i < 2 || i + 2 >= c.Count) return false; var v = side == "low" ? c[i].Low : c[i].High; for (var p = i - 2; p <= i + 2; p++) if (p != i && (side == "low" ? c[p].Low < v : c[p].High > v)) return false; return true; }
        private static bool IsPivot(List<Candle> c, int i, string side, int exclusiveCount) { if (i < 2 || i + 2 >= exclusiveCount) return false; var v = side == "low" ? c[i].Low : c[i].High; for (var p = i - 2; p <= i + 2; p++) if (p != i && (side == "low" ? c[p].Low < v : c[p].High > v)) return false; return true; }
        private static double SnapToPriorExtreme(List<Candle> source, int index, double value, bool preferPivot) { var c = source.Take(index + 1).ToList(); var levels = new List<Level>(); var atrThreshold = BroadEdgeSnapAtr * AtrAt(c, index); var pivotHighs = new HashSet<int>(Enumerable.Range(0, index).Where(i => IsPivot(c, i, "high"))); var pivotLows = new HashSet<int>(Enumerable.Range(0, index).Where(i => IsPivot(c, i, "low"))); for (var i = 0; i < index; i++) foreach (var side in new[] { "high", "low" }) { var isHigh = side == "high"; var level = isHigh ? c[i].High : c[i].Low; if (Math.Abs(level - value) > atrThreshold) continue; var isPivot = isHigh ? pivotHighs.Contains(i) : pivotLows.Contains(i); var reactionDirection = isHigh ? "bearish" : "bullish"; var isReaction = ConfirmDeparture(c, i, reactionDirection, level, level, null).HasValue; if (isPivot || isReaction) levels.Add(new Level(i, side, level)); } if (levels.Count == 0) return value; var pivots = levels.Where(x => x.Side == "high" ? pivotHighs.Contains(x.Index) : pivotLows.Contains(x.Index)).ToList(); if (preferPivot && pivots.Count > 0) levels = pivots; return levels.OrderBy(x => Round(Math.Abs(x.Value - value))).ThenByDescending(x => x.Index).First().Value; }
        private static void EntryBand(ref double low, ref double high, string direction, string kind, string tf, double atr) { var cap = tf == "M30" && kind != "fvg" ? ReactionEntryCapAtr * atr : kind == "broad-reversal" ? BroadEntryCapAtr * atr : high - low; if (high - low > cap) { if (direction == "bullish") low = high - cap; else high = low + cap; } low = Round(low); high = Round(high); }
        private static double AtrAt(List<Candle> c, int i) { if (i < AtrPeriod) return 0; var sum = 0.0; for (var x = i - AtrPeriod + 1; x <= i; x++) sum += TrueRange(c[x], c[x - 1].Close); return sum / AtrPeriod; }
        private static double CurrentAtr14(IList<Candle> input)
        {
            // The dashboard's detector-independent current ATR consumes the supplied
            // closed M5 stream directly. Unlike formation normalization, a flat closed
            // candle remains valid ordinal ATR evidence.
            var closed = (input ?? new List<Candle>())
                .Where(candle => candle != null && candle.IsClosed)
                .ToList();
            if (closed.Count < 15)
                return 0;
            var recent = closed.Skip(closed.Count - 15).ToList();
            return Enumerable.Range(1, 14)
                .Sum(index => TrueRange(recent[index], recent[index - 1].Close)) / 14;
        }
        private static double TrueRange(Candle x, double previousClose) { return Math.Max(x.High - x.Low, Math.Max(Math.Abs(x.High - previousClose), Math.Abs(x.Low - previousClose))); }
        private static double BodyRatio(Candle x) { return Math.Abs(x.Close - x.Open) / (x.High - x.Low); }
        private static DateTime CloseAt(Candle x, string tf) { return x.OpenTimeUtc.AddSeconds(tf == "H4" ? 14400 : tf == "H1" ? 3600 : tf == "M30" ? 1800 : 300); }
        private static string FormationId(string tf, string kind, DateTime origin, DateTime confirmed, double low, double high, string direction) { return DetectorVersion + "|" + tf + "|" + kind + "|" + Iso(origin) + "|" + Iso(confirmed) + "|" + low.ToString("F2", CultureInfo.InvariantCulture) + "|" + high.ToString("F2", CultureInfo.InvariantCulture) + "|" + direction; }
        private static string EvidenceIso(DateTime time)
        {
            var utc = time.Kind == DateTimeKind.Utc ? time : time.ToUniversalTime();
            // datetime.isoformat() preserves six digits whenever microseconds exist.
            var format = utc.Ticks % TimeSpan.TicksPerSecond == 0
                ? "yyyy-MM-ddTHH:mm:ss" : "yyyy-MM-ddTHH:mm:ss.ffffff";
            return utc.ToString(format, CultureInfo.InvariantCulture) + "+00:00";
        }
        private static string Iso(DateTime time)
        {
            var u = time.Kind == DateTimeKind.Utc ? time : time.ToUniversalTime();
            var fractional = u.ToString("yyyy-MM-ddTHH:mm:ss.fffffff", CultureInfo.InvariantCulture).TrimEnd('0');
            return fractional.TrimEnd('.') + "+00:00";
        }
        // Numeric format conversion follows CPython's executable two-decimal
        // behavior at binary half-cent boundaries; Math.Round does not.
        private static double Round(double value)
        {
            return double.Parse(value.ToString("F2", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
        }
        private static bool Finite(double value) { return !double.IsNaN(value) && !double.IsInfinity(value); }
        private static bool FinitePositive(double value) { return Finite(value) && value > 0; }

        private static object[] RankKey(ZoneCandidate z, double price, double spread, double atr)
        {
            var contains = z.EntryLow <= price && price <= z.EntryHigh; var distance = contains ? 0 : Math.Min(Math.Abs(price - z.EntryLow), Math.Abs(price - z.EntryHigh));
            var bucket = Math.Max(0, (int)Math.Ceiling(distance / (.5 * atr)) - 1); var fill = z.Type == "demand" ? price + spread : price;
            var stop = StructuralStop(z, fill, spread, out var risk); var feasible = stop && risk >= MinRisk && risk <= MaxRisk;
            return new object[] { feasible ? 0 : 1, contains ? 0 : 1, bucket, -z.QualityScore, distance, z.Tested, -(z.ConfirmedAtUtc ?? z.FormedAtUtc).Ticks, z.FormationId };
        }
        private static bool StructuralStop(ZoneCandidate z, double fill, double spread, out double risk) { risk = 0; if (!Finite(z.FormationAtr) || !Finite(z.StructuralLow) || !Finite(z.StructuralHigh) || !Finite(fill) || !Finite(spread) || z.FormationAtr <= 0 || z.StructuralHigh <= z.StructuralLow || spread < 0) return false; var buffer = Math.Max(.1 * z.FormationAtr, 2 * spread); var stop = z.Type == "demand" ? Round(z.StructuralLow - buffer) : z.Type == "supply" ? Round(z.StructuralHigh + buffer + spread) : double.NaN; risk = Round(z.Type == "demand" ? fill - stop : stop - fill); return risk > 0; }
        private sealed class RankComparer : IComparer<object[]> { internal static readonly RankComparer Instance = new RankComparer(); public int Compare(object[] a, object[] b) { for (var i = 0; i < a.Length; i++) { var x = a[i] as IComparable; var y = b[i] as IComparable; var q = x.CompareTo(y); if (q != 0) return q; } return 0; } }
        private struct Confirmation { public Confirmation(int index, double departure, bool structure) { Index = index; Departure = departure; Structure = structure; } public int Index; public double Departure; public bool Structure; }
        private struct Extreme { public Extreme(int index, double level, int defendedAt) { Index = index; Level = level; DefendedAt = defendedAt; } public int Index; public double Level; public int DefendedAt; }
        private struct Reaction { public Reaction(int index, int confirmedIndex, double departure, bool structure) { Index = index; ConfirmedIndex = confirmedIndex; Departure = departure; Structure = structure; } public int Index; public int ConfirmedIndex; public double Departure; public bool Structure; }
        private struct Level { public Level(int index, string side, double value) { Index = index; Side = side; Value = value; } public int Index; public string Side; public double Value; }
    }
}
