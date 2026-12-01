/** Shader code shared by the program rewrite and shader import tests. */
internal static class SpsShaderTestSources {
    internal const string Common = @"
struct AppData {
    float4 vertex : POSITION;
    float3 normal : NORMAL;
    float4 tangent : TANGENT;
};

struct VertexOutput {
    float4 position : SV_POSITION;
};

float4 frag() : SV_Target {
    return 0;
}
";
}
