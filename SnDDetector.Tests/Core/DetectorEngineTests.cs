using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using SnDDetector.Core;
using Xunit;

namespace SnDDetector.Tests.Core
{
    public sealed class DetectorEngineTests
    {
        [Fact]
        public void Evaluate_ExcludesOpenTerminalBar_FromClosedFvgLifecycle()
        {
            var h1 = Baseline("H1", 18);
            h1[14] = Bar(h1[14].OpenTimeUtc, 100, 101, 99, 100, true);
            h1[15] = Bar(h1[15].OpenTimeUtc, 104, 106, 103, 105, true);
            h1[16] = Bar(h1[16].OpenTimeUtc, 104, 105, 103, 104, true);
            // This close would invalidate the demand FVG if the forming row were admitted.
            h1[17] = Bar(h1[17].OpenTimeUtc, 102, 103, 97, 98, false);

            var result = new DetectorEngine().Evaluate(new MarketSnapshot(
                new List<Candle>(), h1, new List<Candle>(), Baseline("M5", 15), 102, 0));

            var fvg = Assert.Single(result.Candidates, z => z.CandidateKind == "fvg" && z.Type == "demand" && z.LifecycleState == "active" && z.OriginAtUtc == h1[16].OpenTimeUtc);
            Assert.Equal("active", fvg.LifecycleState);
            Assert.False(fvg.Broken);
            Assert.Equal(101, fvg.EntryLow, 8);
            Assert.Equal(103, fvg.EntryHigh, 8);
        }

        [Fact]
        public void Evaluate_KeepsCandidatesAsEvidence_WhenM5AtrIsUnavailable()
        {
            var h1 = Baseline("H1", 17);
            h1[14] = Bar(h1[14].OpenTimeUtc, 100, 101, 99, 100, true);
            h1[15] = Bar(h1[15].OpenTimeUtc, 104, 106, 103, 105, true);
            h1[16] = Bar(h1[16].OpenTimeUtc, 104, 105, 103, 104, true);

            var result = new DetectorEngine().Evaluate(new MarketSnapshot(
                new List<Candle>(), h1, new List<Candle>(), Baseline("M5", 14), 102, 0));

            Assert.NotEmpty(result.Candidates);
            Assert.Empty(result.Promoted);
            Assert.All(result.Candidates, z =>
            {
                Assert.False(z.Actionable);
                Assert.Equal("evidence", z.Role);
                Assert.Equal("candidate-evidence", z.ReferenceRole);
            });
        }

        [Fact]
        public void Evaluate_CurrentM5AtrRetainsAClosedFlatTerminalCandle()
        {
            var h1 = Baseline("H1", 17);
            h1[14] = Bar(h1[14].OpenTimeUtc, 100, 101, 99, 100, true);
            h1[15] = Bar(h1[15].OpenTimeUtc, 104, 106, 103, 105, true);
            h1[16] = Bar(h1[16].OpenTimeUtc, 104, 105, 103, 104, true);
            var m5 = Baseline("M5", 15);
            m5[14] = Bar(m5[14].OpenTimeUtc, 100, 100, 100, 100, true);

            var result = new DetectorEngine().Evaluate(new MarketSnapshot(
                new List<Candle>(), h1, new List<Candle>(), m5, 102, 0));

            Assert.NotEmpty(result.Promoted);
        }

        [Fact]
        public void Promote_ClonesAndRelabelsWithoutRerunningOrMutatingInventory()
        {
            var h1 = Baseline("H1", 17);
            h1[14] = Bar(h1[14].OpenTimeUtc, 100, 101, 99, 100, true);
            h1[15] = Bar(h1[15].OpenTimeUtc, 104, 106, 103, 105, true);
            h1[16] = Bar(h1[16].OpenTimeUtc, 104, 105, 103, 104, true);
            var engine = new DetectorEngine();
            var inventory = engine.Evaluate(new MarketSnapshot(new List<Candle>(), h1, new List<Candle>(), Baseline("M5", 15), 102, 0));
            var original = inventory.Candidates.First(z => z.Actionable);

            var relabelled = engine.Promote(inventory.Candidates, Baseline("M5", 15), 0, 0);

            Assert.NotSame(original, relabelled.Candidates.First(z => z.FormationId == original.FormationId));
            Assert.True(original.Actionable);
            Assert.Empty(relabelled.Promoted);
            Assert.All(relabelled.Candidates, z => Assert.False(z.Actionable));
        }

