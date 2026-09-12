using System;
using System.Collections.Generic;
using System.Linq;
using SnDDetector.Rendering;
using Xunit;

namespace SnDDetector.Tests.Rendering
{
    public sealed class ZoneRendererTests
    {
        [Fact]
        public void Render_UsesPromotedCapRefinedEntryAndDiffsUnchangedObjects()
        {
            var surface = new RecordingSurface();
            var renderer = new ZoneRenderer(surface, new ZoneRenderSettings { MaximumZones = 8 }, "test");
            var items = Enumerable.Range(0, 9)
                .Select(index => new ZoneRenderItem("id-" + index, index % 2 == 0 ? "supply" : "demand", "H1", 100 + index, 102 + index, 100.5 + index, 101 + index, Utc(10), 100 - index))
                .ToArray();

            renderer.Render(items, Utc(12), "ready");

            Assert.Equal(8, surface.Rectangles.Count(rectangle => rectangle.Name.EndsWith(":struct", StringComparison.Ordinal)));
            Assert.Equal(8, surface.Rectangles.Count(rectangle => rectangle.Name.EndsWith(":entry", StringComparison.Ordinal)));
            Assert.Contains(surface.Rectangles, rectangle => rectangle.Name.EndsWith(":struct", StringComparison.Ordinal) && !rectangle.Filled);
            Assert.Contains(surface.Rectangles, rectangle => rectangle.Name.EndsWith(":entry", StringComparison.Ordinal) && rectangle.Filled);

            var rectangleCount = surface.Rectangles.Count;
            var textCount = surface.Texts.Count;
            renderer.Render(items, Utc(12), "ready");
            Assert.Equal(rectangleCount, surface.Rectangles.Count);
            Assert.Equal(textCount, surface.Texts.Count);
        }

        [Fact]
        public void Render_DisplayCapPreservesCanonicalPromotionOrder()
        {
            var surface = new RecordingSurface();
            var renderer = new ZoneRenderer(surface, new ZoneRenderSettings { MaximumZones = 1 }, "test");
            var canonicalFirst = new ZoneRenderItem("canonical-first", "supply", "H1", 100, 102, 100.5, 101, Utc(10), 1);
            var higherQualitySecond = new ZoneRenderItem("higher-quality-second", "demand", "M30", 90, 92, 90.5, 91, Utc(10), 2);

            renderer.Render(new[] { canonicalFirst, higherQualitySecond }, Utc(12), "ready");

            Assert.Contains(surface.Texts, text => text.Name.Contains("Y2Fub25pY2FsLWZpcnN0", StringComparison.Ordinal));
            Assert.DoesNotContain(surface.Texts, text => text.Name.Contains("aGlnaGVyLXF1YWxpdHktc2Vjb25k", StringComparison.Ordinal));
        }

        [Fact]
        public void Render_NumbersEachSideBySpatialPositionAndRemovesObsoleteOwnedObjects()
        {
            var surface = new RecordingSurface();
            var renderer = new ZoneRenderer(surface, new ZoneRenderSettings(), "test");
            var highSupply = new ZoneRenderItem("high", "supply", "H1", 200, 210, 203, 205, Utc(10), 2);
            var lowSupply = new ZoneRenderItem("low", "supply", "M30", 100, 110, 103, 105, Utc(10), 3);

            renderer.Render(new[] { highSupply, lowSupply }, Utc(12), "ready");

            Assert.Contains(surface.Texts, text => text.Text.StartsWith("S2 · H1", StringComparison.Ordinal));
            Assert.Contains(surface.Texts, text => text.Text.StartsWith("S1 · M30", StringComparison.Ordinal));
            renderer.Render(new[] { highSupply }, Utc(12), "ready");
            Assert.Equal(4, surface.Removed.Count);
        }

        [Fact]
        public void Render_RespectsLabelAndStructuralPresentationSettings()
        {
            var surface = new RecordingSurface();
            var renderer = new ZoneRenderer(surface, new ZoneRenderSettings { ShowLabels = false, ShowStructuralBounds = false }, "test");

            renderer.Render(new[] { new ZoneRenderItem("only-entry", "demand", "M30", 100, 110, 103, 106, Utc(10), 1.25) }, Utc(12), "ready");

            Assert.Equal(2, surface.Rectangles.Count);
            Assert.True(surface.Rectangles[0].Filled);
            Assert.Empty(surface.Texts);
        }

        [Fact]
        public void Render_CapsOwnedObjectsAndRemovesInvalidatedZones()
        {
            var surface = new RecordingSurface();
            var renderer = new ZoneRenderer(surface, new ZoneRenderSettings { MaximumZones = 8 }, "owned");
            var promoted = Enumerable.Range(0, 9)
                .Select(index => new ZoneRenderItem("zone-" + index, "demand", "H1", 100 + index, 102 + index, 100.5 + index, 101 + index, Utc(10), index))
                .ToArray();

            renderer.Render(promoted, Utc(12), "ready");

            // At most eight zones, with structure, entry fill, entry edge and label per retained zone.
            Assert.Equal(32, surface.ActiveNames.Count);
            renderer.Render(Array.Empty<ZoneRenderItem>(), Utc(12), "empty");
            Assert.Empty(surface.ActiveNames);
            Assert.Equal(32, surface.Removed.Count);
        }

