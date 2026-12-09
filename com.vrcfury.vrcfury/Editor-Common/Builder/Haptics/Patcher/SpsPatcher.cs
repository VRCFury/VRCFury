using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Rendering;
using UnityEngine;
using VF.Exceptions;
using VF.Utils;

namespace VF.Builder.Haptics.Patcher {
    internal sealed class SpsPatcher {
        [ReflectionHelperOptional]
        private abstract class LilReflection : ReflectionHelper {
            public static readonly Type LilShaderContainer = ReflectionUtils.GetTypeFromAnyAssembly("lilToon.lilShaderContainer");
            public static readonly MethodInfo UnpackContainer = LilShaderContainer?.GetMethods()
                .FirstOrDefault(m => m.Name == "UnpackContainer" && m.GetParameters().Length == 2);
            public static readonly FieldInfo ShaderLibsPath = LilShaderContainer?.VFStaticField("shaderLibsPath");
        }

        [ReflectionHelperOptional]
        private abstract class ShaderGraphReflection : ReflectionHelper {
            public static readonly MethodInfo GetShaderText = ReflectionUtils
                .GetTypeFromAnyAssembly("UnityEditor.ShaderGraph.ShaderGraphImporter")
                ?.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
                .FirstOrDefault(m => m.Name == "GetShaderText" && m.GetParameters().Length == 4
                    && m.GetParameters()[3].IsOut);
        }

        internal const string ShaderNamePrefix = "Hidden/SPSPatched/";
        internal const string LockedShaderNamePrefix = "Hidden/Locked/SPSPatched/";
        private const string HashBuster = "79";
        internal const string ShaderCacheDirectory = "SPS-" + HashBuster;
        internal const string ShaderCacheFolder = TmpFilePackage.TmpDirPath + "/" + ShaderCacheDirectory + "/";
        // Leave fallback selection to Unity until SPS needs to rewrite a fallback pass.
        private static readonly bool PatchFallbacks = false;
        private static readonly Regex PcssCustomIncludeRegex = new("(?m)^(\\s*#include\\s*\"[^\"]*[\\\\/]custom\\.hlsl\"\\s*)$", RegexOptions.Compiled);
        private static readonly Regex UrpSubShaderRegex = new(@"""RenderPipeline""\s*=\s*""UniversalPipeline""", RegexOptions.Compiled);
        private static readonly Regex SkippedLightModeRegex = new(@"""LightMode""\s*=\s*""(?:Meta|Never)""", RegexOptions.Compiled);
        
        private readonly ShaderIncludeResolver includeResolver = new();
        private readonly Dictionary<(Shader shader, bool keepImports, bool hasBlendshapes), Shader> patchedShaders = new();
        private readonly Dictionary<string, bool> packageRequirementsMet = new();
        private readonly HashSet<Shader> preparingShaders = new();

        public static void Patch(Material mat, bool keepImports, bool hasBlendshapes) {
            new SpsPatcher().PatchMaterial(mat, keepImports, hasBlendshapes);
        }

        internal void PatchMaterial(Material mat, bool keepImports, bool hasBlendshapes) {
            if (!mat.shader) return;
            if (mat.shader.name == "VRChat/Mobile/Particles/Additive") return;
            SpsPlugReceiverService.RequireMaterialContacts();
            try {
                var renderQueue = mat.renderQueue;
                PatchUnsafe(mat, keepImports, hasBlendshapes);
                mat.renderQueue = renderQueue;
            } catch(SpsErrorMatException e) {
                var msg = $"Your avatar is using a material ({mat.name}) that couldn't load properly.\n\n" +
                          $"The shader used by this material may be broken or out of date in your project. Ask the creator of this asset what shader and version should be used.";
                if (e.Message != null) {
                    msg += "\n\n" + e.Message;
                }
                throw new SneakyException(msg);
            } catch (Exception e) {
                throw new ExceptionWithCause(
                    $"Failed to patch shader with SPS. Report this on the VRCFury Discord. " +
                    $"Maybe this shader isn't supported yet: {mat.shader.name}",
                    e
                );
            }
        }