        [Fact]
        public void Evaluate_NormalizesMalformedDuplicateAndPermutedClosedRows()
        {
            var canonical = FvgH1(0);
            var noisy = canonical.AsEnumerable().Reverse().ToList();
            noisy.Add(canonical[8]); // exact duplicate opening time must not alter evidence.
            noisy.Add(Bar(canonical[9].OpenTimeUtc.AddMinutes(30), double.NaN, 101, 99, 100, true));
            noisy.Add(Bar(canonical[10].OpenTimeUtc.AddMinutes(30), 100, 98, 99, 100, true));

            var engine = new DetectorEngine();
            var expected = engine.Evaluate(new MarketSnapshot(new List<Candle>(), canonical, new List<Candle>(), Baseline("M5", 15), 102, 0));
            var actual = engine.Evaluate(new MarketSnapshot(new List<Candle>(), noisy, new List<Candle>(), Baseline("M5", 15), 102, 0));

            Assert.Equal(expected.Candidates.Select(z => z.FormationId), actual.Candidates.Select(z => z.FormationId));
            Assert.Equal(expected.Promoted.Select(z => z.FormationId), actual.Promoted.Select(z => z.FormationId));
        }

        [Fact]
        public void Evaluate_TreatsTimestampGapsAsOrdinalEvidence()
        {
            var continuous = FvgH1(0);
            var gapped = FvgH1(0);
            for (var i = 12; i < gapped.Count; i++)
            {
                var source = gapped[i];
                gapped[i] = Bar(source.OpenTimeUtc.AddDays(2), source.Open, source.High, source.Low, source.Close, source.IsClosed);
            }

            var engine = new DetectorEngine();
            var withoutGap = engine.Evaluate(new MarketSnapshot(new List<Candle>(), continuous, new List<Candle>(), Baseline("M5", 15), 102, 0));
            var withGap = engine.Evaluate(new MarketSnapshot(new List<Candle>(), gapped, new List<Candle>(), Baseline("M5", 15), 102, 0));

            Assert.Contains(withoutGap.Candidates, z => z.CandidateKind == "fvg" && z.Type == "demand");
            Assert.Contains(withGap.Candidates, z => z.CandidateKind == "fvg" && z.Type == "demand");
        }

        [Fact]
        public void Promote_RanksRiskBoundariesBeforeOutOfRangeHigherQualityCandidates()
        {
            var atMinimum = Candidate("at-minimum", "demand", 90, 91, 99.0, 101.8, 0.1); // 3.00 risk
            var atMaximum = Candidate("at-maximum", "demand", 92, 93, 84.0, 101.8, 0.2); // 18.00 risk
            var belowMinimum = Candidate("below-minimum", "demand", 94, 95, 99.01, 101.8, 100); // 2.99 risk
            var aboveMaximum = Candidate("above-maximum", "demand", 96, 97, 83.99, 101.8, 99); // 18.01 risk

            var result = new DetectorEngine().Promote(new[] { belowMinimum, aboveMaximum, atMaximum, atMinimum }, Baseline("M5", 15), 101.8, 0);

            Assert.Equal(new[] { "at-maximum", "at-minimum" }, result.Promoted.Take(2).Select(z => z.FormationId));
            Assert.Equal(new[] { "above-maximum", "below-minimum" }, result.Promoted.Skip(2).Select(z => z.FormationId));
        }

        [Fact]
        public void Promote_TreatsTouchingEntryBandsAsOneCollision()
        {
            var first = Candidate("first", "supply", 100, 102, 102, 101, 100);
            var touching = Candidate("touching", "supply", 102, 104, 102, 103, 99);
            var separate = Candidate("separate", "supply", 104.01, 106, 104.01, 105, 0.5);

            var result = new DetectorEngine().Promote(new[] { touching, separate, first }, Baseline("M5", 15), 100, 0);

            Assert.Equal(new[] { "first", "separate" }, result.Promoted.Select(z => z.FormationId));
            Assert.False(result.Candidates.Single(z => z.FormationId == "touching").Actionable);
        }

