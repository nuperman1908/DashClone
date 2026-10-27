using System;
using DashClone.Core;
using UnityEngine;

namespace DashClone.Game
{
    /// <summary>
    /// Phần hình ảnh của trigger (GDD 5.5): Color, Pulse, Alpha, Camera. Mô phỏng chỉ báo trigger nào vừa chạy;
    /// lớp này đọc tham số từ object nguồn và diễn hoạt. Không ảnh hưởng vật lý.
    /// Tham số: Color {channel: bg|ground, color, duration}; Pulse {channel, color, fadeIn, hold, fadeOut};
    /// Alpha {target, opacity, duration}; Camera {zoom, offsetY, duration}.
    /// </summary>
    public sealed class TriggerEffects
    {
        struct ColorTween
        {
            public Color From, To;
            public float Time, Duration;
            public Color Value => Duration <= 0f ? To : Color.Lerp(From, To, Mathf.Clamp01(Time / Duration));
        }

        struct PulseState
        {
            public Color Color;
            public float Time, FadeIn, Hold, FadeOut;
            public bool Active;

            public float Weight
            {
                get
                {
                    if (!Active) return 0f;
                    if (Time < FadeIn) return FadeIn <= 0f ? 1f : Time / FadeIn;
                    if (Time < FadeIn + Hold) return 1f;
                    float t = Time - FadeIn - Hold;
                    return FadeOut <= 0f ? 0f : Mathf.Clamp01(1f - t / FadeOut);
                }
            }
        }

        /// <summary>Sức chứa ban đầu, không phải giới hạn: đầy thì nới gấp đôi.</summary>
        const int InitialAlphaTweens = 32;

        struct AlphaTween
        {
            public int Group;
            public float From, To, Time, Duration;
        }

        readonly LevelView _levelView;
        readonly CameraRig _camera;
        readonly float _baseViewWidth;

        BakedLevel _level;
        Color[] _colors = new Color[0]; // màu của từng trigger, parse sẵn để lúc chơi không cấp phát
        Color _baseBg, _baseGround;
        ColorTween _bg, _ground;
        PulseState _pulseBg, _pulseGround;
        AlphaTween[] _alphas = new AlphaTween[InitialAlphaTweens];
        int _alphaCount;
        float _zoomFrom = 1f, _zoomTo = 1f, _zoomTime, _zoomDuration;
        float _offFrom, _offTo;

        public Color Background { get; private set; }
        public Color Ground { get; private set; }

        public TriggerEffects(LevelView levelView, CameraRig camera)
        {
            _levelView = levelView;
            _camera = camera;
            _baseViewWidth = camera.ViewWidth;
        }

        /// <summary>Về trạng thái đầu level.</summary>
        public void Reset(BakedLevel level)
        {
            _level = level;
            if (_colors.Length != level.Count) _colors = new Color[level.Count];
            for (int i = 0; i < level.Count; i++)
                if (level.Objects[i].Category == ObjectCategory.Script)
                    _colors[i] = Palette.Hex(level.Source.Objects[level.Objects[i].SourceIndex].GetString("color", "#FFFFFF"));
            _baseBg = Palette.Hex(level.Source.BackgroundColor);
            _baseGround = Palette.Hex(level.Source.GroundColor);
            _bg = new ColorTween { From = _baseBg, To = _baseBg };
            _ground = new ColorTween { From = _baseGround, To = _baseGround };
            _pulseBg = default;
            _pulseGround = default;
            _alphaCount = 0;
            for (int i = 0; i < level.Count; i++)
                _levelView.SetAlpha(i, level.Source.Objects[level.Objects[i].SourceIndex].GetFloat("opacity", 1f));
            _zoomFrom = _zoomTo = 1f;
            _zoomDuration = 0f;
            _offFrom = _offTo = 0f;
            _camera.ViewWidth = _baseViewWidth;
            _camera.ExtraOffsetY = 0f;
            Background = _baseBg;
            Ground = _baseGround;
        }

        /// <summary>
        /// Sau khi hồi sinh tại checkpoint: áp ngay trạng thái cuối của mọi trigger x đã đi qua,
        /// để màu và camera khớp với chỗ đang đứng.
        /// </summary>
        public void CatchUp(GameSimulation sim)
        {
            Reset(sim.Level);
            var xt = sim.Level.XTriggers;
            for (int k = 0; k < xt.Length && sim.Level.Objects[xt[k]].X <= sim.Players[0].X; k++)
                OnTrigger(xt[k], instant: true);
        }

