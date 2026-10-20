using DashClone.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace DashClone.Game
{
    /// <summary>
    /// Vẽ hitbox bằng GL sau khi camera render (cờ ShowHitboxes, TECH_PLAN 4).
    /// Đỏ: hazard, xanh dương: solid, xanh lá: trigger, vàng: khối đặc biệt, trắng/lam: người chơi.
    /// </summary>
    public sealed class HitboxView
    {
        readonly Material _material;
        GameSimulation _sim;
        Camera _camera;
        public bool Enabled;

        static readonly Color SolidColor = new Color(0.3f, 0.6f, 1f, 1f);
        static readonly Color HazardColor = new Color(1f, 0.25f, 0.25f, 1f);
        static readonly Color TriggerColor = new Color(0.3f, 1f, 0.4f, 1f);
        static readonly Color ZoneColor = new Color(1f, 0.9f, 0.2f, 1f);

        public HitboxView(Material material)
        {
            _material = material;
            RenderPipelineManager.endCameraRendering += OnEndCamera;
        }

        public void Bind(GameSimulation sim, Camera camera)
        {
            _sim = sim;
            _camera = camera;
        }

        public void Dispose() => RenderPipelineManager.endCameraRendering -= OnEndCamera;

        void OnEndCamera(ScriptableRenderContext ctx, Camera cam)
        {
            if (!Enabled || _sim == null || cam != _camera || _material == null)
                return;
            _material.SetPass(0);
            GL.PushMatrix();
            GL.LoadProjectionMatrix(cam.projectionMatrix);
            GL.modelview = cam.worldToCameraMatrix;
            GL.Begin(GL.LINES);

            float minX = cam.transform.position.x - cam.orthographicSize * cam.aspect - 2f;
            float maxX = cam.transform.position.x + cam.orthographicSize * cam.aspect + 2f;
            DrawObjects(_sim.Level.Objects, minX, maxX);

            for (int i = 0; i < _sim.PlayerCount; i++)
            {
                var p = _sim.Players[i];
                float h = _sim.HalfSize(p);
                DrawBox(Aabb.FromCenter(p.X, p.Y, h, h), Color.white);
                float inner = p.Form == FormKind.Wave
                    ? h * _sim.Config.wave.hitboxScale
                    : h * _sim.Config.innerHitboxSize / _sim.Config.playerSize;
                DrawBox(Aabb.FromCenter(p.X, p.Y, inner, inner), Color.cyan);
            }
            GL.End();
            GL.PopMatrix();
        }

        /// <summary>Vẽ hitbox các object có x trong [minX, maxX]. Gọi trong GL.Begin(GL.LINES) (editor dùng lại, F11).</summary>
        public static void DrawObjects(BakedObject[] objs, float minX, float maxX)
        {
            for (int i = 0; i < objs.Length; i++)
            {
                ref readonly var o = ref objs[i];
                if (o.Shape.Bounds.MaxX < minX || o.Shape.Bounds.MinX > maxX)
                    continue;
                if (o.Category == ObjectCategory.Slope)
                {
                    o.Slope.Vertices(out var a, out var b, out var cc);
                    GL.Color(SolidColor);
                    Line(new Vector2(a.X, a.Y), new Vector2(b.X, b.Y));
                    Line(new Vector2(b.X, b.Y), new Vector2(cc.X, cc.Y));
                    Line(new Vector2(cc.X, cc.Y), new Vector2(a.X, a.Y));
                    continue;
                }
                Color c = o.Category switch
                {
                    ObjectCategory.Solid => SolidColor,
                    ObjectCategory.Hazard => HazardColor,
                    ObjectCategory.Trigger => TriggerColor,
                    ObjectCategory.Zone => ZoneColor,
                    _ => Color.gray,
                };
                DrawShape(o.Shape, c);
            }
        }

        static void DrawShape(in Shape s, Color c)
        {
            switch (s.Kind)
            {
                case ShapeKind.Box:
                    DrawBox(s.Bounds, c);
                    break;
                case ShapeKind.Circle:
                    GL.Color(c);
                    const int seg = 20;
                    for (int k = 0; k < seg; k++)
                    {
                        float a0 = k / (float)seg * Mathf.PI * 2f;
                        float a1 = (k + 1) / (float)seg * Mathf.PI * 2f;
                        GL.Vertex3(s.CenterX + Mathf.Cos(a0) * s.Radius, s.CenterY + Mathf.Sin(a0) * s.Radius, 0);
                        GL.Vertex3(s.CenterX + Mathf.Cos(a1) * s.Radius, s.CenterY + Mathf.Sin(a1) * s.Radius, 0);
                    }
                    break;
                default:
                {
                    GL.Color(c);
                    var u = new Vector2(s.Cos, s.Sin) * s.HalfW;
                    var v = new Vector2(-s.Sin, s.Cos) * s.HalfH;
                    var ctr = new Vector2(s.CenterX, s.CenterY);
                    Vector2 p0 = ctr - u - v, p1 = ctr + u - v, p2 = ctr + u + v, p3 = ctr - u + v;
                    Line(p0, p1); Line(p1, p2); Line(p2, p3); Line(p3, p0);
                    break;
                }
            }
        }

        static void DrawBox(in Aabb b, Color c)
        {
            GL.Color(c);
            var p0 = new Vector2(b.MinX, b.MinY);
            var p1 = new Vector2(b.MaxX, b.MinY);
            var p2 = new Vector2(b.MaxX, b.MaxY);
            var p3 = new Vector2(b.MinX, b.MaxY);
            Line(p0, p1); Line(p1, p2); Line(p2, p3); Line(p3, p0);
        }

        static void Line(Vector2 a, Vector2 b)
        {
            GL.Vertex3(a.x, a.y, 0f);
            GL.Vertex3(b.x, b.y, 0f);
        }
    }
}
