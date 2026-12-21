using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using VF.Builder;
using VF.Feature.Base;
using VF.Hooks;
using VF.Injector;
using VF.Model;
using VF.Utils;
using VF.Utils.Controller;
using Object = UnityEngine.Object;

namespace VF.Service {
    /**
     * Allows setting / retrieving properties on the avatar, given the corresponding VFBinding.
     * Typically, this would be trivial, but unfortunately there are a lot of small edges cases which must be handled.
     */
    [VFService]
    internal class AvatarBindingStateService {
        [VFAutowired] private readonly GlobalsService globals;
        private VFGameObject avatarObject => globals.avatarObject;

        internal readonly VFMultimapList<VFGameObject, VRCFuryDebugInfo.PropertyChange> changes = new();
        private bool? recordChanges;
        internal bool RecordChanges => recordChanges ??= !IsActuallyUploadingHook.Get();

        internal void RecordChange<T>(
            VFGameObject target,
            string property,
            T before,
            T after,
            string reason = null,
            AnimationClip clip = null
        ) {
            if (!RecordChanges || EqualityComparer<T>.Default.Equals(before, after)) return;
            var scope = BuildScope.Capture();
            changes.Put(
                target,
                new VRCFuryDebugInfo.PropertyChange {
                    owner = scope?.Owner,
                    componentPath = scope?.OwnerDescription ?? reason ?? scope?.Description,
                    clip = scope?.Owner == null ? clip : null,
                    change = $"{property}   {before.ToString() ?? "∅"} → {after.ToString() ?? "∅"}"
                }
            );
        }

        public void ApplyClip(VFClip clip, string reason) {
            if (clip == null) return;
            var raw = clip.Save(avatarObject) as AnimationClip;
            // SampleAnimation writes the entire clip at once. Read only the properties it touches.
            List<(VFBinding, FloatOrObject)> before = null;
            if (RecordChanges && clip.curveEntries.Count > 0) {
                before = new List<(VFBinding, FloatOrObject)>(clip.curveEntries.Count);
                foreach (var (binding, isFloat) in clip.GetBindingTypes()) {
                    if (binding.target != null && Read(binding, isFloat, out var value)) before.Add((binding, value));
                }
            }
            raw?.SampleAnimation(avatarObject, 0);
            foreach (var (binding, value) in clip.GetLastValues()) {
                HandleMaterialSwaps(binding, value);
                HandleMaterialProperties(binding, value, reason);
            }
            if (before == null) return;
            foreach (var (binding, old) in before) {
                if (!Read(binding, old.IsFloat(), out var current)) continue;
                RecordChange(
                    binding.target,
                    $"{binding.type.Name} / {binding.propertyName}",
                    old,
                    current,
                    reason,
                    clip.GetSourceAsset() as AnimationClip
                );
            }

            bool Read(VFBinding binding, bool isFloat, out FloatOrObject data) {
                if (binding.type == typeof(GameObject) && binding.propertyName == "m_IsActive") {
                    data = binding.target.active ? 1f : 0f;
                    return true;
                }
                return Get(binding, isFloat, out data);
            }
        }

        public bool Get(VFBinding binding, bool isFloat, out FloatOrObject data, bool trustUnity = false) {
            if (isFloat) {
                var r = GetFloat(binding, out var d, trustUnity);
                data = d;
                return r;
            } else {
                var r = GetObject(binding, out var d, trustUnity);
                data = d;
                return r;
            }
        }
        
        public bool GetFloat(VFBinding binding, out float data, bool trustUnity = false) {
            // Unity always pulls material properties from the first material, even if it doesn't have the property.
            // We improve on this by pulling from the first material that actually has it.
            if (TryParseMaterialProperty(binding, out var matProp)) {
                if (!trustUnity) {
                    if (TryFindObject(binding, out var obj) &&
                        forcedMaterialProperties.TryGetValue((obj, matProp), out var forcedValue)) {
                        data = forcedValue.Item1;
                        return true;
                    }
                }

                if (TryFindComponent<Renderer>(binding, out var renderer)) {
                    if (trustUnity) {
                        // For some reason, in game, the default value only ever pulls from the first material slot
                        // However, in editor, AnimationUtility.GetFloatValue pulls from all slots. We need to replicate
                        // the in-game behaviour here so that FixWriteDefaults knows to record defaults affected by this
                        if (renderer.sharedMaterials.Length < 1 || renderer.sharedMaterials[0] == null ||
                            renderer.sharedMaterials[0].GetPropertyType(matProp) == null) {
                            data = 0;
                            return false;
                        }
                    } else {
                        foreach (var mat in renderer.sharedMaterials.NotNull()) {
                            if (mat.TryGetFloatFast(matProp, out data)) {
                                return true;
                            }
                        }
                    }
                }
            }

            return binding.TryGetCurrentFloat(avatarObject, out data);
        }
        public bool GetObject(VFBinding binding, out Object data, bool trustUnity = false) {
            if (!trustUnity) {
                // Unity incorrectly says that material slots do not exist at all if the material in the slot is unset (null)
                if (TryParseMaterialSlot(binding, out var renderer, out var slotNum)) {
                    data = renderer.sharedMaterials[slotNum];
                    return true;
                }
            }

            try {
                return AnimationUtility.GetObjectReferenceValue(avatarObject, binding.ToEditorCurveBinding(avatarObject), out data);
            } catch (Exception) {
                // Unity throws a `UnityException: Invalid type` if you request an object that is actually a float or vice versa
                data = null;
                return false;
            }
        }