        public void OnTrigger(int index, bool instant = false)
        {
            if (_level == null) return;
            ref readonly var o = ref _level.Objects[index];
            var src = _level.Source.Objects[o.SourceIndex];
            float duration = instant ? 0f : o.Duration;
            switch (o.Type)
            {
                case ObjectType.TriggerColor:
                {
                    var target = _colors[index];
                    if (src.GetString("channel", "bg") == "ground")
                        _ground = new ColorTween { From = _ground.Value, To = target, Duration = duration };
                    else
                        _bg = new ColorTween { From = _bg.Value, To = target, Duration = duration };
                    break;
                }
                case ObjectType.TriggerPulse:
                {
                    if (instant) break; // nhịp sáng đã qua thì bỏ
                    var p = new PulseState
                    {
                        Active = true,
                        Color = _colors[index],
                        FadeIn = src.GetFloat("fadeIn", 0.05f),
                        Hold = src.GetFloat("hold", 0.05f),
                        FadeOut = src.GetFloat("fadeOut", 0.3f),
                    };
                    if (src.GetString("channel", "bg") == "ground") _pulseGround = p;
                    else _pulseBg = p;
                    break;
                }
                case ObjectType.TriggerAlpha:
                {
                    float to = Mathf.Clamp01(src.GetFloat("opacity", 1f));
                    var members = _level.GroupMembers(o.TargetGroup);
                    float from = members.Length > 0 ? _levelView.GetAlpha(members[0]) : 1f;
                    if (duration <= 0f)
                    {
                        foreach (int m in members) _levelView.SetAlpha(m, to);
                    }
                    else
                    {
                        if (_alphaCount == _alphas.Length) Array.Resize(ref _alphas, _alphas.Length * 2);
                        _alphas[_alphaCount++] = new AlphaTween { Group = o.TargetGroup, From = from, To = to, Duration = duration };
                    }
                    break;
                }
                case ObjectType.TriggerCamera:
                    _zoomFrom = CurrentZoom;
                    _offFrom = CurrentOffset;
                    _zoomTo = Mathf.Clamp(src.GetFloat("zoom", 1f), 0.4f, 3f);
                    _offTo = src.GetFloat("offsetY", 0f);
                    _zoomTime = 0f;
                    _zoomDuration = duration;
                    break;
            }
        }

        float CameraT => _zoomDuration <= 0f ? 1f : Mathf.Clamp01(_zoomTime / _zoomDuration);
        float CurrentZoom => Mathf.Lerp(_zoomFrom, _zoomTo, Smooth(CameraT));
        float CurrentOffset => Mathf.Lerp(_offFrom, _offTo, Smooth(CameraT));
        static float Smooth(float t) => t * t * (3f - 2f * t);

        /// <summary>Tiến thời gian hiệu ứng và áp lên camera, nền, object. Trả true nếu màu nền/sàn đổi.</summary>
        public bool Update(float dt)
        {
            if (_level == null) return false;
            _bg.Time += dt;
            _ground.Time += dt;
            if (_pulseBg.Active) { _pulseBg.Time += dt; if (_pulseBg.Weight <= 0f && _pulseBg.Time > _pulseBg.FadeIn) _pulseBg.Active = false; }
            if (_pulseGround.Active) { _pulseGround.Time += dt; if (_pulseGround.Weight <= 0f && _pulseGround.Time > _pulseGround.FadeIn) _pulseGround.Active = false; }

            var bg = Color.Lerp(_bg.Value, _pulseBg.Color, _pulseBg.Weight);
            var ground = Color.Lerp(_ground.Value, _pulseGround.Color, _pulseGround.Weight);
            bool changed = bg != Background || ground != Ground;
            Background = bg;
            Ground = ground;

            int w = 0;
            for (int i = 0; i < _alphaCount; i++)
            {
                var a = _alphas[i];
                a.Time += dt;
                float t = Mathf.Clamp01(a.Time / a.Duration);
                float v = Mathf.Lerp(a.From, a.To, t);
                foreach (int m in _level.GroupMembers(a.Group)) _levelView.SetAlpha(m, v);
                if (t < 1f) _alphas[w++] = a;
            }
            _alphaCount = w;

            _zoomTime += dt;
            _camera.ViewWidth = _baseViewWidth * CurrentZoom;
            _camera.ExtraOffsetY = CurrentOffset;
            return changed;
        }
    }
}
