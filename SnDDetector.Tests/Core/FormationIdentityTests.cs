using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using SnDDetector.Core;
using Xunit;

namespace SnDDetector.Tests.Core
{
    public sealed class FormationIdentityTests
    {
        private static readonly DateTime Start = new DateTime(2026, 4, 1, 0, 0, 0, DateTimeKind.Utc);

        [Fact]
        public void RefinedEntryCannotHideDifferentStructuralBoundsOrDefenseEvidence()
        {
            var first = Make(110, new[] { Start.AddHours(7) });
            var wider = Make(112, new[] { Start.AddHours(7) });
            var regrouped = Make(110, new[] { Start.AddHours(6.5), Start.AddHours(7) });
            Assert.Equal(first.EntryLow, wider.EntryLow);
            Assert.Equal(first.EntryHigh, wider.EntryHigh);
            Assert.NotEqual(first.FormationId, wider.FormationId);
            Assert.NotEqual(first.FormationId, regrouped.FormationId);
            Assert.Equal(first.FormationId, Make(110, new[] { Start.AddHours(7) }).FormationId);
        }

        [Theory]
        [InlineData(0, "bbb9ef3cba3469fd3c93e3694cf0415540097c7744c059177a2bc680b9356e92")]
        [InlineData(100000, "36ab7d0f7eb9dcdb9b1a20b504079aeae7427b58991662c7f531bf1fe55b9515")]
        public void GroupFingerprintMatchesPythonUtcUtf8Sha256(int microseconds, string expectedHash)
        {
            var zone = Make(110, new[] { Start.AddHours(7).AddTicks(microseconds * 10L) });
            Assert.Equal("chat-v6.8-terminal-v3|M30|reaction-cluster|2026-04-01T07:00:00+00:00|2026-04-01T08:00:00+00:00|100.00|110.00|bearish|evidence|" +
                expectedHash, zone.FormationId);
        }

        private static ZoneCandidate Make(double high, DateTime[] timestamps)
        {
            var rows = Enumerable.Range(0, 18).Select(i => new Candle(Start.AddMinutes(30 * i), 100, 102, 98, 100, true)).ToList();
            // Test the creation boundary directly; production detection remains private.
            var method = typeof(DetectorEngine).GetMethod("MakeZone", BindingFlags.NonPublic | BindingFlags.Static);
            return (ZoneCandidate)method.Invoke(null, new object[] {
                rows, "M30", 100.0, 100.0, high, 14, 15, "reaction-cluster", "bearish",
                false, 0.0, false, 0, "identity-regression", timestamps, 0
            });
        }
    }
}
