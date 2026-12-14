using static VF.Localization.VFLocale;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using VF.Builder;
using VF.Utils;
using Object = UnityEngine.Object;

namespace VF.Inspector {

    internal static class VRCFuryEditorUtils {
        public static IVisualElementScheduledItem ScheduleSafe(this VisualElement element, Action callback) {
            IVisualElementScheduledItem scheduled = null;
            scheduled = element.schedule.Execute(() => {
                try {
                    callback();
                } catch (Exception e) {
                    // Let Unity finish updating bindings, and avoid retrying a broken timer forever.
                    scheduled.Pause();
                    UnityEngine.Debug.LogException(e);
                }
            });
            return scheduled;
        }

        private static void RefreshWhenChanged(VisualElement element, Action callback, float interval) {
            var version = EditorChanges.Version;
            element.ScheduleSafe(() => {
                if (version == EditorChanges.Version) return;
                version = EditorChanges.Version;
                callback();
            }).Every((long)(interval * 1000));
        }

        public static VisualElement List(
            SerializedProperty list,
            Action onPlus = null,
            Func<VisualElement> onEmpty = null,
            Func<SerializedProperty, int, VisualElement> renderItem = null,
            int max = int.MaxValue,
            Action<int> onRemove = null,
            Action<int, int> onMove = null
        ) {
            var output = new VisualElement();
            output.AddToClassList("vfList");

            if (list == null) {
                return Error(Tr("vrcFuryEditorUtils.listIsNull"));
            }
            if (!list.isArray) {
                return Error(Tr("vrcFuryEditorUtils.listIsNotAn"));
            }

            void OnClickPlus() {
                if (list.arraySize >= max) return;
                if (onPlus != null) {
                    onPlus();
                } else {
                    AddToList(list);
                }
            }

            void Remove(int index) {
                if (onRemove != null) {
                    onRemove(index);
                } else {
                    list.DeleteArrayElementAtIndex(index);
                    list.serializedObject.ApplyModifiedProperties();
                }
            }

            void OnClickMinus() {
                if (list.arraySize == 0) {
                } else if (list.arraySize == 1) {
                    Remove(0);
                } else {
                    DialogUtils.DisplayDialog(Tr("common.vrcfury"), Tr("vrcFuryEditorUtils.rightClickTheElement"), Tr("common.uppercaseOk"));
                }
            }

            void MoveSerializedItem(int from, int to) {
                if (from < 0 || from >= list.arraySize || to < 0 || to >= list.arraySize || from == to) return;
                if (onMove != null) {
                    onMove(from, to);
                } else if (list.MoveArrayElement(from, to)) {
                    list.serializedObject.ApplyModifiedProperties();
                }
            }

            Action<int, int> move = (from, to) => {
                MoveSerializedItem(from, to);
                output.Bind(list.serializedObject);
            };

            void CreateRightClickMenu(VisualElement el) {
                el.AddManipulator(new ContextualMenuManipulator(e => {
                    var offset = (int)el.userData;
                    if (e.menu.MenuItems().Count > 0) {
                        e.menu.AppendSeparator();
                    }
                    e.menu.AppendAction(Tr("vrcFuryEditorUtils.removeItem"), a => {
                        Remove(offset);
                    });
                    e.menu.AppendSeparator();
                    var disabledIfTop = offset == 0 ? DropdownMenuAction.Status.Disabled : DropdownMenuAction.Status.Normal;
                    var disabledIfBottom = offset == list.arraySize - 1 ? DropdownMenuAction.Status.Disabled : DropdownMenuAction.Status.Normal;
                    e.menu.AppendAction(Tr("vrcFuryEditorUtils.moveUp"), a => {
                        move(offset, offset - 1);
                    }, disabledIfTop);
                    e.menu.AppendAction(Tr("vrcFuryEditorUtils.moveDown"), a => {
                        move(offset, offset + 1);
                    }, disabledIfBottom);
                    e.menu.AppendSeparator();
                    e.menu.AppendAction(Tr("vrcFuryEditorUtils.moveToTop"), a => {
                        move(offset, 0);
                    }, disabledIfTop);
                    e.menu.AppendAction(Tr("vrcFuryEditorUtils.moveToBottom"), a => {
                        move(offset, list.arraySize - 1);
                    }, disabledIfBottom);
                    e.StopPropagation();
                }));
            }

#if UNITY_2021_2_OR_NEWER
            var listView = new ListView();
            listView.AddToClassList("vfList__listView");
            listView.reorderable = true;
            listView.reorderMode = ListViewReorderMode.Animated;
            listView.virtualizationMethod = CollectionVirtualizationMethod.DynamicHeight;
            listView.showBorder = true;
            listView.showAddRemoveFooter = false;
            listView.showBoundCollectionSize = false;
            listView.selectionType = SelectionType.None;
            listView.showAlternatingRowBackgrounds = AlternatingRowBackground.All;

            if (onMove == null) {
                listView.bindingPath = list.propertyPath;
            } else {
                // Leave the list unbound so the custom move owns the serialized edit.
                listView.name = list.propertyPath;
                listView.itemIndexChanged += MoveSerializedItem;
                move = (from, to) => listView.viewController.Move(from, to);
            }

            listView.makeItem = () => {
                VisualElement field = renderItem == null ? new PropertyField() : new VisualElement();
                CreateRightClickMenu(field);
                return field;
            };
            listView.bindItem = (element, i) => {
                var item = list.GetArrayElementAtIndex(i);
                if (renderItem == null) ((PropertyField)element).bindingPath = item.propertyPath;
                else {
                    element.Clear();
                    element.Add(renderItem(item, i));
                }
                element.Bind(list.serializedObject);
                element.userData = i;
            };
            listView.unbindItem = (element, i) => {
                element.Unbind();
            };

            var footer = new VisualElement() {
                name = BaseListView.footerUssClassName
            };
            footer.AddToClassList(BaseListView.footerUssClassName);
            footer.Add(new Button(OnClickMinus) {
                name = BaseListView.footerRemoveButtonName,
                text = "-"
            });
            footer.Add(new Button(OnClickPlus) {
                name = BaseListView.footerAddButtonName,
                text = "+"
            });

            output.Add(listView);
            output.Add(footer);
            var empty = onEmpty?.Invoke();
            if (empty != null) output.Add(empty);
            if (onMove != null || empty != null) {
                void UpdateSize() {
                    var count = list.arraySize;
                    if (onMove != null && listView.itemsSource?.Count != count) {
                        listView.itemsSource = Enumerable.Range(0, count).ToList();
                    }
                    if (empty != null) {
                        listView.SetVisible(count > 0);
                        footer.SetVisible(count > 0);
                        empty.SetVisible(count == 0);
                    }
                }
                UpdateSize();
                output.TrackProperty(list, _ => UpdateSize());
            }
#else
            var entriesContainer = new VisualElement()
                .Border(1)
                .BorderColor(Color.black)
                .BorderRadius(5);
            output.Add(entriesContainer);
            entriesContainer.style.backgroundColor = new Color(0,0,0,0.1f);
            entriesContainer.style.minHeight = 20;

            entriesContainer.Add(RefreshOnChange(() => {
                var entries = new VisualElement();
                var size = list.arraySize;
                for (var i = 0; i < size; i++) {
                    var offset = i;
                    var el = list.GetArrayElementAtIndex(i);
                    var row = new VisualElement {
                        style = {
                            flexDirection = FlexDirection.Row
                        }
                    };
                    row.AddToClassList("vfListRow");
                    if (offset != size - 1) {
                        row.AddToClassList("vfList2019__notLastItem");
                    }
                    row.style.alignItems = Align.FlexStart;
                    entries.Add(row);

                    VisualElement data = (renderItem == null ? Prop(el) : renderItem(el, i)).Padding(5);
                    data.AddToClassList("vfListRowData");
                    data.style.flexGrow = 1;
                    row.Add(data);

                    row.userData = i;
                    CreateRightClickMenu(row);

                    data.AddToClassList("vfListRowButtons");
                }
                if (size == 0) {
                    if (onEmpty != null) {
                        entries.Add(onEmpty());
                    } else {
                        var label = WrappedLabel(Tr("vrcFuryEditorUtils.thisListIsEmpty")).Padding(5);
                        label.style.unityTextAlign = TextAnchor.MiddleCenter;
                        entries.Add(label);
                    }
                }
                return entries;
            }, list));

            var buttonRow = new VisualElement();
            buttonRow.style.flexDirection = FlexDirection.Row;
            output.Add(buttonRow);

            var buttonSpacer = new VisualElement();
            buttonRow.Add(buttonSpacer);
            buttonSpacer.style.flexGrow = 1;

            entriesContainer.style.borderBottomRightRadius = 0;
            var buttons = new VisualElement();
            buttons.AddToClassList("vfList2019__buttons");
            buttonRow.Add(buttons);

            var add = new Label("+");
            add.AddToClassList("vfList2019__button");
            add.AddManipulator(new Clickable(OnClickPlus));
            buttons.Add(add);
            
            var subtract = new Label("-");
            subtract.AddToClassList("vfList2019__button");
            subtract.AddManipulator(new Clickable(OnClickMinus));
            buttons.Add(subtract);
#endif
            return output;
        }

