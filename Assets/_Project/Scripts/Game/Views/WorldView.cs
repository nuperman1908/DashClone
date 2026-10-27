using System.Collections.Generic;
using DashClone.Core;
using UnityEngine;

namespace DashClone.Game
{
    /// <summary>Sàn, trần của vùng chơi, nền parallax và hiệu ứng (vỡ khi chết, vòng sáng pad/orb/portal).</summary>
    public sealed class WorldView
    {
        readonly SpriteFactory _sprites;
        readonly Material _material;
        readonly Transform _root;
        readonly SpriteRenderer _ground;
        readonly SpriteRenderer _groundLine;
        readonly SpriteRenderer _ceiling;
        readonly SpriteRenderer _ceilingLine;
        readonly SpriteRenderer _floorBand;
        readonly SpriteRenderer _floorBandLine;
        readonly List<SpriteRenderer> _bgSquares = new List<SpriteRenderer>();
        readonly List<Vector2> _bgBase = new List<Vector2>();

        const int ParticlePool = 64;
        readonly List<Particle> _particles = new List<Particle>(ParticlePool);
        readonly Stack<SpriteRenderer> _free = new Stack<SpriteRenderer>();

        float _ceilY = float.NaN;
        float _floorY = float.NaN;

        struct Particle
        {
            public SpriteRenderer Sr;
            public Vector2 Vel;
            public float Life;
            public float MaxLife;
            public float Spin;
            public float StartScale;
            public float EndScale;
            public Color Color;
        }

        public WorldView(Transform parent, SpriteFactory sprites, Material material)
        {
            _sprites = sprites;
            _material = material;
            _root = new GameObject("World").transform;
            _root.SetParent(parent, false);

            // Trên mọi object của level (tối đa 30), dưới player (40+).
            const int GroundOrder = 35;
            _ground = Quad("Ground", GroundOrder);
            _groundLine = Quad("GroundLine", GroundOrder + 1);
            _ceiling = Quad("Ceiling", GroundOrder);
            _ceilingLine = Quad("CeilingLine", GroundOrder + 1);
            _floorBand = Quad("FloorBand", GroundOrder);
            _floorBandLine = Quad("FloorBandLine", GroundOrder + 1);

            var rng = new System.Random(3);
            for (int i = 0; i < 14; i++)
            {
                var sr = Quad("Bg", -10);
                sr.sprite = sprites.Block;
                float s = 2f + (float)rng.NextDouble() * 5f;
                sr.transform.localScale = new Vector3(s, s, 1f);
                _bgBase.Add(new Vector2((float)rng.NextDouble() * 60f, (float)rng.NextDouble() * 12f));
                sr.transform.localRotation = Quaternion.Euler(0, 0, (float)rng.NextDouble() * 90f);
                _bgSquares.Add(sr);
            }

            // Tạo sẵn renderer cho hiệu ứng để lúc chơi không phải tạo GameObject.
            for (int i = 0; i < ParticlePool; i++)
            {
                var fx = Quad("Fx", 60);
                fx.gameObject.SetActive(false);
                _free.Push(fx);
            }
        }

