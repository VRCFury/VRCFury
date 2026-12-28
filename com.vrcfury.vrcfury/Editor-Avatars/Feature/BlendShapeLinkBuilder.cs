using static VF.Localization.VFLocale;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using VF.Actions;
using VF.Builder;
using VF.Feature.Base;
using VF.Exceptions;
using VF.Injector;
using VF.Inspector;
using VF.Model.Feature;
using VF.Service;
using VF.Utils;
#if VRCSDK_HAS_FACE_TRACKING
using VRC.SDK3.Avatars.Components;
using VRC.SDKBase;
#endif

namespace VF.Feature {
    [FeatureTitle("blendShapeLinkBuilder.title")]
    internal class BlendShapeLinkBuilder : FeatureBuilder<BlendShapeLink> {
        [VFAutowired] private readonly VFGameObject avatarObject;
        [VFAutowired] private readonly ControllersService controllers;
        [VFAutowired] private readonly AvatarBindingStateService bindingState;
        [VFAutowired] private readonly WorkLogService workLog;
#if VRCSDK_HAS_FACE_TRACKING
        [VFAutowired] private readonly VRCAvatarDescriptor avatar;
        [VFAutowired] private readonly FaceTrackingService faceTracking;
#endif

        [CustomPropertyDrawer(typeof(BlendShapeLink.Exclude))]
        public class ExcludeDrawer : PropertyDrawer {
            public override VisualElement CreatePropertyGUI(SerializedProperty exclude) {
                return VRCFuryEditorUtils.Prop(exclude.FindPropertyRelative("name"));
            }
        }
        
        [CustomPropertyDrawer(typeof(BlendShapeLink.Include))]
        public class IncludeDrawer : PropertyDrawer {
            public override VisualElement CreatePropertyGUI(SerializedProperty include) {
                var row = new VisualElement().Row();
                row.Add(VRCFuryEditorUtils.Prop(include.FindPropertyRelative("nameOnBase")).FlexBasis(1).FlexGrow(1));
                row.Add(VRCFuryEditorUtils.Prop(include.FindPropertyRelative("nameOnLinked")).FlexBasis(1).FlexGrow(1));
                return row;
            }
        }
        
        [CustomPropertyDrawer(typeof(BlendShapeLink.LinkSkin))]
        public class LinkSkinDrawer : PropertyDrawer {
            public override VisualElement CreatePropertyGUI(SerializedProperty prop) {
                return VRCFuryEditorUtils.Prop(prop.FindPropertyRelative("renderer"));
            }
        }