        public static VisualElement CheckboxPair(SerializedProperty first, string firstLabel, SerializedProperty second, string secondLabel) {
            var row = new VisualElement().Row();
            void Add(SerializedProperty value, SerializedProperty other, string label) {
                var toggle = new Toggle { name = label };
                toggle.SetValueWithoutNotify(value.boolValue);
                toggle.TrackProperty(value, p => toggle.SetValueWithoutNotify(p.boolValue));
                toggle.RegisterValueChangedCallback(evt => {
                    value.boolValue = evt.newValue;
                    if (!evt.newValue) other.boolValue = true;
                    value.serializedObject.ApplyModifiedProperties();
                });
                row.Add(BetterProp(null, label, fieldOverride: toggle).PaddingRight(5));
            }
            Add(first, second, firstLabel);
            Add(second, first, secondLabel);
            return row;
        }

        public static SerializedProperty AddToList(SerializedProperty list, Action<SerializedProperty> doWith = null) {
            list.serializedObject.Update();
            list.InsertArrayElementAtIndex(list.arraySize);
            var newEntry = list.GetArrayElementAtIndex(list.arraySize-1);
            list.serializedObject.ApplyModifiedProperties();

            // InsertArrayElementAtIndex makes a copy of the last element for some reason, instead of a fresh copy
            // We fix that here by finding the raw array and creating a fresh object for the new element
            if (newEntry.propertyType == SerializedPropertyType.ManagedReference) {
                newEntry.managedReferenceValue = null;
                list.serializedObject.ApplyModifiedPropertiesWithoutUndo();
            } else {
                if (list.GetObject() is IList listObj) {
                    var type = listObj[listObj.Count - 1].GetType();
                    if (type == typeof(string)) {
                        listObj[listObj.Count - 1] = "";
                    } else {
                        listObj[listObj.Count - 1] = Activator.CreateInstance(type);
                    }
                    list.serializedObject.Update();
                } else {
                    UnityEngine.Debug.LogError(Tr("vrcFuryEditorUtils.failedToFindThe"));
                }
            }

            if (doWith != null) {
                doWith(newEntry);
                list.serializedObject.ApplyModifiedPropertiesWithoutUndo();
            }

            return newEntry;
        }

