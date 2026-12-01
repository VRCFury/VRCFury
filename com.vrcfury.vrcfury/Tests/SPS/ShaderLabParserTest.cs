using System;
using System.Collections.Generic;
using NUnit.Framework;
using VF.Builder.Haptics.Patcher;

public class ShaderLabParserTest {
    /** Preserves an opaque GLSL program and rewrites the CG pass that follows it. */
    [Test]
    public void PreservesRawGlslWhileRewritingCgPasses() {
        const string glsl = "GLSLPROGRAM\n#if VERTEX\n void main() {\n#endif\nENDGLSL";
        const string cg = "CGPROGRAM\nbody\nENDCG";
        var source = "SubShader { Pass { " + glsl + " } Pass { " + cg + " } }";
        var patched = ShaderLabParser.WithEachSubShader(source, subShader => ShaderLabParser.WithEachPass(
            subShader,
            pass => ShaderLabParser.WithEachProgram(pass, (program, _) => program.Replace("body", "patched")),
            null
        ));
        StringAssert.Contains(glsl, patched);
        StringAssert.Contains("CGPROGRAM\npatched\nENDCG", patched);
    }

    [Test]
    public void TraversesMultipleCgAndHlslPrograms() {
        var input = @"
before
CGPROGRAM
cg body
ENDCG
between
HLSLPROGRAM
hlsl body
ENDHLSL
after
";
        var visited = new List<bool>();
        var output = ShaderLabParser.WithEachProgram(input, (program, isCg) => {
            visited.Add(isCg);
            return program.ToUpperInvariant();
        });
        Assert.That(visited, Is.EqualTo(new[] { true, false }));
        Assert.That(output, Does.Contain("CG BODY"));
        Assert.That(output, Does.Contain("HLSL BODY"));
        Assert.That(output, Does.Contain("before"));
        Assert.That(output, Does.Contain("after"));
    }

    /** Checks that braces within an embedded program cannot end its enclosing pass. */
    [Test]
    public void TraversesPassWithPreprocessorDependentProgramBraces() {
        var input = @"
Shader ""Hidden/VRCFury/Tests/SpsPatcher/PreprocessorBraces"" {
    SubShader {
        Pass {
            HLSLPROGRAM
#if ENABLE_FEATURE
            if (true) {
#else
            {
#endif
            }
            ENDHLSL
        }
    }
}";
        var output = ShaderLabParser.WithEachSubShader(
            input,
            subShader => ShaderLabParser.WithEachPass(subShader, pass => "PATCHED" + pass, rest => rest)
        );
        Assert.That(output, Does.Contain("PATCHED"));
    }

    [Test]
    public void RewritesOnlyCompleteProgramMarkersAndPreservesTheOtherText() {
        const string input = "CGPROGRAM \t\nbody\nENDCG\n"
            + "// HLSLPROGRAM\nCGPROGRAM_SUFFIX\n"
            + " \tHLSLPROGRAM\nother body\n\tENDHLSL";
        var output = ShaderLabParser.WithEachProgram(input, (program, isCg) =>
            isCg ? "<cg>" + program + "</cg>" : "<hlsl>" + program + "</hlsl>"
        );
        Assert.That(output, Is.EqualTo(
            "CGPROGRAM<cg> \t\nbody\n</cg>ENDCG\n"
            + "// HLSLPROGRAM\nCGPROGRAM_SUFFIX\n"
            + " \tHLSLPROGRAM<hlsl>\nother body\n\t</hlsl>ENDHLSL"
        ));
    }

    /** Checks that inline markers are read and ShaderLab commands after ENDCG are preserved. */
    [Test]
    public void ReadsInlineCgIncludeAndProgramMarkers() {
        const string input = "SubShader { /* CGINCLUDE ignored ENDCG */\n"
            + "Tags { \"Description\" = \"CGINCLUDE\" }\n"
            + "HLSLINCLUDE\nfloat CGINCLUDE;\nENDHLSL\n"
            + "CGINCLUDE // shared code\nfloat shared; ENDCG\n"
            + "Pass /* outer /* inner */ comment */ { CGPROGRAM #pragma vertex vert\n"
            + "/* ENDCG */ float4 vert() { return 0; } ENDCG Cull Off }\n"
            + "CGPROGRAM #pragma surface surf Lambert\nENDCG }";
        var includes = new List<string>();
        ShaderLabParser.WithEachIncludeBlock(input, (include, isCg) => {
            if (isCg) includes.Add(include);
        });
        Assert.That(includes, Is.EqualTo(new[] { " // shared code\nfloat shared; " }));
        var passPrograms = 0;
        var surfacePrograms = 0;
        var output = ShaderLabParser.WithEachSubShader(input, subShader => ShaderLabParser.WithEachPass(
            subShader,
            pass => ShaderLabParser.WithEachProgram(pass, (program, isCg) => {
                Assert.That(isCg, Is.True);
                Assert.That(program, Is.EqualTo(" #pragma vertex vert\n/* ENDCG */ float4 vert() { return 0; } "));
                passPrograms++;
                return program.Replace("return 0", "return 1");
            }),
            rest => ShaderLabParser.WithEachProgram(rest, (program, _) => {
                Assert.That(program, Does.Contain("#pragma surface"));
                surfacePrograms++;
                return program;
            })
        ));
        Assert.That(passPrograms, Is.EqualTo(1));
        Assert.That(surfacePrograms, Is.EqualTo(1));
        Assert.That(output, Does.Contain("return 1; } ENDCG Cull Off"));
    }

    /** Reproduces a locked Goo shadow pass disabled by an outer block comment. */
    [Test]
    public void SkipsCommentedOutPassesAndPrograms() {
        const string disabledPass = @"
    /* Disabled shadow pass
    Pass {
        CGPROGRAM
        /* Comment from the copied shader code */
        ENDCG
    }
    */";
        var shader = "SubShader {\n" + disabledPass + @"
    Pass {
        CGPROGRAM
        active
        ENDCG
    }
}";
        var visited = 0;
        var output = ShaderLabParser.WithEachSubShader(shader, subShader => ShaderLabParser.WithEachPass(
            subShader,
            pass => ShaderLabParser.WithEachProgram(pass, (program, _) => {
                visited++;
                return program.Replace("active", "patched");
            }),
            rest => ShaderLabParser.WithEachProgram(rest, (_, _) => throw new Exception("Unexpected program"))
        ));
        Assert.That(visited, Is.EqualTo(1));
        Assert.That(output, Does.Contain(disabledPass));
        Assert.That(output, Does.Contain("patched"));
    }

    /** Checks that comments and braces sharing a line with ENDCG survive rewriting. */
    [TestCase(" // end of program", "\n    }")]
    [TestCase(" /* end of program */", "\n    }")]
    [TestCase("", " }")]
    public void PreservesShaderLabTextAfterProgramEnd(string comment, string closingBrace) {
        var input = "Pass {\n    CGPROGRAM\n    body\n    ENDCG" + comment + closingBrace;
        var output = ShaderLabParser.WithEachPass(
            input,
            pass => ShaderLabParser.WithEachProgram(pass, (program, _) => program.Replace("body", "patched")),
            rest => rest
        );
        Assert.That(output, Does.Contain("CGPROGRAM\n    patched\n    ENDCG" + comment));
        Assert.That(output, Does.EndWith("}"));
    }
}