        /**
         * PCSS has a broken META pass which does not compile.
         * Rather than wait, we can just patch it here.
         */
        private static string ApplyPcssFix(Shader shader, string contents) {
            if (shader == null) return contents;
            if (shader.name.IndexOf("PCSS", StringComparison.OrdinalIgnoreCase) < 0) return contents;
            return PcssCustomIncludeRegex.Replace(
                contents,
                "$1\n#undef LIL_V2F_POSITION_WS",
                1
            );
        }

        private void PatchUnsafe(Material mat, bool keepImports, bool hasBlendshapes) {
            var newShader = GetPatchedShader(mat.shader, keepImports, hasBlendshapes);
            ShaderExtensions.WithAsyncCompilationDuringBuild(() => mat.shader = newShader);
            mat.enableInstancing = false;
            mat.Dirty();
        }

        private class PatchResult {
            public Shader shader;
            public Shader source;
            public string name;
            public string path;
            public string contents;
        }

        private Shader GetPatchedShader(
            Shader shader,
            bool keepImports,
            bool hasBlendshapes
        ) {
            var key = (shader, keepImports, hasBlendshapes);
            if (patchedShaders.TryGetValue(key, out var cached) && cached != null) return cached;

            var pending = new List<PatchResult>();
            var root = PrepareShader(
                shader,
                keepImports,
                hasBlendshapes,
                null,
                pending
            );
            if (pending.Count > 0) {
                if (keepImports) ImportShadersInOrder(pending);
                else CreateShaderAssets(pending);
            }
            return patchedShaders[key] = root.shader;
        }

        /** Plans a shader and its dependencies, guarding against cycles in the reference chain. */
        private PatchResult PrepareShader(
            Shader shader,
            bool keepImports,
            bool hasBlendshapes,
            string parentHash,
            List<PatchResult> pending,
            HashSet<string> requiredPasses = null,
            bool optionalFallback = false
        ) {
            if (!preparingShaders.Add(shader)) {
                if (optionalFallback) return null;
                throw new Exception($"Circular UsePass reference to {shader.name}");
            }
            try {
                return PrepareShaderCore(shader, keepImports, hasBlendshapes, parentHash, pending, requiredPasses, optionalFallback);
            } finally {
                preparingShaders.Remove(shader);
            }
        }

