using NUnit.Framework;
using UnityEngine;
using VF.Builder;
using VF.Service;
using VRC.SDK3.Avatars.Components;

namespace VF.Tests {
    public class FixMipmapStreamingServiceTest {
        [TestCase(false)]
        [TestCase(true)]
        public void ChecksUnsavedTexturesOnTheRenderer(bool mipmaps) {
            var avatar = new GameObject("Avatar");
            var original = new Material(Shader.Find("Standard"));
            var texture = new Texture2D(16, 16, TextureFormat.RGBA32, mipmaps);
            Material output = null;
            Texture outputTexture = null;
            try {
                original.SetTexture("_MainTex", texture);
                var renderer = avatar.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = original;
                var descriptor = avatar.AddComponent<VRCAvatarDescriptor>();
                VRCFuryInjectorBuilder.GetInjector(descriptor).GetService<FixMipmapStreamingService>().Apply();

                output = renderer.sharedMaterial;
                outputTexture = output.GetTexture("_MainTex");
                Assert.That(output != original, Is.EqualTo(mipmaps));
                Assert.That(outputTexture != texture, Is.EqualTo(mipmaps));
                Assert.That(((Texture2D)outputTexture).streamingMipmaps, Is.EqualTo(mipmaps));
                Assert.That(original.GetTexture("_MainTex"), Is.EqualTo(texture));
                Assert.That(texture.streamingMipmaps, Is.False);
            } finally {
                Object.DestroyImmediate(avatar);
                if (output != null && output != original) Object.DestroyImmediate(output);
                if (outputTexture != null && outputTexture != texture) Object.DestroyImmediate(outputTexture);
                Object.DestroyImmediate(original);
                Object.DestroyImmediate(texture);
            }
        }
    }
}
