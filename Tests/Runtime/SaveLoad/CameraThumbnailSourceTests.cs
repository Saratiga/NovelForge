using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace NovelForge.Runtime.Tests
{
    public class CameraThumbnailSourceTests
    {
        private GameObject _camera;
        private GameObject _sprite;

        [TearDown]
        public void TearDown()
        {
            if (_camera != null)
                Object.DestroyImmediate(_camera);
            if (_sprite != null)
                Object.DestroyImmediate(_sprite);
        }

        [Test]
        public void CameraThumbnail_IsJpegOfExpectedWidth()
        {
            _camera = new GameObject("Camera");
            var camera = _camera.AddComponent<Camera>();
            camera.orthographic = true;
            camera.transform.position = new Vector3(0f, 0f, -10f);
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.red;
            RenderTexture before = camera.targetTexture;

            byte[] bytes = new CameraThumbnailSource(camera).Capture();

            Assert.That(bytes, Is.Not.Null);
            Assert.That(bytes[0], Is.EqualTo(0xFF));
            Assert.That(bytes[1], Is.EqualTo(0xD8));
            var texture = new Texture2D(2, 2);
            Assert.That(texture.LoadImage(bytes), Is.True);
            Assert.That(texture.width, Is.EqualTo(320));
            Assert.That(texture.height, Is.EqualTo(CameraThumbnailSource.HeightFor(320, Screen.width, Screen.height)));
            Assert.That(camera.targetTexture, Is.SameAs(before));
            Object.DestroyImmediate(texture);
        }

        // A mid grey shows whether the picture went through a wrong colour conversion, which only a linear project can do.
        [Test]
        public void CameraThumbnail_KeepsTheColourAsTheScreenShowsIt()
        {
            _camera = new GameObject("Camera");
            var camera = _camera.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.5f, 0.5f, 0.5f);

            byte[] bytes = new CameraThumbnailSource(camera).Capture();

            var texture = new Texture2D(2, 2);
            Assert.That(texture.LoadImage(bytes), Is.True);
            Color middle = texture.GetPixel(texture.width / 2, texture.height / 2);
            Object.DestroyImmediate(texture);
            Assert.That(middle.r, Is.EqualTo(0.5f).Within(0.05f));
            Assert.That(middle.g, Is.EqualTo(0.5f).Within(0.05f));
            Assert.That(middle.b, Is.EqualTo(0.5f).Within(0.05f));
        }

        [TestCase(1920, 1080, 180)]
        [TestCase(2400, 1080, 144)]
        [TestCase(0, 0, 180)]
        public void HeightFollowsScreenAspect(int screenWidth, int screenHeight, int expected)
        {
            Assert.That(CameraThumbnailSource.HeightFor(320, screenWidth, screenHeight), Is.EqualTo(expected));
        }

        [Test]
        public void NullCamera_ReturnsNullWithOneError()
        {
            LogAssert.Expect(LogType.Error, new Regex("NovelForge: .*thumbnail"));

            Assert.That(new CameraThumbnailSource(null).Capture(), Is.Null);
        }
    }
}
