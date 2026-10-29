using System;
using DashClone.Core;
using UnityEngine;

namespace DashClone.Game
{
    /// <summary>
    /// Phần hình ảnh của trigger (GDD 5.5): Color, Pulse, Alpha, Camera. Mô phỏng chỉ báo trigger nào vừa chạy;
    /// lớp này đọc tham số từ object nguồn và diễn hoạt. Không ảnh hưởng vật lý.
    /// Tham số: Color {channel: 1..999|bg|ground|line|object|3dl|p1|p2|lbg, color, duration}; Pulse {channel | group, color, fadeIn, hold, fadeOut};
    /// Alpha {target, opacity, duration}; Camera {zoom, offsetY, duration}; Camera Offset {offsetX, offsetY, duration};
    /// Camera Static {target, duration, follow, xOnly, yOnly}; Camera Follow {duration}.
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

        /// <summary>Pulse theo group: nháy màu lên object của group (fadeIn → hold → fadeOut).</summary>
        struct GroupPulse
        {
            public int Group;
            public Color Color;
            public float Time, FadeIn, Hold, FadeOut;
        }

        /// <summary>
        /// Trạng thái camera do trigger đặt (zoom, lệch, Static/Follow, kể cả tween đang dở), lưu kèm checkpoint practice.
        /// Không suy lại bằng cách chạy lại trigger: trigger có thể nổ theo x, khi chạm hoặc qua Spawn, thứ tự không dựng lại được.
        /// </summary>
        public struct CameraState
        {
            internal float ZoomFrom, ZoomTo, ZoomTime, ZoomDuration;
            internal float OffXFrom, OffXTo, OffYFrom, OffYTo, OffTime, OffDuration;
            internal float BlendXFrom, BlendXTo, BlendYFrom, BlendYTo, BlendTime, BlendDuration;
            internal float StaticX, StaticY;
            internal int StaticGroup;
            internal bool StaticFollow;
        }

        readonly LevelView _levelView;
        readonly CameraRig _camera;
        readonly float _baseViewWidth;

        BakedLevel _level;
        Rgb[] _colors = new Rgb[0]; // màu của từng trigger, parse sẵn để lúc chơi không cấp phát
        AlphaTween[] _alphas = new AlphaTween[InitialAlphaTweens];
        int _alphaCount;
        GroupPulse[] _pulses = new GroupPulse[InitialAlphaTweens];
        int _pulseCount;
        float _zoomFrom = 1f, _zoomTo = 1f, _zoomTime, _zoomDuration;
        // Lệch camera (Camera Zoom đặt Y, Camera Offset đặt cả X lẫn Y): một tween chung.
        float _offXFrom, _offXTo, _offYFrom, _offYTo, _offTime, _offDuration;
        // Camera Static: trộn từ bám người chơi sang điểm tĩnh, mỗi trục một trọng số.
        float _blendXFrom, _blendXTo, _blendYFrom, _blendYTo, _blendTime, _blendDuration;
        int _staticGroup;
        bool _staticFollow;
        GameSimulation _sim;

        public Color Background { get; private set; }
        public Color Ground { get; private set; }

        public TriggerEffects(LevelView levelView, CameraRig camera)
        {
            _levelView = levelView;
            _camera = camera;
            _baseViewWidth = camera.ViewWidth;
        }