        [FeatureEditor]
        public static VisualElement Editor(SerializedProperty prop, VFGameObject avatarObject, BlendShapeLink model) {
            var content = new VisualElement();
            
            content.Add(VRCFuryEditorUtils.Info(
                Tr("blendShapeLinkBuilder.thisFeatureWillLink")));
            
            content.Add(VRCFuryEditorUtils.WrappedLabel(Tr("blendShapeLinkBuilder.nameOfSkinnedMesh")));
            content.Add(VRCFuryEditorUtils.Prop(prop.FindPropertyRelative("baseObj")));

            content.Add(VRCFuryEditorUtils.WrappedLabel(Tr("blendShapeLinkBuilder.skinnedMeshesToLink")));
            content.Add(VRCFuryEditorUtils.List(prop.FindPropertyRelative("linkSkins")));
            
            var adv = new Foldout {
                text = Tr("blendShapeLinkBuilder.advancedOptions"),
                value = false
            };
            content.Add(adv);

            var includeAll = prop.FindPropertyRelative("includeAll");
            var excludes = prop.FindPropertyRelative("excludes");
            var exactMatch = prop.FindPropertyRelative("exactMatch");

            adv.Add(VRCFuryEditorUtils.Prop(includeAll, Tr("blendShapeLinkBuilder.includeAllBlendshapesFrom")));
            adv.Add(VRCFuryEditorUtils.Prop(exactMatch, Tr("blendShapeLinkBuilder.linkBlendshapesWithExact")));
            adv.Add(VRCFuryEditorUtils.RefreshOnChange(() => {
                var o = new VisualElement();
                if (includeAll.boolValue) {
                    o.Add(VRCFuryEditorUtils.WrappedLabel(Tr("blendShapeLinkBuilder.excludeBlendshapes")));
                    o.Add(VRCFuryEditorUtils.List(excludes));
                }
                
                o.Add(VRCFuryEditorUtils.WrappedLabel(includeAll.boolValue ? Tr("blendShapeLinkBuilder.additionalLinkedBlendshapes") : Tr("blendShapeLinkBuilder.linkedBlendshapes2")));
                var header = new VisualElement().Row();
                header.Add(VRCFuryEditorUtils.WrappedLabel(Tr("blendShapeLinkBuilder.nameOnBase")).FlexGrow(1));
                header.Add(VRCFuryEditorUtils.WrappedLabel(Tr("blendShapeLinkBuilder.nameOnLinked")).FlexGrow(1));
                o.Add(header);
                
                o.Add(VRCFuryEditorUtils.List(prop.FindPropertyRelative("includes")));
                
                return o;
            }, includeAll));
            
            adv.Add(new Button(() => {
                var skins = new List<SkinnedMeshRenderer>();
                if (prop.FindPropertyRelative("linkSkins").GetObject() is IList linkList) {
                    skins.AddRange(linkList.OfType<BlendShapeLink.LinkSkin>().Select(l => l.renderer).NotNull());
                }
                var baseName = prop.FindPropertyRelative("baseObj").stringValue;
                if (avatarObject != null) {
                    var baseObj = avatarObject.Find(baseName);
                    if (baseObj != null) {
                        var baseSkin = baseObj.GetComponent<SkinnedMeshRenderer>();
                        if (baseSkin != null) skins.Add(baseSkin);
                    }
                }
                BlendshapeActionBuilder.ShowBlendshapeSearchWindow(skins, value => {
                    GUIUtility.systemCopyBuffer = value;
                });
            }) { text = Tr("blendShapeLinkBuilder.copyBlendshapeToClipboard") });
            
            content.Add(VRCFuryEditorUtils.Debug(refreshMessage: () => {
                if (avatarObject == null) {
                    return Tr("blendShapeLinkBuilder.avatarDescriptorIsMissing");
                }
                var baseSkin = GetBaseSkin(avatarObject, model);
                if (!baseSkin) {
                    return Tr("blendShapeLinkBuilder.baseSkinCouldNot");
                }

                var linkSkins = GetLinkSkins(model);
                var mappingsWithSkin = linkSkins
                    .SelectMany(s => GetMappings(model, baseSkin, s, exactMatch.boolValue).Select(m => (s, (m.Key, m.Value))))
                    .ToImmutableHashSet();
                var allMappings = mappingsWithSkin
                    .Select(tuple => tuple.Item2)
                    .Distinct()
                    .OrderBy(mapping => mapping)
                    .ToArray();

                var text = new List<string>();
                text.Add(Tr("blendShapeLinkBuilder.baseSkin", baseSkin.owner().name));
                if (linkSkins.Count > 0) {
                    text.Add(Tr(
                        "blendShapeLinkBuilder.linkedSkins",
                        linkSkins.Select(l => l.owner().name).Join(", ")
                    ));
                } else {
                    text.Add(Tr("blendShapeLinkBuilder.noValidLinkedSkins"));
                }

                if (allMappings.Length > 0) {
                    string FormatMapping((string,string) pair) {
                        var (from, to) = pair;
                        var skinListStr = "";
                        if (linkSkins.Count > 1) {
                            var skinList = linkSkins
                                .Where(s => mappingsWithSkin.Contains((s, pair)))
                                .Select(s => s.name);
                            skinListStr = " (" + skinList.Join(',') + ")";
                        }

                        if (from == to) return from + skinListStr;
                        return from + " > " + to + skinListStr;
                    }
                    text.Add(Tr(
                        "blendShapeLinkBuilder.linkedBlendshapes",
                        allMappings.Select(FormatMapping).Join('\n')
                    ));
                } else {
                    text.Add(Tr("blendShapeLinkBuilder.noValidMappingsFound"));
                }
                return text.Join('\n');
            }));

            return content;
        }