        [Fact]
        public void Clear_RemovesOnlyTheCallingInstanceObjectsAndPreservesOtherDrawings()
        {
            var surface = new RecordingSurface();
            surface.ActiveNames.Add("unrelated-user-drawing");
            var first = new ZoneRenderer(surface, new ZoneRenderSettings(), "instance-a");
            var second = new ZoneRenderer(surface, new ZoneRenderSettings(), "instance-b");
            var zone = new ZoneRenderItem("shared-zone", "supply", "H1", 100, 102, 100.5, 101, Utc(10), 1);

            first.Render(new[] { zone }, Utc(12), "a");
            second.Render(new[] { zone }, Utc(12), "b");
            first.Clear();

            Assert.Contains("unrelated-user-drawing", surface.ActiveNames);
            Assert.DoesNotContain(surface.ActiveNames, name => name.StartsWith("instance-a:", StringComparison.Ordinal));
            Assert.Contains(surface.ActiveNames, name => name.StartsWith("instance-b:", StringComparison.Ordinal));
            Assert.DoesNotContain(surface.Removed, name => name.StartsWith("instance-b:", StringComparison.Ordinal));
        }

        [Fact]
        public void BadgeLayout_SeparatesCrowdedLabelsAndKeepsThemWithinViewport()
        {
            var targets = new double[] { 3, 4, 5, 550, 551, 599 };
            var positions = BadgeLayout.Arrange(targets, 600, 24);
            Assert.True(positions[0] >= 20);
            Assert.True(positions[^1] <= 544);
            for (var i = 1; i < positions.Length; i++)
                Assert.True(positions[i] - positions[i - 1] >= 24);
            Assert.Equal(new double[] { 3, 4, 5, 550, 551, 599 }, targets);
            Assert.Empty(BadgeLayout.Arrange(Array.Empty<double>(), 600, 24));
        }

        [Fact]
        public void Render_SeparatesStructuralContextFromEntryAndKeepsQualityOptional()
        {
            var surface = new RecordingSurface();
            var renderer = new ZoneRenderer(surface, new ZoneRenderSettings(), "test");
            var zone = new ZoneRenderItem("zone", "supply", "H1", 100, 120, 105, 106, Utc(10), 1.51);
            renderer.Render(new[] { zone }, Utc(12), "ready");
            var structure = surface.Rectangles.Single(r => r.Name.EndsWith(":struct"));
            var edge = surface.Rectangles.Single(r => r.Name.EndsWith(":edge"));
            Assert.True(structure.Color.Alpha < edge.Color.Alpha);
            Assert.Equal(100, structure.Low);
            Assert.Equal(120, structure.High);
            Assert.Equal(105, edge.Low);
            Assert.Equal(106, edge.High);
            Assert.Equal("S1 · H1", surface.Texts.Single().Text);
            Assert.Equal(105.5, surface.Texts.Single().Price);
            var details = new RecordingSurface();
            new ZoneRenderer(details, new ZoneRenderSettings { ShowQuality = true }, "details")
                .Render(new[] { zone }, Utc(12), "ready");
            Assert.Equal("S1 · H1 · Quality 1.51", details.Texts.Single().Text);
        }

        private static DateTime Utc(int hour) => new DateTime(2026, 9, 12, hour, 0, 0, DateTimeKind.Utc);

        private sealed class RecordingSurface : IZoneChartSurface
        {
            public List<RectangleCall> Rectangles { get; } = new List<RectangleCall>();
            public List<TextCall> Texts { get; } = new List<TextCall>();
            public List<string> Removed { get; } = new List<string>();
            public HashSet<string> ActiveNames { get; } = new HashSet<string>(StringComparer.Ordinal);

            public void DrawRectangle(string name, DateTime fromUtc, double low, DateTime toUtc, double high, RenderColor color, int thickness, bool filled)
            {
                Rectangles.Add(new RectangleCall(name, filled, color, low, high));
                ActiveNames.Add(name);
            }

            public void DrawText(string name, string text, DateTime timeUtc, double price, RenderColor color, int fontSize)
            {
                Texts.Add(new TextCall(name, text, price));
                ActiveNames.Add(name);
            }

            public void Remove(string name)
            {
                Removed.Add(name);
                ActiveNames.Remove(name);
            }
            public void SetStatus(string text) { }
        }

        private sealed class RectangleCall
        {
            public RectangleCall(string name, bool filled, RenderColor color, double low, double high) { Name = name; Filled = filled; Color = color; Low = low; High = high; }
            public RenderColor Color { get; }
            public double Low { get; }
            public double High { get; }
            public string Name { get; }
            public bool Filled { get; }
        }

        private sealed class TextCall
        {
            public TextCall(string name, string text, double price) { Name = name; Text = text; Price = price; }
            public double Price { get; }
            public string Name { get; }
            public string Text { get; }
        }
    }
}
