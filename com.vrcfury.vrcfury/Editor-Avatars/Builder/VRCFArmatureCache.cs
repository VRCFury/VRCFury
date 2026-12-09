using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using JetBrains.Annotations;
using UnityEditor;
using UnityEngine;
using VF.Exceptions;
using VF.Injector;
using VF.Utils;

namespace VF.Builder {
    [VFService]
    internal class VRCFArmatureCache {
        private static readonly Dictionary<VFGameObject, VRCFArmatureCache> perFrame
            = new Dictionary<VFGameObject, VRCFArmatureCache>();
        [VFAutowired] [CanBeNull] private VFGameObject avatarObject;
        private Snapshot snapshot;

        private class Snapshot {
            public readonly Dictionary<HumanBodyBones, string> bonePaths = new Dictionary<HumanBodyBones, string>();
            public readonly Dictionary<HumanBodyBones, VFGameObject> boneObjects = new Dictionary<HumanBodyBones, VFGameObject>();
            public readonly HashSet<VFGameObject> nonEyeBoneParents = new HashSet<VFGameObject>();
            public HumanoidHipsCorrection hipsCorrection;
        }

        public static VRCFArmatureCache GetPerFrame(VFGameObject avatarObject) {
            return perFrame.GetOrCreate(
                avatarObject,
                () => {
                    var cache = new VRCFArmatureCache {
                        avatarObject = avatarObject
                    };
                    return cache;
                }
            );
        }

        [VFInit]
        private static void Init() {
            Scheduler.Schedule(perFrame.Clear, 0);
        }

        private Snapshot GetSnapshot() => snapshot ??= CreateSnapshot(avatarObject);

        public void Capture() => snapshot = CreateSnapshot(avatarObject);

        internal HumanoidHipsCorrection GetHipsCorrection() => GetSnapshot()?.hipsCorrection;

        private static Snapshot CreateSnapshot(VFGameObject avatarObject) {
            if (avatarObject == null) return null;
            var animator = avatarObject.GetComponent<Animator>();
            if (animator == null || animator.avatar == null) return null;

            var snapshot = new Snapshot();

            using var so = new SerializedObject(animator.avatar);
            var skeletonIndexToBoneHash = GetSkeletonIndexToBoneHash(so);
            var boneHashToPath = GetBoneHashToPath(so);

            foreach (var bone in GetAllBoneTypes()) {
                var path = GetBonePath(so, bone, skeletonIndexToBoneHash, boneHashToPath);
                if (path == null) continue;
                snapshot.bonePaths[bone] = path;
                var obj = avatarObject.Find(path);
                if (obj != null) snapshot.boneObjects[bone] = obj;
            }

            if (snapshot.boneObjects.TryGetValue(HumanBodyBones.Hips, out var mappedHips)
                && snapshot.boneObjects.TryGetValue(HumanBodyBones.Spine, out var spine)) {
                var correction = HumanoidHipsCorrection.Find(
                    so,
                    avatarObject,
                    mappedHips,
                    spine,
                    boneHashToPath
                );
                if (correction != null) {
                    snapshot.hipsCorrection = correction;
                    snapshot.bonePaths[HumanBodyBones.Hips] = correction.hips.GetPath(avatarObject);
                    snapshot.boneObjects[HumanBodyBones.Hips] = correction.hips;
                }
            }

            foreach (var pair in snapshot.boneObjects) {
                if (pair.Key == HumanBodyBones.LeftEye || pair.Key == HumanBodyBones.RightEye) continue;
                var current = pair.Value;
                while (current != null && current != avatarObject && snapshot.nonEyeBoneParents.Add(current)) {
                    current = current.parent;
                }
            }
            snapshot.nonEyeBoneParents.Add(avatarObject);
            return snapshot;
        }

        private static string GetBonePath(
            SerializedObject avatar,
            HumanBodyBones bone,
            Dictionary<int, long> skeletonIndexToBoneHash,
            Dictionary<long, string> boneHashToPath
        ) {
            return skeletonIndexToBoneHash.TryGetValue(GetSkeletonIndex(avatar, bone), out var hash)
                && boneHashToPath.TryGetValue(hash, out var path) ? path : null;
        }

        public VFGameObject FindBoneOnArmatureOrNull(HumanBodyBones findBone) {
            try {
                return FindBoneOnArmatureOrException(findBone);
            } catch (Exception) {
                return null;
            }
        }

