using static VF.Localization.VFLocale;
using System;
using System.Globalization;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using VF.Localization;
using VF.Utils;

namespace VF.Inspector {
    internal static class VRCFuryComponentHeader {
        private abstract class Reflection : ReflectionHelper {
            public static readonly Action ForceRebuildInspectors = typeof(EditorUtility)
                .GetMatchingDelegate<Action>("ForceRebuildInspectors");
        }

        private class Triangle : VisualElement {
            private readonly bool pointLeft;
            private readonly Color color;

            public Triangle(bool pointLeft, Color color) {
                this.pointLeft = pointLeft;
                this.color = color;
                style.width = 10;
                style.height = 20;
                pickingMode = PickingMode.Ignore;
                generateVisualContent += Draw;
            }

            private void Draw(MeshGenerationContext context) {
                var rect = contentRect;
                var mesh = context.Allocate(3, 3);
                void AddVertex(float x, float y) {
                    mesh.SetNextVertex(new Vertex {
                        position = new Vector3(x, y, Vertex.nearZ),
                        tint = color
                    });
                }
                if (pointLeft) {
                    AddVertex(rect.xMax, rect.yMin);
                    AddVertex(rect.xMax, rect.yMax);
                    AddVertex(rect.xMin, rect.yMax);
                } else {
                    AddVertex(rect.xMin, rect.yMin);
                    AddVertex(rect.xMax, rect.yMin);
                    AddVertex(rect.xMin, rect.yMax);
                }
                mesh.SetNextIndex(0);
                mesh.SetNextIndex(1);
                mesh.SetNextIndex(2);
            }
        }

        private static VisualElement FindEditor(VisualElement el) {
            if (el == null) return null;
            if (el is InspectorElement) return el.parent;
            return FindEditor(el.parent);
        }

        private static VisualElement RenderHeader(string title) {
            var row = new VisualElement {
                style = {
                    position = Position.Absolute,
                    height = 20,
                    left = 18,
                    // Leave room for Unity's help, presets, and context menu buttons.
                    right = 64,
                    flexDirection = FlexDirection.Row,
                    overflow = Overflow.Hidden
                },
                pickingMode = PickingMode.Ignore
            };
            row.AddToClassList("vrcfHeaderRow");

            var badge = new VisualElement().Row().AlignItems(Align.Stretch).FlexShrink(0);
            badge.pickingMode = PickingMode.Ignore;
            row.Add(badge);
            // Drop the badge before it crowds the component title or the language picker.
            row.RegisterCallback<GeometryChangedEvent>(e => badge.SetVisible(e.newRect.width >= 140));

            var normalLabelColor = new Color(0.05f, 0.05f, 0.05f);
            badge.Add(new Triangle(true, normalLabelColor).FlexShrink(0));
            var label = new Label(Tr("common.vrcfury")) {
                style = {
                    color = new Color(0.8f, 0.4f, 0f),
                    borderTopRightRadius = 0,
                    borderBottomRightRadius = 0,
                    paddingLeft = 3,
                    paddingRight = 3,
                    backgroundColor = normalLabelColor,
                    unityTextAlign = TextAnchor.MiddleCenter,
                    unityFontStyleAndWeight = FontStyle.Bold
                },
                pickingMode = PickingMode.Ignore
            }.FlexShrink(0);
            badge.Add(label);
            badge.Add(new Triangle(false, normalLabelColor).FlexShrink(0));

            var name = new Label(title) {
                style = {
                    //color = Color.white,
                    unityTextAlign = TextAnchor.MiddleLeft,
                    unityFontStyleAndWeight = FontStyle.Bold,
                    paddingLeft = 3,
                    flexBasis = 0,
                    minWidth = 0,
                    overflow = Overflow.Hidden,
                    textOverflow = TextOverflow.Ellipsis,
                    whiteSpace = WhiteSpace.NoWrap
                },
                pickingMode = PickingMode.Ignore
            }.FlexGrow(1);
            row.Add(name);
            row.Add(CreateLanguageMenu());

            return row;
        }

