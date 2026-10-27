using DashClone.Core;
using UnityEngine;

namespace DashClone.Game
{
    /// <summary>
    /// Vẽ hitbox bằng mesh phủ (cờ ShowHitboxes, TECH_PLAN 4).
    /// Đỏ: hazard, xanh dương: solid, xanh lá: trigger, vàng: khối đặc biệt, trắng/lam: người chơi.
    /// </summary>
    public sealed class HitboxView
    {
        readonly OverlayMesh _mesh;
        GameSimulation _sim;
        Camera _camera;
        public bool Enabled;

        static readonly Color SolidColor = new Color(0.3f, 0.6f, 1f, 1f);
        static readonly Color HazardColor = new Color(1f, 0.25f, 0.25f, 1f);
        static readonly Color TriggerColor = new Color(0.3f, 1f, 0.4f, 1f);
        static readonly Color ZoneColor = new Color(1f, 0.9f, 0.2f, 1f);

        public HitboxView(Transform parent, Material material)
        {
            _mesh = new OverlayMesh(parent, material, 90, "Hitboxes");
        }

        public void Bind(GameSimulation sim, Camera camera)
        {
            _sim = sim;
            _camera = camera;
            if (sim == null) _mesh.SetActive(false);
        }

        public void Dispose() => _mesh.Dispose();

        /// <summary>Dựng lại mesh hitbox theo khung nhìn của camera; gọi sau khi camera đã đặt vị trí.</summary>
        public void Render()
        {
            bool show = Enabled && _sim != null && _camera != null;
            _mesh.SetActive(show);
            if (!show) return;
            var cam = _camera;
            _mesh.Clear();

            float minX = cam.transform.position.x - cam.orthographicSize * cam.aspect - 2f;
            float maxX = cam.transform.position.x + cam.orthographicSize * cam.aspect + 2f;
            DrawObjects(_mesh, _sim.Level.Objects, minX, maxX);

            for (int i = 0; i < _sim.PlayerCount; i++)
            {
                var p = _sim.Players[i];
                float h = _sim.HalfSize(p);
                _mesh.Color = Color.white;
                DrawBox(_mesh, Aabb.FromCenter(p.X, p.Y, h, h));
                float inner = p.Form == FormKind.Wave
                    ? h * _sim.Config.wave.hitboxScale
                    : h * _sim.Config.innerHitboxSize / _sim.Config.playerSize;
                _mesh.Color = Color.cyan;
                DrawBox(_mesh, Aabb.FromCenter(p.X, p.Y, inner, inner));
            }
            _mesh.Apply();
        }

        /// <summary>Vẽ hitbox các object có x trong [minX, maxX] vào <paramref name="m"/> (editor dùng lại, F11).</summary>
        public static void DrawObjects(OverlayMesh m, BakedObject[] objs, float minX, float maxX)
        {
            for (int i = 0; i < objs.Length; i++)
            {
                ref readonly var o = ref objs[i];
                if (o.Shape.Bounds.MaxX < minX || o.Shape.Bounds.MinX > maxX || ObjectRegistry.IsDecoration(o.Type))
                    continue;
                if (o.Category == ObjectCategory.Slope)
                {
                    o.Slope.Vertices(out var a, out var b, out var cc);
                    m.Color = SolidColor;
                    m.Line(a.X, a.Y, b.X, b.Y);
                    m.Line(b.X, b.Y, cc.X, cc.Y);
                    m.Line(cc.X, cc.Y, a.X, a.Y);
                    continue;
                }
                m.Color = o.Category switch
                {
                    ObjectCategory.Solid => SolidColor,
                    ObjectCategory.Hazard => HazardColor,
                    ObjectCategory.Trigger => TriggerColor,
                    ObjectCategory.Zone => ZoneColor,
                    _ => Color.gray,
                };
                DrawShape(m, o.Shape);
            }
        }

        static void DrawShape(OverlayMesh m, in Shape s)
        {
            switch (s.Kind)
            {
                case ShapeKind.Box:
                    DrawBox(m, s.Bounds);
                    break;
                case ShapeKind.Circle:
                    const int seg = 20;
                    for (int k = 0; k < seg; k++)
                    {
                        float a0 = k / (float)seg * Mathf.PI * 2f;
                        float a1 = (k + 1) / (float)seg * Mathf.PI * 2f;
                        m.Line(s.CenterX + Mathf.Cos(a0) * s.Radius, s.CenterY + Mathf.Sin(a0) * s.Radius,
                            s.CenterX + Mathf.Cos(a1) * s.Radius, s.CenterY + Mathf.Sin(a1) * s.Radius);
                    }
                    break;
                default:
                {
                    var u = new Vector2(s.Cos, s.Sin) * s.HalfW;
                    var v = new Vector2(-s.Sin, s.Cos) * s.HalfH;
                    var ctr = new Vector2(s.CenterX, s.CenterY);
                    Vector2 p0 = ctr - u - v, p1 = ctr + u - v, p2 = ctr + u + v, p3 = ctr - u + v;
                    m.Line(p0.x, p0.y, p1.x, p1.y);
                    m.Line(p1.x, p1.y, p2.x, p2.y);
                    m.Line(p2.x, p2.y, p3.x, p3.y);
                    m.Line(p3.x, p3.y, p0.x, p0.y);
                    break;
                }
            }
        }

        static void DrawBox(OverlayMesh m, in Aabb b) => m.Rect(b.MinX, b.MinY, b.MaxX, b.MaxY);
    }
}
