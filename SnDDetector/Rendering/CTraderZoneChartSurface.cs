using System;
using System.Collections.Generic;
using System.Linq;
using cAlgo.API;

namespace SnDDetector.Rendering
{
    internal sealed class CTraderZoneChartSurface : IZoneChartSurface, IDisposable
    {
        private const double LabelRightInset = 2;
        private readonly Chart _chart;
        private readonly Border _status;
        private bool _layoutDirty = true;
        private string _viewport;
        private string _statusMessage = string.Empty;
        private readonly TextBlock _statusText;
        private readonly Dictionary<string, Badge> _badges = new Dictionary<string, Badge>();

        public CTraderZoneChartSurface(Chart chart, bool statusAtTop)
        {
            _chart = chart;
            _statusText = new TextBlock { FontSize = 10, ForegroundColor = Color.Silver, Margin = 8 };
            _status = new Border
            {
                Child = _statusText,
                BackgroundColor = Color.FromArgb(235, 20, 23, 29),
                VerticalAlignment = statusAtTop ? VerticalAlignment.Top : VerticalAlignment.Bottom,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = 12,
                IsVisible = false
            };
            _chart.AddControl(_status);
            _chart.ScrollChanged += OnScroll;
            _chart.ZoomChanged += OnZoom;
            _chart.SizeChanged += OnSize;
        }

        public void DrawRectangle(string name, DateTime fromUtc, double low, DateTime toUtc, double high, RenderColor color, int thickness, bool filled)
        {
            var rectangle = _chart.DrawRectangle(name, fromUtc, low, toUtc, high, ToCTrader(color), Math.Max(1, thickness));
            rectangle.IsFilled = filled;
            rectangle.LineStyle = name.EndsWith(":struct", StringComparison.Ordinal) ? LineStyle.Lines : LineStyle.Solid;
            rectangle.IsInteractive = false;
        }

        public void DrawText(string name, string text, DateTime timeUtc, double price, RenderColor color, int fontSize)
        {
            if (!_badges.TryGetValue(name, out var badge))
            {
                badge = new Badge();
                _badges.Add(name, badge);
                _chart.AddControl(badge.Box);
            }
            _layoutDirty = true;
            badge.Price = price;
            badge.From = timeUtc;
            badge.Color = ToCTrader(color);
            badge.Text.Text = text;
            badge.Text.FontSize = fontSize;
            badge.Text.ForegroundColor = badge.Color;
        }

        public void RefreshLabels()
        {
            var viewport = string.Join("|", _chart.Width, _chart.Height, _chart.TopY, _chart.BottomY, _chart.FirstVisibleBarIndex, _chart.LastVisibleBarIndex);
            if (!_layoutDirty && viewport == _viewport)
                return;
            _layoutDirty = false;
            _viewport = viewport;
            var laneWidth = _badges.Count == 0 ? 100 : Math.Max(100, _badges.Values.Max(b => b.Text.Text.Length * b.Text.FontSize * 0.75 + 16));
            if (_chart.Height <= 100 || _chart.Width <= laneWidth + 40 || _chart.TopY <= _chart.BottomY)
            {
                _statusText.Text = _statusMessage + (_badges.Count > 0 ? " · labels hidden (resize chart)" : string.Empty);
                foreach (var pair in _badges)
                {
                    pair.Value.Box.IsVisible = false;
                    _chart.RemoveObject(pair.Key + ":connector");
                }
                return;
            }
            var visible = _badges.Where(pair => pair.Value.Price >= _chart.BottomY && pair.Value.Price <= _chart.TopY
                && _chart.TimeToX(pair.Value.From) < _chart.Width - laneWidth - LabelRightInset)
                .OrderByDescending(pair => pair.Value.Price).ThenBy(pair => pair.Key, StringComparer.Ordinal).ToArray();
            foreach (var pair in _badges)
            {
                pair.Value.Box.IsVisible = false;
                _chart.RemoveObject(pair.Key + ":connector");
            }
            var height = visible.Length == 0 ? 24 : visible.Max(pair => pair.Value.Text.FontSize) + 12;
            var capacity = Math.Max(0, (int)((_chart.Height - 88) / height));
            var hidden = Math.Max(0, visible.Length - capacity);
            visible = visible.Take(capacity).ToArray();
            _statusText.Text = _statusMessage + (hidden > 0 ? " · " + hidden + " labels hidden (resize chart)" : string.Empty);
            var targets = visible.Select(pair => (_chart.TopY - pair.Value.Price) / (_chart.TopY - _chart.BottomY) * _chart.Height).ToArray();
            var positions = BadgeLayout.Arrange(targets, _chart.Height, height);
            for (var index = 0; index < visible.Length; index++)
            {
                var pair = visible[index];
                var badge = pair.Value;
                badge.Box.IsVisible = true;
                badge.Box.Width = laneWidth;
                badge.Box.Margin = new Thickness(0, positions[index] - height / 2, LabelRightInset, 0);
            }
        }

        public void Remove(string name)
        {
            _layoutDirty = true;
            _chart.RemoveObject(name);
            _chart.RemoveObject(name + ":connector");
            if (_badges.Remove(name, out var badge))
                _chart.RemoveControl(badge.Box);
        }

        public void SetStatus(string text)
        {
            _status.IsVisible = !string.IsNullOrWhiteSpace(text);
            var normal = text != null && text.Contains("promoted zone(s).", StringComparison.Ordinal);
            _statusMessage = normal ? "S&D  ·  " + text.Replace("SnDDetector: ", "").Replace("promoted zone(s).", "zones") : text;
            // Layout is refreshed only when zone content or viewport changes.
            if (_statusText.Text != _statusMessage)
                _layoutDirty = true;
            _statusText.Text = _statusMessage;
            _statusText.ForegroundColor = normal ? Color.Silver : Color.Goldenrod;
            RefreshLabels();
        }

        public void Dispose()
        {
            _chart.ScrollChanged -= OnScroll;
            _chart.ZoomChanged -= OnZoom;
            _chart.SizeChanged -= OnSize;
            foreach (var name in _badges.Keys.ToArray()) Remove(name);
            _chart.RemoveControl(_status);
        }

        private void OnScroll(ChartScrollEventArgs args) => RefreshLabels();
        private void OnZoom(ChartZoomEventArgs args) => RefreshLabels();
        private void OnSize(ChartSizeEventArgs args) => RefreshLabels();
        private static Color ToCTrader(RenderColor color) => Color.FromArgb(color.Alpha, color.Red, color.Green, color.Blue);

        private sealed class Badge
        {
            public readonly TextBlock Text = new TextBlock { Margin = new Thickness(4, 4, 0, 4), TextAlignment = TextAlignment.Right };
            public readonly Border Box;
            public double Price;
            public DateTime From;
            public Color Color;
            public Badge()
            {
                Box = new Border
                {
                    Child = Text,
                    Width = 128,
                    BackgroundColor = Color.Transparent,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Top
                };
            }
        }
    }
}