        SpriteRenderer Quad(string name, int order)
        {
            var go = new GameObject(name);
            go.transform.SetParent(_root, false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = _sprites.White;
            sr.sortingOrder = order;
            if (_material != null) sr.sharedMaterial = _material;
            return sr;
        }

        public void SetColors(Color background, Color ground)
        {
            _ground.color = ground;
            _ceiling.color = ground;
            _floorBand.color = ground;
            _groundLine.color = Color.white.WithAlpha(0.9f);
            _ceilingLine.color = Color.white.WithAlpha(0.9f);
            _floorBandLine.color = Color.white.WithAlpha(0.9f);
            var bg = Color.Lerp(background, Color.white, 0.25f).WithAlpha(0.07f);
            foreach (var sr in _bgSquares) sr.color = bg;
        }

        /// <summary>Cập nhật vị trí theo camera và vùng chơi của icon chính.</summary>
        public void Render(CameraRig cam, in PlayerState p, float dt, bool instant)
        {
            float cx = cam.Camera.transform.position.x;
            float cy = cam.Camera.transform.position.y;
            float w = cam.HalfWidth * 2f + 4f;
            float h = cam.HalfHeight * 2f + 4f;

            Band(_ground, _groundLine, cx, w, 0f, -30f);

            float targetCeil = p.HasCorridor ? p.CorridorTop : float.NaN;
            float targetFloor = p.HasCorridor && p.CorridorBottom > 0f ? p.CorridorBottom : float.NaN;
            _ceilY = Approach(_ceilY, targetCeil, cy + h, dt, instant);
            _floorY = Approach(_floorY, targetFloor, cy - h, dt, instant);

            Toggle(_ceiling, _ceilingLine, !float.IsNaN(_ceilY));
            if (!float.IsNaN(_ceilY)) Band(_ceiling, _ceilingLine, cx, w, _ceilY, _ceilY + 30f);
            Toggle(_floorBand, _floorBandLine, !float.IsNaN(_floorY));
            if (!float.IsNaN(_floorY)) Band(_floorBand, _floorBandLine, cx, w, _floorY, _floorY - 30f);

            // Nền parallax: trôi chậm theo camera, lặp mỗi 60 block.
            for (int i = 0; i < _bgSquares.Count; i++)
            {
                var b = _bgBase[i];
                float x = cx + Mathf.Repeat(b.x - cx * 0.1f, 60f) - 30f;
                _bgSquares[i].transform.localPosition = new Vector3(x, cy * 0.8f + b.y - 5f, 0f);
            }

            UpdateParticles(dt);
        }

        static float Approach(float current, float target, float offscreen, float dt, bool instant)
        {
            if (instant) return target;
            if (float.IsNaN(target))
            {
                if (float.IsNaN(current)) return float.NaN;
                // Trượt ra khỏi màn hình rồi tắt.
                float next = Mathf.MoveTowards(current, offscreen, 40f * dt);
                return Mathf.Abs(next - offscreen) < 0.01f ? float.NaN : next;
            }
            if (float.IsNaN(current)) current = offscreen;
            return Mathf.MoveTowards(current, target, 40f * dt);
        }

        static void Toggle(SpriteRenderer a, SpriteRenderer b, bool on)
        {
            if (a.enabled != on) { a.enabled = on; b.enabled = on; }
        }

        static void Band(SpriteRenderer fill, SpriteRenderer line, float cx, float width, float edge, float far)
        {
            float lo = Mathf.Min(edge, far);
            float hi = Mathf.Max(edge, far);
            fill.transform.localPosition = new Vector3(cx, (lo + hi) * 0.5f, 0f);
            fill.transform.localScale = new Vector3(width, hi - lo, 1f);
            line.transform.localPosition = new Vector3(cx, edge, 0f);
            line.transform.localScale = new Vector3(width, 0.06f, 1f);
        }

        // ------------------------------------------------------------ Hiệu ứng

        public void DeathBurst(Vector2 pos, Color color)
        {
            for (int i = 0; i < 18; i++)
            {
                float a = i / 18f * Mathf.PI * 2f + Random.value * 0.3f;
                float sp = 4f + Random.value * 8f;
                Spawn(_sprites.White, pos, new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * sp, 0.6f + Random.value * 0.3f,
                    0.25f, 0.05f, color, Random.Range(-720f, 720f));
            }
            Spawn(_sprites.Ring, pos, Vector2.zero, 0.35f, 0.5f, 4f, Color.white, 0f);
        }

        public void Pulse(Vector2 pos, Color color, float size = 2.5f)
            => Spawn(_sprites.Ring, pos, Vector2.zero, 0.3f, 0.6f, size, color, 0f);

        void Spawn(Sprite sprite, Vector2 pos, Vector2 vel, float life, float s0, float s1, Color c, float spin)
        {
            var sr = _free.Count > 0 ? _free.Pop() : Quad("Fx", 60);
            sr.gameObject.SetActive(true);
            sr.sprite = sprite;
            sr.color = c;
            sr.transform.localPosition = pos;
            sr.transform.localScale = Vector3.one * s0;
            _particles.Add(new Particle { Sr = sr, Vel = vel, Life = life, MaxLife = life, Spin = spin, StartScale = s0, EndScale = s1, Color = c });
        }

        void UpdateParticles(float dt)
        {
            for (int i = _particles.Count - 1; i >= 0; i--)
            {
                var p = _particles[i];
                p.Life -= dt;
                if (p.Life <= 0f)
                {
                    p.Sr.gameObject.SetActive(false);
                    _free.Push(p.Sr);
                    _particles.RemoveAt(i);
                    continue;
                }
                float k = 1f - p.Life / p.MaxLife;
                var t = p.Sr.transform;
                t.localPosition += (Vector3)(p.Vel * dt);
                t.localRotation *= Quaternion.Euler(0, 0, p.Spin * dt);
                t.localScale = Vector3.one * Mathf.Lerp(p.StartScale, p.EndScale, k);
                p.Sr.color = p.Color.WithAlpha(p.Color.a * (1f - k));
                p.Vel *= 1f - 2f * dt;
                _particles[i] = p;
            }
        }

        public void ClearEffects()
        {
            foreach (var p in _particles)
            {
                p.Sr.gameObject.SetActive(false);
                _free.Push(p.Sr);
            }
            _particles.Clear();
        }
    }
}
