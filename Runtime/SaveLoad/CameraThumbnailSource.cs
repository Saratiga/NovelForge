using System;
using UnityEngine;

namespace NovelForge.Runtime
{
    // Renders the stage camera into a small texture and encodes it as JPEG. The interface sits on an overlay canvas,
    // so it is not in the picture, and the capture is synchronous: it works on pause, before a choice and with the
    // menu open.
    public class CameraThumbnailSource : ISaveThumbnailSource
    {
        public const int JpegQuality = 75;

        private readonly Camera _camera;
        private readonly int _width;
        private readonly Func<IDisposable> _holdStage;

        // holdStage, when given, runs around the render: what it returns is disposed right after the picture is taken.
        public CameraThumbnailSource(Camera camera, int width = 320, Func<IDisposable> holdStage = null)
        {
            _camera = camera;
            _width = width;
            _holdStage = holdStage;
        }

        // The screen's aspect ratio, so a 20:9 phone is not cropped; 16:9 when the screen size is unknown.
        public static int HeightFor(int width, int screenWidth, int screenHeight) =>
            screenWidth > 0 && screenHeight > 0
                ? Mathf.Max(1, Mathf.RoundToInt(width * (float)screenHeight / screenWidth))
                : Mathf.RoundToInt(width * 9f / 16f);

        public byte[] Capture()
        {
            if (_camera == null)
            {
                Debug.LogError("NovelForge: no camera for the save thumbnail — saving without a picture.");
                return null;
            }

            int height = HeightFor(_width, Screen.width, Screen.height);
            RenderTexture previousTarget = _camera.targetTexture;
            RenderTexture previousActive = RenderTexture.active;
            RenderTexture target = RenderTexture.GetTemporary(_width, height, 24);
            Texture2D picture = null;
            try
            {
                _camera.targetTexture = target;
                using (_holdStage?.Invoke())
                    _camera.Render();
                RenderTexture.active = target;
                picture = new Texture2D(_width, height, TextureFormat.RGB24, false);
                picture.ReadPixels(new Rect(0, 0, _width, height), 0, 0);
                picture.Apply();
                return picture.EncodeToJPG(JpegQuality);
            }
            catch (Exception e)
            {
                Debug.LogError($"NovelForge: could not capture a save thumbnail — {e.Message}");
                return null;
            }
            finally
            {
                _camera.targetTexture = previousTarget;
                RenderTexture.active = previousActive;
                RenderTexture.ReleaseTemporary(target);
                if (picture != null)
                    UnityEngine.Object.DestroyImmediate(picture);
            }
        }
    }
}
