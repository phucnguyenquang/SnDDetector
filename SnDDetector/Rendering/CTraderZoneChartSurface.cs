using System;
using cAlgo.API;

namespace SnDDetector.Rendering
{
    internal sealed class CTraderZoneChartSurface : IZoneChartSurface
    {
        private readonly ChartArea _chart;
        private readonly string _statusName;

        public CTraderZoneChartSurface(ChartArea chart, string statusName)
        {
            _chart = chart;
            _statusName = statusName;
        }

        public void DrawRectangle(string name, DateTime fromUtc, double low, DateTime toUtc, double high, RenderColor color, int thickness, bool filled)
        {
            var rectangle = _chart.DrawRectangle(name, fromUtc, low, toUtc, high, ToCTrader(color), Math.Max(1, thickness));
            rectangle.IsFilled = filled;
            rectangle.IsInteractive = false;
        }

        public void DrawText(string name, string text, DateTime timeUtc, double price, RenderColor color, int fontSize)
        {
            var chartText = _chart.DrawText(name, text, timeUtc, price, ToCTrader(color));
            chartText.FontSize = Math.Max(6, fontSize);
            chartText.IsBold = true;
            chartText.IsInteractive = false;
        }

        public void Remove(string name) => _chart.RemoveObject(name);

        public void SetStatus(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                _chart.RemoveObject(_statusName);
                return;
            }

            var status = _chart.DrawStaticText(_statusName, text, VerticalAlignment.Top, HorizontalAlignment.Left, Color.Goldenrod);
            status.IsInteractive = false;
        }

        private static Color ToCTrader(RenderColor color) => Color.FromArgb(color.Alpha, color.Red, color.Green, color.Blue);
    }
}