        public static Label WrappedLabel(string text) {
            return new Label(text).TextWrap();
        }
        
        public static VisualElement BetterProp(
            SerializedProperty prop,
            string label = null,
            string tooltip = null,
            VisualElement fieldOverride = null,
            string placeholder = null
        ) {
            var el = Prop(prop, label, tooltip: tooltip, fieldOverride: fieldOverride, placeholder: placeholder);
            el.PaddingBottom(5);
            return el;
        }

        public static VisualElement AutoIdProp(SerializedProperty prop, string label, Func<string> getAutomaticId) {
            var textField = new TextFieldWithPlaceholder {
                bindingPath = prop.propertyPath
            };

            void RefreshAutoId() {
                textField.Placeholder = Tr("vrcFuryEditorUtils.automatic", getAutomaticId());
            }

            textField.RegisterValueChangedCallback(_ => {
                RefreshAutoId();
            });

            var output = Prop(
                prop,
                label,
                fieldOverride: textField,
                onChange: RefreshAutoId
            ).PaddingBottom(5);
            RefreshAutoId();
            return output;
        }

        public static (VisualElement, VisualElement) CreateTooltip(string label, string content) {
            VisualElement labelBox = null;
            if (label != null) {
                if (content == null) {
                    return (WrappedLabel(label), null);
                }

                labelBox = new VisualElement().Row();
                labelBox.Add(WrappedLabel(label));
                var im = new Image {
                    image = EditorGUIUtility.FindTexture("_Help"),
                    scaleMode = ScaleMode.ScaleToFit
                };
                labelBox.Add(im);
            }

            VisualElement tooltipBox = null;
            if (content != null && labelBox != null) {
                tooltipBox = Info(content);
                tooltipBox.AddToClassList("vfTooltip");
                tooltipBox.AddToClassList("vfTooltipHidden");
                labelBox.AddManipulator(new Clickable(e => {
                    tooltipBox.ToggleInClassList("vfTooltipHidden");
                }));
            }

            return (labelBox, tooltipBox);
        }
        
