using static VF.Localization.VFLocale;
using System;
using UnityEngine;

namespace VF.Utils {
    internal static class SkinnedMeshRendererExtensions {
        public static float GetBlendShapeWeight(this SkinnedMeshRenderer skin, string name) {
            var id = skin.GetBlendShapeIndex(name);
            if (id < 0) throw new Exception(Tr("skinnedMeshRendererExtensions.blendshapeDoesNotExist"));
            return skin.GetBlendShapeWeight(id);
        }
        
        public static void SetBlendShapeWeight(this SkinnedMeshRenderer skin, string name, float value) {
            var id = skin.GetBlendShapeIndex(name);
            if (id < 0) throw new Exception(Tr("skinnedMeshRendererExtensions.blendshapeDoesNotExist"));
            skin.SetBlendShapeWeight(id, value);
        }
    }
}