        /// <summary>Về trạng thái đầu level.</summary>
        public void Reset(BakedLevel level, GameSimulation sim = null)
        {
            _level = level;
            _sim = sim;
            if (_colors.Length != level.Count) _colors = new Rgb[level.Count];
            for (int i = 0; i < level.Count; i++)
                if (level.Objects[i].Category == ObjectCategory.Script)
                    _colors[i] = Rgb.Parse(level.Source.Objects[level.Objects[i].SourceIndex].GetString("color", "#FFFFFF"), Rgb.White);
            _levelView.Channels.Reset(level.Source);
            _alphaCount = 0;
            _pulseCount = 0;
            _levelView.ClearPulses();
            for (int i = 0; i < level.Count; i++)
                _levelView.SetAlpha(i, level.Source.Objects[level.Objects[i].SourceIndex].GetFloat("opacity", 1f));
            _zoomFrom = _zoomTo = 1f;
            _zoomDuration = 0f;
            _offXFrom = _offXTo = _offYFrom = _offYTo = 0f;
            _offTime = _offDuration = 0f;
            _blendXFrom = _blendXTo = _blendYFrom = _blendYTo = 0f;
            _blendTime = _blendDuration = 0f;
            _staticGroup = 0;
            _staticFollow = false;
            _camera.ViewWidth = _baseViewWidth;
            _camera.ExtraOffsetX = _camera.ExtraOffsetY = 0f;
            _camera.StaticBlendX = _camera.StaticBlendY = 0f;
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
        public void CatchUp(GameSimulation sim, CameraState? camera = null)
        {
            Reset(sim.Level, sim);
            var xt = sim.Level.XTriggers;
            for (int k = 0; k < xt.Length && sim.Level.Objects[xt[k]].X <= sim.Players[0].X; k++)
                OnTrigger(xt[k], instant: true);
            // Trigger kích hoạt khi chạm: chạy lại những cái đã nổ trước checkpoint.
            var ta = sim.Level.TouchActivated;
            for (int k = 0; k < ta.Length; k++)
                if (sim.IsActivated(0, ta[k])) OnTrigger(ta[k], instant: true);
            // Camera lấy đúng trạng thái lúc đặt checkpoint, đè lên kết quả chạy lại ở trên.
            if (camera.HasValue) RestoreCamera(camera.Value);
            else ApplyCamera();
        }

        /// <summary>Chụp trạng thái camera hiện tại (gọi lúc đặt checkpoint).</summary>
        public CameraState CaptureCamera() => new CameraState
        {
            ZoomFrom = _zoomFrom, ZoomTo = _zoomTo, ZoomTime = _zoomTime, ZoomDuration = _zoomDuration,
            OffXFrom = _offXFrom, OffXTo = _offXTo, OffYFrom = _offYFrom, OffYTo = _offYTo, OffTime = _offTime, OffDuration = _offDuration,
            BlendXFrom = _blendXFrom, BlendXTo = _blendXTo, BlendYFrom = _blendYFrom, BlendYTo = _blendYTo,
            BlendTime = _blendTime, BlendDuration = _blendDuration,
            StaticX = _camera.StaticX, StaticY = _camera.StaticY,
            StaticGroup = _staticGroup, StaticFollow = _staticFollow,
        };

        /// <summary>Khôi phục trạng thái camera đã chụp và áp ngay lên camera.</summary>
        public void RestoreCamera(in CameraState s)
        {
            _zoomFrom = s.ZoomFrom; _zoomTo = s.ZoomTo; _zoomTime = s.ZoomTime; _zoomDuration = s.ZoomDuration;
            _offXFrom = s.OffXFrom; _offXTo = s.OffXTo; _offYFrom = s.OffYFrom; _offYTo = s.OffYTo;
            _offTime = s.OffTime; _offDuration = s.OffDuration;
            _blendXFrom = s.BlendXFrom; _blendXTo = s.BlendXTo; _blendYFrom = s.BlendYFrom; _blendYTo = s.BlendYTo;
            _blendTime = s.BlendTime; _blendDuration = s.BlendDuration;
            _camera.StaticX = s.StaticX;
            _camera.StaticY = s.StaticY;
            _staticGroup = s.StaticGroup;
            _staticFollow = s.StaticFollow;
            ApplyCamera();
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
                    int pulseGroup = (int)src.GetFloat("group", 0f);
                    if (pulseGroup > 0)
                    {
                        if (_pulseCount == _pulses.Length) Array.Resize(ref _pulses, _pulses.Length * 2);
                        var pc = _colors[index];
                        _pulses[_pulseCount++] = new GroupPulse
                        {
                            Group = pulseGroup, Color = new Color(pc.R, pc.G, pc.B, 1f),
                            FadeIn = src.GetFloat("fadeIn", 0.05f), Hold = src.GetFloat("hold", 0.05f), FadeOut = src.GetFloat("fadeOut", 0.3f),
                        };
                        break;
                    }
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
                    _zoomTo = Mathf.Clamp(src.GetFloat("zoom", 1f), 0.4f, 3f);
                    _zoomTime = 0f;
                    _zoomDuration = duration;
                    // Thiếu offsetY (Camera Zoom nhập từ GD) thì giữ nguyên lệch Y hiện tại.
                    if (src.HasParam("offsetY")) StartOffset(CurrentOffsetX, src.GetFloat("offsetY", 0f), duration);
                    break;
                case ObjectType.TriggerCameraOffset:
                    StartOffset(src.GetFloat("offsetX", 0f), src.GetFloat("offsetY", 0f), duration);
                    break;
                case ObjectType.TriggerCameraStatic:
                {
                    bool xOnly = src.GetBool("xOnly", false), yOnly = src.GetBool("yOnly", false);
                    _staticGroup = o.TargetGroup;
                    _staticFollow = _staticGroup > 0 && src.GetBool("follow", false);
                    if (_staticGroup > 0 && _sim != null && _level.GroupMembers(_staticGroup).Length > 0)
                        SetStaticPoint(_staticGroup);
                    else
                    {
                        _staticGroup = 0;
                        // Đóng băng tại chỗ camera đang đứng. Lúc hồi sinh (instant) camera chưa biết chỗ cũ nên lấy x theo trigger.
                        _camera.StaticX = instant ? o.X + _camera.ViewWidth / 6f : _camera.CenterX;
                        _camera.StaticY = _camera.CenterY;
                    }
                    StartBlend(yOnly ? CurrentBlendX : 1f, xOnly ? CurrentBlendY : 1f, duration);
                    break;
                }
                case ObjectType.TriggerCameraFollow:
                    _staticGroup = 0;
                    _staticFollow = false;
                    StartBlend(0f, 0f, duration);
                    break;
            }
        }

