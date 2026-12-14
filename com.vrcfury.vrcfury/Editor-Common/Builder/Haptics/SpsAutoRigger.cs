using static VF.Localization.VFLocale;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditorInternal;
using UnityEngine;
using VF.Exceptions;
using VF.Utils;
using VRC.Dynamics;
using VRC.SDK3.Dynamics.PhysBone.Components;
using Object = UnityEngine.Object;

namespace VF.Builder.Haptics {
    internal static class SpsAutoRigger {
        private abstract class Reflection : ReflectionHelper {
            public static readonly Func<UnityEngine.Component, GameObject, bool> MoveComponentToGameObject =
                typeof(ComponentUtility).GetMatchingDelegate<Func<UnityEngine.Component, GameObject, bool>>("MoveComponentToGameObject");
        }

        public static Renderer AutoRig(
            Renderer renderer,
            VFGameObject bakeRoot,
            float worldLength,
            float worldRadius,
            float[] activeFromMask,
            ICollection<Action> finishRendererSwaps
        ) {
            if (renderer is SkinnedMeshRenderer existingSkin) {
                var existingBoneCount = existingSkin.bones.Length;
                if (existingBoneCount > 1) return renderer;
                if (existingBoneCount == 0 && existingSkin.sharedMesh.HasSkinningData()) {
                    // Optimize Game Objects can hide an entire rig from SkinnedMeshRenderer.bones.
                    var animator = existingSkin.owner().GetComponentInSelfOrParent<Animator>();
                    if (animator != null && animator.avatar != null && !animator.hasTransformHierarchy) return renderer;
                }
            }

            SkinnedMeshRenderer skin;
            if (renderer is MeshRenderer mr) {
                var obj = mr.owner();
                var staticMesh = mr.GetMeshForReading();
                var meshFilter = obj.GetComponent<MeshFilter>();
                var mats = mr.sharedMaterials;
                var enabled = mr.enabled;
                var shadowCastingMode = mr.shadowCastingMode;
                var receiveShadows = mr.receiveShadows;
                var lightProbeUsage = mr.lightProbeUsage;
                var reflectionProbeUsage = mr.reflectionProbeUsage;
                var probeAnchor = mr.probeAnchor;

                if (finishRendererSwaps == null) {
                    Object.DestroyImmediate(mr);
                    Object.DestroyImmediate(meshFilter);
                    skin = obj.AddComponent<SkinnedMeshRenderer>();
                } else {
                    // Adding directly replaces the MeshRenderer. Moving keeps both available while actions bind.
                    var temporary = GameObjects.Create("SPS Renderer", obj, removeFromPhysbones: false);
                    try {
                        skin = temporary.AddComponent<SkinnedMeshRenderer>();
                        if (Reflection.MoveComponentToGameObject?.Invoke(skin, obj) != true) {
                            throw new VRCFBuilderException(Tr("spsAutoRigger.unityCouldNotAttach"));
                        }
                    } finally {
                        temporary.Destroy();
                    }
                    finishRendererSwaps.Add(() => {
                        if (mr != null && skin != null) {
                            // Carry over changes made to the original by post-bake actions.
                            if (mr.enabled != enabled) skin.enabled = mr.enabled;
                            var currentMaterials = mr.sharedMaterials;
                            if (!mats.SequenceEqual(currentMaterials)) skin.sharedMaterials = currentMaterials;
                        }
                        Object.DestroyImmediate(mr);
                        Object.DestroyImmediate(meshFilter);
                    });
                }
                skin.SetMesh(staticMesh);
                skin.sharedMaterials = mats;
                skin.enabled = enabled;
                skin.shadowCastingMode = shadowCastingMode;
                skin.receiveShadows = receiveShadows;
                skin.lightProbeUsage = lightProbeUsage;
                skin.reflectionProbeUsage = reflectionProbeUsage;
                skin.probeAnchor = probeAnchor;
            } else if (renderer is SkinnedMeshRenderer s) {
                skin = s;
            } else {
                return renderer;
            }

            var mesh = skin.GetMutableMesh(Tr("spsAutoRigger.spsAutorig"));
            if (mesh == null) throw new Exception(Tr("spsAutoRigger.missingMesh"));

            if (!mesh.HasSkinningData() || skin.bones.FirstOrDefault() == null) {
                var mainBone = GameObjects.Create("SpsMainBone", skin.owner());
                mesh.boneWeights = mesh.vertices.Select(v => new BoneWeight { weight0 = 1 }).ToArray();
                mesh.bindposes = new[] { Matrix4x4.identity };
                mesh.Dirty();
                skin.bones = new Transform[] { mainBone };
            }

            float GetActive(int i) {
                return activeFromMask.GetOrDefault(i, 1);
            }

            var bake = MeshBaker.BakeMesh(skin, bakeRoot);
            const int boneCount = 10;

            // This is left outside of the bake root so that it isn't shown by head chop
            var autoRigRoot = GameObjects.Create("SpsAutoRig", skin.owner(), useTransformFrom: bakeRoot);

            var lastParent = autoRigRoot;
            var bones = new List<Transform>();
            var bindPoses = new List<Matrix4x4>();
            var localLength = worldLength / bakeRoot.worldScale.z;
            var localRadius = worldRadius / bakeRoot.worldScale.z;
            for (var i = 0; i < boneCount; i++) {
                var bone = GameObjects.Create("Bone" + i, lastParent);
                var pos = bone.localPosition;
                pos.z = localLength / boneCount;
                bone.localPosition = pos;
                bones.Add(bone);
                lastParent = bone;
                bindPoses.Add(bone.worldToLocalMatrix * skin.localToWorldMatrix);
            }

            var boneOffset = skin.bones.Length;
            skin.bones = skin.bones.Concat(bones).ToArray();
            mesh.bindposes = mesh.bindposes.Concat(bindPoses).ToArray();
            var weights = mesh.boneWeights;
            var bakedVertexCount = bake?.vertices?.Length ?? 0;
            for (var i = 0; i < mesh.vertexCount && i < bakedVertexCount; i++) {
                var bakedVert = bake.vertices[i];
                if (bakedVert.z < 0) continue;
                var boneNum = bakedVert.z / localLength * boneCount;

                var closestBoneId = (int)boneNum + boneOffset;
                var otherBoneId = (boneNum % 0.5) > 0.5 ? closestBoneId + 1 : closestBoneId - 1;
                var distanceToOther = (boneNum % 0.5) > 0.5 ? (1 - boneNum % 1) : boneNum % 1;
                closestBoneId = VrcfMath.Clamp(closestBoneId, 0, boneCount + boneOffset - 1);
                otherBoneId = VrcfMath.Clamp(otherBoneId, 0, boneCount + boneOffset - 1);

                weights[i] = CalculateWeight(closestBoneId, otherBoneId, distanceToOther, GetActive(i));
            }
            mesh.boneWeights = weights;
            mesh.RecalculateBounds();

            var physbone = autoRigRoot.AddComponent<VRCPhysBone>();
            physbone.integrationType = VRCPhysBoneBase.IntegrationType.Advanced;
            physbone.pull = 0.8f;
            physbone.spring = 0.1f;
            physbone.stiffness = 0.3f;
            physbone.rootTransform = bones.First();

            var radiusEnd = Mathf.Max(0.0f, 1.0f - localRadius / localLength);
            physbone.radiusCurve = AnimationCurve.Linear(radiusEnd, 1.0f, 1.0f, 0.0f);
            physbone.radius = localRadius;

            return skin;
        }

        private static BoneWeight CalculateWeight(int closestBoneId, int otherBoneId, float distanceToOther, float activeFromMask) {
            var overlap = 0.5f;
            if (distanceToOther > overlap) {
                return new BoneWeight() {
                    weight0 = activeFromMask, boneIndex0 = closestBoneId, // closest bone
                    weight1 = 1 - activeFromMask, boneIndex1 = 0, // root bone
                };
            } else {
                var weightOfOther = (1 - (distanceToOther / overlap)) * 0.5f;
                return new BoneWeight() {
                    weight0 = (1-weightOfOther) * activeFromMask, boneIndex0 = closestBoneId, // closest bone
                    weight1 = weightOfOther * activeFromMask, boneIndex1 = otherBoneId, // other bone
                    weight2 = 1 - activeFromMask, boneIndex2 = 0, // root bone
                };
            }
        }
    }
}
