using NUnit.Framework;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using VF.Utils;

namespace VF.Tests {
    internal class Texture2DExtensionsTest {
        [Test]
        public void ResizingReadableIconIncludesPendingPixelEdits() {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("Requires a graphics device.");
            var source = new Texture2D(8, 8, TextureFormat.RGBA32, false);
            var readback = new Texture2D(4, 4);
            Texture2D resized = null;
            try {
                source.SetPixels(Enumerable.Repeat(Color.red, 64).ToArray());
                source.Apply();
                source.SetPixels(Enumerable.Repeat(Color.blue, 64).ToArray());
                resized = source.Optimize(forceCompression: false, maxSize: 4);
                readback.ReadPixelsFrom(resized, RenderTextureReadWrite.Linear);
                Assert.That(readback.GetPixel(0, 0).b, Is.GreaterThan(0.9f));
            } finally {
                Object.DestroyImmediate(resized);
                Object.DestroyImmediate(readback);
                Object.DestroyImmediate(source);
            }
        }

        [Test]
        public void PixelReadbackRestoresActiveRenderTarget() {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("Requires a graphics device.");
            var previous = RenderTexture.active;
            var target = RenderTexture.GetTemporary(8, 8);
            var destination = new Texture2D(4, 4);
            try {
                RenderTexture.active = target;
                destination.ReadPixelsFrom(Texture2D.whiteTexture, RenderTextureReadWrite.Linear);
                Assert.That(RenderTexture.active, Is.EqualTo(target));
                Assert.That(destination.GetPixel(0, 0), Is.EqualTo(Color.white));
            } finally {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
                Object.DestroyImmediate(destination);
            }
        }
    }
}
