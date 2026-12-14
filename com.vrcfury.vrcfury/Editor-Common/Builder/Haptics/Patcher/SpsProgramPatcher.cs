using static VF.Localization.VFLocale;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using VF.Utils;

namespace VF.Builder.Haptics.Patcher {
    /** Rewrites CG and HLSL vertex entry points to apply SPS deformation. */
    internal static class SpsProgramPatcher {
        private const int MaxCachedPatterns = 256;
        private static readonly Dictionary<string, Regex> RegexCache = new();

        private static Regex GetRegex(string pattern) {
            lock (RegexCache) {
                if (RegexCache.TryGetValue(pattern, out var regex)) return regex;
                // These patterns can include user-defined function and struct names.
                if (RegexCache.Count >= MaxCachedPatterns) RegexCache.Clear();
                return RegexCache[pattern] = new Regex(pattern, RegexOptions.Compiled);
            }
        }

        private static string StripBuiltInShaderGraphVariants(string program) {
            if (!program.Contains("BUILTIN_TARGET_API")) return program;
            if (!GetRegex(@"(?m)^[ \t]*#define[ \t]+BUILTIN_TARGET_API[ \t]+1\b").IsMatch(program)) return program;

            // Shader Graph emits SRP lighting keywords even for the Built-In pipeline.
            // Built-In uses its own fwdbase/fwdadd/shadowcaster variants. Keep those,
            // the shared lightmap keywords, and all user-authored Graph Keywords.
            return GetRegex(@"(?ms)^([ \t]*// Keywords\r?\n)(.*?)(?=^[ \t]*// GraphKeywords\b)")
                .Replace(program, block => block.Groups[1].Value + GetRegex(
                    @"(?m)^[ \t]*#pragma[ \t]+multi_compile[ \t]+(?:"
                    + @"_[ \t]+(?:_SCREEN_SPACE_OCCLUSION|_ADDITIONAL_LIGHT_SHADOWS|_SHADOWS_SOFT)"
                    + @"|_[ \t]+_MAIN_LIGHT_SHADOWS[ \t]+_MAIN_LIGHT_SHADOWS_CASCADE[ \t]+_MAIN_LIGHT_SHADOWS_SCREEN"
                    + @"|_ADDITIONAL_LIGHTS_VERTEX[ \t]+_ADDITIONAL_LIGHTS[ \t]+_ADDITIONAL_OFF"
                    + @")[ \t]*\r?\n"
                ).Replace(block.Groups[2].Value, ""));
        }

