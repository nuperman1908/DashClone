using System;
using DashClone.Core;
using UnityEngine;

namespace DashClone.Game
{
    /// <summary>
    /// Phần hình ảnh của trigger (GDD 5.5): Color, Pulse, Alpha, Camera. Mô phỏng chỉ báo trigger nào vừa chạy;
    /// lớp này đọc tham số từ object nguồn và diễn hoạt. Không ảnh hưởng vật lý.
    /// Tham số: Color {channel: 1..999|bg|ground|line|object, color, duration}; Pulse {channel, color, fadeIn, hold, fadeOut};
    /// Alpha {target, opacity, duration}; Camera {zoom, offsetY, duration}.
    /// Màu chạy theo kênh trong <see cref="LevelView.Channels"/>; nền và sàn chỉ là hai kênh đặc biệt bg và ground.
    /// </summary>
    public sealed class TriggerEffects
    {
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
        Rgb[] _colors = new Rgb[0]; // màu của từng trigger, parse sẵn để lúc chơi không cấp phát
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
            if (_colors.Length != level.Count) _colors = new Rgb[level.Count];
            for (int i = 0; i < level.Count; i++)
                if (level.Objects[i].Category == ObjectCategory.Script)
                    _colors[i] = Rgb.Parse(level.Source.Objects[level.Objects[i].SourceIndex].GetString("color", "#FFFFFF"), Rgb.White);
            _levelView.Channels.Reset(level.Source);
            _alphaCount = 0;
            for (int i = 0; i < level.Count; i++)
                _levelView.SetAlpha(i, level.Source.Objects[level.Objects[i].SourceIndex].GetFloat("opacity", 1f));
            _zoomFrom = _zoomTo = 1f;
            _zoomDuration = 0f;
            _offFrom = _offTo = 0f;
            _camera.ViewWidth = _baseViewWidth;
            _camera.ExtraOffsetY = 0f;
            _camera.ShakeX = _camera.ShakeY = 0f;
            Background = ChannelColor(ColorChannel.Bg, level.Source.BackgroundColor);
            Ground = ChannelColor(ColorChannel.Ground, level.Source.GroundColor);
        }

        Color ChannelColor(int channel, string fallbackHex)
        {
            var c = _levelView.Channels.GetChannel(channel, Rgb.Parse(fallbackHex, Rgb.White));
            return new Color(c.R, c.G, c.B, 1f);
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
                    _levelView.Channels.Apply(ColorChannel.Read(src, ColorChannel.Bg), _colors[index], duration);
                    break;
                }
                case ObjectType.TriggerPulse:
                {
                    if (instant) break; // nhịp sáng đã qua thì bỏ
                    _levelView.Channels.Pulse(ColorChannel.Read(src, ColorChannel.Bg), _colors[index],
                        src.GetFloat("fadeIn", 0.05f), src.GetFloat("hold", 0.05f), src.GetFloat("fadeOut", 0.3f));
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
            _levelView.Channels.Advance(dt);

            var bg = ChannelColor(ColorChannel.Bg, _level.Source.BackgroundColor);
            var ground = ChannelColor(ColorChannel.Ground, _level.Source.GroundColor);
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
