#if UNITY_6000_0_67
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.Text;
using VF.Utils;

namespace VF.Tests {
    internal class FixEditorFontAtlasHookTest {
        [TestCase(HideFlags.HideAndDontSave, false)]
        [TestCase(HideFlags.None, true)]
        public void OnlySavesAtlasTexturesForSaveableFonts(HideFlags flags, bool shouldSave) {
            if (HarmonyTest.PatchingError != null) Assert.Ignore(HarmonyTest.PatchingError);
            var path = AssetDatabase.GenerateUniqueAssetPath("Assets/VF Font Test.asset");
            var font = ScriptableObject.CreateInstance<FontAsset>();
            var texture = new Texture2D(4, 4);
            try {
                // Built-in editor fonts are persistent even though their atlases are temporary.
                AssetDatabase.CreateAsset(font, path);
                font.hideFlags = texture.hideFlags = flags;
                Assert.That(EditorUtility.IsPersistent(font), Is.True);

                // Trigger the atlas callback without relying on installed fonts or glyph coverage.
                ReflectionUtils.GetTypeFromAnyAssembly("UnityEditor.TextCore.Text.TextEditorResourceManager")
                    .VFStaticMethod("AddTextureToAsset")
                    .Invoke(null, new object[] { texture, font });

                Assert.That(texture != null, Is.True);
                Assert.That(EditorUtility.IsPersistent(texture), Is.EqualTo(shouldSave));
            } finally {
                if (font != null) font.hideFlags = HideFlags.None;
                if (texture != null && !texture.IsSaved()) Object.DestroyImmediate(texture);
                AssetDatabase.DeleteAsset(path);
                if (font != null && !font.IsSaved()) Object.DestroyImmediate(font);
            }
        }
    }
}
#endif