        public static VisualElement Prop(
            SerializedProperty prop,
            string label = null,
            int labelWidth = 100,
            Func<string,string> formatEnum = null,
            string tooltip = null,
            VisualElement fieldOverride = null,
            bool forceLabelOnOwnLine = false,
            Action onChange = null,
            string placeholder = null
        ) {
            VisualElement field = null;
            var isCheckbox = false;
            if (fieldOverride != null) {
                field = fieldOverride;
                isCheckbox = field is Toggle;
                if (placeholder != null && field is TextFieldWithPlaceholder textFieldOverride) {
                    textFieldOverride.Placeholder = placeholder;
                }
            } else if (prop == null) {
                field = WrappedLabel(Tr("vrcFuryEditorUtils.propIsNull"));
            } else {
                switch (prop.propertyType) {
                    case SerializedPropertyType.Vector4: {
                        field = new Vector4Field { bindingPath = prop.propertyPath };
                        break;
                    }
                    case SerializedPropertyType.Enum: {
                        field = new PopupField<string>(
                            prop.enumDisplayNames.ToList(),
                            prop.enumValueIndex,
                            formatSelectedValueCallback: formatEnum,
                            formatListItemCallback: formatEnum
                        ) { bindingPath = prop.propertyPath };
                        break;
                    }
                    case SerializedPropertyType.Boolean: {
                        var toggle = new Toggle { bindingPath = prop.propertyPath };
                        toggle.RegisterValueChangedCallback(e => {
                            onChange?.Invoke();
                        });
                        field = toggle;
                        break;
                    }
                    case SerializedPropertyType.Color: {
                        field = new ColorField { bindingPath = prop.propertyPath, hdr = true };
                        break;
                    }
                    case SerializedPropertyType.ObjectReference: {
                        var objectField = new ObjectField { bindingPath = prop.propertyPath };
                        objectField.objectType = GetPropertyType(prop);
                        field = objectField;
                        break;
                    }
                    case SerializedPropertyType.String: {
                        if (placeholder != null) {
                            var textField = new TextFieldWithPlaceholder {
                                bindingPath = prop.propertyPath,
                                Placeholder = placeholder
                            };
                            textField.RegisterValueChangedCallback(e => {
                                onChange?.Invoke();
                            });
                            field = textField;
                        }
                        break;
                    }
                    case SerializedPropertyType.Generic: {
                        if (prop.type == "State") {
                            return VRCFuryActionSetDrawer.render(prop, label, labelWidth, tooltip);
                        }

                        break;
                    }
                }
                if (field == null) {
                    field = new PropertyField(prop);
                }
                isCheckbox = prop.propertyType == SerializedPropertyType.Boolean;
            }

            field.AddToClassList("VrcFuryEditorProp");

            return AssembleProp(
                label,
                tooltip,
                field,
                isCheckbox,
                forceLabelOnOwnLine,
                labelWidth
            );
        }

