using DashClone.Core;
using UnityEngine;

namespace DashClone.Game
{
    /// <summary>
    /// Vẽ một icon người chơi từ snapshot mô phỏng (nội suy giữa tick trước và tick hiện tại).
    /// Góc xoay chỉ là hiệu ứng (GDD 4.2), không ảnh hưởng vật lý.
    /// </summary>
    public sealed class PlayerView
    {
        readonly Transform _root;
        readonly SpriteRenderer _icon;
        readonly SpriteRenderer _glow;
        readonly TrailRenderer _trail;
        readonly SpriteFactory _sprites;
        float _angle;
        FormKind _form = (FormKind)255;
        bool _wasAlive;

        public Vector3 Position => _root.position;

        public PlayerView(Transform parent, SpriteFactory sprites, Material material, Color primary, string name)
        {
            _sprites = sprites;
            _root = new GameObject(name).transform;
            _root.SetParent(parent, false);

            var glowGo = new GameObject("Glow");
            glowGo.transform.SetParent(_root, false);
            glowGo.transform.localScale = Vector3.one * 2.2f;
            _glow = glowGo.AddComponent<SpriteRenderer>();
            _glow.sprite = sprites.Glow;
            _glow.color = primary.WithAlpha(0.35f);
            _glow.sortingOrder = 40;

            var iconGo = new GameObject("Icon");
            iconGo.transform.SetParent(_root, false);
            _icon = iconGo.AddComponent<SpriteRenderer>();
            _icon.color = primary;
            _icon.sortingOrder = 50;

            _trail = _root.gameObject.AddComponent<TrailRenderer>();
            _trail.time = 0.35f;
            _trail.minVertexDistance = 0.05f;
            _trail.widthCurve = new AnimationCurve(new Keyframe(0f, 0.35f), new Keyframe(1f, 0f));
            _trail.startColor = primary.WithAlpha(0.8f);
            _trail.endColor = primary.WithAlpha(0f);
            _trail.sortingOrder = 45;
            _trail.emitting = false;

            if (material != null)
            {
                _icon.sharedMaterial = material;
                _glow.sharedMaterial = material;
                _trail.sharedMaterial = material;
            }
        }

        public void SetVisible(bool visible)
        {
            if (_root.gameObject.activeSelf != visible)
                _root.gameObject.SetActive(visible);
            if (!visible) _trail.Clear();
        }

        /// <summary>Dịch tức thời (hồi sinh, checkpoint): xóa vệt và đặt lại góc.</summary>
        public void Snap(in PlayerState p)
        {
            _root.position = new Vector3(p.X, p.Y, 0f);
            _trail.Clear();
            _angle = 0f;
        }

        public void Render(in PlayerState prev, in PlayerState cur, float alpha, float horizontalSpeed, float dt, PhysicsConfig cfg,
            bool hidden = false, byte trailMode = 0)
        {
            if (!cur.Alive)
            {
                if (_wasAlive) SetVisible(false);
                _wasAlive = false;
                return;
            }
            if (!_wasAlive) { SetVisible(true); Snap(cur); }
            _wasAlive = true;

            // Bước nhảy lớn (teleport, spider) thì không nội suy để khỏi vẽ vệt xuyên tường.
            bool jump = Mathf.Abs(cur.Y - prev.Y) > 1.5f || Mathf.Abs(cur.X - prev.X) > 1.5f;
            float x = jump ? cur.X : Mathf.LerpUnclamped(prev.X, cur.X, alpha);
            float y = jump ? cur.Y : Mathf.LerpUnclamped(prev.Y, cur.Y, alpha);
            _root.position = new Vector3(x, y, 0f);

            if (cur.Form != _form)
            {
                _form = cur.Form;
                _icon.sprite = _sprites.FormSprite(_form);
                _angle = 0f;
            }

            float size = cfg.playerSize * (cur.Mini ? cfg.miniScale : 1f);
            float flipY = cur.Gravity < 0 ? -1f : 1f;
            _icon.transform.localScale = new Vector3(size, size * flipY, 1f);
            _glow.transform.localScale = Vector3.one * (2.2f * size);

            UpdateAngle(cur, horizontalSpeed, dt, cfg);
            _icon.transform.localRotation = Quaternion.Euler(0f, 0f, _angle);

            bool trail = cur.Form == FormKind.Wave || cur.Form == FormKind.Ship || cur.Form == FormKind.Swing || cur.Dashing;
            // Trigger Trail: 1 luôn vẽ vệt, 2 tắt; ẩn icon thì ẩn luôn vệt (root vẫn bật để camera bám theo).
            if (trailMode == 1) trail = true;
            else if (trailMode == 2) trail = false;
            _icon.enabled = !hidden;
            _glow.enabled = !hidden;
            _trail.emitting = trail && !hidden;
            _trail.widthMultiplier = cur.Mini ? 0.5f : 1f;
        }

        void UpdateAngle(in PlayerState p, float speed, float dt, PhysicsConfig cfg)
        {
            float s = p.Gravity;
            switch (p.Form)
            {
                case FormKind.Cube:
                    if (p.OnGround)
                        _angle = Mathf.MoveTowardsAngle(_angle, Mathf.Round(_angle / 90f) * 90f, 900f * dt);
                    else
                        _angle -= cfg.cube.airSpinDegPerSec * dt * s;
                    break;
                case FormKind.Ball:
                    _angle -= speed / (Mathf.PI * cfg.playerSize) * 360f * dt * s;
                    break;
                case FormKind.Ship:
                case FormKind.Swing:
                {
                    float target = Mathf.Atan2(p.VelY, Mathf.Max(1f, speed)) * Mathf.Rad2Deg * (p.Form == FormKind.Swing ? 0.5f : 1f);
                    // VelY là vận tốc thế giới nên mũi tàu bám theo luôn, không nhân s.
                    _angle = Mathf.MoveTowardsAngle(_angle, target, 600f * dt);
                    break;
                }
                case FormKind.Wave:
                {
                    float slope = p.Mini ? cfg.wave.miniSlope : cfg.wave.slope;
                    float deg = Mathf.Atan(slope) * Mathf.Rad2Deg;
                    float target = p.OnGround || p.OnCeiling ? 0f : Mathf.Sign(p.VelY) * deg;
                    _angle = target;
                    break;
                }
                default:
                    _angle = Mathf.MoveTowardsAngle(_angle, 0f, 600f * dt);
                    break;
            }
        }
    }
}