        public VFGameObject FindBoneOnArmatureOrException(HumanBodyBones findBone) {
            var current = GetSnapshot();
            if (current != null) {
                if (current.boneObjects.TryGetValue(findBone, out var obj) && obj != null) return obj;
                if (current.bonePaths.TryGetValue(findBone, out var path)) {
                    throw new VRCFBuilderException(
                        "Failed to find " + findBone + " object on avatar, but bone was listed in humanoid descriptor. " +
                        "Did you rename one of your avatar's bones by accident? The path to this bone should be:\n" +
                        path
                    );
                }
            }
            if (current?.bonePaths.ContainsKey(HumanBodyBones.Hips) != true) {
                var animator = avatarObject == null ? null : avatarObject.GetComponent<Animator>();
                if (animator == null)
                    throw new Exception($"{findBone} bone could not be found because the avatar's Animator is missing");
                if (animator.avatar == null)
                    throw new Exception($"{findBone} bone could not be found because the Animator doesn't have an Avatar set");
                throw new Exception($"{findBone} bone could not be found because avatar's rig is not set to humanoid");
            }
            throw new VRCFBuilderException($"{findBone} bone isn't set in this avatar's rig");
        }

        private static int GetSkeletonIndex(SerializedObject so, HumanBodyBones humanoidIndex) {
            int indexInBoneIndex;
            string boneIndexProp;

            if (humanoidIndex <= HumanBodyBones.Chest) {
                indexInBoneIndex = (int)humanoidIndex;
                boneIndexProp = "m_Avatar.m_Human.data.m_HumanBoneIndex";
            } else if (humanoidIndex <= HumanBodyBones.Jaw) {
                indexInBoneIndex = (int)humanoidIndex + 1;
                boneIndexProp = "m_Avatar.m_Human.data.m_HumanBoneIndex";
            } else if (humanoidIndex == HumanBodyBones.UpperChest) {
                indexInBoneIndex = 9;
                boneIndexProp = "m_Avatar.m_Human.data.m_HumanBoneIndex";
            } else if (humanoidIndex <= HumanBodyBones.LeftLittleDistal) {
                indexInBoneIndex = (int)humanoidIndex - (int)HumanBodyBones.LeftThumbProximal;
                boneIndexProp = "m_Avatar.m_Human.data.m_LeftHand.data.m_HandBoneIndex";
            } else if (humanoidIndex <= HumanBodyBones.RightLittleDistal) {
                indexInBoneIndex = (int)humanoidIndex - (int)HumanBodyBones.RightThumbProximal;
                boneIndexProp = "m_Avatar.m_Human.data.m_RightHand.data.m_HandBoneIndex";
            } else {
                throw new VRCFBuilderException("Unknown bone index " + humanoidIndex);
            }

            using var array = so.FindProperty(boneIndexProp);
            if (array == null || !array.isArray) {
                return -1;
            }

            if (indexInBoneIndex < 0 || indexInBoneIndex >= array.arraySize) {
                return -1;
            }

            using var element = array.GetArrayElementAtIndex(indexInBoneIndex);
            return element.intValue;
        }

        private static Dictionary<int,long> GetSkeletonIndexToBoneHash(SerializedObject so) {
            var output = new Dictionary<int, long>();
            using var boneHashArray = so.FindProperty("m_Avatar.m_Human.data.m_Skeleton.data.m_ID");
            if (boneHashArray == null || !boneHashArray.isArray) {
                throw new VRCFBuilderException("Bone hash array is missing");
            }
            var index = 0;
            foreach (var element in boneHashArray.IterateArray()) {
                output[index++] = element.longValue;
            }
            return output;
        }

        private static Dictionary<long,string> GetBoneHashToPath(SerializedObject so) {
            using var tosArray = so.FindProperty("m_TOS");
            if (tosArray == null || !tosArray.isArray) {
                throw new VRCFBuilderException("TOS array is missing");
            }
            int count = tosArray.arraySize;
            var output = new Dictionary<long, string>(count);
            if (count == 0) return output;
            // m_TOS contains (hash, path) pairs. Walk their fields in sequence so Unity
            // can read a large rig without seeking back through the array for each bone.
            using var field = tosArray.GetArrayElementAtIndex(0);
            int pairDepth = field.depth;
            bool valid = true;
            for (int i = 0; i < count && valid; i++) {
                long? hash = null;
                string path = null;
                valid = field.Next(true);
                while (valid && field.depth > pairDepth) {
                    switch (field.name) {
                        case "first": hash = field.longValue; break;
                        case "second": path = field.stringValue; break;
                    }
                    valid = field.Next(false);
                }
                if (hash.HasValue && path != null) output[hash.Value] = path;
            }
            return output;
        }

        private static ISet<HumanBodyBones> GetAllBoneTypes() {
            return VRCFEnumUtils.GetValues<HumanBodyBones>()
                .Where(bone => bone != HumanBodyBones.LastBone)
                .ToImmutableHashSet();
        }

        public IReadOnlyDictionary<HumanBodyBones, VFGameObject> GetAllBones() {
            var current = GetSnapshot();
            if (current == null) return ImmutableDictionary<HumanBodyBones, VFGameObject>.Empty;
            return current.boneObjects.Where(pair => pair.Value != null).ToDictionary(pair => pair.Key, pair => pair.Value);
        }

        public bool IsNonEyeBoneParent(VFGameObject obj) {
            return GetSnapshot()?.nonEyeBoneParents.Contains(obj) == true;
        }
    }
}
