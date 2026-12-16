using UnityEngine;

namespace PotionLab
{
    /// <summary>粒子用的圆形柔边贴图（避免 Sprites/Default 默认白色方块）。</summary>
    public static class SoftDot
    {
        private static Texture2D texture;

        public static Texture2D Texture
        {
            get
            {
                if (texture != null) return texture;
                const int size = 32;
                texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
                {
                    name = "SoftDot",
                    wrapMode = TextureWrapMode.Clamp
                };
                var px = new Color32[size * size];
                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        float dx = (x + 0.5f) / size * 2f - 1f;
                        float dy = (y + 0.5f) / size * 2f - 1f;
                        float d = Mathf.Sqrt(dx * dx + dy * dy);
                        byte a = (byte)(Mathf.Clamp01(1f - d) * 255f);
                        px[y * size + x] = new Color32(255, 255, 255, a);
                    }
                }
                texture.SetPixels32(px);
                texture.Apply();
                return texture;
            }
        }
    }
}