        public static VisualElement AssembleProp(
            string label,
            string tooltip,
            VisualElement field,
            bool isCheckbox,
            bool forceLabelOnOwnLine,
            int labelWidth
        ) {
            var (labelBox, tooltipBox) = CreateTooltip(label, tooltip);
            var wrapper = new VisualElement();
            var addFieldLast = false;
            if (forceLabelOnOwnLine) {
                if (labelBox != null) {
                    wrapper.Add(labelBox);
                }
                addFieldLast = true;
            } else if (isCheckbox && labelBox != null) {
                var row = new VisualElement().Row().FlexShrink(0);
                field.style.paddingRight = 3;
                row.Add(field);
                labelBox.style.flexShrink = 1;
                row.Add(labelBox);
                wrapper.Add(row);
            } else if ((label != null && label.Length > 16) || labelBox == null || field == null) {
                if (labelBox != null) {
                    wrapper.Add(labelBox);
                }
                addFieldLast = true;
            } else {
                var labelRow = new VisualElement().Row();
                labelBox.style.minWidth = labelWidth;
                labelBox.style.flexGrow = 0;
                labelRow.Add(labelBox);

                field.style.flexGrow = 1;
                field.style.flexShrink = 1;
                labelRow.Add(field);

                wrapper.Add(labelRow);
            }

            if (tooltipBox != null) {
                wrapper.Add(tooltipBox);
            }
            if (field != null && addFieldLast) {
                wrapper.Add(field);
            }

            return wrapper;
        }

        public static VisualElement OnChange(SerializedProperty prop, Action changed) {
            // Lists intentionally track only their size, not edits to their children.
            var watched = prop.isArray && prop.propertyType != SerializedPropertyType.String
                ? prop.FindPropertyRelative("Array.size") : prop;
            var watcher = new VisualElement();
            if (watched.propertyPath.Contains(".Array.data[")) {
                // Older Unity cannot unregister a property tracker after its array element
                // is deleted. Track the object instead and resolve the property on each change.
                // This was fixed (no longer requiring this workaround) between 2022.3.6 and 2022.3.22
                var serialized = watched.serializedObject;
                var path = watched.propertyPath;
                watcher.RegisterCallback<AttachToPanelEvent>(_ => {
                    var hash = serialized.FindProperty(path)?.contentHash;
                    watcher.TrackSerializedObjectValue(serialized, _ => {
                        var current = serialized.FindProperty(path);
                        if (current == null) return;
                        var currentHash = current.contentHash;
                        if (currentHash == hash) return;
                        hash = currentHash;
                        changed();
                    });
                });
            } else {
                watcher.RegisterCallback<AttachToPanelEvent>(_ =>
                    watcher.TrackPropertyValue(watched, _ => changed()));
            }
            watcher.RegisterCallback<DetachFromPanelEvent>(_ => watcher.Unbind());
            return watcher;
        }

        // Keep manual UI synchronization on a separate tracker so rebinding the owner
        // does not replace its property tracking with Unity's field binding.
        public static void TrackProperty(this VisualElement owner, SerializedProperty prop, Action<SerializedProperty> changed) {
            owner.Add(OnChange(prop, () => changed(prop)));
        }