        private static IList<SkinnedMeshRenderer> GetLinkSkins(BlendShapeLink model) {
            return model.linkSkins
                .Select(link => link.renderer)
                .NotNull()
                .ToArray();
        }

        private static SkinnedMeshRenderer GetBaseSkin(VFGameObject avatarObject, BlendShapeLink model) {
            return avatarObject.GetComponentsInSelfAndChildren<SkinnedMeshRenderer>()
                .Where(skin => skin.name == model.baseObj)
                .OrderBy(skin => skin.owner().GetPath(avatarObject).Length)
                .FirstOrDefault();
        }

        private class FuzzyFinder {
            private readonly ISet<string> exactNames;
            private readonly Lazy<IDictionary<string, string>> looseNames;

            public FuzzyFinder(ISet<string> names, bool exact) {
                exactNames = names;
                if (!exact) looseNames = new Lazy<IDictionary<string, string>>(() => Index(names, Normalize));
            }

            private static string Normalize(string name) =>
                string.Concat(name.ToLower().Split((char[])null, StringSplitOptions.RemoveEmptyEntries));

            private static IDictionary<string, string> Index(ICollection<string> names, Func<string, string> normalize) {
                var index = new Dictionary<string, string>();
                foreach (var name in names) {
                    var key = normalize(name);
                    if (!index.TryAdd(key, name)) index[key] = null;
                }
                return index;
            }

            public string Lookup(string name) {
                if (exactNames.Contains(name)) return name;
                if (looseNames != null && looseNames.Value.TryGetValue(Normalize(name), out var result)) return result;
                return null;
            }
        }

        private static VFMultimapSet<string, string> GetMappings(BlendShapeLink model, SkinnedMeshRenderer baseSkin, SkinnedMeshRenderer linkSkin, bool exact) {
            var baseBlendshapes = baseSkin.GetBlendshapeNames();
            var baseBlendshapesLookup = new FuzzyFinder(baseBlendshapes, exact);
            var linkBlendshapes = linkSkin.GetBlendshapeNames();
            var linkBlendshapesLookup = new FuzzyFinder(linkBlendshapes, exact);
            var outputMap = new VFMultimapSet<string, string>();

            void Attempt(string from, string to, bool allowDuplicates) {
                from = baseBlendshapesLookup.Lookup(from);
                if (from == null) return;
                if (outputMap.ContainsKey(from) && !allowDuplicates) return;
                to = linkBlendshapesLookup.Lookup(to);
                if (to == null) return;
                outputMap.Put(from, to);
            }
            
            foreach (var include in model.includes) {
                if (string.IsNullOrWhiteSpace(include.nameOnBase)) {
                    if (string.IsNullOrWhiteSpace(include.nameOnLinked)) continue;
                    Attempt(include.nameOnLinked, include.nameOnLinked, true);
                } else if (string.IsNullOrWhiteSpace(include.nameOnLinked)) {
                    Attempt(include.nameOnBase, include.nameOnBase, true);
                } else {
                    Attempt(include.nameOnBase, include.nameOnLinked, true);
                }
            }
            
            if (model.includeAll) {
                var excludes = model.excludes.Select(ex => ex.name).ToImmutableHashSet();
                foreach (var name in baseBlendshapes) {
                    if (excludes.Contains(name)) continue;
                    Attempt(name, name, false);
                }
            }

            return outputMap;
        }

        internal static HashSet<string> GetLinkedBlendshapes(
            VFGameObject avatarObject,
            IEnumerable<BlendShapeLink> models,
            SkinnedMeshRenderer skin
        ) {
            var names = new HashSet<string>();
            foreach (var model in models) {
                if (!GetLinkSkins(model).Contains(skin)) continue;
                var baseSkin = GetBaseSkin(avatarObject, model);
                if (baseSkin == null) continue;
                foreach (var mapping in GetMappings(model, baseSkin, skin, model.exactMatch)) names.Add(mapping.Value);
            }
            return names;
        }

