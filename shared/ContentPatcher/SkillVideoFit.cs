namespace CesiumLoader.ContentPatcher
{
    internal static class SkillVideoFit
    {
        internal static void Cover(float width, float height, out float w, out float h)
        {
            float scale = System.Math.Max(width / 16f, height / 9f);
            w = 16f * scale;
            h = 9f * scale;
        }
    }
}
