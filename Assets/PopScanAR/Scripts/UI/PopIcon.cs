using UnityEngine;
using UnityEngine.UIElements;

namespace PopScanAR.UI
{
    /// <summary>
    /// Stroke icons drawn with Painter2D so they stay crisp at any size and take the element's text colour.
    /// UXML: &lt;PopScanAR.UI.PopIcon icon="home" /&gt;. Icons: home, scan, star, close, lock, bolt, check, pause, back.
    /// </summary>
    [UxmlElement]
    public partial class PopIcon : VisualElement
    {
        string icon = "home";

        [UxmlAttribute]
        public string Icon
        {
            get => icon;
            set { icon = value; MarkDirtyRepaint(); }
        }

        public PopIcon()
        {
            pickingMode = PickingMode.Ignore;
            AddToClassList("pop-icon");
            generateVisualContent += Draw;
            // Redraw when the colour changes (e.g. nav item becomes active).
            RegisterCallback<CustomStyleResolvedEvent>(_ => MarkDirtyRepaint());
        }

        public PopIcon(string icon) : this() => Icon = icon;

        void Draw(MeshGenerationContext ctx)
        {
            var r = contentRect;
            if (r.width <= 0f || r.height <= 0f) return;
            var p = ctx.painter2D;
            var s = Mathf.Min(r.width, r.height) / 24f; // icons are designed on a 24-unit grid
            var o = new Vector2(r.x + (r.width - 24f * s) / 2f, r.y + (r.height - 24f * s) / 2f);
            Vector2 P(float x, float y) => o + new Vector2(x * s, y * s);

            p.strokeColor = resolvedStyle.color;
            p.fillColor = resolvedStyle.color;
            p.lineWidth = 2.4f * s;
            p.lineCap = LineCap.Round;
            p.lineJoin = LineJoin.Round;

            switch (icon)
            {
                case "home":
                    p.BeginPath();
                    p.MoveTo(P(4, 11)); p.LineTo(P(12, 4)); p.LineTo(P(20, 11)); p.LineTo(P(20, 20));
                    p.LineTo(P(15, 20)); p.LineTo(P(15, 14)); p.LineTo(P(9, 14)); p.LineTo(P(9, 20));
                    p.LineTo(P(4, 20)); p.ClosePath();
                    p.Stroke();
                    break;

                case "scan":
                    Corner(p, P(4, 8), P(4, 4), P(8, 4));
                    Corner(p, P(16, 4), P(20, 4), P(20, 8));
                    Corner(p, P(20, 16), P(20, 20), P(16, 20));
                    Corner(p, P(8, 20), P(4, 20), P(4, 16));
                    p.BeginPath(); p.Arc(P(12, 12), 3f * s, 0f, 360f); p.Stroke();
                    break;

                case "star":
                    p.BeginPath();
                    for (int i = 0; i < 10; i++)
                    {
                        var a = Mathf.Deg2Rad * (-90f + i * 36f);
                        var rad = (i % 2 == 0 ? 9f : 4f);
                        var pt = P(12 + Mathf.Cos(a) * rad, 12.5f + Mathf.Sin(a) * rad);
                        if (i == 0) p.MoveTo(pt); else p.LineTo(pt);
                    }
                    p.ClosePath();
                    p.Stroke();
                    break;

                case "close":
                    Line(p, P(6, 6), P(18, 18));
                    Line(p, P(18, 6), P(6, 18));
                    break;

                case "back":
                    p.BeginPath(); p.MoveTo(P(15, 5)); p.LineTo(P(8, 12)); p.LineTo(P(15, 19)); p.Stroke();
                    break;

                case "check":
                    p.BeginPath(); p.MoveTo(P(5, 12.5f)); p.LineTo(P(10, 17.5f)); p.LineTo(P(19, 7)); p.Stroke();
                    break;

                case "lock":
                    p.BeginPath();
                    p.MoveTo(P(5, 11)); p.LineTo(P(19, 11)); p.LineTo(P(19, 21)); p.LineTo(P(5, 21)); p.ClosePath();
                    p.Stroke();
                    p.BeginPath(); p.MoveTo(P(8, 11)); p.LineTo(P(8, 7)); p.Arc(P(12, 7), 4f * s, 180f, 360f); p.LineTo(P(16, 11)); p.Stroke();
                    break;

                case "bolt":
                    p.BeginPath();
                    p.MoveTo(P(13, 3)); p.LineTo(P(5, 14)); p.LineTo(P(11, 14)); p.LineTo(P(10, 21)); p.LineTo(P(18, 10));
                    p.LineTo(P(12, 10)); p.ClosePath();
                    p.Stroke();
                    break;

                case "pause":
                    p.BeginPath(); p.MoveTo(P(8, 5)); p.LineTo(P(8, 19)); p.Stroke();
                    p.BeginPath(); p.MoveTo(P(16, 5)); p.LineTo(P(16, 19)); p.Stroke();
                    break;
            }
        }

        static void Line(Painter2D p, Vector2 a, Vector2 b)
        {
            p.BeginPath(); p.MoveTo(a); p.LineTo(b); p.Stroke();
        }

        static void Corner(Painter2D p, Vector2 a, Vector2 b, Vector2 c)
        {
            p.BeginPath(); p.MoveTo(a); p.LineTo(b); p.LineTo(c); p.Stroke();
        }
    }
}