        [FeatureBuilderAction(FeatureOrder.BlendShapeLinkFixAnimations)]
        public void Apply() {
            var baseSkin = GetBaseSkin(avatarObject, model);
            if (baseSkin == null) {
                workLog.AddNote(Tr("blendShapeLinkBuilder.blendshapeLinkCouldNot"));
                return;
            }
            var linkSkins = GetLinkSkins(model);
            var baseObject = baseSkin.owner();
            bool IsBaseBlendShape(VFBinding binding) => binding.type == typeof(SkinnedMeshRenderer)
                && binding.propertyName.StartsWith("blendShape.", StringComparison.Ordinal)
                && binding.Targets(baseObject);

            foreach (var linked in linkSkins) {
                var linkedObject = linked.owner();
                var baseToLinkedMapping = GetMappings(model, baseSkin, linked, model.exactMatch);
#if VRCSDK_HAS_FACE_TRACKING
                foreach (var mapping in baseToLinkedMapping)
                    faceTracking.Link(baseSkin, mapping.Key, linked, mapping.Value);
                var linkedBlendshapes = baseToLinkedMapping.Select(pair => pair.Key).ToArray();
                UpgradeLegacyVisemesIfNeeded(baseSkin, linkedBlendshapes);
                UpgradeLegacyEyelidsIfNeeded(baseSkin, linkedBlendshapes);
#endif
                foreach (var (baseName,linkedName) in baseToLinkedMapping.Select(x => (x.Key, x.Value))) {
                    var baseI = baseSkin.GetBlendShapeIndex(baseName);
                    var linkedI = linked.GetBlendShapeIndex(linkedName);
                    if (baseI < 0 || linkedI < 0) continue;
                    var baseWeight = baseSkin.GetBlendShapeWeight(baseI);
                    if (bindingState?.RecordChanges == true) {
                        bindingState.RecordChange(linkedObject, linkedName, linked.GetBlendShapeWeight(linkedI), baseWeight);
                    }
                    linked.SetBlendShapeWeight(linkedI, baseWeight);
                }

                foreach (var c in controllers.GetAllUsedControllers()) {
                    foreach (var clip in c.GetClips()) {
                        foreach (var binding in clip.GetFloatBindings(IsBaseBlendShape)) {
                            var baseName = binding.propertyName.Substring(11);

                            if (!baseToLinkedMapping.TryGetValue(baseName, out var linkedNames)) continue;
                            foreach (var linkedName in linkedNames) {
                                var newBinding = binding
                                    .WithTarget(linkedObject)
                                    .WithPropertyName("blendShape." + linkedName);

                                clip.SetEntry(newBinding, clip.curveEntries[binding]);
                            }
                        }
                    }
                }
            }
        }

#if VRCSDK_HAS_FACE_TRACKING

        private void UpgradeLegacyVisemesIfNeeded(SkinnedMeshRenderer baseSkin, IEnumerable<string> linkedBlendshapes) {
            var (mesh, names) = FaceTrackingUtils.GetLegacyVisemes(avatar);
            if (mesh != baseSkin) return;
            if (!linkedBlendshapes.Intersect(names
                    .Where(name => !string.IsNullOrEmpty(name))).Any()) return;

            faceTracking.EnsureVisemesEnabled();
        }

        private void UpgradeLegacyEyelidsIfNeeded(SkinnedMeshRenderer baseSkin, IEnumerable<string> linkedBlendshapes) {
            var (mesh, names) = FaceTrackingUtils.GetLegacyEyelids(avatar);
            if (mesh != baseSkin) return;
            if (!linkedBlendshapes.Intersect(names
                    .Where(name => !string.IsNullOrEmpty(name))).Any()) return;

            faceTracking.EnsureEyelidsEnabled();
        }
#endif
    }
}