        [Fact]
        public void Evaluate_H4WickRequiresStrictStructuralOverlap()
        {
            var h1 = FvgH1(0);
            var boundaryH4 = new List<Candle> { Bar(h1[0].OpenTimeUtc, 102, 104, 99, 101, true) };
            var overlappingH4 = new List<Candle> { Bar(h1[0].OpenTimeUtc, 102, 104, 99, 101.01, true) };
            var engine = new DetectorEngine();

            var boundary = DemandFvg(engine.Evaluate(new MarketSnapshot(boundaryH4, h1, new List<Candle>(), Baseline("M5", 15), 102, 0)));
            var overlap = DemandFvg(engine.Evaluate(new MarketSnapshot(overlappingH4, h1, new List<Candle>(), Baseline("M5", 15), 102, 0)));

            Assert.False(boundary.H4Confluence);
            Assert.True(overlap.H4Confluence);
        }

        [Fact]
        public void Evaluate_CreatesAtMostOneReversalGeneration()
        {
            var h1 = FvgH1(3);
            h1[17] = Bar(h1[17].OpenTimeUtc, 102, 103, 97, 98, true); // breaks original demand FVG
            h1[18] = Bar(h1[18].OpenTimeUtc, 102, 103, 99, 100, true); // bearish rejection retest creates child
            h1[19] = Bar(h1[19].OpenTimeUtc, 102, 105, 101, 104, true); // invalidates child supply

            var result = new DetectorEngine().Evaluate(new MarketSnapshot(new List<Candle>(), h1, new List<Candle>(), Baseline("M5", 15), 102, 0));
            var children = result.Candidates.Where(z => z.CandidateKind == "role-reversal").ToList();

            Assert.NotEmpty(children);
            var childIds = new HashSet<string>(children.Select(z => z.FormationId), StringComparer.Ordinal);
            Assert.All(children, child => Assert.DoesNotContain(child.ParentFormationId, childIds));
        }

        [Fact]
        public void Evaluate_MatchesGeneratedPythonOracle_20260827_154504()
        {
            using (var document = JsonDocument.Parse(File.ReadAllText(OraclePath("20260827-154504.json"))))
            {
                var root = document.RootElement;
                var actual = new DetectorEngine().Evaluate(Snapshot(root.GetProperty("input")));
                var expected = root.GetProperty("expected");
                Assert.Equal(expected.GetProperty("candidates").GetArrayLength(), actual.Candidates.Count);
                Assert.Equal(expected.GetProperty("promoted").GetArrayLength(), actual.Promoted.Count);

                var actualCandidates = actual.Candidates.ToDictionary(z => z.FormationId, StringComparer.Ordinal);
                foreach (var row in expected.GetProperty("candidates").EnumerateArray())
                {
                    ZoneCandidate candidate;
                    Assert.True(actualCandidates.TryGetValue(row.GetProperty("formation_id").GetString(), out candidate), "missing oracle candidate " + row.GetProperty("formation_id").GetString());
                    AssertCandidate(row, candidate);
                }

                var actualPromoted = new HashSet<string>(actual.Promoted.Select(z => z.FormationId), StringComparer.Ordinal);
                foreach (var row in expected.GetProperty("promoted").EnumerateArray())
                    Assert.Contains(row.GetProperty("formation_id").GetString(), actualPromoted);
            }
        }

