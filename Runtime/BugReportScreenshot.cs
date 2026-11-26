using UnityEngine;

namespace RubensGames.BugReporting
{
    public static class BugReportScreenshot
    {
        /// <summary>
        /// Screenshot of the game as a texture, scaled down when taller than maxHeight.
        /// Call at the end of a frame (after WaitForEndOfFrame). The caller destroys the texture.
        /// </summary>
        public static Texture2D Capture(int maxHeight)
        {
            Texture2D full = ScreenCapture.CaptureScreenshotAsTexture();
            if (full == null) return null;
            if (maxHeight <= 0 || full.height <= maxHeight) return full;

            int h = maxHeight;
            int w = Mathf.Max(1, Mathf.RoundToInt(full.width * (h / (float)full.height)));
            // scale on the GPU; halve in steps so a big reduction stays sharp
            // the render texture uses the same colour encoding as the capture, so the pixel values pass through unchanged
            var encoding = full.isDataSRGB ? RenderTextureReadWrite.sRGB : RenderTextureReadWrite.Linear;
            RenderTexture current = null;
            Texture source = full;
            int cw = full.width, ch = full.height;
            while (true)
            {
                int nw = Mathf.Max(w, cw / 2), nh = Mathf.Max(h, ch / 2);
                var rt = RenderTexture.GetTemporary(nw, nh, 0, RenderTextureFormat.ARGB32, encoding);
                rt.filterMode = FilterMode.Bilinear;
                Graphics.Blit(source, rt);
                if (current != null) RenderTexture.ReleaseTemporary(current);
                current = rt;
                source = rt;
                cw = nw;
                ch = nh;
                if (cw == w && ch == h) break;
            }

            var previous = RenderTexture.active;
            RenderTexture.active = current;
            var small = new Texture2D(w, h, TextureFormat.RGB24, false);
            small.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            small.Apply(false);
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(current);
            Object.Destroy(full);
            return small;
        }
    }
}