        public static bool TryParseMaterialProperty(VFBinding binding, out string propertyName) {
            if (binding.propertyName.StartsWith("material.")) {
                propertyName = binding.propertyName.Substring("material.".Length);
                return true;
            }
            propertyName = null;
            return false;
        }
        
        private bool TryFindObject(VFBinding binding, out VFGameObject obj) {
            obj = binding.target;
            return obj != null;
        }

        private bool TryFindComponent<T>(VFBinding binding, out T component) where T : UnityEngine.Component {
            component = null;
            if (!TryFindObject(binding, out var obj)) return false;
            if (binding.type == null || !typeof(UnityEngine.Component).IsAssignableFrom(binding.type)) return false;
            component = obj.GetComponent(binding.type) as T;
            return component != null;
        }

        public bool TryParseMaterialSlot(VFBinding binding, out Renderer renderer, out int slotNum) {
            renderer = null;
            if (!binding.TryParseArraySlot(out var prefix, out slotNum, out var suffix)) return false;
            if (prefix != "m_Materials") return false;
            if (suffix != "") return false;
            if (!TryFindComponent(binding, out renderer)) return false;
            if (slotNum < 0 || slotNum >= renderer.sharedMaterials.Length) return false;
            return true;
        }

        private void HandleMaterialSwaps(VFBinding binding, FloatOrObject val) {
            if (val.IsFloat()) return;
            var newMat = val.GetObject() as Material;
            if (newMat == null) return;
            if (!TryParseMaterialSlot(binding, out var renderer, out var num)) return;
            renderer.sharedMaterials = renderer.sharedMaterials
                .Select((mat,i) => (i == num) ? newMat : mat)
                .ToArray();
            renderer.Dirty();
        }

        /**
         * There are some edge cases where users may want to animate a material property on a renderer that does not
         * actually /contain/ that property by default. (For instance, if they want to animate a property on a material
         * that is later material swapped to). To allow this, we allow them to set the initial value using Apply During Upload,
         * even if the property isn't actually currently present on the renderer. We store those initial values in this dictionary,
         * so that the avatar state reader can later find them here.
         *
         * We store using the gameobject instead of the renderer, as the renderer type is converted from mesh to skinned
         * during the build in some cases.
         */
        private readonly Dictionary<(VFGameObject, string), (float,string)> forcedMaterialProperties =
            new Dictionary<(VFGameObject, string), (float,string)>();

        private void HandleMaterialProperties(VFBinding binding, FloatOrObject val_, string reason) {
            if (!val_.IsFloat()) return;
            var val = val_.GetFloat();
            if (!TryParseMaterialProperty(binding, out var propName)) return;
            if (!TryFindComponent<Renderer>(binding, out var renderer)) return;
            forcedMaterialProperties[(renderer.owner(), propName)] = (val, reason);
        }

        [FeatureBuilderAction(FeatureOrder.ApplyModifiedMaterialProperties)]
        public void ApplyModifiedMaterialProperties() {
            foreach (var rendererGroup in forcedMaterialProperties.GroupBy(p => p.Key.Item1)) {
                var rendererOwner = rendererGroup.Key;
                if (rendererOwner == null) continue;
                var renderer = rendererOwner.GetComponent<Renderer>();
                if (renderer == null) continue;
                renderer.sharedMaterials = renderer.sharedMaterials.Select(mat => {
                    foreach (var pair in rendererGroup) {
                        mat = mat.ApplyProperty(pair.Key.Item2, pair.Value.Item1, pair.Value.Item2);
                    }
                    return mat;
                }).ToArray();
                renderer.Dirty();
            }
        }
    }
}