        /** Rewrites the vertex entry point and adds SPS deformation to one CG or HLSL program. */
        internal static string Patch(
            string originalProgram,
            bool isCgProgram,
            string spsMain,
            string sharedIncludes,
            bool isSurfaceShader,
            ShaderIncludeResolver includeResolver
        ) {
            var program = EnsureMinimumShaderTarget(originalProgram);
            program = StripBuiltInShaderGraphVariants(program);
            // The patched material disables ordinary GPU instancing. Single-pass stereo has its own keyword.
            if (!isSurfaceShader) program = "#pragma skip_variants INSTANCING_ON\n" + program;

            const string newVertFunctionName = "spsVert";
            var pragmaKeyword = isSurfaceShader ? "surface" : "vertex";
            var pragma = HlslParser.FindPragma(program, pragmaKeyword);
            if (!pragma.Success) throw new Exception(Tr("spsProgramPatcher.failedToFindPragma", pragmaKeyword));

            string vanillaVertFunctionName = null;
            string newPragma;
            if (isSurfaceShader) {
                var pragmaSuffix = pragma.Groups[3].Value;
                var comment = pragmaSuffix.IndexOf("//", StringComparison.Ordinal);
                if (comment >= 0) pragmaSuffix = pragmaSuffix.Substring(0, comment);
                pragmaSuffix = pragmaSuffix.TrimEnd();
                // Surface shaders generate their own instancing directives. Disable them at the source.
                if (!Regex.IsMatch(pragmaSuffix, @"(?:^|\s)noinstancing(?:\s|$)")) pragmaSuffix += " noinstancing";
                pragmaSuffix = GetRegex(@"vertex:(\S+)").Replace(pragmaSuffix, vertMatch => {
                    vanillaVertFunctionName = vertMatch.Groups[1].ToString();
                    return "vertex:" + newVertFunctionName;
                });
                if (vanillaVertFunctionName == null) {
                    pragmaSuffix += $" vertex:{newVertFunctionName}";
                }
                newPragma = $"{pragma.Groups[1]}{pragma.Groups[2]}{pragmaSuffix}";
            } else {
                vanillaVertFunctionName = pragma.Groups[2].ToString();
                newPragma = $"{pragma.Groups[1]}{newVertFunctionName}{pragma.Groups[3]}";
            }

            program = program.Remove(pragma.Index, pragma.Length).Insert(pragma.Index, $"// {pragma.Value}\n{newPragma}\n");
            var flattenedProgram = includeResolver.FlattenProgram(program, isCgProgram, sharedIncludes, isSurfaceShader);

            string returnTypeName;
            string returnSemantic = null;
            ParsedParamList parsedParams;
            var structBodies = new Dictionary<string, string>();

            string GetStructBody(string typeName) {
                if (structBodies.TryGetValue(typeName, out var body)) return body;
                return structBodies[typeName] = HlslParser.FindStructBody(flattenedProgram, typeName);
            }

            if (vanillaVertFunctionName != null) {
                var vanillaVertCandidates = HlslParser.FindFunctionCandidates(flattenedProgram, vanillaVertFunctionName);
                if (vanillaVertCandidates.Length > 1) {
                    vanillaVertCandidates = vanillaVertCandidates.Distinct().ToArray();
                }
                // Special case for Standard
                if (vanillaVertCandidates.Length > 1) {
                    vanillaVertCandidates = vanillaVertCandidates.Where(m => !m.returnTypeName.Contains("Simple")).ToArray();
                }
                // Special case for Fast Fur
                if (vanillaVertCandidates.Length > 1) {
                    if (flattenedProgram.Contains("FUR_SKIN_LAYER")) {
                        var skinLayerDefined = flattenedProgram.Contains("#define FUR_SKIN_LAYER");
                        vanillaVertCandidates = vanillaVertCandidates.Where(m => m.returnTypeName == (skinLayerDefined ? "fragInput" : "hullGeomInput")).ToArray();
                    }
                }

                if (vanillaVertCandidates.Length == 0) {
                    throw new Exception(Tr("spsProgramPatcher.failedToFindVertex", vanillaVertFunctionName));
                }

                if (vanillaVertCandidates.Length > 1) {
                    throw new Exception(Tr(
                        "spsProgramPatcher.foundVertexMethodMultiple",
                        vanillaVertFunctionName,
                        vanillaVertCandidates.Select(f => f.returnTypeName + " " + f.paramList).Join('\n')
                    )
                    );
                }

                var vanillaParamList = vanillaVertCandidates[0].paramList;
                returnTypeName = vanillaVertCandidates[0].returnTypeName;
                returnSemantic = vanillaVertCandidates[0].returnSemantic;

                if (vanillaParamList.Trim().IsEmpty()) {
                    // Used occasionally as an "empty" pass. The vertex shader doesn't accept any params, so it's basically impossible
                    // for the pass to render anything, so just return it as is.
                    return originalProgram;
                }

                parsedParams = ParseParamList(
                    vanillaParamList,
                    isSurfaceShader,
                    GetStructBody
                );
            } else {
                returnTypeName = "void";
                parsedParams = ParseParamList("inout appdata_full input", isSurfaceShader, GetStructBody);
                parsedParams.vanillaVertArgs = null;
            }

            var newStructBody = new List<string>();
            newStructBody.Add(parsedParams.newInputStructBody);
            newStructBody.Add(parsedParams.vanillaStructDefines);
            newStructBody.Add(GetKeywordDefinesFromStruct(parsedParams.newInputStructBody));

            void AddParamIfMissing(string keyword, string defaultName, string defaultTypeName) {
                newStructBody.Add($"#ifndef SPS_STRUCT_{keyword}_NAME");
                newStructBody.Add($"  {defaultTypeName} {defaultName} : {keyword};");
                newStructBody.Add($"  #define SPS_STRUCT_{keyword}_TYPE {defaultTypeName}");
                newStructBody.Add($"  #define SPS_STRUCT_{keyword}_TYPE_{defaultTypeName}");
                newStructBody.Add($"  #define SPS_STRUCT_{keyword}_NAME {defaultName}");
                newStructBody.Add($"#endif");
            }
            newStructBody.Add("");
            newStructBody.Add("// Add parameters needed by SPS if missing from the existing struct");
            AddParamIfMissing("POSITION", "spsPosition", "float3");
            AddParamIfMissing("NORMAL", "spsNormal", "float3");
            AddParamIfMissing("TANGENT", "spsTangent", "float4");
            AddParamIfMissing("SV_VertexID", "spsVertexId", "uint");
            AddParamIfMissing("COLOR", "spsColor", "float4");

            var newBody = new List<string>();
            
            // Silent Crosstone
            var wrapsSilentCrosstoneStages = false;
            if (flattenedProgram.Contains("SCSS_FORWARD_VERTEX_INCLUDED") && !isSurfaceShader) {
                wrapsSilentCrosstoneStages = true;
                newBody.Add("#if (defined(SHADER_STAGE_VERTEX) || defined(SHADER_STAGE_GEOMETRY))");
            }

            newBody.Add("struct SpsInputs {");
            newBody.AddRange(newStructBody);
            newBody.Add("};");

            newBody.Add(spsMain);

            var returnSemanticSuffix = returnSemantic.IsEmpty() ? "" : $" : {returnSemantic}";
            newBody.Add($"{returnTypeName} {newVertFunctionName}({parsedParams.newVertParams}){returnSemanticSuffix} {{");

            newBody.Add($"  sps_apply({parsedParams.inputName});");

            if (parsedParams.vanillaVertArgs != null) {
                if (parsedParams.beforeVanillaCall.IsNotEmpty()) {
                    newBody.Add(parsedParams.beforeVanillaCall);
                }
                if (parsedParams.afterVanillaCall.IsEmpty()) {
                    var returnPrefix = returnTypeName == "void" ? "" : "return ";
                    newBody.Add($"  {returnPrefix}{vanillaVertFunctionName}({parsedParams.vanillaVertArgs});");
                } else if (returnTypeName == "void") {
                    newBody.Add($"  {vanillaVertFunctionName}({parsedParams.vanillaVertArgs});");
                    newBody.Add(parsedParams.afterVanillaCall);
                } else {
                    newBody.Add($"  {returnTypeName} {parsedParams.returnValueName} = {vanillaVertFunctionName}({parsedParams.vanillaVertArgs});");
                    newBody.Add(parsedParams.afterVanillaCall);
                    newBody.Add($"  return {parsedParams.returnValueName};");
                }
            }

            newBody.Add("}");
            
            // Silent Crosstone
            if (wrapsSilentCrosstoneStages) {
                newBody.Add("#endif");
            }
            
            program = "\n"
                      + program
                      + "\n"
                      + newBody.Join('\n')
                      + "\n";

            return program;
        }