        private static ToolbarMenu CreateLanguageMenu() {
            var menu = new ToolbarMenu {
                name = "vrcfLanguageMenu",
                text = VFLocale.SelectedLanguage,
                style = {
                    flexShrink = 0,
                    alignSelf = Align.Center
                }
            };

            void AddChoice(string label, string languageOverride) {
                menu.menu.AppendAction(
                    label,
                    _ => {
                        if (!VFLocale.SetLanguage(languageOverride)) return;
                        menu.text = VFLocale.SelectedLanguage;
                        // Rebuild after the menu closes, including locked inspectors.
                        EditorApplication.delayCall += () => {
                            if (Reflection.ForceRebuildInspectors != null) Reflection.ForceRebuildInspectors();
                            else ActiveEditorTracker.sharedTracker.ForceRebuild();
                            SceneView.RepaintAll();
                        };
                    },
                    _ => VFLocale.LanguageOverride == languageOverride
                        ? DropdownMenuAction.Status.Checked
                        : DropdownMenuAction.Status.Normal
                );
            }

            AddChoice(Tr("vrcFuryComponentHeader.systemDefault", VFLocale.SystemLanguage), null);
            menu.menu.AppendSeparator();
            foreach (var language in VFLocale.SupportedLanguages) {
                var nativeName = CultureInfo.GetCultureInfo(language).NativeName;
                AddChoice($"{nativeName} ({language})", language);
            }
            return menu;
        }

        private static bool HasMultipleHeaders(VisualElement root) {
            if (root == null) return false;
            if (root.ClassListContains("vrcfMultipleHeaders")) return true;
            return HasMultipleHeaders(root.parent);
        }

        private static void AttachHeaderOverlay(VisualElement body, string title) {
            var inspectorRoot = FindEditor(body);

            var nativeHeader = inspectorRoot?.Children().FirstOrDefault(e => e.name.EndsWith("Header"));
            if (nativeHeader == null || HasMultipleHeaders(body)) {
                body.Add(new Label(title) { style = { marginTop = 10 } }.Bold());
                return;
            }

            var row = RenderHeader(title);
            // Prefab controls can precede the native header. Leave its top border visible.
            row.style.top = nativeHeader.layout.y + 1;
            void UpdatePosition(GeometryChangedEvent evt) {
                row.style.top = evt.newRect.y + 1;
            }
            nativeHeader.RegisterCallback<GeometryChangedEvent>(UpdatePosition);
            row.AddToClassList("vrcfHeaderOverlay");
            row.styleSheets.Add(VRCFuryEditorUtils.GetResource<StyleSheet>("VRCFuryStyle.uss"));
            inspectorRoot.Insert(inspectorRoot.IndexOf(nativeHeader) + 1, row);

            void UpdateHover(PointerMoveEvent evt) {
                row.EnableInClassList("vrcfHeaderHovered", nativeHeader.worldBound.Contains(evt.position));
            }

            void ClearHover(PointerLeaveEvent evt) {
                row.RemoveFromClassList("vrcfHeaderHovered");
            }

            void Detach(DetachFromPanelEvent evt) {
                nativeHeader.UnregisterCallback<GeometryChangedEvent>(UpdatePosition);
                inspectorRoot.UnregisterCallback<PointerMoveEvent>(UpdateHover, TrickleDown.TrickleDown);
                inspectorRoot.UnregisterCallback<PointerLeaveEvent>(ClearHover);
                body.UnregisterCallback<DetachFromPanelEvent>(Detach);
                row.RemoveFromHierarchy();
            }

            inspectorRoot.RegisterCallback<PointerMoveEvent>(UpdateHover, TrickleDown.TrickleDown);
            inspectorRoot.RegisterCallback<PointerLeaveEvent>(ClearHover);
            body.RegisterCallback<DetachFromPanelEvent>(Detach);
        }

        public static VisualElement CreateHeaderOverlay(string title) {
            var el = new VisualElement();
            el.AddToClassList("vrcfHeader");
            el.RegisterCallback<AttachToPanelEvent>(e => {
                AttachHeaderOverlay(el, title);
            });

            return el;
        }
    }
}
