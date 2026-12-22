// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 Danilo De Simone, Dino Apicella
namespace Concilium;

/// <summary>Strumenti di disegno della lavagna. Le figure viaggiano come normali tratti (elenchi di punti): chi riceve non ha bisogno di nulla di nuovo.</summary>
enum ShapeKind { Free, Line, Arrow, Rect, Ellipse }

static class Shapes
{
    /// <summary>Punti della figura trascinata da a a b (coordinate della lavagna).</summary>
    public static List<PointF> Build(ShapeKind kind, PointF a, PointF b, float width)
    {
        var pts = new List<PointF>();
        switch (kind)
        {
            case ShapeKind.Line:
                pts.Add(a); pts.Add(b);
                break;
            case ShapeKind.Arrow:
            {
                pts.Add(a); pts.Add(b);
                float dx = a.X - b.X, dy = a.Y - b.Y;
                float len = (float)Math.Sqrt(dx * dx + dy * dy);
                if (len < 1f) break;
                float head = Math.Min(len * 0.6f, 18f + width * 3f);
                double ang = Math.Atan2(dy, dx);
                foreach (double off in new[] { 0.45, -0.45 })
                {
                    pts.Add(b);
                    pts.Add(new PointF(b.X + head * (float)Math.Cos(ang + off), b.Y + head * (float)Math.Sin(ang + off)));
                }
                break;
            }
            case ShapeKind.Rect:
                pts.Add(a); pts.Add(new PointF(b.X, a.Y)); pts.Add(b); pts.Add(new PointF(a.X, b.Y)); pts.Add(a);
                break;
            case ShapeKind.Ellipse:
            {
                float cx = (a.X + b.X) / 2, cy = (a.Y + b.Y) / 2, rx = Math.Abs(b.X - a.X) / 2, ry = Math.Abs(b.Y - a.Y) / 2;
                const int n = 48;
                for (int i = 0; i <= n; i++)
                {
                    double t = 2 * Math.PI * i / n;
                    pts.Add(new PointF(cx + rx * (float)Math.Cos(t), cy + ry * (float)Math.Sin(t)));
                }
                break;
            }
        }
        return pts;
    }

    public static bool TooSmall(PointF a, PointF b) => Math.Abs(a.X - b.X) < 3 && Math.Abs(a.Y - b.Y) < 3;
}
