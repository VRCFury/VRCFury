using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Rendering;
using UnityEngine;
using VF;
using VF.Builder.Haptics;
using VF.Builder.Haptics.Patcher;
using VF.Utils;
using static SpsShaderTestSources;

public class SpsPatcherTest {
    [Test]
    public void DeletesOnlyOldShaderCacheFolders() {
        var root = AssetDatabase.GenerateUniqueAssetPath("Assets/SpsCacheCleanupTest");
        try {
            VRCFuryAssetDatabase.CreateFolder(root);
            foreach (var name in new[] { "SPS", "SPS-0", SpsPatcher.ShaderCacheDirectory, "XR" }) {
                AssetDatabase.CreateFolder(root, name);
            }
            SpsPatcher.DeleteOldShaderCaches(root);
            Assert.That(AssetDatabase.GetSubFolders(root), Is.EquivalentTo(new[] {
                root + "/" + SpsPatcher.ShaderCacheDirectory,
                root + "/XR"
            }));
        } finally {
            AssetDatabase.DeleteAsset(root);
        }
    }

#if VRCSDK_HAS_MATERIAL_CONTACTS
    private const string UsePassTestPass = @"
    Pass {
        Name ""IMPORTED""
        CGPROGRAM
        #pragma target 5.0
        #pragma vertex vert
        #pragma fragment frag
        " + Common + @"
        VertexOutput vert(AppData data) {
            VertexOutput output;
            output.position = data.vertex;
            return output;
        }
        ENDCG
    }";