        /** Sets the minimum shader model required for native contacts and leaves higher targets intact. */
        private static string EnsureMinimumShaderTarget(string program) {
            var targets = HlslParser.FindShaderTargets(program);
            if (targets.Count == 0) return "#pragma target 4.5\n" + program;

            StringBuilder output = null;
            var copiedThrough = 0;
            foreach (Match target in targets) {
                var version = target.Groups[2];
                // Native contact indexing and bit fields require shader model 4.5.
                if (float.Parse(version.Value, CultureInfo.InvariantCulture) >= 4.5f) continue;
                output ??= new StringBuilder(program.Length);
                output.Append(program, copiedThrough, version.Index - copiedThrough).Append("4.5");
                copiedThrough = version.Index + version.Length;
            }
            return output?.Append(program, copiedThrough, program.Length - copiedThrough).ToString() ?? program;
        }

        private static string GetKeywordDefinesFromStruct(string structBody, string prefix = "SPS_STRUCT") {
            structBody = HlslParser.RemoveComments(structBody);
            var output = new List<string>();
            var sinceLastIf = "";
            void ProcessSinceLast() {
                foreach (var (type, name, semantic) in HlslParser.FindSemanticFields(sinceLastIf)) {
                    var typeKeyword = Regex.Replace(type, @"[^a-zA-Z0-9_]", "_");
                    var keyword = semantic;
                    if (keyword.EndsWith("0")) {
                        keyword = keyword.Substring(0, keyword.Length - 1);
                    }
                    output.Add($"#define {prefix}_{keyword}_TYPE {type}");
                    output.Add($"#define {prefix}_{keyword}_TYPE_{typeKeyword}");
                    output.Add($"#define {prefix}_{keyword}_NAME {name}");
                }
                sinceLastIf = "";
            }
            foreach (var line in structBody.Split('\n')) {
                if (line.TrimStart().StartsWith("#")) {
                    ProcessSinceLast();
                    output.Add(line);
                } else {
                    sinceLastIf += "\n" + line;
                }
            }
            ProcessSinceLast();
            return output.Join('\n');
        }