        /** Prepares source for one shader and queues it after its dependencies. */
        private PatchResult PrepareShaderCore(
            Shader shader,
            bool keepImports,
            bool hasBlendshapes,
            string parentHash,
            List<PatchResult> pending,
            HashSet<string> requiredPasses,
            bool optionalFallback
        ) {
            var pathToSps = GetPathToSps();
            var sourcePath = ResolveShaderSource(shader, optionalFallback);
            if (sourcePath == null) return null;
            var hash = GetPatchHash(
                sourcePath,
                pathToSps,
                keepImports,
                hasBlendshapes,
                parentHash,
                requiredPasses
            );

            string newShaderName;
            if (shader.name.StartsWith("Hidden/Locked/")) {
                // Special case for Poiyomi
                // This prevents Poiyomi from complaining that the mat isn't locked and bailing on the build
                newShaderName = LockedShaderNamePrefix + hash;
            } else {
                newShaderName = ShaderNamePrefix + hash;
            }
            var path = $"{TmpFilePackage.GetPath()}/{ShaderCacheDirectory}/{hash}.{(keepImports ? "shader" : "asset")}";
            var alreadyExists = Shader.Find(newShaderName);
            var loadNativeAsset = !alreadyExists && !keepImports;
            if (loadNativeAsset) alreadyExists = AssetDatabase.LoadAssetAtPath<Shader>(path);
            if (alreadyExists != null && alreadyExists.name == newShaderName && !ShaderUtil.ShaderHasError(alreadyExists)) {
                if (loadNativeAsset) ShaderUtil.RegisterShader(alreadyExists);
                return new PatchResult {
                    shader = alreadyExists,
                    name = newShaderName
                };
            }

            var contents = ReadShaderSource(sourcePath);
            if (contents.Contains("PackageRequirements")) {
                contents = ShaderLabParser.WithEachSubShader(contents, subShader => {
                    if (!MeetsPackageRequirements(subShader)) return null;
                    return ShaderLabParser.WithEachPass(subShader, pass => MeetsPackageRequirements(pass) ? pass : null, null);
                });
            }
            if (requiredPasses != null) contents = KeepOnlyRequiredPasses(shader, contents, requiredPasses);
            contents = ApplyPcssFix(shader, contents);
            contents = SpsProgramPatcher.DisableLegacyDeformation(contents);

            if (contents.Contains("_SPS_Bake")) {
                throw new Exception("Shader appears to already be patched, which should be impossible");
            }

            var properties = parentHash == null ? includeResolver.ReadExpandedFile($"{pathToSps}/deform/sps_props.cginc") : null;
            contents = RewriteShaderHeader(contents, newShaderName, properties);

            string spsMain;
            if (keepImports) {
                spsMain = $"{(hasBlendshapes ? "#define SPS_HAS_BLENDSHAPES\n" : "")}#include \"{pathToSps}/deform/sps_main.cginc\"";
            } else {
                spsMain = (hasBlendshapes ? "#define SPS_HAS_BLENDSHAPES\n" : "")
                    + includeResolver.ReadExpandedFile($"{pathToSps}/deform/sps_main.cginc");
            }
            
            var cgIncludes = new StringBuilder();
            var hlslIncludes = new StringBuilder();
            ShaderLabParser.WithEachIncludeBlock(contents, (include, isCg) => {
                (isCg ? cgIncludes : hlslIncludes).Append(include).Append('\n');
            });
            var cgHeader = cgIncludes.ToString();
            var hlslHeader = hlslIncludes.ToString();

            var patchedPrograms = 0;
            var passNum = 0;
            contents = ShaderLabParser.WithEachSubShader(contents, subShader => {
                if (IsUrpSubShader(subShader)) return subShader;
                return ShaderLabParser.WithEachPass(subShader,
                    pass => {
                        passNum++;
                        try {
                            var (newPass, num) = PatchPass(pass, spsMain, cgHeader, hlslHeader, false);
                            patchedPrograms += num;
                            return newPass;
                        } catch (Exception e) {
                            throw new ExceptionWithCause($"Failed to patch pass #{passNum}", e);
                        }
                    },
                    rest => {
                        try {
                            var (newRest, num) = PatchPass(rest, spsMain, cgHeader, hlslHeader, true);
                            patchedPrograms += num;
                            return newRest;
                        } catch (Exception e) {
                            throw new ExceptionWithCause($"Failed to patch non-pass segment", e);
                        }
                    }
                );
            });
            var referenced = PatchShaderReferences(contents, keepImports, hasBlendshapes, hash, pending);
            contents = referenced.contents;
            if (patchedPrograms == 0 && !referenced.patched) {
                if (optionalFallback) return null;
                throw new Exception("No programs found");
            }

            var patch = new PatchResult {
                source = shader,
                name = newShaderName,
                path = path,
                contents = contents
            };
            pending.Add(patch);
            return patch;
        }