    [Test]
    public void LockedPcssShadowBiasCompilesForSpotlights() {
        var id = Guid.NewGuid().ToString("N");
        var path = $"Assets/Pcss_{id}.shader";
        Material material = null;
        string generated = null;
        try {
            File.WriteAllText(
                path,
                $@"Shader ""Hidden/Locked/PCSS4VRC/PCSS4Poi/Pro/{id}"" {{
                SubShader {{ Pass {{
                    Tags {{ ""LightMode"" = ""ForwardAdd"" }}
                    CGPROGRAM
                    #pragma target 5.0
                    #pragma multi_compile_fwdadd_fullshadows
                    #pragma vertex vert
                    #pragma fragment pcssFrag
                    {Common}
                    VertexOutput vert(AppData data) {{
                        VertexOutput output;
                        output.position = data.vertex;
                        return output;
                    }}
                    #if defined(SPOT) && defined(SHADOWS_DEPTH)
                    inline float3 OffsetWorldPos(float3 worldPos) {{
                        float3 worldPosOffset = float3(0, 0.015, 0);
                        return worldPos + worldPosOffset;
                    }}
                    #endif
                    float4 pcssFrag(VertexOutput input) : SV_Target {{
                        #if defined(SPOT) && defined(SHADOWS_DEPTH)
                        float biasStrength = input.position.x;
                        0.0 *= biasStrength;
                        0.015 *= biasStrength;
                        0.0 *= biasStrength;
                        return float4(OffsetWorldPos(input.position.xyz), 1);
                        #else
                        return 0;
                        #endif
                    }}
                    ENDCG
                }} }} }}"
            );
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            material = new Material(AssetDatabase.LoadAssetAtPath<Shader>(path));
            SpsPatcher.Patch(material, keepImports: false, hasBlendshapes: false);
            generated = AssetDatabase.GetAssetPath(material.shader);
            var pass = ShaderUtil.GetShaderData(material.shader).GetSerializedSubshader(0).GetPass(0);
            var compiled = pass.CompileVariant(
                ShaderType.Fragment,
                new[] { "SPOT", "SHADOWS_DEPTH" },
                ShaderCompilerPlatform.D3D,
                BuildTarget.StandaloneWindows64
            );
            Assert.That(
                compiled.Success,
                Is.True,
                string.Join("\n", compiled.Messages.Select(message => message.message))
            );
            Assert.That(compiled.ShaderData, Is.Not.Null.And.Not.Empty);
        } finally {
            if (material != null) UnityEngine.Object.DestroyImmediate(material);
            if (generated != null) AssetDatabase.DeleteAsset(generated);
            AssetDatabase.DeleteAsset(path);
        }
    }

    /** Compiles shared HLSL through a Category and skips passes excluded by Unity's package rules. */
    [Test]
    public void PatchesCategoryWithSharedHlslAndPackageRequirements() {
        var id = Guid.NewGuid().ToString("N");
        var sourcePath = $"Assets/SpsCategory_{id}.shader";
        var shaderName = "Hidden/VRCFury/Tests/SpsCategory/" + id;
        var generated = "";
        Material material = null;
        try {
            File.WriteAllText(sourcePath, $@"
Shader ""{shaderName}"" {{
    HLSLINCLUDE
    {Common}
    VertexOutput sharedVert(AppData data) {{
        VertexOutput output;
        output.position = data.vertex;
        return output;
    }}
    ENDHLSL
    Category {{
        Cull Off
        SubShader {{
            PackageRequirements {{ ""com.vrcfury.never-installed-test-package"" }}
            Pass {{ Name ""MISSING_PACKAGE""
                HLSLPROGRAM
                #pragma vertex missingVertex
                ENDHLSL
            }}
        }}
        SubShader {{
            Pass {{
                PackageRequirements {{ ""unity"": ""[1000.0]"" }}
                Name ""EXCLUDED_VERSION""
                HLSLPROGRAM
                #pragma vertex missingVertex
                ENDHLSL
            }}
            Pass {{
                PackageRequirements {{ ""com.vrcfury.vrcfury"" }}
                Name ""SHARED""
                HLSLPROGRAM
                #pragma target 5.0
                #pragma vertex sharedVert
                #pragma fragment frag
                ENDHLSL
            }}
        }}
    }}
}}");
            AssetDatabase.ImportAsset(sourcePath, ImportAssetOptions.ForceSynchronousImport);
            material = new Material(AssetDatabase.LoadAssetAtPath<Shader>(sourcePath));
#if VRCSDK_HAS_MATERIAL_CONTACTS
            SpsPatcher.Patch(material, keepImports: true, hasBlendshapes: false);
            generated = AssetDatabase.GetAssetPath(material.shader);
            var sharedPass = material.FindPass("SHARED");
            Assert.That(sharedPass, Is.GreaterThanOrEqualTo(0));
            ShaderUtil.CompilePass(material, sharedPass, true);
            Assert.That(ShaderUtil.ShaderHasError(material.shader), Is.False);
            var output = File.ReadAllText(generated);
            StringAssert.Contains("#pragma vertex spsVert", output);
            StringAssert.Contains("PackageRequirements", output);
            StringAssert.DoesNotContain("missingVertex", output);
#else
            Assert.That(Assert.Throws<Exception>(() => SpsPatcher.Patch(material, true, false)).Message,
                Is.EqualTo(VF.Exceptions.VRCFExceptionUtils.NewerVrcsdkRequired));
#endif
        } finally {
            if (material != null) UnityEngine.Object.DestroyImmediate(material);
            if (generated.Length > 0 && generated != sourcePath) AssetDatabase.DeleteAsset(generated);
            AssetDatabase.DeleteAsset(sourcePath);
        }
    }

    /** Keeps the original fallback reference without generating a patched copy. */
    [Test]
    public void PreservesProgrammableFallbackReferences([Values] bool keepImports) {
        var id = Guid.NewGuid().ToString("N");
        var sourcePath = $"Assets/SpsFallback_{id}.shader";
        var fallbackPath = $"Assets/SpsFallbackChild_{id}.shader";
        var shaderName = "Hidden/VRCFury/Tests/SpsFallback/" + id;
        var fallbackName = shaderName + "/Child";
        var generated = "";
        Material material = null;
        try {
            File.WriteAllText(fallbackPath, $"Shader \"{fallbackName}\" {{ SubShader {{ {UsePassTestPass} }} FallBack \"VertexLit\" }}");
            File.WriteAllText(sourcePath, $"Shader \"{shaderName}\" {{ SubShader {{ {UsePassTestPass} }} FallBack /* child */ \"{fallbackName}\" }}");
            AssetDatabase.ImportAsset(fallbackPath, ImportAssetOptions.ForceSynchronousImport);
            AssetDatabase.ImportAsset(sourcePath, ImportAssetOptions.ForceSynchronousImport);
            material = new Material(AssetDatabase.LoadAssetAtPath<Shader>(sourcePath));
#if VRCSDK_HAS_MATERIAL_CONTACTS
            SpsPatcher.Patch(material, keepImports, hasBlendshapes: false);
            generated = AssetDatabase.GetAssetPath(material.shader);
            var stem = Path.GetFileNameWithoutExtension(generated);
            var extension = Path.GetExtension(generated);
            var dependencies = Directory.GetFiles(Path.GetDirectoryName(generated), stem + "-*" + extension);
            Assert.That(dependencies, Is.Empty);
            Assert.That(ShaderUtil.ShaderHasError(material.shader), Is.False);
            if (keepImports) {
                StringAssert.Contains($"FallBack /* child */ \"{fallbackName}\"", File.ReadAllText(generated));
            }
#else
            Assert.That(Assert.Throws<Exception>(() => SpsPatcher.Patch(material, keepImports, false)).Message,
                Is.EqualTo(VF.Exceptions.VRCFExceptionUtils.NewerVrcsdkRequired));
#endif
        } finally {
            if (material != null) UnityEngine.Object.DestroyImmediate(material);
            if (generated.Length > 0 && generated != sourcePath) {
                var stem = Path.GetFileNameWithoutExtension(generated);
                var extension = Path.GetExtension(generated);
                AssetDatabase.DeleteAsset(generated);
                foreach (var dependency in Directory.GetFiles(Path.GetDirectoryName(generated), stem + "-*" + extension)) {
                    AssetDatabase.DeleteAsset(dependency.Replace('\\', '/'));
                }
            }
            AssetDatabase.DeleteAsset(sourcePath);
            AssetDatabase.DeleteAsset(fallbackPath);
        }
    }

    [Test]
    public void PatchesEditableShaderAndItsUsePassDependencies([Values] bool multipleSubShaders) {
        var id = Guid.NewGuid().ToString("N");
        var sourcePath = $"Assets/SpsBatch_{id}.shader";
        var childPath = $"Assets/SpsBatchChild_{id}.shader";
        var sourceName = $"Hidden/VRCFury/Tests/SpsBatch/{id}";
        var childName = sourceName + "/Child";
        const string pass = UsePassTestPass;
        const string commentedShader = "/*\nShader \"Hidden/CommentedDecoy\" {\nProperties {}\n}\n*/\n";
        var secondSubShader = multipleSubShaders ? $"SubShader {{\n{pass.Replace("IMPORTED", "SECOND")}\n}}\n" : "";
        var materials = new List<Material>();
        const string output = SpsPatcher.ShaderCacheFolder;
        IEnumerable<string> GeneratedShaders() => Directory.Exists(output)
            ? Directory.GetFiles(output, "*.shader").Select(path => path.Replace('\\', '/'))
            : Enumerable.Empty<string>();
        var existing = GeneratedShaders().ToHashSet();
        try {
            File.WriteAllText(
                childPath,
                commentedShader + $"Shader \"{childName}\" {{\nProperties {{}}\nSubShader {{\n{pass}\n"
                + pass.Replace("IMPORTED", "OTHER") + "\n"
                + pass.Replace("IMPORTED", "UNUSED") + "\n}\n"
                + secondSubShader + "}"
            );
            File.WriteAllText(
                sourcePath,
                commentedShader + $"Shader \"{sourceName}\" {{\nProperties {{}}\nSubShader {{\n"
                + $"/* ignored UsePass \"Missing/Shadow\" */ UsePass /* import */ \"{childName}/IMPORTED\" "
                + $"UsePass \"{childName}/OTHER\"\n"
                + $"{pass.Replace("IMPORTED", "LOCAL")}\n}}\n}}"
            );
            AssetDatabase.ImportAsset(childPath, ImportAssetOptions.ForceSynchronousImport);
            AssetDatabase.ImportAsset(sourcePath, ImportAssetOptions.ForceSynchronousImport);
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(sourcePath);
            var patcher = new SpsPatcher();
            foreach (var hasBlendshapes in new[] { false, true }) {
                var material = new Material(shader);
                materials.Add(material);
                patcher.PatchMaterial(material, keepImports: true, hasBlendshapes: hasBlendshapes);
                var path = AssetDatabase.GetAssetPath(material.shader);
                Assert.That(path, Is.Not.EqualTo(sourcePath));
                Assert.That(path, Does.EndWith(".shader"));
                var stem = Path.GetFileNameWithoutExtension(path);
                var dependencies = Directory.GetFiles(Path.GetDirectoryName(path), stem + "-*.shader");
                Assert.That(dependencies, Has.Length.EqualTo(1));
                var dependencySource = File.ReadAllText(dependencies[0]);
                Assert.That(dependencySource.Contains("Name \"UNUSED\""), Is.EqualTo(multipleSubShaders));
                Assert.That(material.FindPass("IMPORTED"), Is.GreaterThanOrEqualTo(0));
                Assert.That(material.FindPass("OTHER"), Is.GreaterThanOrEqualTo(0));
                Assert.That(material.FindPass("LOCAL"), Is.GreaterThanOrEqualTo(0));
                Assert.That(material.HasProperty(SpsConfigurer.SpsEnabled), Is.True);
                Assert.That(ShaderUtil.ShaderHasError(material.shader), Is.False);
            }
            Assert.That(materials[0].shader, Is.Not.EqualTo(materials[1].shader));
            Assert.That(GeneratedShaders().Except(existing).Count(), Is.EqualTo(4));
        } finally {
            foreach (var material in materials) UnityEngine.Object.DestroyImmediate(material);
            foreach (var path in GeneratedShaders().Except(existing)) AssetDatabase.DeleteAsset(path);
            AssetDatabase.DeleteAsset(sourcePath);
            AssetDatabase.DeleteAsset(childPath);
        }
    }

    [Test]
    public void ReplacesRejectedShaderCacheEntry() {
        var id = Guid.NewGuid().ToString("N");
        var sourcePath = $"Assets/SpsReplace_{id}.shader";
        string cachePath = null;
        Material material = null;
        try {
            File.WriteAllText(
                sourcePath,
                $"Shader \"Hidden/VRCFury/Tests/{id}\" {{\nSubShader {{\n{UsePassTestPass}\n}}\n}}"
            );
            AssetDatabase.ImportAsset(sourcePath, ImportAssetOptions.ForceSynchronousImport);
            var source = AssetDatabase.LoadAssetAtPath<Shader>(sourcePath);
            material = new Material(source);
            SpsPatcher.Patch(material, keepImports: false, hasBlendshapes: false);
            cachePath = AssetDatabase.GetAssetPath(material.shader);
            var expectedName = material.shader.name;

            // Leave a cache file with no usable shader, without relying on a GPU compilation error.
            material.shader = source;
            Assert.That(AssetDatabase.DeleteAsset(cachePath), Is.True);
            AssetDatabase.CreateAsset(ScriptableObject.CreateInstance<BinaryContainer>(), cachePath);
            Assert.That(AssetDatabase.LoadAssetAtPath<Shader>(cachePath), Is.Null);
            using (VRCFuryAssetDatabase.WithAssetEditing()) {
                SpsPatcher.Patch(material, keepImports: false, hasBlendshapes: false);
            }
            Assert.That(material.shader.name, Is.EqualTo(expectedName));
            Assert.That(AssetDatabase.LoadAssetAtPath<Shader>(cachePath), Is.EqualTo(material.shader));
        } finally {
            if (material != null) UnityEngine.Object.DestroyImmediate(material);
            if (cachePath != null) AssetDatabase.DeleteAsset(cachePath);
            AssetDatabase.DeleteAsset(sourcePath);
        }
    }

    [Test]
    public void CreatesPersistentShaderAndUsePassDependenciesWithoutResumingImports() {
        var folder = AssetDatabase.GenerateUniqueAssetPath("Assets/VF Batched SPS Test");
        var childPath = folder + "/Child.shader";
        var parentPath = folder + "/Parent.shader";
        var witnessPath = folder + "/Pending.shader";
        var materialPath = folder + "/Material.mat";
        var shaderName = $"Hidden/VRCFury/Tests/BatchedSPS/{Guid.NewGuid():N}";
        var childName = shaderName + "/Child";
        const string generated = SpsPatcher.ShaderCacheFolder;
        var output = new HashSet<string>();
        IEnumerable<string> GeneratedShaders() => Directory.Exists(generated)
            ? Directory.GetFiles(generated, "*.asset").Select(path => path.Replace('\\', '/'))
            : Enumerable.Empty<string>();
        var existing = GeneratedShaders().ToHashSet();
        Material material = null;
        Material otherMaterial = null;
        try {
            VRCFuryAssetDatabase.CreateFolder(folder);
            File.WriteAllText(childPath, $"Shader \"{childName}\" {{\nSubShader {{\n{UsePassTestPass}\n}}\n}}");
            File.WriteAllText(parentPath,
                $"Shader \"{shaderName}\" {{\nProperties {{}}\nSubShader {{\nUsePass \"{childName}/IMPORTED\"\n}}\n}}");
            AssetDatabase.ImportAsset(childPath, ImportAssetOptions.ForceSynchronousImport);
            AssetDatabase.ImportAsset(parentPath, ImportAssetOptions.ForceSynchronousImport);
            var source = AssetDatabase.LoadAssetAtPath<Shader>(parentPath);
            material = new Material(source);
            Assert.That(material.FindPass("IMPORTED"), Is.GreaterThanOrEqualTo(0));
            string shaderPath;
            using (VRCFuryAssetDatabase.WithAssetEditing()) {
                File.WriteAllText(witnessPath, $"Shader \"{shaderName}/Pending\" {{ SubShader {{ {UsePassTestPass} }} }}");
                AssetDatabase.ImportAsset(witnessPath, ImportAssetOptions.ForceSynchronousImport);
                Assert.That(AssetDatabase.LoadAssetAtPath<Shader>(witnessPath), Is.Null);

                SpsPatcher.Patch(material, keepImports: false, hasBlendshapes: false);
                shaderPath = VRCFuryAssetDatabase.GetAssetPath(material.shader);
                Assert.That(shaderPath, Does.EndWith(".asset"));
                Assert.That(material.HasProperty(SpsConfigurer.SpsEnabled), Is.True);
                Assert.That(material.FindPass("IMPORTED"), Is.GreaterThanOrEqualTo(0));
                Assert.That(AssetDatabase.LoadAssetAtPath<Shader>(witnessPath), Is.Null);
                output.UnionWith(GeneratedShaders().Except(existing));
                Assert.That(output, Has.Count.EqualTo(2));

                otherMaterial = new Material(source);
                SpsPatcher.Patch(otherMaterial, keepImports: false, hasBlendshapes: false);
                Assert.That(otherMaterial.shader, Is.EqualTo(material.shader));
                VRCFuryAssetDatabase.SaveAsset(material, materialPath);
            }
            Assert.That(AssetDatabase.LoadAssetAtPath<Shader>(witnessPath), Is.Not.Null);
            var saved = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            Assert.That(AssetDatabase.GetAssetPath(saved.shader), Is.EqualTo(shaderPath));
            Assert.That(saved.FindPass("IMPORTED"), Is.GreaterThanOrEqualTo(0));
            using (var file = File.OpenRead(shaderPath)) {
                var header = new byte[5];
                Assert.That(file.Read(header, 0, header.Length), Is.EqualTo(header.Length));
                Assert.That(System.Text.Encoding.ASCII.GetString(header), Is.Not.EqualTo("%YAML"));
            }

            var originalFile = File.ReadAllBytes(shaderPath);
            var originalTimestamp = File.GetLastWriteTimeUtc(shaderPath);
            saved.shader.hideFlags |= HideFlags.NotEditable;
            EditorUtility.SetDirty(saved.shader);
            AssetDatabase.SaveAssets();
            Assert.That(File.GetLastWriteTimeUtc(shaderPath), Is.EqualTo(originalTimestamp));
            Assert.That(File.ReadAllBytes(shaderPath), Is.EqualTo(originalFile));

            // The parent has no programs of its own. It can be rebuilt using the existing child.
            otherMaterial.shader = source;
            Assert.That(AssetDatabase.DeleteAsset(shaderPath), Is.True);
            SpsPatcher.Patch(otherMaterial, keepImports: false, hasBlendshapes: false);
            Assert.That(otherMaterial.FindPass("IMPORTED"), Is.GreaterThanOrEqualTo(0));
        } finally {
            if (material != null && !material.IsSaved()) UnityEngine.Object.DestroyImmediate(material);
            if (otherMaterial != null) UnityEngine.Object.DestroyImmediate(otherMaterial);
            AssetDatabase.DeleteAsset(folder);
            output.UnionWith(GeneratedShaders().Except(existing));
            foreach (var path in output) AssetDatabase.DeleteAsset(path);
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public void RepatchesSameLengthUsePassEdit(bool deleteGeneratedParent) {
        var id = Guid.NewGuid().ToString("N");
        var sourcePath = $"Assets/SpsPassEdit_{id}.shader";
        var childPath = $"Assets/SpsPassEditChild_{id}.shader";
        var sourceName = $"Hidden/VRCFury/Tests/SpsPassEdit/{id}";
        var childName = sourceName + "/Child";
        var localPass = UsePassTestPass.Replace("IMPORTED", "LOCAL");
        var generated = new HashSet<string>();
        string PatchParent(string passName) {
            File.WriteAllText(
                sourcePath,
                $"Shader \"{sourceName}\" {{\nProperties {{}}\nSubShader {{\n"
                + $"UsePass \"{childName}/{passName}\"\n{localPass}\n}}\n}}"
            );
            AssetDatabase.ImportAsset(sourcePath, ImportAssetOptions.ForceSynchronousImport);
            var material = new Material(AssetDatabase.LoadAssetAtPath<Shader>(sourcePath));
            try {
                Assert.That(material.FindPass(passName), Is.GreaterThanOrEqualTo(0));
                SpsPatcher.Patch(material, keepImports: false, hasBlendshapes: false);
                var path = AssetDatabase.GetAssetPath(material.shader);
                generated.Add(path);
                var stem = Path.GetFileNameWithoutExtension(path);
                foreach (var dependency in Directory.GetFiles(Path.GetDirectoryName(path), stem + "-*.asset")) {
                    generated.Add(dependency.Replace('\\', '/'));
                }
                Assert.That(material.FindPass(passName), Is.GreaterThanOrEqualTo(0));
                return path;
            } finally {
                UnityEngine.Object.DestroyImmediate(material);
            }
        }

        try {
            File.WriteAllText(
                childPath,
                $"Shader \"{childName}\" {{\nSubShader {{\n"
                + UsePassTestPass.Replace("IMPORTED", "FIRST")
                + UsePassTestPass.Replace("IMPORTED", "OTHER") + "\n}\n}"
            );
            AssetDatabase.ImportAsset(childPath, ImportAssetOptions.ForceSynchronousImport);
            var firstGenerated = PatchParent("FIRST");
            var sourceLength = new FileInfo(sourcePath).Length;
            if (deleteGeneratedParent) AssetDatabase.DeleteAsset(firstGenerated);

            var secondGenerated = PatchParent("OTHER");

            Assert.That(new FileInfo(sourcePath).Length, Is.EqualTo(sourceLength));
            Assert.That(secondGenerated, Is.Not.EqualTo(firstGenerated));
        } finally {
            foreach (var path in generated) AssetDatabase.DeleteAsset(path);
            AssetDatabase.DeleteAsset(sourcePath);
            AssetDatabase.DeleteAsset(childPath);
        }
    }
#endif

    [TestCase(false, false)]
    [TestCase(false, true)]
    [TestCase(true, false)]
    [TestCase(true, true)]
    public void PatchesBuiltInSubShaderWithoutPatchingUrpSubShader(bool keepImports, bool hasBlendshapes) {
        var source = @"
Shader /* outer /* inner */ comment */ ""Hidden/VRCFury/Tests/SpsPatcher/UrpSubShader"" {
    Properties /* outer /* inner */ comment */ {}
    SubShader {
        Tags { ""RenderPipeline"" = ""UniversalPipeline"" }
        Pass {
            HLSLPROGRAM
            // Unity ignores this inactive pragma, but SPS's pragma scanner does not. This
            // reproduces the preprocessor-guarded URP pragma in the reported shader.
            #if 0
            #pragma vertex vert
            #endif
            #pragma vertex validVert
            #pragma fragment frag
            float4 validVert(float4 vertex : POSITION) : SV_POSITION { return vertex; }
            float4 frag() : SV_Target { return 0; }
            ENDHLSL
        }
    }
    SubShader {
        Pass {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            " + Common + @"
            VertexOutput vert(AppData data) {
                VertexOutput output;
                output.position = data.vertex;
                return output;
            }
            ENDHLSL
        }
    }
}";
        var sourcePath = $"Assets/{Guid.NewGuid()}.shader";
        var patchedPath = "";
        Material material = null;
        try {
            File.WriteAllText(sourcePath, source);
            AssetDatabase.ImportAsset(sourcePath, ImportAssetOptions.ForceSynchronousImport);
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(sourcePath);
            material = new Material(shader);

#if !VRCSDK_HAS_MATERIAL_CONTACTS
            Assert.That(Assert.Throws<Exception>(() => SpsPatcher.Patch(material, keepImports, hasBlendshapes)).Message,
                Is.EqualTo(VF.Exceptions.VRCFExceptionUtils.NewerVrcsdkRequired));
#else
            SpsPatcher.Patch(material, keepImports: keepImports, hasBlendshapes: hasBlendshapes);
            for (var pass = 0; pass < material.passCount; pass++) ShaderUtil.CompilePass(material, pass, true);
            Assert.That(ShaderUtil.ShaderHasError(material.shader), Is.False);

            patchedPath = AssetDatabase.GetAssetPath(material.shader);
            Assert.That(patchedPath, Does.StartWith(SpsPatcher.ShaderCacheFolder));
            var patchedSource = File.ReadAllText(patchedPath);
            Assert.That(patchedSource, Does.Not.Contain("_VFGrid"));
            Assert.That(patchedSource, Does.Not.Contain("GrabPass"));
            Assert.That(patchedSource, Does.Not.Contain("_SPS_PlayerId"));
#endif
        } finally {
            if (material != null) UnityEngine.Object.DestroyImmediate(material);
            AssetDatabase.DeleteAsset(sourcePath);
            if (!string.IsNullOrEmpty(patchedPath)) AssetDatabase.DeleteAsset(patchedPath);
        }
    }

    [Test]
    public void DeformIncludesDoNotExcludeD3d11() {
        var package = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(SpsPatcher).Assembly);
        Assert.That(package, Is.Not.Null);
        foreach (var file in Directory.GetFiles(Path.Combine(package.resolvedPath, "SPS"), "*.cginc", SearchOption.AllDirectories)) {
            Assert.That(File.ReadAllText(file), Does.Not.Match(@"(?m)^\s*#pragma\s+exclude_renderers\b[^\r\n]*\bd3d11\b"), file);
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public void PatchesInvisibleShaderWithoutProperties(bool keepImports) {
        var sourcePath = $"Assets/{Guid.NewGuid()}.shader";
        var patchedPath = "";
        Material material = null;
        try {
            // Hidden material swaps can legitimately omit the optional Properties block.
            File.WriteAllText(sourcePath, @"
Shader ""Hidden/VRCFury/Tests/NoProperties"" {
    SubShader {
        Pass {
            ColorMask 0
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float4 vert(float4 vertex : POSITION) : SV_POSITION { return float4(0, 0, 0, 1); }
            float4 frag() : SV_Target { discard; return 0; }
            ENDCG
        }
    }
}");
            AssetDatabase.ImportAsset(sourcePath, ImportAssetOptions.ForceSynchronousImport);
            material = new Material(AssetDatabase.LoadAssetAtPath<Shader>(sourcePath));
#if !VRCSDK_HAS_MATERIAL_CONTACTS
            Assert.Ignore("SPS requires material contacts.");
#else
            SpsPatcher.Patch(material, keepImports, hasBlendshapes: false);
            patchedPath = AssetDatabase.GetAssetPath(material.shader);
            Assert.That(material.HasProperty("_SPS_BakedLength"), Is.True);
            ShaderUtil.CompilePass(material, 0, true);
            Assert.That(ShaderUtil.ShaderHasError(material.shader), Is.False);
            if (keepImports) Assert.That(File.ReadAllText(patchedPath), Does.Contain("ColorMask 0"));
#endif
        } finally {
            if (material != null) UnityEngine.Object.DestroyImmediate(material);
            AssetDatabase.DeleteAsset(sourcePath);
            if (!string.IsNullOrEmpty(patchedPath)) AssetDatabase.DeleteAsset(patchedPath);
        }
    }

    [TestCase("Standard.shader")]
    [TestCase("StandardSpecular.shader")]
    [TestCase("Unlit-Color.shader")]
    public void PackagedBuiltinShaderSourcesBypassAssetImport(string fileName) {
        var package = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(SpsPatcher).Assembly);
        var shaderPath = $"SPS/.vanilla/{fileName}";
        Assert.That(File.Exists(Path.Combine(package.resolvedPath, shaderPath)), Is.True, shaderPath);
        Assert.That(AssetDatabase.AssetPathToGUID($"{package.assetPath}/{shaderPath}"), Is.Empty);
    }

    [TestCase("Unlit/Color", false)]
    [TestCase("Unlit/Color", true)]
    [TestCase("Standard", false)]
    [TestCase("Standard", true)]
    [TestCase("Standard (Specular setup)", false)]
    [TestCase("Standard (Specular setup)", true)]
    public void NativeContactPathCompilesInBuiltinShaders(string shaderName, bool keepImports) {
        var material = new Material(Shader.Find(shaderName));
        try {
#if !VRCSDK_HAS_MATERIAL_CONTACTS
            Assert.That(Assert.Throws<Exception>(() => SpsPatcher.Patch(material, keepImports, true)).Message,
                Is.EqualTo(VF.Exceptions.VRCFExceptionUtils.NewerVrcsdkRequired));
#else
            material.enableInstancing = true;
            SpsPatcher.Patch(material, keepImports, hasBlendshapes: true);
            Assert.IsFalse(material.enableInstancing);
            // Error checks alone can pass when Unity's upgrader has excluded the graphics API.
            var compiled = ShaderUtil.GetShaderData(material.shader).GetSerializedSubshader(0).GetPass(0)
                .CompileVariant(ShaderType.Vertex, Array.Empty<string>(), ShaderCompilerPlatform.D3D,
                    BuildTarget.StandaloneWindows64);
            Assert.That(compiled.Success, Is.True, string.Join("\n", compiled.Messages.Select(message => message.message)));
            Assert.That(compiled.ShaderData, Is.Not.Null.And.Not.Empty, "Expected actual DX11 vertex bytecode");
            for (var pass = 0; pass < material.passCount; pass++) ShaderUtil.CompilePass(material, pass, true);
            var errors = ShaderUtil.GetShaderMessages(material.shader)
                .Where(message => message.severity == ShaderCompilerMessageSeverity.Error)
                .Select(message => message.message).ToArray();
            Assert.That(errors, Is.Empty, string.Join("\n", errors));
#endif
        } finally {
            UnityEngine.Object.DestroyImmediate(material);
        }
    }

}
