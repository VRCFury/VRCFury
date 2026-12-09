using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using VF.Hooks.UnityFixes;
using Object = UnityEngine.Object;

namespace VF.Utils {
    internal class SaveAssetsSession {
        private const int BinaryClipMinKeyCount = 4096;
        public string OutputDir { get; }
        private readonly Action<Object, bool> onAssetSaved;
        private readonly List<BinaryContainer> otherFiles = new List<BinaryContainer>();
        private readonly HashSet<Object> assetsToSave = new HashSet<Object>();
        private readonly HashSet<Object> otherAssetsToSave = new HashSet<Object>();
        private readonly HashSet<string> savedMaterialGuids = new HashSet<string>();

        public SaveAssetsSession(string outputDirName, Action<Object, bool> onAssetSaved = null)
            : this(TmpFilePackage.GetPath() + "/Builds", outputDirName, onAssetSaved, 16) {
        }

        private SaveAssetsSession(
            string directory,
            string outputDirName,
            Action<Object, bool> onAssetSaved,
            int maxNameLength = 64
        ) {
            this.onAssetSaved = onAssetSaved;
            OutputDir = VRCFuryAssetDatabase.GetUniquePath(
                directory,
                outputDirName,
                startMaxLen: maxNameLength
            );
        }

        public SaveAssetsSession CreateSubfolderSession(string directory, string name) =>
            new SaveAssetsSession(OutputDir + "/" + directory, name, onAssetSaved);

        public void SaveAssetAndChildren(Object root) {
            otherAssetsToSave.UnionWith(GetUnsavedChildren(root, otherAssetsToSave));

#if UNITY_6000_0_OR_NEWER
            if (root is SkinnedMeshRenderer skin && VrcfObjectFactory.DidCreate(skin.sharedMesh)) {
                Unity6RendererFixHook.Register(skin);
            }
#endif
        }

        private void AttachAsset(Object child, Object parent) {
            if (IsControllerInternalAsset(child)) child.hideFlags |= HideFlags.HideInHierarchy;
            VRCFuryAssetDatabase.AttachAsset(child, parent);
            RecordSavedSubAsset(child);
            assetsToSave.Add(parent);
        }

        private void RecordSavedSubAsset(Object child) {
            if (child is Material && AssetDatabase.TryGetGUIDAndLocalFileIdentifier(child, out var guid, out long _)) {
                savedMaterialGuids.Add(guid);
            }
            onAssetSaved?.Invoke(child, false);
        }

        private static IEnumerable<Object> GetUnsavedChildren(Object obj, ISet<Object> alreadyQueued) {
            var unsavedChildren = new List<Object>();
            bool CollectGeneratedAsset(Object asset) {
                if (!VrcfObjectFactory.DidCreate(asset) || alreadyQueued.Contains(asset)) return false;
                if (!asset.IsSaved()) unsavedChildren.Add(asset);
                return true;
            }
            MutableManager.ForEachChild(obj, asset => {
                if (asset is AnimatorController || asset is GameObject || asset is UnityEngine.Component) {
                    if (asset == obj) return true;
                    return false;
                }
                if (obj is MonoBehaviour m && MonoScript.FromMonoBehaviour(m) == asset) return false;
                if (!CollectGeneratedAsset(asset)) return false;
                if (asset is Material material && material.parent == null && material.shader != null
                    && !VrcfObjectFactory.DidCreate(material.shader) && !PlayerSettings.GetVirtualTexturingSupportEnabled()) {
                    // A plain material can reference generated textures even in slots left by a previous shader.
                    // Reading those slots directly avoids serializing thousands of unrelated material properties.
                    try {
                        foreach (var id in material.GetTexturePropertyNameIDs()) {
                            CollectGeneratedAsset(material.GetTexture(id));
                        }
                        return false;
                    } catch (UnityException) {
                        // Let the serialized reference walk handle materials Unity can't inspect.
                    }
                }
                return true;
            });
            return unsavedChildren.Distinct();
        }

        public void SaveAssetWithChildren(Object asset, IEnumerable<Object> children) {
            SaveParent(asset);
            foreach (var child in children) AttachAsset(child, asset);
        }

        public void SaveControllerAndChildren(
            AnimatorController controller,
            IEnumerable<Object> children,
            IEnumerable<Object> otherAssets,
            long clipKeyCount,
            bool allowSeparateClipFile = true
        ) {
            if (!VrcfObjectFactory.DidCreate(controller)) return;
            SaveParent(controller);
            // A second asset file is worthwhile when the animation keys would make the controller large.
            var separateClips = allowSeparateClipFile && clipKeyCount >= BinaryClipMinKeyCount;
            var clips = new HashSet<Object>();
            foreach (var asset in children) {
                if (separateClips && asset is AnimationClip) clips.Add(asset);
                else AttachAsset(asset, controller);
            }
            // Save objects used by animation keyframes before serializing the clips that reference them.
            foreach (var asset in otherAssets) {
                foreach (var child in GetUnsavedChildren(asset, clips)) AttachAsset(child, controller);
            }
            if (clips.Count > 0) {
                var parent = VrcfObjectFactory.Create<BinaryContainer>();
                parent.name = controller.name + " Clips";
                SaveBinaryFile(parent, clips);
            }
        }

        private void SaveBinaryFile(BinaryContainer parent, IReadOnlyCollection<Object> children) {
            var path = VRCFuryAssetDatabase.GetUniquePath(OutputDir, parent.name, "asset");
            VRCFuryAssetDatabase.SaveAsset(parent, path, children);
            onAssetSaved?.Invoke(parent, true);
            foreach (var child in children) RecordSavedSubAsset(child);
        }

        private static bool IsControllerInternalAsset(Object asset) {
            return asset is AnimatorStateMachine
                   || asset is AnimatorState
                   || asset is AnimatorTransitionBase
                   || asset is StateMachineBehaviour
                   || asset is BlendTree;
        }

        private void SaveParent(Object parent) {
            if (parent == null || !VrcfObjectFactory.DidCreate(parent)) return;
            if (!parent.IsSaved()) {
                VRCFuryAssetDatabase.SaveAsset(parent, OutputDir, parent.name);
                assetsToSave.Add(parent);
            }
            onAssetSaved?.Invoke(parent, true);
        }

        public void FlushAssets() {
            var otherAssets = otherAssetsToSave.Where(asset => !asset.IsSaved()).ToArray();
            if (otherAssets.Length > 0) {
                // Save any edits to earlier files. Put new assets in their own file so Unity
                // can import them without rewriting the earlier meshes and textures.
                assetsToSave.UnionWith(otherFiles.Where(file => file != null));
                var parent = VrcfObjectFactory.Create<BinaryContainer>();
                parent.name = "VRCFury Other";
                SaveBinaryFile(parent, otherAssets);
                otherFiles.Add(parent);
            }
            otherAssetsToSave.Clear();
            foreach (var asset in assetsToSave) {
                VRCFuryAssetDatabase.SaveAssetIfDirty(asset);
            }
            assetsToSave.Clear();
            PoiyomiUtils.AddToKnownMaterials(savedMaterialGuids);
            savedMaterialGuids.Clear();
        }
    }
}