        private class ParsedParamList {
            public string inputName;
            public string newInputStructBody;
            public string vanillaStructDefines;
            public string newVertParams;
            public string vanillaVertArgs;
            public string beforeVanillaCall;
            public string afterVanillaCall;
            public string returnValueName;
        }

        private static ParsedParamList ParseParamList(
            string paramList,
            bool isSurfaceShader,
            Func<string, string> getStructBody
        ) {
            var (parts, parsedParamMatches) = HlslParser.ParseParameters(paramList);
            string GetModifier(Match match) {
                return match.Groups["modifier"].ToString().Trim();
            }
            bool IsOutParam(Match match) {
                return GetRegex(@"\bout\b").IsMatch(GetModifier(match));
            }
            bool IsInoutParam(Match match) {
                return GetRegex(@"\binout\b").IsMatch(GetModifier(match));
            }
            string GetBody(Match match) {
                return getStructBody(match.Groups["type"].ToString());
            }
            bool IsStructParam(Match match) {
                return match.Groups["semantic"].ToString().IsEmpty()
                       && !IsOutParam(match)
                       && GetBody(match) != null;
            }

            var allParamMatches = parsedParamMatches.Values.ToArray();
            // A raw shader entry point's inout parameters are outputs even when the function also has out
            // parameters or a return value. Keep those outputs separate from SpsInputs, which also contains
            // input-only semantics such as SV_VertexID and therefore cannot itself be used as an output.
            var useSeparateInoutOutputs = !isSurfaceShader;
            var structParamMatches = allParamMatches
                .Where(match => match.Groups["semantic"].ToString().IsEmpty())
                .Where(match => !IsOutParam(match))
                .Where(match => IsStructParam(match))
                .ToArray();

            var usedNames = allParamMatches
                .Select(match => match.Groups["name"].ToString())
                .ToHashSet();
            string MakeUniqueName(string desired) {
                var name = desired.MakeUnique(usedNames);
                usedNames.Add(name);
                return name;
            }
            var inputName = MakeUniqueName("input");
            var returnValueName = MakeUniqueName("spsReturnValue");
            var localNames = new Dictionary<string, string>();
            var outputNames = new Dictionary<string, string>();
            string GetLocalName(Match match) {
                var name = match.Groups["name"].ToString();
                if (!localNames.TryGetValue(name, out var localName)) {
                    localName = MakeUniqueName("vanillaInput_" + name);
                    localNames[name] = localName;
                }
                return localName;
            }
            string GetOutputName(Match match) {
                var name = match.Groups["name"].ToString();
                if (!outputNames.TryGetValue(name, out var outputName)) {
                    outputName = MakeUniqueName("spsOutput_" + name);
                    outputNames[name] = outputName;
                }
                return outputName;
            }

            string RenderWithDirectives(Func<Match,string> renderParam, bool preserveCommas, bool requireStatement) {
                var output = new List<string>();
                var hasContent = false;
                foreach (var part in parts) {
                    if (part.StartsWith("#")) {
                        output.Add(part);
                    } else if (part == ",") {
                        if (preserveCommas) output.Add(part);
                    } else {
                        var rendered = renderParam(parsedParamMatches[part]);
                        if (rendered == null) continue;
                        output.Add(rendered);
                        hasContent = true;
                    }
                }
                if (requireStatement && !hasContent) return "";
                return "\n" + output.Join('\n') + "\n";
            }

            var newInputStructBody = RenderWithDirectives(match => {
                if (IsStructParam(match)) return GetBody(match);
                if (match.Groups["semantic"].ToString().IsEmpty() || IsOutParam(match)) return null;
                return $"{match.Groups["type"]} {match.Groups["name"]}{match.Groups["array"]} : {match.Groups["semantic"]};";
            }, preserveCommas: false, requireStatement: false);

            var structParamNames = structParamMatches
                .Select(match => match.Groups["name"].ToString())
                .Distinct()
                .ToArray();
            var vanillaStructDefines = structParamNames.Length == 1
                ? RenderWithDirectives(match => {
                    if (!IsStructParam(match) || match.Groups["name"].ToString() != structParamNames[0]) return null;
                    var typeName = match.Groups["type"].ToString();
                    return "#define SPS_VANILLA_STRUCT_EXISTS\n"
                           + "#define SPS_VANILLA_VERT_PARAM_TYPE " + typeName + "\n"
                           + GetKeywordDefinesFromStruct(GetBody(match), "SPS_VANILLA_STRUCT");
                }, preserveCommas: false, requireStatement: true)
                : "";

            string RenderParamList(string firstParam, Func<Match,string> renderParam) {
                var output = new List<string>();
                var hasParam = firstParam != null;
                var conditionalStack = new Stack<(bool before, bool anyBranch)>();
                if (hasParam) output.Add(firstParam);
                foreach (var part in parts) {
                    if (part.StartsWith("#")) {
                        output.Add(part);
                        var directive = Regex.Match(part, @"^#\s*(\w+)").Groups[1].ToString();
                        if (directive == "if" || directive == "ifdef" || directive == "ifndef") {
                            conditionalStack.Push((hasParam, false));
                        } else if ((directive == "else" || directive == "elif") && conditionalStack.Count > 0) {
                            var conditional = conditionalStack.Pop();
                            conditional.anyBranch |= hasParam;
                            hasParam = conditional.before;
                            conditionalStack.Push(conditional);
                        } else if (directive == "endif" && conditionalStack.Count > 0) {
                            var conditional = conditionalStack.Pop();
                            hasParam |= conditional.anyBranch;
                        }
                        continue;
                    }
                    if (part == ",") continue;
                    var paramMatch = parsedParamMatches[part];
                    var rendered = renderParam(paramMatch);
                    if (rendered == null) continue;
                    output.Add((hasParam ? ", " : "") + rendered);
                    hasParam = true;
                }
                return "\n" + output.Join('\n') + "\n";
            }

            var structModifier = isSurfaceShader
                                 && structParamMatches.Any(IsInoutParam)
                ? "inout "
                : "";
            var newVertParams = RenderParamList(structModifier + "SpsInputs " + inputName, match => {
                if (IsOutParam(match)) return match.Value;
                var embeddedInput = IsStructParam(match) || match.Groups["semantic"].ToString().IsNotEmpty();
                if (useSeparateInoutOutputs && embeddedInput && IsInoutParam(match)) {
                    var modifier = Regex.Replace(GetModifier(match), @"\binout\b", "out");
                    var semantic = match.Groups["semantic"].ToString();
                    var semanticSuffix = semantic.IsEmpty() ? "" : " : " + semantic;
                    return $"{modifier} {match.Groups["type"]} {GetOutputName(match)}{match.Groups["array"]}{semanticSuffix}";
                }
                if (embeddedInput) return null;
                return match.Value;
            });

            var beforeVanillaCall = !useSeparateInoutOutputs ? "" : RenderWithDirectives(match => {
                var embeddedInput = IsStructParam(match) || match.Groups["semantic"].ToString().IsNotEmpty();
                if (!embeddedInput || !IsInoutParam(match)) return null;
                var initialValue = IsStructParam(match)
                    ? $"({match.Groups["type"]}){inputName}"
                    : $"{inputName}.{match.Groups["name"]}";
                return $"  {match.Groups["type"]} {GetLocalName(match)} = {initialValue};";
            }, preserveCommas: false, requireStatement: true);
            var afterVanillaCall = !useSeparateInoutOutputs ? "" : RenderWithDirectives(match => {
                var embeddedInput = IsStructParam(match) || match.Groups["semantic"].ToString().IsNotEmpty();
                if (!embeddedInput || !IsInoutParam(match)) return null;
                return $"  {GetOutputName(match)} = {GetLocalName(match)};";
            }, preserveCommas: false, requireStatement: true);

            var vanillaVertArgs = RenderWithDirectives(match => {
                var name = match.Groups["name"].ToString();
                if (IsOutParam(match)) return name;
                var embeddedInput = IsStructParam(match) || match.Groups["semantic"].ToString().IsNotEmpty();
                if (useSeparateInoutOutputs && embeddedInput && IsInoutParam(match)) return GetLocalName(match);
                if (IsStructParam(match)) {
                    return $"({match.Groups["type"]}){inputName}";
                }
                if (match.Groups["semantic"].ToString().IsNotEmpty()) return $"{inputName}.{name}";
                return name;
            }, preserveCommas: true, requireStatement: false);

            return new ParsedParamList {
                inputName = inputName,
                newInputStructBody = newInputStructBody,
                vanillaStructDefines = vanillaStructDefines,
                newVertParams = newVertParams,
                vanillaVertArgs = vanillaVertArgs,
                beforeVanillaCall = beforeVanillaCall,
                afterVanillaCall = afterVanillaCall,
                returnValueName = returnValueName
            };
        }
        
