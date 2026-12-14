using static VF.Localization.VFLocale;
using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace VF.Utils {
    internal static class Texture2DExtensions {
        public static void ForceReadable(this Texture2D texture, bool on = true) {
            if (texture.isReadable == on) return;
            using var so = new SerializedObject(texture);
            var sp = so.FindProperty("m_IsReadable");
            sp.boolValue = on;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
        
        public static Texture2D Optimize(this Texture2D original, bool forceCompression = true, int maxSize = 256) {
            var needsCompressed = false;
            if (forceCompression) {
#if UNITY_2022_2_OR_NEWER
                var isCompressed = GraphicsFormatUtility.IsCompressedFormat(original.format);
#else
                var isCompressed = GraphicsFormatUtility.IsCompressedFormat(GraphicsFormatUtility.GetGraphicsFormat(original.format, true));
#endif
                needsCompressed = !isCompressed;
            }

            var outputWidth = original.width;
            var outputHeight = original.height;
            if (needsCompressed || outputWidth > maxSize || outputHeight > maxSize) {
                var multiplier = ((double)maxSize) / Math.Max(original.width, original.height);
                if (multiplier > 1) multiplier = 1;

                int MakeSafeSize(double size) {
                    return Math.Max(4, Mathf.ClosestPowerOfTwo((int)Math.Round(size)));
                }
                outputWidth = MakeSafeSize(original.width * multiplier);
                outputHeight = MakeSafeSize(original.height * multiplier);
            }
            var needsResized = outputWidth != original.width || outputHeight != original.height;

            if (!needsResized && !needsCompressed) return original;
            
            Texture2D CloneReadable() {
                var clone = original.Clone();
                clone.ForceReadable();
                return clone;
            }

            Texture2D output;
            if (needsResized) {
                // Cloning includes pending CPU pixel edits and keeps the existing path for streamed mips.
                var resizeSource = original.isReadable || original.streamingMipmaps ? CloneReadable() : original;
                output = VrcfObjectFactory.CreateTexture2D(
                    outputWidth,
                    outputHeight,
                    TextureFormat.RGBA32,
                    false,
                    false,
                    copyWorkLogFrom: resizeSource
                );
                output.name = resizeSource.name;
                output.filterMode = FilterMode.Bilinear;
                output.wrapMode = TextureWrapMode.Clamp;
                output.ReadPixelsFrom(resizeSource, RenderTextureReadWrite.Default);
                output.WorkLog(Tr(
                    "texture2DExtensions.resizedFromXTo",
                    original.width,
                    original.height,
                    outputWidth,
                    outputHeight
                ));
            } else {
                output = CloneReadable();
            }

            var compressedTypeTest = VrcfObjectFactory.CreateTexture2D(
                256,
                256,
                original.format,
                false,
                false,
                copyWorkLogFrom: original
            );
            compressedTypeTest.Compress(false);
            var autoCompressFormat = compressedTypeTest.format;
            EditorUtility.CompressTexture(output, autoCompressFormat, TextureCompressionQuality.Best);
            output.WorkLog(Tr("texture2DExtensions.compressedToSatisfyVrcsdk", autoCompressFormat));

            return output;
        }

        public static void ReadPixelsFrom(this Texture2D destination, Texture source, RenderTextureReadWrite readWrite) {
            var previous = RenderTexture.active;
            var temporary = RenderTexture.GetTemporary(
                destination.width,
                destination.height,
                0,
                RenderTextureFormat.Default,
                readWrite
            );
            try {
                Graphics.Blit(source, temporary);
                RenderTexture.active = temporary;
                destination.ReadPixels(new Rect(0, 0, destination.width, destination.height), 0, 0);
            } finally {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(temporary);
            }
        }
    }
}