        /**
         * Patches shaders referenced by UsePass before their consumer. When enabled, fallback
         * patching keeps the original reference if its shader has no patchable source or passes.
         */
        private (string contents, bool patched) PatchShaderReferences(
            string contents,
            bool keepImports,
            bool hasBlendshapes,
            string hash,
            List<PatchResult> pending
        ) {
            if (!contents.Contains("UsePass")
                && (!PatchFallbacks || contents.IndexOf("Fallback", StringComparison.OrdinalIgnoreCase) < 0)) {
                return (contents, false);
            }
            var references = new List<(string shader, string pass, int start, int end)>();
            foreach (var block in ShaderLabParser.ReadBlocks(contents)) {
                if (block.kind != "UsePass" && (!PatchFallbacks || block.kind != "Fallback")) continue;
                var target = contents.Substring(block.bodyStart, block.bodyEnd - block.bodyStart);
                if (block.kind == "UsePass") {
                    var separator = target.LastIndexOf('/');
                    if (separator < 0) continue;
                    references.Add((target.Substring(0, separator), target.Substring(separator + 1), block.bodyStart, block.bodyEnd));
                } else {
                    references.Add((target, null, block.bodyStart, block.bodyEnd));
                }
            }
            var children = new Dictionary<string, string>();
            foreach (var group in references.GroupBy(reference => reference.shader)) {
                var usePasses = group.Where(reference => reference.pass != null)
                    .Select(reference => reference.pass).ToHashSet(StringComparer.OrdinalIgnoreCase);
                var shader = Shader.Find(group.Key);
                if (!shader) {
                    if (usePasses.Count > 0) throw new Exception("Failed to find included shader: " + group.Key);
                    continue;
                }
                var child = PrepareShader(
                    shader,
                    keepImports,
                    hasBlendshapes,
                    hash,
                    pending,
                    requiredPasses: group.Any(reference => reference.pass == null) ? null : usePasses,
                    optionalFallback: usePasses.Count == 0
                );
                if (child != null) children.Add(group.Key, child.name);
            }
            if (children.Count == 0) return (contents, false);

            var output = new StringBuilder(contents.Length);
            var copiedThrough = 0;
            foreach (var reference in references) {
                if (!children.TryGetValue(reference.shader, out var name)) continue;
                output.Append(contents, copiedThrough, reference.start - copiedThrough).Append(name);
                if (reference.pass != null) output.Append('/').Append(reference.pass);
                copiedThrough = reference.end;
            }
            return (output.Append(contents, copiedThrough, contents.Length - copiedThrough).ToString(), true);
        }

        /** Uses Unity's own importer to evaluate the requirements of a SubShader or Pass. */
        private bool MeetsPackageRequirements(string body) {
            if (!body.Contains("PackageRequirements")) return true;
            var requirements = ShaderLabParser.ReadBlocks(body)
                .FirstOrDefault(block => block.depth == 0 && block.kind == "PackageRequirements");
            if (requirements.kind == null) return true;
            var declaration = body.Substring(requirements.start, requirements.end - requirements.start);
            if (packageRequirementsMet.TryGetValue(declaration, out var cached)) return cached;

            // The unconditional pass keeps the probe valid when Unity excludes the second pass.
            var probe = ShaderUtil.CreateShaderAsset(
                "Shader \"Hidden/VRCFury/Package Requirements Probe\" { SubShader { Pass {} Pass { "
                + declaration + " } } }",
                compileInitialShaderVariants: false
            );
            try {
                var data = ShaderUtil.GetShaderData(probe);
                var met = data.SerializedSubshaderCount != 0 && data.GetSerializedSubshader(0).PassCount == 2;
                return packageRequirementsMet[declaration] = met;
            } finally {
                UnityEngine.Object.DestroyImmediate(probe);
            }
        }

        /** Renames the shader and adds SPS properties to its Properties block, creating one if needed. */
        private static string RewriteShaderHeader(string contents, string newName, string properties) {
            var declaration = ShaderLabParser.ReadShaderDeclaration(contents)
                ?? throw new VRCFBuilderException("Failed to find the shader declaration.");
            var (nameStart, nameLength, brace) = declaration;

            if (properties != null) {
                var block = ShaderLabParser.ReadBlocks(contents).FirstOrDefault(b => b.kind == "Properties" && b.depth == 0);
                // ShaderLab also allows shaders without a Properties block.
                contents = block.kind == null
                    ? contents.Insert(brace + 1, $"\nProperties {{\n{properties}\n}}\n")
                    : contents.Insert(block.bodyStart, $"\n{properties}\n");
            }

            return contents.Remove(nameStart, nameLength).Insert(nameStart, newName);
        }

