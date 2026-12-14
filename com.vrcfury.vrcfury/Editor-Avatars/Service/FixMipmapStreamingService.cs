using static VF.Localization.VFLocale;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using VF.Feature.Base;
using VF.Injector;
using VF.Utils;

namespace VF.Service {
    /**
     * The VRCSDK requires that mipmap streaming must be enabled on textures if mipmaps are present.
     * For textures added using vrcfury, we just automatically fix this for the user.
     */
    [VFService]
    internal class FixMipmapStreamingService {
        [VFAutowired] private readonly ControllersService controllers;
        [VFAutowired] private readonly VFGameObject avatarObject;

        [FeatureBuilderAction(FeatureOrder.FixMipmapStreaming)]
        public void Apply() {
            ShaderExtensions.WithAsyncCompilationDuringBuild(FixMaterials);
        }

        private void FixMaterials() {
            var texCache = new Dictionary<Texture2D, Texture2D>();
            Texture2D OptimizeTexture(Texture2D original) {
                if (texCache.TryGetValue(original, out var output)) return output;
                if (NeedsStreaming(original)) {
                    output = original.Clone(Tr("fixMipmapStreamingService.enabledMipmapStreaming"));
                    using var so = new SerializedObject(output);
                    so.FindProperty("m_StreamingMipmaps").boolValue = true;
                    so.FindProperty("m_StreamingMipmapsPriority").intValue = 0;
                    so.ApplyModifiedPropertiesWithoutUndo();
                } else {
                    output = original;
                }
                return texCache[original] = output;
            }

            var matCache = new Dictionary<Material, Material>();
            var textureProperties = new List<int>();
            Material OptimizeMat(Material original) {
                if (original == null) return null;
                if (matCache.TryGetValue(original, out var output)) return output;
                if (!MayNeedStreaming(original, textureProperties)) return matCache[original] = original;
                output = original;
                foreach (var (propertyName, oldTexture) in original.GetTexture2DProperties()) {
                    var newTexture = OptimizeTexture(oldTexture);
                    if (oldTexture != newTexture) {
                        output = output.Clone(Tr("fixMipmapStreamingService.replacedWithACopy", oldTexture.name));
                        output.SetTextureFast(propertyName, newTexture);
                    }
                }
                return matCache[original] = output;
            }

            foreach (var renderer in avatarObject.GetComponentsInSelfAndChildren<Renderer>()) {
                renderer.sharedMaterials = renderer.sharedMaterials.Select(OptimizeMat).ToArray();
            }

            var clipRewriter = AnimationRewriter.RewriteObject(o => (o is Material m) ? OptimizeMat(m) : o);
            foreach (var controller in controllers.GetAllUsedControllers()) {
                controller.Rewrite(clipRewriter);
            }
        }

        private static bool NeedsStreaming(Texture2D texture) => texture.mipmapCount > 1 && !texture.streamingMipmaps;

        /**
         * Most materials already pass. Check their textures directly before paying to
         * serialize a whole material to find the slots to rewrite. Variants use the
         * existing slot lookup to resolve inherited assignments and overrides.
         */
        private static bool MayNeedStreaming(Material material, List<int> propertyIds) {
            if (material.shader == null || material.parent != null) return true;
            try {
                propertyIds.Clear();
                material.GetTexturePropertyNameIDs(propertyIds);
                foreach (var id in propertyIds) {
                    if (material.GetTexture(id) is Texture2D texture && NeedsStreaming(texture)) return true;
                }
                return false;
            } catch (UnityException) {
                return true;
            }
        }
    }
}
