using static VF.Localization.VFLocale;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.UIElements;
using VF.Hooks.UnityFixes;
using VF.Model;
using VF.Utils;
using Item = UnityEngine.UIElements.TreeViewItemData<(string text, UnityEngine.Object asset)>;

namespace VF.Inspector {
    [CustomEditor(typeof(VRCFuryDebugInfo), true)]
    internal class VRCFuryDebugInfoEditor : VRCFuryComponentEditor<VRCFuryDebugInfo> {
        private class SourceRow : VisualElement {
            private readonly Button button = new Button();
            private readonly Label label = VRCFuryEditorUtils.WrappedLabel("");
            private Object asset;

            public SourceRow() {
                button.style.height = StyleKeyword.Auto;
                button.style.whiteSpace = WhiteSpace.Normal;
                button.style.unityTextAlign = TextAnchor.MiddleLeft;
                button.clicked += Open;
                Add(button);
                Add(label);
            }

            public void Bind(string text, Object target) {
                asset = target;
                button.style.display = asset != null ? DisplayStyle.Flex : DisplayStyle.None;
                label.style.display = asset == null ? DisplayStyle.Flex : DisplayStyle.None;
                button.text = asset != null ? text : "";
                label.text = asset == null ? text : "";
            }

            private void Open() {
                if (asset == null) return;
                if (asset is AnimatorState state) AnimatorControllerToolHelper.FocusState(state);
                else if (asset is AnimationClip clip) OpenAnimationClipHook.FocusClip(clip);
                else {
                    Selection.activeObject = asset;
                    EditorGUIUtility.PingObject(asset);
                }
            }
        }

        private static TreeView CreateTree(List<Item> roots) {
            var tree = new TreeView {
                selectionType = SelectionType.None,
                virtualizationMethod = CollectionVirtualizationMethod.DynamicHeight,
                makeItem = () => new SourceRow(),
                style = {
                    flexGrow = 0,
                    flexShrink = 0,
                    flexBasis = StyleKeyword.Auto,
                    maxHeight = 400
                }
            };
            tree.bindItem = (element, index) => {
                var (text, asset) = tree.GetItemDataForIndex<(string, Object)>(index);
                ((SourceRow)element).Bind(text, asset);
            };
            tree.SetRootItems(roots);
            tree.ExpandAll();
            return tree;
        }

        protected override string GetHeaderTitle(VRCFuryDebugInfo target) {
            if (target.animationSources?.Length > 0) return Tr("animationBindingReportService.whatAnimates");
            if (target.propertyChanges?.Length > 0) return Tr("animationBindingReportService.whatChanged");
            return string.IsNullOrEmpty(target.title) ? base.GetHeaderTitle(target) : target.title;
        }

        protected override VisualElement CreateEditor(SerializedObject serializedObject, VRCFuryDebugInfo target) {
            var row = new VisualElement();
            var nextId = 0;
            List<Item> Section(List<Item> parent, string text, Object asset = null) {
                var children = new List<Item>();
                parent.Add(new Item(++nextId, (text, asset), children));
                return children;
            }

            List<Item> ClipSection(List<Item> parent, AnimationClip clip) {
                return clip == null ? parent : Section(parent, Tr("animationBindingReportService.clip", clip.name), clip);
            }

            void Properties(List<Item> parent, IEnumerable<VRCFuryDebugInfo.AnimationSource> sources) {
                foreach (var property in sources.Select(s => s.property).Distinct().OrderBy(p => p)) {
                    if (string.IsNullOrEmpty(property)) continue;
                    parent.Add(new Item(++nextId, (property, null)));
                }
            }

            var hasAnimations = target.animationSources?.Length > 0;
            if (hasAnimations) {
                var roots = new List<Item>();
                foreach (var group in target.animationSources.GroupBy(s => (s.componentPath, s.owner))) {
                    var fromDescriptor = string.IsNullOrEmpty(group.Key.componentPath);
                    var title = fromDescriptor ? Tr("common.avatarDescriptor") : group.Key.componentPath;
                    var source = Section(roots, title, group.Key.owner);
                    foreach (var controller in group.GroupBy(s => s.controller)) {
                        if (controller.Key == null) {
                            Properties(source, controller);
                            continue;
                        }
                        var parent = Section(
                            source,
                            Tr("animationBindingReportService.controller", controller.Key.name),
                            controller.Key
                        );
                        foreach (var entry in controller.GroupBy(s => (s.layer, s.state)).OrderBy(g => g.Key.layer)) {
                            var (layer, state) = entry.Key;
                            var section = state == null
                                ? Section(parent, layer, group.Key.owner)
                                : Section(parent, $"{layer} / {Tr("animationBindingReportService.state", state.name)}", state);
                            foreach (var clip in entry.GroupBy(s => s.clip)) {
                                Properties(ClipSection(section, clip.Key), clip);
                            }
                        }
                    }
                }
                row.Add(CreateTree(roots));
            }
            if (target.propertyChanges?.Length > 0) {
                if (hasAnimations) {
                    row.Add(VRCFuryEditorUtils.WrappedLabel(Tr("animationBindingReportService.whatChanged")).Bold());
                }
                var roots = new List<Item>();
                foreach (var group in target.propertyChanges.GroupBy(c => (c.componentPath, c.owner))) {
                    var source = Section(roots, group.Key.componentPath, group.Key.owner);
                    foreach (var clip in group.GroupBy(c => c.owner == null ? c.clip : null)) {
                        var parent = ClipSection(source, clip.Key);
                        foreach (var change in clip) {
                            parent.Add(new Item(++nextId, (change.change, null)));
                        }
                    }
                }
                row.Add(CreateTree(roots));
            }
            if (!string.IsNullOrEmpty(target.debugInfo)) {
                row.Add(VRCFuryEditorUtils.WrappedLabel(target.debugInfo));
            }
            return target.warn ? VRCFuryEditorUtils.Warn(row) : row;
        }
    }
}
