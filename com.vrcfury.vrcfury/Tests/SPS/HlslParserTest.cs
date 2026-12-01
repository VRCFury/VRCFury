using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using VF.Builder.Haptics.Patcher;

public class HlslParserTest {
    [Test]
    public void IncludeSearchPreservesMatchSpansAndGroups() {
        const string source = "\r\n\t#include \"First.inc\"\r\n"
            + "code #include \"Inline.inc\"\r\n"
            + "\n  #include_with_pragmas \"Second.inc\"\n"
            + "#include  \"WrongWhitespace.inc\"\n"
            + "#include_with_hyphen \"WrongKeyword.inc\"\n"
            + "#include \"Multiline\nPath.inc\"\n"
            + "#include\t\"Last.inc\"";
        var expected = Regex.Matches(source, @"(?:^|\n)(\s*#(?:include|include_with_pragmas)\s"")([^""]+)("")")
            .Cast<Match>()
            .Select(match => (match.Index, match.Value, match.Groups[1].Value, match.Groups[2].Value));
        var actual = HlslParser.FindIncludes(source)
            .Select(match => (match.Index, match.Value, match.Groups[1].Value, match.Groups[2].Value));
        Assert.That(actual, Is.EqualTo(expected));
    }

    [Test]
    public void ReadsPragmasAndStructFieldsFromSource() {
        const string source = "#pragma target 3.0\n#pragma vertex vert // entry point\n"
            + "struct Input { /* float decoy : COLOR; */ float4 position : POSITION; };";
        var pragma = HlslParser.FindPragma(source, "vertex");
        Assert.That(pragma.Groups[2].Value, Is.EqualTo("vert"));
        Assert.That(pragma.Groups[3].Value, Is.EqualTo(" // entry point"));
        Assert.That(HlslParser.FindShaderTargets(source)[0].Groups[2].Value, Is.EqualTo("3.0"));

        var body = HlslParser.FindStructBody(source, "Input");
        var fields = HlslParser.FindSemanticFields(HlslParser.RemoveComments(body)).ToArray();
        Assert.That(fields, Is.EqualTo(new[] { ("float4", "position", "POSITION") }));
        Assert.That(HlslParser.FindStructBody(source, "Missing"), Is.Null);
    }

    [Test]
    public void ReadsFunctionDefinitionAndPreservesConditionalParameters() {
        const string source = "float4 vert(float4 position : POSITION,\n#if ENABLE_UV\n"
            + "float2 uv : TEXCOORD0,\n#endif\nuint id : SV_VertexID) : SV_POSITION { return position; }\n"
            + "void call() { vert(position, uv, id); }";
        var signature = HlslParser.FindFunctionCandidates(source, "vert").Single();
        Assert.That(signature.returnTypeName, Is.EqualTo("float4"));
        Assert.That(signature.returnSemantic, Is.EqualTo("SV_POSITION"));

        var (parts, parameters) = HlslParser.ParseParameters(signature.paramList);
        Assert.That(parts, Does.Contain("#if ENABLE_UV"));
        Assert.That(parts, Does.Contain("#endif"));
        Assert.That(parameters.Values.Select(parameter => parameter.Groups["name"].Value),
            Is.EquivalentTo(new[] { "position", "uv", "id" }));
    }
}
