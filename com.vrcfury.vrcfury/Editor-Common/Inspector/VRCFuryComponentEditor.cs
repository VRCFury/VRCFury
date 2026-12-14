using static VF.Localization.VFLocale;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using VF.Builder;
using VF.Component;
using VF.Model;
using VF.Model.Feature;
using VF.Utils;

namespace VF.Inspector {
    [CustomEditor(typeof(VRCFuryComponent), true)]
    internal class VRCFuryComponentEditor : VRCFuryComponentEditor<VRCFuryComponent> {
        public static Func<UnityEngine.Component,string> getDebugLine;
        public static Action<VFGameObject, VisualElement> renderWarnings;

        internal static void AddUnityVersionWarning(VisualElement content) {
#if UNITY_2022_3_6
            content.Add(VRCFuryEditorUtils.Warn(
                Tr("vrcFuryComponentEditor.yourUnityVersionIs", AlcomUtils.GetName())
            ));
#endif
        }

        internal static void AddRepositoryWarnings(VisualElement content) {
            var warning = new VisualElement();
            content.Add(warning);
            warning.RegisterCallback<AttachToPanelEvent>(async _ => {
                var message = await VccRepositoryStatus.GetWarning();
                warning.Clear();
                if (message != null) warning.Add(VRCFuryEditorUtils.Warn(message));
            });
        }

        internal static C CreateUpgradedClone<C>(C original, out GameObject cloneObject)
            where C : VRCFuryComponent {
            cloneObject = EditorUtility.CreateGameObjectWithHideFlags("", HideFlags.HideAndDontSave);
            var wasRunningFakeUpgrade = VRCFury.RunningFakeUpgrade;
            try {
                cloneObject.SetActive(false);
                // Don't use AddComponent<C>, since C might not be the concrete type.
                var copy = (C)cloneObject.AddComponent(original.GetType());
                UnitySerializationUtils.CloneSerializable(original, copy);
                // Some migrations depend on the component's world transform.
                cloneObject.transform.SetPositionAndRotation(original.transform.position, original.transform.rotation);
                cloneObject.transform.localScale = original.transform.lossyScale;
                VRCFury.RunningFakeUpgrade = true;
                copy.Upgrade();
                foreach (var component in cloneObject.GetComponents<VRCFuryComponent>()) {
                    component.gameObjectOverride = original.owner();
                }
                return copy;
            } catch {
                DestroyImmediate(cloneObject);
                cloneObject = null;
                throw;
            } finally {
                VRCFury.RunningFakeUpgrade = wasRunningFakeUpgrade;
            }
        }

        protected override VisualElement CreateEditor(SerializedObject serializedObject, VRCFuryComponent target) {
            return VRCFuryEditorUtils.Error(Tr("vrcFuryComponentEditor.thisVrcfuryComponentIs2"));
        }
    }

    internal class VRCFuryComponentEditor<T> : UnityEditor.Editor where T : VRCFuryComponent {
        private GameObject dummyObject;
        private VisualElement previewBody;
        private readonly List<SerializedObject> previewObjects = new();

        public sealed override VisualElement CreateInspectorGUI() {
            VisualElement versionLabel;
            if (VRCFuryComponentEditor.getDebugLine != null) {
                versionLabel = new Label(VRCFuryComponentEditor.getDebugLine.Invoke(target as UnityEngine.Component));
                versionLabel.AddToClassList("vfVersionLabel");
            } else {
                versionLabel = new VisualElement();
            }

            var content = new VisualElement();
            content.styleSheets.Add(VRCFuryEditorUtils.GetResource<StyleSheet>("VRCFuryStyle.uss"));
            VRCFuryComponentEditor.AddUnityVersionWarning(content);
            VRCFuryComponentEditor.AddRepositoryWarnings(content);

            try {
                content.Add(CreateInspectorGUIUnsafe(versionLabel));
            } catch (Exception e) {
                Debug.LogException(new Exception(Tr("vrcFuryComponentEditor.failedToRenderEditor2"), e));
                content.Add(versionLabel);
                content.Add(VRCFuryEditorUtils.Error(Tr("vrcFuryComponentEditor.failedToRenderEditor")));
            }

            return content;
        }

