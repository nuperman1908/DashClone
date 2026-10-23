using System;
using UnityEngine;

namespace DashClone.Game
{
    /// <summary>
    /// Cấp sprite cho game từ art vẽ tay trong Resources/Sprites (tạo bởi Tools/DrawSprites.ps1).
    /// Mỗi sprite rộng 1 unit = 1 block. Màu trắng để tô bằng SpriteRenderer.color, trừ khi ghi khác.
    /// </summary>
    public sealed class SpriteFactory
    {
        const string Folder = "Sprites/";

        static readonly string[] FormNames = { "Cube", "Ship", "Ball", "Ufo", "Wave", "Robot", "Spider", "Swing" };

        public Sprite White { get; }
        public Sprite Block { get; }
        public Sprite Spike { get; }
        public Sprite Slope { get; }
        public Sprite Saw { get; }
        public Sprite Circle { get; }
        public Sprite Ring { get; }
        public Sprite Portal { get; }
        public Sprite Pad { get; }
        public Sprite Arrow { get; }
        public Sprite Glow { get; }
        public Sprite[] Forms { get; }

        public SpriteFactory()
        {
            White = Load("White");
            Block = Load("Block");
            Spike = Load("Spike");
            Slope = Load("Slope");
            Saw = Load("Saw");
            Circle = Load("Circle");
            Ring = Load("Ring");
            Portal = Load("Portal");
            Pad = Load("Pad");
            Arrow = Load("Arrow");
            Glow = Load("Glow");

            Forms = new Sprite[FormNames.Length];
            for (int i = 0; i < Forms.Length; i++) Forms[i] = Load(FormNames[i]);
        }

        static Sprite Load(string name)
        {
            var s = Resources.Load<Sprite>(Folder + name);
            if (s == null)
                throw new InvalidOperationException(
                    $"Thiếu sprite 'Resources/{Folder}{name}.png'. Chạy Tools/DrawSprites.ps1 để vẽ lại rồi để Unity import.");
            return s;
        }

        public Sprite FormSprite(Core.FormKind form) => Forms[Math.Min((int)form, Forms.Length - 1)];
    }
}
