using static VF.Localization.VFLocale;
using UnityEditor;
using UnityEngine.UIElements;
using VF.Feature.Base;
using VF.Injector;
using VF.Inspector;
using VF.Model.Feature;
using VF.Service;

namespace VF.Feature {

    [FeatureTitle("toesBuilder.title")]
    [FeatureRootOnly]
    internal class ToesBuilder : FeatureBuilder<Toes> {
        [VFAutowired] private readonly GlobalsService globals;

        [FeatureBuilderAction]
        public void Apply() {
            var toes = new Puppet {
                name = "Toes"
            };
            toes.stops.Add(new Puppet.Stop(0,-1,model.down));
            toes.stops.Add(new Puppet.Stop(0,1,model.up));
            toes.stops.Add(new Puppet.Stop(-1,0,model.splay));
            toes.stops.Add(new Puppet.Stop(1,0,model.splay));
            if (toes.stops.Count > 0) {
                globals.addOtherFeature(toes);
            }
        }

        [FeatureEditor]
        public static VisualElement Editor(SerializedProperty prop) {
            var content = new VisualElement();
            content.Add(VRCFuryActionSetDrawer.render(prop.FindPropertyRelative("down"), Tr("toesBuilder.down")));
            content.Add(VRCFuryActionSetDrawer.render(prop.FindPropertyRelative("up"), Tr("toesBuilder.up")));
            content.Add(VRCFuryActionSetDrawer.render(prop.FindPropertyRelative("splay"), Tr("toesBuilder.splay")));
            return content;
        }
    }

}
