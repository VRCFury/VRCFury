using VF.Builder;
using VF.Hooks.UnityFixes;
using VF.Service;
using VF.Service.Compressor;
using VF.Utils;
using VF.Utils.Controller;
using VRC.SDK3.Avatars.Components;

namespace VF.Hooks {
    internal class ParameterCompressorHook : VrcfAvatarPreprocessor {
        protected override int order => int.MaxValue - 100;

        protected override void Process(VFGameObject avatarObject) {
            using (SkipAssetPostprocessorsForVrcfAssetWritesHook.Suppress()) {
                VRCFuryAssetDatabase.WithAssetEditing(() => {
                    var injector = VRCFuryInjectorBuilder.GetInjector(avatarObject.GetComponent<VRCAvatarDescriptor>());
                    injector.GetService<ControllersService>().ClearCache(applyBaseMask: false);
                    var expressionParams = injector.GetService<ExpressionParamsService>();
                    expressionParams.ClearCache();
                    injector.GetService<ParameterCompressorService>().Apply();
                    injector.GetService<SaveDebugCopiesService>().SaveEnd();
                    // This is the last VRCFury pass that saves avatar assets.
                    var workLog = injector.GetService<WorkLogService>();
                    expressionParams.WriteBuildReport(workLog);
                    var bindingReport = injector.GetService<AnimationBindingReportService>();
                    bindingReport.AttachDebugComponents();
                    bindingReport.WriteTo(workLog);
                    workLog.Write(injector.GetService<SaveAssetsService>().Session.OutputDir);
                });
            }
        }
    }
}