        private static void AssertCandidate(JsonElement expected, ZoneCandidate actual)
        {
            Assert.Equal(expected.GetProperty("type").GetString(), actual.Type);
            Assert.Equal(expected.GetProperty("tf").GetString(), actual.Timeframe);
            Assert.Equal(expected.GetProperty("candidate_kind").GetString(), actual.CandidateKind);
            Assert.Equal(expected.GetProperty("source_direction").GetString(), actual.SourceDirection);
            Assert.Equal(expected.GetProperty("lifecycle_state").GetString(), actual.LifecycleState);
            Assert.Equal(expected.GetProperty("execution_role").GetString(), actual.ExecutionRole);
            Assert.Equal(expected.GetProperty("base_origin_kind").GetString(), actual.BaseOriginKind);
            Assert.Equal(expected.GetProperty("evidence_code").GetString(), actual.EvidenceCode);
            Assert.Equal(expected.GetProperty("qualification_path").GetString(), actual.QualificationPath);
            Assert.Equal(expected.GetProperty("reaction").GetString(), actual.Reaction);
            Assert.Equal(expected.GetProperty("detector_version").GetString(), actual.DetectorVersion);
            Assert.Equal(expected.GetProperty("execution_tier").GetString(), actual.ExecutionTier);
            Assert.Equal(expected.GetProperty("origin").GetString(), actual.Origin);
            Assert.Equal(expected.GetProperty("role").GetString(), actual.Role);
            Assert.Equal(NullableString(expected, "reference_role"), actual.ReferenceRole);
            Assert.Equal(NullableString(expected, "parent_formation_id"), actual.ParentFormationId);
            Assert.Equal(expected.GetProperty("structural_low").GetDouble(), actual.StructuralLow, 8);
            Assert.Equal(expected.GetProperty("structural_high").GetDouble(), actual.StructuralHigh, 8);
            Assert.Equal(expected.GetProperty("entry_low").GetDouble(), actual.EntryLow, 8);
            Assert.Equal(expected.GetProperty("entry_high").GetDouble(), actual.EntryHigh, 8);
            Assert.Equal(expected.GetProperty("formation_atr").GetDouble(), actual.FormationAtr, 8);
            Assert.Equal(expected.GetProperty("original_width_atr").GetDouble(), actual.OriginalWidthAtr, 8);
            Assert.Equal(expected.GetProperty("width_atr").GetDouble(), actual.WidthAtr, 8);
            Assert.Equal(expected.GetProperty("departure_atr").GetDouble(), actual.DepartureAtr, 8);
            Assert.Equal(expected.GetProperty("quality_score").GetDouble(), actual.QualityScore, 8);
            Assert.Equal(expected.GetProperty("max_penetration_fraction").GetDouble(), actual.MaxPenetrationFraction, 8);
            Assert.Equal(expected.GetProperty("favorable_excursion_atr").GetDouble(), actual.FavorableExcursionAtr, 8);
            Assert.Equal(expected.GetProperty("tested").GetInt32(), actual.Tested);
            Assert.Equal(expected.GetProperty("max_dwell_bars").GetInt32(), actual.MaxDwellBars);
            Assert.Equal(expected.GetProperty("age_bars").GetInt32(), actual.AgeBars);
            Assert.Equal(expected.GetProperty("num_base").GetInt32(), actual.NumBase);
            Assert.Equal(expected.GetProperty("num_leg").GetInt32(), actual.NumLeg);
            Assert.Equal(expected.GetProperty("pivot_count").GetInt32(), actual.PivotCount);
            Assert.Equal(expected.GetProperty("structure_confirmed").GetBoolean(), actual.StructureConfirmed);
            Assert.Equal(expected.GetProperty("strong").GetBoolean(), actual.Strong);
            Assert.Equal(expected.GetProperty("broken").GetBoolean(), actual.Broken);
            Assert.Equal(expected.GetProperty("actionable").GetBoolean(), actual.Actionable);
            Assert.Equal(expected.GetProperty("fvg").GetBoolean(), actual.Fvg);
            Assert.Equal(expected.GetProperty("h4_confluence").GetBoolean(), actual.H4Confluence);
            Assert.Equal(expected.GetProperty("sweep_aligned").GetBoolean(), actual.SweepAligned);
            Assert.Equal(expected.GetProperty("session_origin").GetBoolean(), actual.SessionOrigin);
            Assert.Equal(expected.GetProperty("conflict").GetBoolean(), actual.Conflict);
            Assert.Equal(expected.GetProperty("same_side_overlap").GetBoolean(), actual.SameSideOverlap);
            Assert.Equal(Stamp(expected, "origin_at"), actual.OriginAtUtc);
            Assert.Equal(Stamp(expected, "displacement_at"), actual.DisplacementAtUtc);
            Assert.Equal(Stamp(expected, "formed_at"), actual.FormedAtUtc);
            Assert.Equal(NullableStamp(expected, "confirmed_at"), actual.ConfirmedAtUtc);
            Assert.Equal(NullableStamp(expected, "actionable_at"), actual.ActionableAtUtc);
            Assert.Equal(NullableStamp(expected, "break_at"), actual.BreakAtUtc);
            Assert.Equal(NullableStamp(expected, "fvg_anchor_at"), actual.FvgAnchorAtUtc);
            Assert.Equal(expected.GetProperty("evidence_levels").EnumerateArray().Select(x => x.GetDouble()), actual.EvidenceLevels);
            Assert.Equal(expected.GetProperty("evidence_timestamps").EnumerateArray().Select(x => x.GetDateTime().ToUniversalTime()), actual.EvidenceTimestampsUtc);
            var quality = expected.GetProperty("quality_breakdown");
            Assert.Equal(quality.GetProperty("departure").GetDouble(), actual.QualityBreakdown["departure"], 8);
            Assert.Equal(quality.GetProperty("structure").GetDouble(), actual.QualityBreakdown["structure"], 8);
            Assert.Equal(quality.GetProperty("compactness").GetDouble(), actual.QualityBreakdown["compactness"], 8);
            Assert.Equal(quality.GetProperty("lifecycle").GetDouble(), actual.QualityBreakdown["lifecycle"], 8);
            Assert.Equal(quality.GetProperty("h4").GetDouble(), actual.QualityBreakdown["h4"], 8);
        }