        public static void TrackEditorChanges(this VisualElement owner, Action changed) {
            var version = EditorChanges.Version;
            IVisualElementScheduledItem pending = null;
            void Refresh() {
                if (pending != null || version == EditorChanges.Version) return;
                pending = owner.ScheduleSafe(() => {
                    pending = null;
                    version = EditorChanges.Version;
                    changed();
                });
            }
            owner.RegisterCallback<AttachToPanelEvent>(_ => {
                EditorChanges.OnChanged += Refresh;
                Refresh();
            });
            owner.RegisterCallback<DetachFromPanelEvent>(_ => {
                EditorChanges.OnChanged -= Refresh;
                pending?.Pause();
                pending = null;
            });
        }
        
        public static VisualElement RefreshOnTrigger(Func<VisualElement> content, SerializedObject obj, out Action triggerRefresh) {
            var inner = new VisualElement();
            inner.Add(content());

            void Refresh() {
                inner.Unbind();
                inner.Clear();
                var newContent = content();
                inner.Add(newContent);
                inner.Bind(obj);
            }

            triggerRefresh = Refresh;
            return inner;
        }

        public static VisualElement RefreshOnChange(Func<VisualElement> content, params SerializedProperty[] props) {
            var container = new VisualElement();
            if (props.Length == 0 || props.Any(p => p == null))
                throw new Exception(Tr("vrcFuryEditorUtils.refreshonchangeReceivedNullProp"));
            container.Add(RefreshOnTrigger(content, props[0].serializedObject, out var triggerRefresh));
            foreach (var prop in props) {
                container.Add(OnChange(prop, triggerRefresh));
            }
            return container;
        }

        public const float MinNormalFloat = 1.17549435e-38f;

        // Animator evaluation can flush subnormals to zero. Step through normal floats and zero.
        private static float NextFloat(float input, int offset) {
            if (float.IsNaN(input) || float.IsPositiveInfinity(input) || float.IsNegativeInfinity(input))
                return input;

            const int minNormalBits = 0x00800000;
            var bits = BitConverter.SingleToInt32Bits(input);
            var magnitude = bits & int.MaxValue;
            if (magnitude == 0) return offset > 0 ? MinNormalFloat : -MinNormalFloat;
            var step = bits < 0 ? -offset : offset;
            var next = magnitude + step;
            if (next < minNormalBits) next = step > 0 ? minNormalBits : 0;
            return BitConverter.Int32BitsToSingle(next | (bits & int.MinValue));
        }

        public static float NextFloatUp(float input) {
            return NextFloat(input, 1);
        }
        public static float NextFloatDown(float input) {
            return NextFloat(input, -1);
        }

        public static VisualElement Section(string title = null, string subtitle = null) {
            var section = new VisualElement() {
                style = {
                    backgroundColor = new Color(0,0,0,0.1f),
                    marginTop = 5,
                    marginBottom = 10
                }
            }.Padding(5).BorderRadius(5);

            if (title != null || subtitle != null) {
                var header = new VisualElement().PaddingBottom(5);
                if (title != null) {
                    header.Add(WrappedLabel(title).Bold().TextAlign(TextAnchor.MiddleCenter));
                }
                if (subtitle != null) {
                    header.Add(WrappedLabel(subtitle).TextAlign(TextAnchor.MiddleCenter));
                }
                section.Add(header);
            }

            return section;
        }

        public static VisualElement Info(string message) {
            var el = new VisualElement() {
                style = {
                    backgroundColor = new Color(0,0,0,0.1f),
                    marginTop = 5,
                    marginBottom = 10,
                    flexDirection = FlexDirection.Row,
                    alignItems = Align.FlexStart
                }
            }.Padding(5).BorderRadius(5);
            el.Add(new Image {
                image = EditorGUIUtility.FindTexture("_Help"),
                scaleMode = ScaleMode.ScaleToFit
            }.FlexShrink(0));
            el.Add(WrappedLabel(message).FlexGrow(1));
            return el;
        }
        