        private static string KeepOnlyRequiredPasses(Shader shader, string contents, HashSet<string> requiredPasses) {
            // This copy is private to its UsePass consumer. Keep more complex layouts intact
            // because other subshaders and generated passes can determine pass availability.
            var shaderData = ShaderUtil.GetShaderData(shader);
            if (shaderData.SerializedSubshaderCount != 1) return contents;
            var subShaderData = shaderData.GetSerializedSubshader(0);
            var passCount = subShaderData.PassCount;
            var passIndex = 0;
            var subShaderCount = 0;
            var canTrim = true;
            var hasPatchedPass = false;
            var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var trimmed = ShaderLabParser.WithEachSubShader(contents, subShader => {
                if (++subShaderCount > 1 || IsUrpSubShader(subShader)) return subShader;
                return ShaderLabParser.WithEachPass(
                    subShader,
                    pass => {
                        var blocks = ShaderLabParser.ReadBlocks(pass).Where(block => block.depth == 0).ToArray();
                        var name = blocks.FirstOrDefault(block => block.kind == "Name");
                        var passName = name.kind == null ? null : pass.Substring(name.bodyStart, name.bodyEnd - name.bodyStart);
                        if (passIndex >= passCount || !string.Equals(
                                passName,
                                subShaderData.GetPass(passIndex++).Name,
                                StringComparison.OrdinalIgnoreCase
                            )) {
                            canTrim = false;
                            return pass;
                        }
                        if (!requiredPasses.Contains(passName)) return null;
                        found.Add(passName);
                        hasPatchedPass |= blocks.Any(block => block.kind == "CGPROGRAM" || block.kind == "HLSLPROGRAM")
                            && !SkippedLightModeRegex.IsMatch(pass);
                        return pass;
                    },
                    rest => {
                        canTrim &= !ShaderLabParser.ReadBlocks(rest).Any(block => block.depth == 0
                            && (block.kind == "CGPROGRAM" || block.kind == "HLSLPROGRAM" || block.kind == "UsePass"));
                        return rest;
                    }
                );
            });
            return subShaderCount == 1 && passIndex == passCount && canTrim && hasPatchedPass && found.SetEquals(requiredPasses)
                ? trimmed : contents;
        }

        /**
         * The list is ordered with UsePass targets before their parents. Register each
         * shader by name so Unity can resolve those passes while imports are paused.
         */
        private static void CreateShaderAssets(List<PatchResult> pending) {
            foreach (var patch in pending) {
                var shader = ShaderUtil.CreateShaderAsset(patch.contents, compileInitialShaderVariants: false);
                BinaryContainer container = null;
                try {
                    ValidatePatchedShader(patch, shader);
                    // Unity's YAML writer can produce unreadable files for large generated shaders.
                    container = ScriptableObject.CreateInstance<BinaryContainer>();
                    VRCFuryAssetDatabase.SaveAsset(container, patch.path, subAssets: new[] { shader });
                    if (!shader.IsSaved()) {
                        throw new VRCFBuilderException($"Failed to save the generated SPS shader at {patch.path}.");
                    }
                    ShaderUtil.RegisterShader(shader);
                    patch.shader = shader;
                } catch {
                    if (shader != null && !shader.IsSaved()) UnityEngine.Object.DestroyImmediate(shader);
                    if (container != null && !container.IsSaved()) UnityEngine.Object.DestroyImmediate(container);
                    throw;
                }
            }
        }

        internal static void DeleteOldShaderCaches(string tmpDir) {
            foreach (var folder in AssetDatabase.GetSubFolders(tmpDir)) {
                var name = Path.GetFileName(folder);
                if (name == ShaderCacheDirectory) continue;
                if (IsShaderCacheDirectory(name)) {
                    VRCFuryAssetDatabase.Delete(folder);
                }
            }
        }

        private static bool IsShaderCacheDirectory(string name) {
            return name == "SPS" || name.StartsWith("SPS-", StringComparison.Ordinal);
        }

        private sealed class ShaderCacheSaveProcessor : AssetModificationProcessor {
            /**
             * Cache entries are written in full when created. Unity can mark them dirty each time
             * it resolves shader fallbacks. Skip old caches too, since they remain until the next build.
             */
            private static string[] OnWillSaveAssets(string[] paths) {
                return paths.Where(path => !IsShaderCacheAsset(path)).ToArray();
            }
        }

        private static bool IsShaderCacheAsset(string path) {
            const string prefix = TmpFilePackage.TmpDirPath + "/";
            if (!path.StartsWith(prefix, StringComparison.Ordinal) || !path.EndsWith(".asset", StringComparison.Ordinal)) {
                return false;
            }

            var folderEnd = path.IndexOf('/', prefix.Length);
            return folderEnd >= 0 && IsShaderCacheDirectory(path.Substring(prefix.Length, folderEnd - prefix.Length));
        }