        private static MarketSnapshot Snapshot(JsonElement input)
        {
            return new MarketSnapshot(Frame(input, "H4"), Frame(input, "H1"), Frame(input, "M30"), Frame(input, "M5"),
                input.GetProperty("bid").GetDouble(), input.GetProperty("spread").GetDouble());
        }

        private static IList<Candle> Frame(JsonElement input, string timeframe)
        {
            return input.GetProperty("frames").GetProperty(timeframe).EnumerateArray().Select(x =>
                new Candle(x.GetProperty("dt").GetDateTime(), x.GetProperty("open").GetDouble(), x.GetProperty("high").GetDouble(),
                    x.GetProperty("low").GetDouble(), x.GetProperty("close").GetDouble(), x.GetProperty("is_closed").GetBoolean())).ToList();
        }

        private static List<Candle> Baseline(string timeframe, int count)
        {
            var seconds = timeframe == "M5" ? 300 : 3600;
            return Enumerable.Range(0, count).Select(i => Bar(new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(i * seconds), 100, 101, 99, 100, true)).ToList();
        }

        private static List<Candle> FvgH1(int extraRows)
        {
            var h1 = Baseline("H1", 17 + extraRows);
            h1[14] = Bar(h1[14].OpenTimeUtc, 100, 101, 99, 100, true);
            h1[15] = Bar(h1[15].OpenTimeUtc, 104, 106, 103, 105, true);
            h1[16] = Bar(h1[16].OpenTimeUtc, 104, 105, 103, 104, true);
            return h1;
        }

        private static ZoneCandidate DemandFvg(DetectionResult result)
        {
            return Assert.Single(result.Candidates, z => z.CandidateKind == "fvg" && z.Type == "demand" && z.OriginAtUtc.Hour == 16);
        }

        private static ZoneCandidate Candidate(string id, string type, double entryLow, double entryHigh, double structuralLow, double bid, double quality)
        {
            var candidate = new ZoneCandidate();
            Set(candidate, "FormationId", id);
            Set(candidate, "Type", type);
            Set(candidate, "Timeframe", "H1");
            Set(candidate, "LifecycleState", "active");
            Set(candidate, "EntryLow", entryLow);
            Set(candidate, "EntryHigh", entryHigh);
            Set(candidate, "StructuralLow", structuralLow);
            Set(candidate, "StructuralHigh", structuralLow + 1);
            Set(candidate, "FormationAtr", 2.0);
            Set(candidate, "QualityScore", quality);
            Set(candidate, "Tested", 0);
            Set(candidate, "ConfirmedAtUtc", new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
            Set(candidate, "FormedAtUtc", new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
            return candidate;
        }

        private static void Set(ZoneCandidate candidate, string property, object value)
        {
            typeof(ZoneCandidate).GetProperty(property).SetValue(candidate, value, null);
        }

        private static Candle Bar(DateTime time, double open, double high, double low, double close, bool closed) { return new Candle(time, open, high, low, close, closed); }
        private static string OraclePath(string name) { return Path.Combine(AppContext.BaseDirectory, "Fixtures", "CorrectedOracles", name); }
        private static DateTime Stamp(JsonElement e, string property) { return e.GetProperty(property).GetDateTime().ToUniversalTime(); }
        private static DateTime? NullableStamp(JsonElement e, string property) { var x = e.GetProperty(property); return x.ValueKind == JsonValueKind.Null ? (DateTime?)null : x.GetDateTime().ToUniversalTime(); }
        private static string NullableString(JsonElement e, string property) { var x = e.GetProperty(property); return x.ValueKind == JsonValueKind.Null ? null : x.GetString(); }
    }
}