        void StartOffset(float toX, float toY, float duration)
        {
            _offXFrom = CurrentOffsetX;
            _offYFrom = CurrentOffsetY;
            _offXTo = toX;
            _offYTo = toY;
            _offTime = 0f;
            _offDuration = duration;
        }

        void StartBlend(float toX, float toY, float duration)
        {
            _blendXFrom = CurrentBlendX;
            _blendYFrom = CurrentBlendY;
            _blendXTo = toX;
            _blendYTo = toY;
            _blendTime = 0f;
            _blendDuration = duration;
        }

        /// <summary>Điểm tĩnh = vị trí hiện tại của object đầu tiên trong group (tính cả Move).</summary>
        void SetStaticPoint(int group)
        {
            int m = _level.GroupMembers(group)[0];
            _camera.StaticX = _level.Objects[m].X + _sim.OffsetX(m);
            _camera.StaticY = _level.Objects[m].Y + _sim.OffsetY(m);
        }

        float ZoomT => _zoomDuration <= 0f ? 1f : Mathf.Clamp01(_zoomTime / _zoomDuration);
        float OffT => _offDuration <= 0f ? 1f : Mathf.Clamp01(_offTime / _offDuration);
        float BlendT => _blendDuration <= 0f ? 1f : Mathf.Clamp01(_blendTime / _blendDuration);
        float CurrentZoom => Mathf.Lerp(_zoomFrom, _zoomTo, Smooth(ZoomT));
        float CurrentOffsetX => Mathf.Lerp(_offXFrom, _offXTo, Smooth(OffT));
        float CurrentOffsetY => Mathf.Lerp(_offYFrom, _offYTo, Smooth(OffT));
        float CurrentBlendX => Mathf.Lerp(_blendXFrom, _blendXTo, Smooth(BlendT));
        float CurrentBlendY => Mathf.Lerp(_blendYFrom, _blendYTo, Smooth(BlendT));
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

            w = 0;
            for (int i = 0; i < _pulseCount; i++)
            {
                var p = _pulses[i];
                p.Time += dt;
                float weight;
                if (p.Time < p.FadeIn) weight = p.Time / p.FadeIn;
                else if (p.Time < p.FadeIn + p.Hold) weight = 1f;
                else if (p.Time < p.FadeIn + p.Hold + p.FadeOut) weight = 1f - (p.Time - p.FadeIn - p.Hold) / p.FadeOut;
                else weight = 0f;
                foreach (int m in _level.GroupMembers(p.Group)) _levelView.SetPulse(m, p.Color, weight);
                if (p.Time < p.FadeIn + p.Hold + p.FadeOut) _pulses[w++] = p;
            }
            _pulseCount = w;

            _zoomTime += dt;
            _offTime += dt;
            _blendTime += dt;
            ApplyCamera();
            return changed;
        }

        /// <summary>Đẩy zoom, lệch và trọng số Static hiện tại lên camera.</summary>
        void ApplyCamera()
        {
            _camera.ViewWidth = _baseViewWidth * CurrentZoom;
            _camera.ExtraOffsetX = CurrentOffsetX;
            _camera.ExtraOffsetY = CurrentOffsetY;
            if (_staticFollow && _sim != null && _staticGroup > 0) SetStaticPoint(_staticGroup);
            _camera.StaticBlendX = CurrentBlendX;
            _camera.StaticBlendY = CurrentBlendY;
        }
    }
}