        public static VisualElement Debug(string message = "", Func<string> refreshMessage = null, Func<VisualElement> refreshElement = null, float interval = 1) {

            var loggedError = false;
            if (refreshElement != null) {
                var holder = new VisualElement();
                void Update() {
                    holder.Clear();
                    try {
                        var newContent = refreshElement();
                        if (newContent != null) {
                            holder.Add(newContent);
                        }
                    } catch (Exception e) {
                        holder.Add(DebugBox(Tr("vrcFuryEditorUtils.errorRenderingDebugInfo", e.Message)));
                        if (!loggedError) {
                            loggedError = true;
                            UnityEngine.Debug.LogException(e);
                        }
                    }
                }
                Update();
                RefreshWhenChanged(holder, Update, interval);
                return holder;
            }

            var el = new VisualElement() {
                style = {
                    backgroundColor = new Color(0,0,0,0.1f),
                    marginTop = 5,
                    marginBottom = 10,
                    flexDirection = FlexDirection.Row,
                    alignItems = Align.FlexStart
                }
            }.Padding(5).BorderRadius(5);
            el.Add(new Image {
                image = EditorGUIUtility.FindTexture("d_Lighting"),
                scaleMode = ScaleMode.ScaleToFit
            });
            var rightColumn = new VisualElement();
            el.Add(rightColumn);
            rightColumn.Add(WrappedLabel(Tr("vrcFuryEditorUtils.debugInfo")).Bold());

            var label = WrappedLabel(message);
            rightColumn.Add(label);
            if (refreshMessage != null) {
                void Update() {
                    var show = false;
                    try {
                        label.text = refreshMessage();
                        show = !string.IsNullOrWhiteSpace(label.text);
                    } catch (Exception e) {
                        label.text = Tr("vrcFuryEditorUtils.error", e.Message);
                        show = true;
                    }
                    el.SetVisible(show);
                }

                Update();
                RefreshWhenChanged(label, Update, interval);
            }

            return el;
        }

        public static VisualElement Error(string message) {
            var i = Section().BorderColor(Color.red).Border(2);
            i.Add(WrappedLabel(message));
            return i;
        }

        public static VisualElement Warn(string message) {
            return Warn(WrappedLabel(message));
        }
        
        public static VisualElement Warn(VisualElement message) {
            var i = Section().BorderColor(Color.yellow).Border(2);
            i.Add(message);
            return i;
        }
        
        public static VisualElement DebugBox(string message) {
            var i = Section().BorderColor(Color.gray).Border(2);
            i.Add(WrappedLabel(message));
            return i;
        }
        
        public static Type GetManagedReferenceType(SerializedProperty prop) {
            var typename = prop.managedReferenceFullTypename;
            var i = typename.IndexOf(' ');
            if (i > 0) {
                var assemblyPart = typename.Substring(0, i);
                var nsClassnamePart = typename.Substring(i);
                return Type.GetType($"{nsClassnamePart}, {assemblyPart}");
            }
            return null;
        }
        
        public static string GetManagedReferenceTypeName(SerializedProperty prop) {
            return GetManagedReferenceType(prop)?.Name;
        }

        /**
         * VRLabs Ragdoll System makes a copy of the entire armature, including VRCFury components,
         * which can result in a lot of duplicates.
         */
        public static bool IsInRagdollSystem(VFGameObject obj) {
            while (obj != null) {
                if (obj.name == "Ragdoll System") return true;
                if (obj.name == "CarbonCopy Container") return true;
                // DexClone_worldSpace/CloneContainer0?
                if (obj.name.StartsWith("CloneContainer")) return true;
                if (obj.name == "DexClone_worldSpace") return true;
                if (obj.name == "CCopy World Space") return true;
                obj = obj.parent;
            }
            return false;
        }
        
        public static void HoverHighlight(VisualElement el) {
            var oldBg = new StyleColor();
            
            el.RegisterCallback<MouseOverEvent>(e => {
                oldBg = el.style.backgroundColor;
                float FadeUp(float val) {
                    return (1 - val) * 0.1f + val;
                }
                var newBg = oldBg.keyword == StyleKeyword.Undefined
                    ? new Color(FadeUp(oldBg.value.r), FadeUp(oldBg.value.g), FadeUp(oldBg.value.b))
                    : new Color(1, 1, 1, 0.1f);
                el.style.backgroundColor = newBg;
            });
            el.RegisterCallback<MouseOutEvent>(e => {
                el.style.backgroundColor = oldBg;
            });
        }