        /**
         * Imports editable shader files, validating each UsePass dependency before
         * importing the shader that refers to it.
         */
        private static void ImportShadersInOrder(List<PatchResult> pending) {
            VRCFuryAssetDatabase.WithoutAssetEditing(() => {
                VRCFuryAssetDatabase.CreateFolder(VRCFuryAssetDatabase.GetDirectoryName(pending[0].path));
                foreach (var patch in pending) {
                    WriteFile(patch.path, patch.contents);
                    AssetDatabase.ImportAsset(patch.path, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                    patch.shader = AssetDatabase.LoadAssetAtPath<Shader>(patch.path);
                    ValidatePatchedShader(patch, patch.shader);
                }
            });
        }

        private static void ValidatePatchedShader(PatchResult patch, Shader newShader) {
            var hasErrors = newShader && ShaderUtil.ShaderHasError(newShader);
            if (newShader && !hasErrors && newShader.name == patch.name) return;
            if (!newShader) {
                throw new VRCFBuilderException("Patch succeeded, but shader failed to generate. Check the Unity log for compiler errors.\n\n" + patch.path);
            }
            if (!hasErrors) {
                throw new VRCFBuilderException($"Expected generated shader '{patch.name}', but Unity imported '{newShader.name}' at {patch.path}.");
            }

            var shader = patch.source;
            var testMat = VrcfObjectFactory.CreateMaterial(shader);
            for (int i = 0; i < testMat.passCount; i++) {
                ShaderUtil.CompilePass(testMat, i, true);
            }
            if (ShaderUtil.ShaderHasError(shader)) {
                var vanillaError = ShaderUtil
                    .GetShaderMessages(shader)
                    .First(x => x.severity == ShaderCompilerMessageSeverity.Error);
                throw new SpsErrorMatException($"The vanilla shader at {AssetDatabase.GetAssetPath(shader)} has an internal error:\n\n" + vanillaError.file+":"+vanillaError.line+" "+vanillaError.message);
            }

            var patchedError = ShaderUtil
                .GetShaderMessages(newShader)
                .First(x => x.severity == ShaderCompilerMessageSeverity.Error);
            throw new VRCFBuilderException("Patch succeeded, but shader failed to compile.\n\n" + patchedError.file+":"+patchedError.line+" "+patchedError.message);
        }

        private (string,int) PatchPass(
            string pass,
            string spsMain,
            string cgIncludes,
            string hlslIncludes,
            bool isSurfaceShader
        ) {
            if (SkippedLightModeRegex.IsMatch(pass)) {
                return (pass, 0);
            }

            var patchedPrograms = 0;
            pass = ShaderLabParser.WithEachProgram(pass, (program, isCgProgram) => {
                patchedPrograms++;
                try {
                    var includes = isCgProgram ? cgIncludes : hlslIncludes;
                    return SpsProgramPatcher.Patch(
                        program,
                        isCgProgram,
                        spsMain,
                        includes,
                        isSurfaceShader,
                        includeResolver
                    );
                } catch (Exception e) {
                    throw new ExceptionWithCause($"Failed to patch program #{patchedPrograms}", e);
                }
            });

            return (pass, patchedPrograms);
        }

        internal static bool IsUrpSubShader(string subShader) {
            return UrpSubShaderRegex.IsMatch(subShader);
        }

        private static string GetPathToSps() {
            var path = AssetDatabase.GUIDToAssetPath("6cf9adf85849489b97305dfeecc74768");
            if (string.IsNullOrWhiteSpace(path)) {
                throw new Exception(
                    "Failed to find the file path to SPS includes. This usually means the unity asset database is confused. Try removing and then re-adding VRCFury.");
            }
            return path;
        }
        private static string GetPatchHash(
            string sourcePath,
            string pathToSps,
            bool keepImports,
            bool hasBlendshapes,
            string parentHash,
            HashSet<string> requiredPasses
        ) {
            using (var md5 = MD5.Create()) {
                var hashContent = new StringBuilder();
                void Add(string value) {
                    hashContent.Append(value ?? "");
                    hashContent.Append('\n');
                }

                void AddFile(string path) {
                    if (string.IsNullOrWhiteSpace(path)) return;
                    Add(path.Replace('\\', '/'));
                    if (File.Exists(path)) {
                        var info = new FileInfo(path);
                        Add(info.Length.ToString());
                    }
                }

                Add(HashBuster);
                Add(keepImports.ToString());
                Add(hasBlendshapes.ToString());
                AddFile(sourcePath);
                // A UsePass edit can change the shader without changing the length of the source file.
                if (File.Exists(sourcePath)) {
                    using var source = File.OpenRead(sourcePath);
                    Add(Convert.ToBase64String(md5.ComputeHash(source)));
                }
                if (parentHash == null) AddFile($"{pathToSps}/deform/sps_props.cginc");
                AddFile($"{pathToSps}/deform/sps_main.cginc");
                if (requiredPasses != null) {
                    foreach (var pass in requiredPasses.OrderBy(pass => pass, StringComparer.OrdinalIgnoreCase)) {
                        Add(pass.ToUpperInvariant());
                    }
                }

                var hashContentBytes = Encoding.UTF8.GetBytes(hashContent.ToString());
                var hashBytes = md5.ComputeHash(hashContentBytes);
                var hash = Enumerable.Range(0, hashBytes.Length)
                    .Select(i => hashBytes[i].ToString("x2"))
                    .Join("");

                if (parentHash != null) {
                    hash = $"{parentHash}-{hash}";
                }

                return hash;
            }
        }

        private static string ResolveShaderSource(Shader shader, bool optionalFallback) {
            var path = AssetDatabase.GetAssetPath(shader);
            if (string.IsNullOrWhiteSpace(path)) {
                if (optionalFallback) return null;
                throw new Exception("Failed to find source file for the shader");
            }

            if (path.StartsWith("Resources") || path.StartsWith("Library")) {
                if (shader.name == "Standard") {
                    path = $"{GetPathToSps()}/vanilla~/Standard.shader";
                } else if (shader.name == "Standard (Specular setup)") {
                    path = $"{GetPathToSps()}/vanilla~/StandardSpecular.shader";
                } else if (shader.name == "Unlit/Color") {
                    path = $"{GetPathToSps()}/vanilla~/Unlit-Color.shader";
                } else if (optionalFallback) {
                    return null;
                } else if (shader.name.Contains("Error")) {
                    throw new SpsErrorMatException();
                } else {
                    throw new VRCFBuilderException(
                        "SPS does not yet support this built-in unity shader.");
                }
            }

            return path;
        }
        private static string ReadShaderSource(string path) {
            string content;
            if (!path.EndsWith(".shader") && !path.EndsWith(".shader.orig")) {
                var sourceAsset = AssetDatabase.LoadAllAssetsAtPath(path).OfType<TextAsset>().FirstOrDefault();
                if (sourceAsset != null) {
                    content = sourceAsset.text;
                } else if (path.EndsWith(".shadergraph", StringComparison.OrdinalIgnoreCase)) {
                    if (!ReflectionHelper.IsReady<ShaderGraphReflection>()) {
                        throw new Exception("Failed to access Shader Graph's shader source generator: " + path);
                    }
                    content = (string)ShaderGraphReflection.GetShaderText.Invoke(null, new object[] { path, null, null, null });
                } else if (path.EndsWith(".lilcontainer")) {
                    if (!ReflectionHelper.IsReady<LilReflection>()) {
                        throw new Exception("Failed to access lilToon shader container internals");
                    }
                    content = (string)ReflectionUtils.CallWithOptionalParams(LilReflection.UnpackContainer, null, path);
                    var shaderLibsPath = (string)LilReflection.ShaderLibsPath.GetValue(null);
                    content = content.Replace("\"Includes", "\"" + shaderLibsPath);
                } else {
                    throw new Exception("Failed to find source for post-processed shader: " + path);
                }
            } else {
                using (var sr = new StreamReader(path)) {
                    content = sr.ReadToEnd();
                }
            }

            return ShaderIncludeResolver.ResolveIncludes(content, path);
        }

        private static void WriteFile(string path, string content) {
            using (var sw = new StreamWriter(path)) {
                sw.Write(content);
            }
        }
    }
}
