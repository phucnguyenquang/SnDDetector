using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using SnDDetector.Core;
using Xunit;

namespace SnDDetector.Tests.Oracle
{
    public sealed class DashboardOracleParityTests
    {
        public static IEnumerable<object[]> Bundles()
        {
            yield return new object[] { "20260827-154504" };
            yield return new object[] { "20260827-170347" };
            yield return new object[] { "20260827-220440" };
            yield return new object[] { "20260828-004334" };
            yield return new object[] { "20260828-053508" };
        }

        [Theory]
        [MemberData(nameof(Bundles))]
        public void CompleteInventoryMatchesUtcCanonicalDashboardOracle(string name)
        {
            using var document = JsonDocument.Parse(
                File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "CorrectedOracles", name + ".json")));
            var root = document.RootElement;
            Assert.Equal("structural-provenance-identity-2026-10-03", root.GetProperty("authority").GetProperty("compatibility").GetString());
            Assert.True(root.GetProperty("authority").GetProperty("working_tree_authority").GetBoolean());

            Assert.Equal("dc7d8d07a205045e06b6c208599282fd192c2b5140b278ba2ab98a620c51cac9", root.GetProperty("authority").GetProperty("files")
                .GetProperty("xau_analys/core/zones/chat_v68_terminal_v3.py").GetString());
            var input = root.GetProperty("input");
            var originalPath = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Oracles", name + ".json");
            Assert.Equal(root.GetProperty("authority").GetProperty("input_oracle_sha256").GetString(),
                Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(originalPath))).ToLowerInvariant());
            using var original = JsonDocument.Parse(File.ReadAllText(originalPath));
            Assert.Equal(original.RootElement.GetProperty("input").GetRawText(), input.GetRawText());
            var frames = input.GetProperty("frames");
            var snapshot = new MarketSnapshot(
                Candles(frames.GetProperty("H4")),
                Candles(frames.GetProperty("H1")),
                Candles(frames.GetProperty("M30")),
                Candles(frames.GetProperty("M5")),
                input.GetProperty("bid").GetDouble(),
                input.GetProperty("spread").GetDouble());

            var actual = new DetectorEngine().Evaluate(snapshot);
            var expected = root.GetProperty("expected");
            var expectedCandidates = expected.GetProperty("candidates").EnumerateArray().ToList();
            var expectedPromoted = expected.GetProperty("promoted").EnumerateArray().ToList();

            Assert.Equal(expectedCandidates.Count, actual.Candidates.Count);
            Assert.Equal(
                expectedPromoted.Select(row => Text(row, "formation_id")),
                actual.Promoted.Select(zone => zone.FormationId));

            var actualById = actual.Candidates.ToDictionary(zone => zone.FormationId, StringComparer.Ordinal);
            foreach (var row in expectedCandidates)
            {
                var id = Text(row, "formation_id");
                Assert.True(actualById.TryGetValue(id, out var zone), "missing candidate " + id);
                Compare(row, zone);
            }
        }

        private static IList<Candle> Candles(JsonElement rows)
        {
            return rows.EnumerateArray().Select(row => new Candle(
                DateTime.Parse(Text(row, "dt"), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind).ToUniversalTime(),
                row.GetProperty("open").GetDouble(),
                row.GetProperty("high").GetDouble(),
                row.GetProperty("low").GetDouble(),
                row.GetProperty("close").GetDouble(),
                row.GetProperty("is_closed").GetBoolean())).ToList();
        }

        private static void Compare(JsonElement expected, ZoneCandidate actual)
        {
            Assert.Equal(Text(expected, "type"), actual.Type);
            Assert.Equal(Text(expected, "tf"), actual.Timeframe);
            Assert.Equal(Text(expected, "candidate_kind"), actual.CandidateKind);
            Assert.Equal(Text(expected, "source_direction"), actual.SourceDirection);
            Assert.Equal(Text(expected, "execution_role"), actual.ExecutionRole);
            Assert.Equal(Text(expected, "base_origin_kind"), actual.BaseOriginKind);
            Assert.Equal(Text(expected, "lifecycle_state"), actual.LifecycleState);
            Assert.Equal(Text(expected, "role"), actual.Role);
            Assert.Equal(NullableText(expected, "reference_role"), actual.ReferenceRole);
            Assert.Equal(NullableText(expected, "parent_formation_id"), actual.ParentFormationId);
            Assert.Equal(Text(expected, "evidence_code"), actual.EvidenceCode);
            Assert.Equal(Text(expected, "qualification_path"), actual.QualificationPath);
            Assert.Equal(Text(expected, "reaction"), actual.Reaction);
            Assert.Equal(Text(expected, "detector_version"), actual.DetectorVersion);
            Assert.Equal(Text(expected, "execution_tier"), actual.ExecutionTier);

            Exact(expected, "structural_low", actual.StructuralLow);
            Exact(expected, "structural_high", actual.StructuralHigh);
            Exact(expected, "entry_low", actual.EntryLow);
            Exact(expected, "entry_high", actual.EntryHigh);
            Close(expected, "formation_atr", actual.FormationAtr);
            Close(expected, "original_width_atr", actual.OriginalWidthAtr);
            Close(expected, "width_atr", actual.WidthAtr);
            Close(expected, "departure_atr", actual.DepartureAtr);
            Exact(expected, "quality_score", actual.QualityScore);
            Close(expected, "max_penetration_fraction", actual.MaxPenetrationFraction);
            Close(expected, "favorable_excursion_atr", actual.FavorableExcursionAtr);

            Assert.Equal(Time(expected, "origin_at"), actual.OriginAtUtc);
            Assert.Equal(Time(expected, "displacement_at"), actual.DisplacementAtUtc);
            Assert.Equal(Time(expected, "formed_at"), actual.FormedAtUtc);
            Assert.Equal(NullableTime(expected, "confirmed_at"), actual.ConfirmedAtUtc);
            Assert.Equal(NullableTime(expected, "actionable_at"), actual.ActionableAtUtc);
            Assert.Equal(NullableTime(expected, "break_at"), actual.BreakAtUtc);

            Assert.Equal(Int(expected, "departure_bars"), actual.DepartureBars);
            Assert.Equal(Int(expected, "structure_score"), actual.StructureScore);
            Assert.Equal(Int(expected, "strength_score"), actual.StrengthScore);
            Assert.Equal(Int(expected, "tested"), actual.Tested);
            Assert.Equal(Int(expected, "max_dwell_bars"), actual.MaxDwellBars);
            Assert.Equal(Int(expected, "age_bars"), actual.AgeBars);
            Assert.Equal(Int(expected, "num_base"), actual.NumBase);
            Assert.Equal(Int(expected, "num_leg"), actual.NumLeg);
            Assert.Equal(Int(expected, "pivot_count"), actual.PivotCount);

            Assert.Equal(Bool(expected, "structure_confirmed"), actual.StructureConfirmed);
            Assert.Equal(Bool(expected, "strong"), actual.Strong);
            Assert.Equal(Bool(expected, "broken"), actual.Broken);
            Assert.Equal(Bool(expected, "expired"), actual.Expired);
            Assert.Equal(Bool(expected, "lifecycle_unknown"), actual.LifecycleUnknown);
            Assert.Equal(Bool(expected, "actionable"), actual.Actionable);
            Assert.Equal(Bool(expected, "fvg"), actual.Fvg);
            Assert.Equal(Bool(expected, "h4_confluence"), actual.H4Confluence);
            Assert.Equal(Bool(expected, "sweep_aligned"), actual.SweepAligned);
            Assert.Equal(Bool(expected, "session_origin"), actual.SessionOrigin);
            Assert.Equal(Bool(expected, "conflict"), actual.Conflict);
            Assert.Equal(Bool(expected, "same_side_overlap"), actual.SameSideOverlap);

            Assert.Equal(
                expected.GetProperty("evidence_levels").EnumerateArray().Select(value => value.GetDouble()),
                actual.EvidenceLevels);
            Assert.Equal(
                expected.GetProperty("evidence_timestamps").EnumerateArray().Select(ParseTime),
                actual.EvidenceTimestampsUtc);
        }

        private static string Text(JsonElement row, string name) => row.GetProperty(name).GetString();
        private static string NullableText(JsonElement row, string name) => row.GetProperty(name).ValueKind == JsonValueKind.Null ? null : Text(row, name);
        private static int Int(JsonElement row, string name) => row.GetProperty(name).GetInt32();
        private static bool Bool(JsonElement row, string name) => row.GetProperty(name).GetBoolean();
        private static DateTime ParseTime(JsonElement value) => DateTime.Parse(value.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind).ToUniversalTime();
        private static DateTime Time(JsonElement row, string name) => ParseTime(row.GetProperty(name));
        private static DateTime? NullableTime(JsonElement row, string name) => row.GetProperty(name).ValueKind == JsonValueKind.Null ? (DateTime?)null : Time(row, name);
        private static void Exact(JsonElement row, string name, double actual) => Assert.Equal(row.GetProperty(name).GetDouble(), actual);
        private static void Close(JsonElement row, string name, double actual) => Assert.Equal(row.GetProperty(name).GetDouble(), actual, 9);
    }
}
