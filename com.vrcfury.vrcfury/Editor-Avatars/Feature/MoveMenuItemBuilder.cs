using static VF.Localization.VFLocale;
using System;
using System.Collections.Generic;
using System.Linq;
using JetBrains.Annotations;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using VF.Feature.Base;
using VF.Inspector;
using VF.Model.Feature;
using VF.Utils;
using VRC.SDK3.Avatars.ScriptableObjects;

namespace VF.Feature {
    [FeatureTitle("moveMenuItemBuilder.title")]
    [FeatureRootOnly]
    internal class MoveMenuItemBuilder : FeatureBuilder<MoveMenuItem> {
        
        [FeatureEditor]
        public static VisualElement Editor(SerializedProperty prop, VFGameObject avatarObject) {
            var content = new VisualElement();
            content.Add(VRCFuryEditorUtils.Info(Tr("moveMenuItemBuilder.thisFeatureWillMove")));

            var fromPath = prop.FindPropertyRelative("fromPath");
            var toPath = prop.FindPropertyRelative("toPath");
            
            content.Add(SelectButton(avatarObject, false, fromPath, label: Tr("moveMenuItemBuilder.fromPath")));
            content.Add(SelectButton(avatarObject, true, toPath, label: Tr("moveMenuItemBuilder.toPath"), append: () => {
                return GetLastMenuSlug(fromPath.stringValue, "New Thing");
            }));

            return content;
        }

        public static string GetLastMenuSlug(string path, string def) {
            var last = path
                .Replace("\\/", "SLAAASH")
                .Split('/')
                .Last()
                .Replace("SLAAASH", "\\/");
            if (last == "") return def;
            return last;
        }

        public static VisualElement SelectButton(
            [CanBeNull] VFGameObject avatarObject,
            bool foldersOnly,
            SerializedProperty prop,
            string label = null,
            Func<string> append = null,
            string selectLabel = null,
            string tooltip = null,
            bool immediate = false,
            Vector2? pos = null,
            string placeholder = null
        ) {
            void Apply(string path) {
                if (append != null) {
                    if (path != "") path += "/";
                    path += append();
                }
                prop.stringValue = path;
                prop.serializedObject.ApplyModifiedProperties();
            }
            
            void OnClick() {
                if (avatarObject == null) return;

                var controlPaths = new List<IList<string>>();
                MenuEstimator.Estimate(avatarObject).GetRaw().ForEachMenu(ForEachItem: (control, path) => {
                    if (!foldersOnly || control.type == VRCExpressionsMenu.Control.ControlType.SubMenu) {
                        controlPaths.Add(path);
                    }

                    return VRCExpressionsMenuExtensions.ForEachMenuItemResult.Continue;
                });

                string PathToString(IList<string> path) {
                    return path.Select(p => p.Replace("/", "\\/")).Join('/');
                }

                void AddItem(VrcfSearchWindow.Group group, IList<string> prefix) {
                    var children = controlPaths
                        .Where(path => path.Count == prefix.Count + 1)
                        .Where(path => prefix.Select((segment, i) => path[i] == segment).All(c => c))
                        .ToList();
                    if (prefix.Count == 0) {
                        if (foldersOnly) {
                            group.Add(Tr("moveMenuItemBuilder.selectThisFolder"), "");
                        }

                        foreach (var child in children) {
                            AddItem(group, child);
                        }
                    } else {
                        if (children.Count > 0) {
                            var subGroup = group.AddGroup(prefix.Last());
                            subGroup.Add(Tr("moveMenuItemBuilder.selectThisFolder"), PathToString(prefix));
                            foreach (var child in children) {
                                AddItem(subGroup, child);
                            }
                        } else {
                            group.Add(prefix.Last(), PathToString(prefix));
                        }
                    }
                }

                var window = new VrcfSearchWindow(Tr("moveMenuItemBuilder.avatarMenuItems"));
                AddItem(window.GetMainGroup(), new string[] { });

                window.Open(Apply, pos);
            }

            if (immediate) {
                OnClick();
                return null;
            }

            var row = new VisualElement().Row();
            row.Add(VRCFuryEditorUtils.Prop(prop, label ?? Tr("moveMenuItemBuilder.menuPath"), tooltip: tooltip, placeholder: placeholder).FlexGrow(1));
            row.Add(new Button(OnClick) { text = selectLabel ?? Tr("moveMenuItemBuilder.select") });
            return row;
        }
    }
}
