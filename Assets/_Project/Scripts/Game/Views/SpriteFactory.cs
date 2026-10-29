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

        // Trang trí kiểu GD (ObjectType 110..132): mỗi loại một sprite đúng tỉ lệ, cao = h/w đơn vị.
        public Sprite DecoSlab { get; }
        public Sprite DecoSlopeWide { get; }
        public Sprite DecoSlopeSmall { get; }
        public Sprite DecoPillar { get; }
        public Sprite DecoPillarTall { get; }
        public Sprite DecoBar { get; }
        public Sprite DecoBeam { get; }
        public Sprite DecoChain { get; }
        public Sprite DecoSpikeTiny { get; }
        public Sprite DecoSpikeLow { get; }
        public Sprite DecoSpikeTall { get; }
        public Sprite DecoDot { get; }
        public Sprite DecoCircleBig { get; }
        public Sprite DecoRingBig { get; }
        public Sprite DecoHalo { get; }
        public Sprite DecoGlowSmall { get; }
        public Sprite DecoGearBig { get; }
        public Sprite DecoGearSmall { get; }
        public Sprite DecoBlockBig { get; }
        public Sprite DecoBlockMini { get; }
        public Sprite DecoSquareBig { get; }
        public Sprite DecoArrowLong { get; }
        public Sprite DecoTriangleBig { get; }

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

            DecoSlab = Load("DecoSlab");
            DecoSlopeWide = Load("DecoSlopeWide");
            DecoSlopeSmall = Load("DecoSlopeSmall");
            DecoPillar = Load("DecoPillar");
            DecoPillarTall = Load("DecoPillarTall");
            DecoBar = Load("DecoBar");
            DecoBeam = Load("DecoBeam");
            DecoChain = Load("DecoChain");
            DecoSpikeTiny = Load("DecoSpikeTiny");
            DecoSpikeLow = Load("DecoSpikeLow");
            DecoSpikeTall = Load("DecoSpikeTall");
            DecoDot = Load("DecoDot");
            DecoCircleBig = Load("DecoCircleBig");
            DecoRingBig = Load("DecoRingBig");
            DecoHalo = Load("DecoHalo");
            DecoGlowSmall = Load("DecoGlowSmall");
            DecoGearBig = Load("DecoGearBig");
            DecoGearSmall = Load("DecoGearSmall");
            DecoBlockBig = Load("DecoBlockBig");
            DecoBlockMini = Load("DecoBlockMini");
            DecoSquareBig = Load("DecoSquareBig");
            DecoArrowLong = Load("DecoArrowLong");
            DecoTriangleBig = Load("DecoTriangleBig");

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
