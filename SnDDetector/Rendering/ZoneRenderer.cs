using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace SnDDetector.Rendering
{
    /// <summary>A deliberately small chart boundary, so render decisions can be recorded in tests.</summary>
    public interface IZoneChartSurface
    {
        void DrawRectangle(string name, DateTime fromUtc, double low, DateTime toUtc, double high, RenderColor color, int thickness, bool filled);
        void DrawText(string name, string text, DateTime timeUtc, double price, RenderColor color, int fontSize);
        void Remove(string name);
        void SetStatus(string text);
    }

    public readonly struct RenderColor : IEquatable<RenderColor>
    {
        public RenderColor(byte alpha, byte red, byte green, byte blue)
        {
            Alpha = alpha;
            Red = red;
            Green = green;
            Blue = blue;
        }

        public byte Alpha { get; }
        public byte Red { get; }
        public byte Green { get; }
        public byte Blue { get; }

        public bool Equals(RenderColor other) => Alpha == other.Alpha && Red == other.Red && Green == other.Green && Blue == other.Blue;
        public override bool Equals(object obj) => obj is RenderColor other && Equals(other);
        public override int GetHashCode() => (Alpha << 24) ^ (Red << 16) ^ (Green << 8) ^ Blue;
    }

    public sealed class ZoneRenderItem
    {
        public ZoneRenderItem(string formationId, string type, string timeframe, double structuralLow, double structuralHigh, double entryLow, double entryHigh, DateTime confirmedAtUtc, double qualityScore)
        {
            FormationId = formationId ?? string.Empty;
            Type = type ?? string.Empty;
            Timeframe = timeframe ?? string.Empty;
            StructuralLow = Math.Min(structuralLow, structuralHigh);
            StructuralHigh = Math.Max(structuralLow, structuralHigh);
            EntryLow = Math.Min(entryLow, entryHigh);
            EntryHigh = Math.Max(entryLow, entryHigh);
            ConfirmedAtUtc = DateTime.SpecifyKind(confirmedAtUtc, DateTimeKind.Utc);
            QualityScore = qualityScore;
        }

        public string FormationId { get; }
        public string Type { get; }
        public string Timeframe { get; }
        public double StructuralLow { get; }
        public double StructuralHigh { get; }
        public double EntryLow { get; }
        public double EntryHigh { get; }
        public DateTime ConfirmedAtUtc { get; }
        public double QualityScore { get; }
        public bool IsSupply => Type.IndexOf("supply", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    public sealed class ZoneRenderSettings
    {
        public int MaximumZones { get; set; } = 8;
        public int OutlineThickness { get; set; } = 1;
        public int LabelFontSize { get; set; } = 10;
        public bool ShowLabels { get; set; } = true;
        public bool ShowQuality { get; set; }
        public bool ShowStructuralBounds { get; set; } = true;
        public RenderColor SupplyOutline { get; set; } = new RenderColor(255, 180, 154, 255);
        public RenderColor SupplyEntryFill { get; set; } = new RenderColor(31, 180, 154, 255);
        public RenderColor DemandOutline { get; set; } = new RenderColor(255, 88, 214, 231);
        public RenderColor DemandEntryFill { get; set; } = new RenderColor(31, 88, 214, 231);
    }

    /// <summary>
    /// Promoted-zone-only, diff-based renderer.  It owns only names below its supplied prefix.
    /// </summary>
    public sealed class ZoneRenderer
    {
        private readonly IZoneChartSurface _surface;
        private readonly ZoneRenderSettings _settings;
        private readonly string _prefix;
        private readonly Dictionary<string, string> _rendered = new Dictionary<string, string>(StringComparer.Ordinal);

        public ZoneRenderer(IZoneChartSurface surface, ZoneRenderSettings settings, string instancePrefix)
        {
            _surface = surface ?? throw new ArgumentNullException(nameof(surface));
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
            _prefix = string.IsNullOrWhiteSpace(instancePrefix) ? "snd" : instancePrefix;
        }

        public void Render(IEnumerable<ZoneRenderItem> promoted, DateTime rightEdgeUtc, string status)
        {
            var rightEdge = DateTime.SpecifyKind(rightEdgeUtc, DateTimeKind.Utc);
            var selected = (promoted ?? Enumerable.Empty<ZoneRenderItem>())
                .Where(item => item != null && !string.IsNullOrWhiteSpace(item.FormationId))
                .Take(Math.Max(0, _settings.MaximumZones))
                .ToList();

            var desired = new Dictionary<string, string>(StringComparer.Ordinal);
            var ranks = BuildSpatialRanks(selected);
            foreach (var item in selected)
            {
                var id = SafeId(item.FormationId);
                var baseName = _prefix + ":zone:" + id;
                var from = item.ConfirmedAtUtc <= rightEdge ? item.ConfirmedAtUtc : rightEdge;
                var category = item.IsSupply ? "S" : "D";
                var rank = ranks[item.FormationId];
                var label = category + rank + " · " + item.Timeframe;
                if (_settings.ShowQuality)
                    label += " · Quality " + item.QualityScore.ToString("0.00", CultureInfo.InvariantCulture);
                var fingerprint = string.Join("|", from.Ticks, rightEdge.Ticks, item.StructuralLow.ToString("R", CultureInfo.InvariantCulture), item.StructuralHigh.ToString("R", CultureInfo.InvariantCulture), item.EntryLow.ToString("R", CultureInfo.InvariantCulture), item.EntryHigh.ToString("R", CultureInfo.InvariantCulture), label);
                desired[id] = fingerprint;
                if (_rendered.TryGetValue(id, out var previous) && previous == fingerprint)
                    continue;

                var outline = item.IsSupply ? _settings.SupplyOutline : _settings.DemandOutline;
                var fill = item.IsSupply ? _settings.SupplyEntryFill : _settings.DemandEntryFill;
                if (_settings.ShowStructuralBounds)
                    _surface.DrawRectangle(baseName + ":struct", from, item.StructuralLow, rightEdge, item.StructuralHigh, new RenderColor((byte)(outline.Alpha * 0.3), outline.Red, outline.Green, outline.Blue), 1, false);
                _surface.DrawRectangle(baseName + ":entry", from, item.EntryLow, rightEdge, item.EntryHigh, fill, 1, true);
                _surface.DrawRectangle(baseName + ":edge", from, item.EntryLow, rightEdge, item.EntryHigh, outline, _settings.OutlineThickness, false);
                if (_settings.ShowLabels)
                    _surface.DrawText(baseName + ":label", label, from, (item.EntryLow + item.EntryHigh) / 2, outline, _settings.LabelFontSize);
            }

            foreach (var obsolete in _rendered.Keys.Where(key => !desired.ContainsKey(key)).ToArray())
                RemoveZone(obsolete);

            _rendered.Clear();
            foreach (var rendered in desired)
                _rendered.Add(rendered.Key, rendered.Value);
            _surface.SetStatus(status ?? string.Empty);
        }

        public void Clear()
        {
            foreach (var id in _rendered.Keys.ToArray())
                RemoveZone(id);
            _rendered.Clear();
            _surface.SetStatus(string.Empty);
        }

        private void RemoveZone(string id)
        {
            var baseName = _prefix + ":zone:" + id;
            _surface.Remove(baseName + ":struct");
            _surface.Remove(baseName + ":entry");
            _surface.Remove(baseName + ":edge");
            _surface.Remove(baseName + ":label");
        }

        private static Dictionary<string, int> BuildSpatialRanks(IEnumerable<ZoneRenderItem> items)
        {
            var ranks = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var group in items.GroupBy(item => item.IsSupply))
            {
                var rank = 1;
                var ordered = group.Key
                    ? group.OrderBy(item => item.EntryLow).ThenBy(item => item.FormationId, StringComparer.Ordinal)
                    : group.OrderByDescending(item => item.EntryHigh).ThenBy(item => item.FormationId, StringComparer.Ordinal);
                foreach (var item in ordered)
                    ranks[item.FormationId] = rank++;
            }

            return ranks;
        }

        private static string SafeId(string value)
        {
            // Object names must be stable and distinct even when detector ids differ only by
            // punctuation (a separator replacement would collide). Base64url stays chart-safe.
            return Convert.ToBase64String(Encoding.UTF8.GetBytes(value))
                .TrimEnd('=')
                .Replace('+', '-')
                .Replace('/', '_');
        }
    }
}

namespace SnDDetector.Rendering
{
    public static class BadgeLayout
    {
        // Sorted screen coordinates; preserve order and leave room for the status panel.
        public static double[] Arrange(double[] targets, double viewportHeight, double spacing)
        {
            var positions = new double[targets.Length];
            var top = spacing / 2 + 44;
            var bottom = viewportHeight - spacing / 2 - 44;
            if (targets.Length > 1)
                spacing = Math.Min(spacing, Math.Max(0, (bottom - top) / (targets.Length - 1)));
            for (var i = 0; i < targets.Length; i++)
                positions[i] = Math.Max(i == 0 ? top : positions[i - 1] + spacing, Math.Min(bottom, targets[i]));
            if (positions.Length > 0 && positions[positions.Length - 1] > bottom)
            {
                positions[positions.Length - 1] = bottom;
                for (var i = positions.Length - 2; i >= 0; i--)
                    positions[i] = Math.Min(positions[i], positions[i + 1] - spacing);
            }
            return positions;
        }
    }
}