        /**
         * Disables legacy TPS and DPS vertex deformation before SPS is added. Clears their keywords
         * at program and include headers and makes known legacy deformation parameters input-only.
         */
        internal static string DisableLegacyDeformation(string content) {
            // Many locked shaders only test these keywords. Starting the search at the literal
            // "#define" avoids running the indented-line rewrite over every line of those shaders.
            var hasLegacyKeywords = GetRegex(@"#define[ \t]+(?:TPS_Penetrator|RALIV_PENETRATION)\b").IsMatch(content);
            // Poiyomi's optimizer retains enabled #ifdef branches even when it bakes properties into constants.
            const string disableKeywords = "\n#undef TPS_Penetrator\n#undef RALIV_PENETRATION\n";
            StringBuilder withUndefs = null;
            var copiedThrough = 0;
            foreach (var block in ShaderLabParser.ReadBlocks(content)) {
                if (block.kind != "CGPROGRAM" && block.kind != "HLSLPROGRAM"
                    && block.kind != "CGINCLUDE" && block.kind != "HLSLINCLUDE") continue;
                var body = block.bodyStart;
                withUndefs ??= new StringBuilder(content.Length);
                withUndefs.Append(content, copiedThrough, body - copiedThrough).Append(disableKeywords);
                copiedThrough = body;
            }
            if (withUndefs != null) {
                content = withUndefs.Append(content, copiedThrough, content.Length - copiedThrough).ToString();
            }
            if (hasLegacyKeywords) {
                content = GetRegex(@"(?m)^[ \t]*#define[ \t]+(TPS_Penetrator|RALIV_PENETRATION)\b[^\r\n]*")
                    .Replace(content, "#undef $1");
            }

            // These includes contain DPS deformation and its helpers, without unrelated inout functions.
            // Make their parameters input-only so deformation cannot modify the caller's vertex/normal.
            if (content.Contains("RalivDPS_Functions.cginc")
                || content.Contains("XSVert.cginc")
                || content.Contains("PenetratorFunctions.cginc")) {
                content = GetRegex(@"(?m)^[ \t]*#(?:include|include_with_pragmas)[ \t]+""(?:[^""\r\n]*[/\\])?(?:RalivDPS_Functions|XSVert|PenetratorFunctions)\.cginc""[^\r\n]*")
                    .Replace(content, match => "\n#define inout in\n" + match.Value + "\n#undef inout\n");
            }

            // Locked/combined shaders can contain these definitions directly instead of including them.
            if (!content.Contains("PenetratorReshape")
                && !content.Contains("applyRalivDynamicPenetrationSystem")
                && !content.Contains("ApplyTPSPenetrator")) return content;
            var functions = GetRegex(@"(?s:/\*.*?\*/)|//[^\r\n]*|""(?:\\.|[^""\\])*""|(?<function>\bvoid\s+(?:PenetratorReshape|applyRalivDynamicPenetrationSystem|ApplyTPSPenetrator)\s*\([^;{}]*\)\s*\{)");
            foreach (var match in functions.Matches(content).Cast<Match>()
                         .Where(m => m.Groups["function"].Success).Reverse()) {
                var close = ShaderLabParser.FindClosingBrace(content, match.Index + match.Length - 1);
                content = content.Substring(0, close + 1) + "\n#undef inout\n" + content.Substring(close + 1);
                content = content.Substring(0, match.Index) + "\n#define inout in\n" + content.Substring(match.Index);
            }
            return content;
        }

    }
}
