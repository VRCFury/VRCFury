using static VF.Localization.VFLocale;
using System.Collections.Generic;
using System.Linq;
using VF.Feature;
using VF.Feature.Base;
using VF.Injector;
using VF.Model.Feature;
using VF.Utils;

namespace VF.Service {
    [VFService]
    internal class MenuChangesService {
        [VFAutowired] private readonly GlobalsService globals;
        [VFAutowired] private readonly MenuService menuService;
        private MenuManager menu => menuService.GetMenu();
        private readonly List<(NewFeatureModel model, BuildScope.Snapshot scope)> extraPreActions = new();

        public void AddExtraAction(NewFeatureModel model) {
            extraPreActions.Add((model, BuildScope.Capture()));
        }

        [FeatureBuilderAction(FeatureOrder.MoveMenuItems)]
        public void Apply() {
            var allActions = extraPreActions.ToList();
            foreach (var builder in globals.allBuildersInRun) {
                NewFeatureModel model = builder switch {
                    MoveMenuItemBuilder move => move.model,
                    SetIconBuilder icon => icon.model,
                    _ => null
                };
                if (model != null) allActions.Add((model, BuildScope.Capture(globals.DescribeFeature(builder))));
            }
            var iconChanges = allActions.Where(action => action.model is SetIcon).ToList();

            void ApplyIcons(string trigger = null) {
                foreach (var action in iconChanges.ToArray()) {
                    var iconChange = (SetIcon)action.model;
                    var found = BuildScope.Run(
                        action.scope,
                        () => BuildScope.Run(trigger, () => menu.TrySetIcon(iconChange.path, iconChange.icon.Get()))
                    );
                    if (found) {
                        iconChanges.Remove(action);
                    }
                }
            }

            ApplyIcons();
            foreach (var (model, scope) in allActions) {
                if (model is not MoveMenuItem move) continue;
                if (!BuildScope.Run(scope, () => menu.Move(move.fromPath, move.toPath))) continue;
                var rule = string.IsNullOrWhiteSpace(move.toPath)
                    ? $"the removal rule for {move.fromPath}"
                    : $"the move rule from {move.fromPath} to {move.toPath}";
                if (scope != null) rule += Tr("menuChangesService.configuredBy", scope.Description);
                ApplyIcons(Tr("menuChangesService.appliedOnRetryAfter", rule));
            }
        }
    }
}