        private VisualElement CreateInspectorGUIUnsafe(VisualElement versionLabel) {
            if (!(target is UnityEngine.Component c)) {
                return VRCFuryEditorUtils.Error(Tr("vrcFuryComponentEditor.thisIsnTA"));
            }
            if (!(c is T v)) {
                return VRCFuryEditorUtils.Error(Tr("vrcFuryComponentEditor.unexpectedType"));
            }

            var loadError = v.GetBrokenMessage();
            if (loadError != null) {
                return VRCFuryEditorUtils.Error(
                    Tr("vrcFuryComponentEditor.thisVrcfuryComponentFailed", loadError));
            }
            
            var isInstance = PrefabUtility.IsPartOfPrefabInstance(v);

            var container = new VisualElement();

            if (isInstance) {
                // We prevent users from adding overrides on prefabs, because it does weird things (at least in unity 2019)
                // when you apply modifications to an object that lives within a SerializedReference. Some properties not overridden
                // will just be thrown out randomly, and unity will dump a bunch of errors.
                container.Add(CreatePrefabInstanceLabel(v));
            }

            container.Add(versionLabel);

            container.Add(CreateOverrideLabel());

            VisualElement body;
            if (isInstance) {
                OnDestroy();
                VRCFuryComponentEditor.CreateUpgradedClone(v, out dummyObject);
                var copyGameObject = dummyObject.asVf();
                // We need to prevent our added children from being bound to
                // the original component by unity
                body = new BindingBlock();
                previewBody = body;
                body.SetEnabled(false);

                var children = copyGameObject.GetComponents<T>();
                if (children.Length != 1) body.Add(VRCFuryComponentHeader.CreateHeaderOverlay(Tr("vrcFuryComponentEditor.legacyMultiComponent")));
                foreach (var child in children) {
                    var childSo = new SerializedObject(child);
                    previewObjects.Add(childSo);
                    var childEditor = _CreateEditor(childSo, child);
                    if (children.Length > 1) childEditor.AddToClassList("vrcfMultipleHeaders");
                    childEditor.Bind(childSo);
                    body.Add(childEditor); 
                }
            } else {
                v.Upgrade();
                if (v == null) return new VisualElement();
                serializedObject.Update();
                body = _CreateEditor(serializedObject, v);
            }
            
            container.Add(body);

            container.Add(VRCFuryEditorUtils.Debug(refreshElement: () => {
                var warning = new VisualElement();

                if (c == null) return warning;

                if (VRCFuryComponentEditor.renderWarnings != null) {
                    VRCFuryComponentEditor.renderWarnings(c.owner(), warning);
                }

                var hasDelete = v is VRCFury z && z.GetAllFeatures().OfType<DeleteDuringUpload>().Any();
                var isDeleted = EditorOnlyUtils.IsInsideEditorOnly(c.owner());
                if (isDeleted && !hasDelete) {
                    warning.Add(VRCFuryEditorUtils.Error(
                        Tr("vrcFuryComponentEditor.thisVrcfuryComponentIs")));
                }
                
                return warning;
            }));

            return container;
        }

        public void OnDestroy() {
            if (previewBody != null) {
                foreach (var child in previewBody.Children()) child.Unbind();
                previewBody = null;
            }
            foreach (var serialized in previewObjects) serialized.Dispose();
            previewObjects.Clear();
            if (dummyObject) {
                DestroyImmediate(dummyObject);
            }
        }
        
        private VisualElement _CreateEditor(SerializedObject serializedObject, T target) {
            if (target is VRCFury) {
                return CreateEditor(serializedObject, target);
            }

            var output = new VisualElement();
            var type = target.GetType();
            var attr = type.GetCustomAttribute<AddComponentMenu>();
            string title;
            if (attr != null) {
                title = attr.componentMenu;
                title = Regex.Replace(title, @".*/", "");
                title = Regex.Replace(title, @"^vrcfury[^a-zA-Z0-9]*", "", RegexOptions.IgnoreCase);
                title = Regex.Replace(title, @" \(VRCFury\)$", "");
            } else {
                title = target.GetType().Name;
                title = Regex.Replace(title, @"(a-z)([A-Z])", "$1 $2");
            }
            title = target switch {
                VRCFuryGlobalCollider => Tr("vrcfGlobalColliderEditor.globalCollider"),
                VRCFuryHapticPlug => Tr("vrcFuryHapticPlugEditor.spsPlug", ""),
                VRCFuryHapticSocket => Tr("vrcFuryHapticSocketGizmo.spsSocket"),
                VRCFuryHapticTouchReceiver => Tr("vrcFuryHapticTouchReceiverEditor.spsTouchZone"),
                VRCFuryHapticTouchSender => Tr("vrcFuryHapticTouchSenderEditor.touchSender"),
                _ => title
            };
            output.Add(VRCFuryComponentHeader.CreateHeaderOverlay(title));
            output.Add(CreateEditor(serializedObject, target));
            return output;
        }

        protected virtual VisualElement CreateEditor(SerializedObject serializedObject, T target) {
            return new VisualElement();
        }
        
        private VisualElement CreateOverrideLabel() {
            var baseText = Tr("vrcFuryComponentEditor.theVrcfuryFeaturesIn");
            var overrideLabel = VRCFuryEditorUtils.Error(baseText);
            overrideLabel.SetVisible(false);

            void CheckOverride() {
                var vrcf = target as VRCFuryComponent;
                if (vrcf == null) return;

                var mods = VRCFPrefabFixer.GetModifications(vrcf);
                var isModified = mods.Count > 0;
                overrideLabel.SetVisible(isModified);
                if (isModified) {
                    overrideLabel.Clear();
                    overrideLabel.Add(VRCFuryEditorUtils.WrappedLabel(baseText + "\n\n" + mods.Select(m => m.propertyPath).Join(", ")));
                }
            }

            //overrideLabel.schedule.Execute(CheckOverride).Every(1000);
            CheckOverride();

            return overrideLabel;
        }

        private VisualElement CreatePrefabInstanceLabel(UnityEngine.Component component) {
            void Open() {
                var componentInBasePrefab = PrefabUtility.GetCorrespondingObjectFromOriginalSource(component);
                var prefabPath = AssetDatabase.GetAssetPath(componentInBasePrefab);
                UnityCompatUtils.OpenPrefab(prefabPath, component.owner());
            }

            var row = new VisualElement().Row();
            row.Add(new VisualElement().FlexGrow(1));

            var label = new Button()
                .OnClick(Open)
                .Text(Tr("vrcFuryComponentEditor.editInPrefab"))
                .TextAlign(TextAnchor.MiddleCenter)
                .TextWrap()
                .Padding(3, 5)
                .BorderColor(Color.black)
                .BorderRadius(5)
                .Margin(0, 10)
                .Border(1);
            label.style.borderTopRightRadius = 0;
            label.style.borderTopLeftRadius = 0;
            label.style.marginTop = -2;
            label.style.borderTopWidth = 0;
            row.Add(label);
            return row;
        }
    }
}
