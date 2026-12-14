using static VF.Hooks.AddComponentHook;
using static VF.Localization.VFLocale;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using VF.Feature;
using VF.Feature.Base;
using VF.Menu;
using VF.Model;
using VF.Model.Feature;
using VF.Updater;
using VF.Utils;

namespace VF.Hooks {
    internal static class AvatarComponentMenuHook {
        [VFInit]
        private static void Init() {
            CollectEntries += CollectAvatarEntries;
            if (UpdateMenuItem.ShouldShow()) {
                MenuItems.RegisterToolsCommand(MenuItems.update, MenuItems.updatePriority, UpdateMenuItem.Upgrade);
            }
        }

        private static void CollectAvatarEntries(List<(string titleKey, Action execute)> entries) {
            var components = List("Component");
            if (components == null) {
                Remove("Component/UI/Button");
                Remove("Component/UI/Slider");
                Remove("Component/UI/Toggle");
                Remove("Component/UI/Legacy/Dropdown");
                Remove("Component/UI/Toggle Group");
            } else {
                foreach (var path in List("Component/UI")) Remove(path);
                foreach (var path in List("Component/UI Toolkit")) Remove(path);
                foreach (var path in List("Component/Physics 2D")) Remove(path);
                foreach (var path in components.Where(path => path.EndsWith("/Signal Receiver", StringComparison.Ordinal))) {
                    Remove(path);
                }
            }

            foreach (var item in FeatureFinder.GetAllFeaturesForMenu<FeatureBuilder>()) {
                entries.Add((item.titleKey, () => AddFeature(item)));
            }
        }

        private static void AddFeature(FeatureFinder.FoundMenuItem item) {
            var failureMsg = item.builderType.GetCustomAttribute<FeatureFailWhenAddedAttribute>()?.Message;
            if (failureMsg != null) {
                DialogUtils.DisplayDialog(Tr("addComponentHook.errorAdding", item.title), failureMsg, Tr("common.ok"));
                return;
            }
            if (item.warning != null) {
                DialogUtils.DisplayDialog(Tr("addComponentHook.vrcfuryNotice"), item.warning, Tr("common.ok"));
            }
            foreach (var obj in Selection.gameObjects) {
                if (obj == null) continue;
                var modelInst = Activator.CreateInstance(item.modelType) as FeatureModel;
                if (modelInst == null) continue;
                var c = Undo.AddComponent<VRCFury>(obj);
                using var so = new SerializedObject(c);
                var content = so.FindProperty("content");
                content.managedReferenceValue = modelInst;
                if (modelInst is ArmatureLink) {
                    ArmatureLinkBuilder.SetLinkFrom(content, ArmatureLinkBuilder.GuessLinkFrom(obj));
                }
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }
    }
}
