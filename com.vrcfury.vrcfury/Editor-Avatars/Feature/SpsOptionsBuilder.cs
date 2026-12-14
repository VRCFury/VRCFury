using static VF.Localization.VFLocale;
using UnityEditor;
using UnityEngine.UIElements;
using Toggle = UnityEngine.UIElements.Toggle;
using VF.Feature.Base;
using VF.Inspector;
using VF.Model.Feature;
using VF.Utils;

namespace VF.Feature {
    [FeatureTitle("spsOptionsBuilder.title")]
    [FeatureOnlyOneAllowed]
    [FeatureRootOnly]
    internal class SpsOptionsBuilder : FeatureBuilder<SpsOptions> {

        [FeatureEditor]
        public static VisualElement Editor(SerializedProperty prop, VFGameObject avatarObject) {
            var c = new VisualElement();
            var menu = VRCFuryEditorUtils.Section(Tr("spsOptionsBuilder.spsMenu"));
            menu.Add(MoveMenuItemBuilder.SelectButton(
                avatarObject,
                true,
                prop.FindPropertyRelative("menuPath"),
                append: () => Tr("spsOptionsBuilder.sps"),
                label: Tr("spsOptionsBuilder.pathOverride"),
                selectLabel: Tr("spsOptionsBuilder.select"),
                placeholder: Tr("spsOptionsBuilder.sps")
            ));
            menu.Add(VRCFuryEditorUtils.Prop(prop.FindPropertyRelative("menuIcon"), Tr("spsOptionsBuilder.iconOverride")));
            menu.Add(VRCFuryEditorUtils.Prop(prop.FindPropertyRelative("saveSockets"), Tr("spsOptionsBuilder.saveActiveSocketsBetween")));
            c.Add(menu);

            var compatibility = VRCFuryEditorUtils.Section(Tr("spsOptionsBuilder.legacyCompatibility"));
            var plugs = prop.FindPropertyRelative("legacyModeAvailable");
            var sockets = prop.FindPropertyRelative("legacySocketCompatibility");
            void CompatibilityCheckbox(string propertyName, string label, string penalty, SerializedProperty enabledWhen = null) {
                VisualElement Checkbox() {
                    if (enabledWhen == null || enabledWhen.boolValue) {
                        return VRCFuryEditorUtils.Prop(prop.FindPropertyRelative(propertyName), label);
                    }
                    var disabled = VRCFuryEditorUtils.Prop(null, label, fieldOverride: new Toggle());
                    disabled.SetEnabled(false);
                    return disabled;
                }
                compatibility.Add(enabledWhen == null ? Checkbox() : VRCFuryEditorUtils.RefreshOnChange(Checkbox, enabledWhen));
                var subtitle = VRCFuryEditorUtils.WrappedLabel(penalty).PaddingLeft(18);
                subtitle.style.fontSize = 11;
                subtitle.style.opacity = 0.75f;
                subtitle.style.marginBottom = 6;
                compatibility.Add(subtitle);
            }
            CompatibilityCheckbox("legacyModeAvailable", Tr("spsOptionsBuilder.dpsTpsSps1Sps22"),
                Tr("spsOptionsBuilder.makesYourSocketsWork"));
            CompatibilityCheckbox("legacySocketCompatibility", Tr("spsOptionsBuilder.dpsTpsSps1Sps2"),
                Tr("spsOptionsBuilder.makesYourPlugsWork"));
            CompatibilityCheckbox("tpsDepthAnimationCompatibility", Tr("spsOptionsBuilder.tpsPlugAnimationsNot"),
                Tr("spsOptionsBuilder.addsContactSenderPer"), enabledWhen: plugs);
            CompatibilityCheckbox("addDpsTipLight", Tr("spsOptionsBuilder.dpsSocketAnimationsNot"),
                Tr("spsOptionsBuilder.addsLightPerPlug"), enabledWhen: sockets);
            var dps = prop.FindPropertyRelative("addDpsTipLight");
            compatibility.Add(VRCFuryEditorUtils.RefreshOnChange(() => {
                var controls = new VisualElement();
                if (!plugs.boolValue && !(sockets.boolValue && dps.boolValue)) return controls;
                controls.Add(VRCFuryEditorUtils.WrappedLabel(Tr("spsOptionsBuilder.legacyModeMenu")).Bold());
                controls.Add(VRCFuryEditorUtils.WrappedLabel(Tr("spsOptionsBuilder.onlyOneSocketCan")));
                controls.Add(VRCFuryEditorUtils.BetterProp(prop.FindPropertyRelative("legacyModeEnabledOnAvatarLoad"), Tr("spsOptionsBuilder.defaultOn")));
                controls.Add(VRCFuryEditorUtils.BetterProp(prop.FindPropertyRelative("legacyModeSaved"), Tr("spsOptionsBuilder.saveSettingBetweenWorlds")));
                return controls;
            }, plugs, sockets, dps));
            c.Add(compatibility);
            var autoAvailable = prop.FindPropertyRelative("autoModeAvailable");
            c.Add(VRCFuryEditorUtils.BetterProp(autoAvailable, Tr("spsOptionsBuilder.includeAutoModeIn")));
            c.Add(VRCFuryEditorUtils.RefreshOnChange(() => {
                if (!autoAvailable.boolValue) return new VisualElement();
                var auto = VRCFuryEditorUtils.Section(Tr("spsOptionsBuilder.autoMode"), Tr("spsOptionsBuilder.automaticallyActivatesASocket"));
                auto.Add(VRCFuryEditorUtils.BetterProp(prop.FindPropertyRelative("autoModeDefaultOn"), Tr("spsOptionsBuilder.defaultOn")));
                auto.Add(VRCFuryEditorUtils.BetterProp(prop.FindPropertyRelative("autoModeSaved"), Tr("spsOptionsBuilder.saveSettingBetweenWorlds")));
                return auto;
            }, autoAvailable));
            return c;
        }
    }
}