        public static string Rev(string s) {
            var charArray = s.ToCharArray();
            Array.Reverse(charArray);
            return new string(charArray);
        }
        
        public static T GetResource<T>(string path) where T : Object {
            var resourcesPath = AssetDatabase.GUIDToAssetPath("c4e4fa889bc2bc54abfc219a5424b763");
            return AssetDatabase.LoadAssetAtPath<T>($"{resourcesPath}/{path}");
        }

        public static T LoadGuid<T>(string guid) where T : Object {
            var path = AssetDatabase.GUIDToAssetPath(guid);
            if (string.IsNullOrWhiteSpace(path)) return null;
            return AssetDatabase.LoadAssetAtPath<T>(path);
        }
        
        private abstract class PropsReflection : ReflectionHelper {
            private static readonly Type ScriptAttributeUtility = ReflectionUtils.GetTypeFromAnyAssembly("UnityEditor.ScriptAttributeUtility");
            public delegate FieldInfo GetFieldInfoFromProperty_(SerializedProperty property, out System.Type type);
            public static readonly GetFieldInfoFromProperty_ GetFieldInfoFromProperty = ScriptAttributeUtility?.GetMatchingDelegate<GetFieldInfoFromProperty_>("GetFieldInfoFromProperty");
        }
        public static Type GetPropertyType(SerializedProperty prop) {
            if (PropsReflection.GetFieldInfoFromProperty == null) {
                throw new Exception(Tr("vrcFuryEditorUtils.failedToDetermineProperty2"));
            }
            PropsReflection.GetFieldInfoFromProperty(prop, out var type);
            if (type == null) {
                throw new Exception(Tr("vrcFuryEditorUtils.failedToDetermineProperty", prop.propertyPath));
            }
            return type;
        }

        public static VisualElement CheckboxList(SerializedProperty depthActionsList, string label, string tooltip, string sectionTitle, VisualElement sectionBody = null) {
            if (sectionBody == null) sectionBody = List(depthActionsList);
            var container = new VisualElement();
            var enabledCheckbox = new Toggle();
            container.Add(BetterProp(
                null,
                label,
                tooltip: tooltip,
                fieldOverride: enabledCheckbox
            ));
            var section = Section(sectionTitle);
            section.Add(sectionBody);
            container.Add(section);

            enabledCheckbox.RegisterValueChangedCallback(e => {
                if (e.newValue) {
                    section.SetVisible(true);
                } else {
                    depthActionsList.ClearArray();
                    depthActionsList.serializedObject.ApplyModifiedProperties();
                    UpdateState();
                }
            });

            void UpdateState() {
                var show = depthActionsList.arraySize > 0;
                section.SetVisible(show);
                enabledCheckbox.SetValueWithoutNotify(show);
            }
            container.Add(OnChange(depthActionsList, UpdateState));
            UpdateState();
            return container;
        }

        public static VisualElement FilteredGameObjectProp<T>(SerializedProperty prop) where T : UnityEngine.Component {
            var output = new VisualElement();

            var visibleField = new ObjectField();
            output.Add(visibleField);
            visibleField.objectType = typeof(T);
            visibleField.RegisterValueChangedCallback(e => {
                GameObject go = null;
                if (e.newValue is T r && r != null) {
                    go = r.owner();
                }
                prop.objectReferenceValue = go;
                prop.serializedObject.ApplyModifiedProperties();
            });

            void UpdateState() {
                Object shown = null;
                var obj = prop.objectReferenceValue as GameObject;
                if (obj != null) {
                    var r = obj.GetComponent<T>();
                    shown = r;
                }
                visibleField.SetValueWithoutNotify(shown);
            }
            output.Add(OnChange(prop, UpdateState));
            UpdateState();
            return output;
        }
    }
}
